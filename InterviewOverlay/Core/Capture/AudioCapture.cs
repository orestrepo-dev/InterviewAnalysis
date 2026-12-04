using System.IO;
using System.Threading.Channels;
using InterviewOverlay.Pipeline;
using NAudio.Wave;

namespace InterviewOverlay.Capture;

public class AudioCapture : IDisposable
{
    private readonly SpeechActivityGate _activity = new();
    private static readonly TimeSpan SilenceDuration = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan PreRollDuration = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan PartialTranscriptionInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaximumUtteranceDuration = TimeSpan.FromSeconds(20);

    private readonly object _gate = new();
    private readonly WhisperTranscriber _transcriber;
    private WasapiLoopbackCapture? _capture;
    private Channel<AudioSegment>? _segments;
    private WaveFormat? _waveFormat;
    private readonly Queue<byte[]> _preRoll = new();
    private readonly List<byte[]> _utterance = new();
    private int _preRollBytes;
    private int _utteranceBytes;
    private int _speechBytes;
    private DateTime _lastSpeechAt;
    private DateTime _utteranceStartedAt;
    private DateTime _lastPartialTranscriptionAt;
    private bool _inSpeech;
    private int _utteranceId;
    private string _partialText = "";
    private DateTime _lastTranscriptProgressAt;
    private static readonly TimeSpan TranscriptStallDuration = TimeSpan.FromSeconds(4.5);
    private bool _disposed;
    private System.Threading.Timer? _silenceTimer;

    public event Action<string>? OnTranscription;
    public event Action<string>? OnPartialTranscription;
    public event Action<string>? OnCaptureStatus;

    public AudioCapture(WhisperTranscriber transcriber)
    {
        _transcriber = transcriber;
    }

    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_capture?.CaptureState == NAudio.CoreAudioApi.CaptureState.Capturing)
                return;
            if (_capture is not null)
                throw new InvalidOperationException("Audio capture is still stopping.");

            var capture = new WasapiLoopbackCapture();
            _capture = capture;
            _waveFormat = capture.WaveFormat;
            Log($"Audio capture format: {_waveFormat}");
            _segments = Channel.CreateBounded<AudioSegment>(new BoundedChannelOptions(1)
            {
                SingleReader = true,
                SingleWriter = true,
                FullMode = BoundedChannelFullMode.DropOldest
            });
            ResetUtterance();
            _activity.Reset();
            _preRoll.Clear();
            _preRollBytes = 0;
            OnCaptureStatus?.Invoke("Listening to computer audio — play a question.");

            var reader = _segments.Reader;
            var format = _waveFormat;
            _ = Task.Run(() => ProcessSegmentsAsync(reader, format));

            capture.DataAvailable += OnDataAvailable;
            capture.RecordingStopped += OnRecordingStopped;
            capture.StartRecording();
            _silenceTimer = new System.Threading.Timer(_ =>
            {
                lock (_gate)
                {
                    if (_inSpeech && _waveFormat is not null &&
                        (DateTime.UtcNow - _lastSpeechAt >= SilenceDuration ||
                         DateTime.UtcNow - _utteranceStartedAt >= MaximumUtteranceDuration ||
                         (_partialText.Length == 0 && DateTime.UtcNow - _utteranceStartedAt >= TimeSpan.FromSeconds(6)) ||
                         (_partialText.Length > 0 && DateTime.UtcNow - _lastTranscriptProgressAt >= TranscriptStallDuration)))
                        FinalizeUtterance();
                }
            }, null, TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(150));
        }
    }

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        lock (_gate)
        {
            if (_segments is null || _waveFormat is null || e.BytesRecorded == 0)
                return;

            var data = new byte[e.BytesRecorded];
            Buffer.BlockCopy(e.Buffer, 0, data, 0, e.BytesRecorded);
            var rms = CalculateRms(data, _waveFormat);
            var speechDetected = _activity.IsActive(rms,
                TimeSpan.FromSeconds((double)data.Length / _waveFormat.AverageBytesPerSecond), _inSpeech);
            var now = DateTime.UtcNow;

            if (!_inSpeech)
            {
                _preRoll.Enqueue(data);
                _preRollBytes += data.Length;
                TrimPreRoll(_waveFormat);

                if (!speechDetected)
                    return;

                _inSpeech = true;
                _utteranceId++;
                _partialText = "";
                _lastTranscriptProgressAt = now;
                _utteranceStartedAt = now;
                _lastSpeechAt = now;
                _lastPartialTranscriptionAt = now;
                foreach (var buffered in _preRoll)
                {
                    _utterance.Add(buffered);
                    _utteranceBytes += buffered.Length;
                }
                _preRoll.Clear();
                _preRollBytes = 0;
                _speechBytes += data.Length;
                Log($"Speech detected (RMS {rms:F4}).");
                OnCaptureStatus?.Invoke("Speech detected — waiting for the question to finish...");
            }
            else
            {
                _utterance.Add(data);
                _utteranceBytes += data.Length;

                if (speechDetected)
                {
                    _lastSpeechAt = now;
                    _speechBytes += data.Length;
                }
            }

            if (now - _lastSpeechAt >= SilenceDuration ||
                now - _utteranceStartedAt >= MaximumUtteranceDuration)
            {
                FinalizeUtterance();
            }
            else if (_inSpeech &&
                     _speechBytes >= _waveFormat.AverageBytesPerSecond / 4 &&
                     now - _lastPartialTranscriptionAt >= PartialTranscriptionInterval)
            {
                QueueUtterance(isFinal: false);
                _lastPartialTranscriptionAt = now;
            }
        }
    }

    private void TrimPreRoll(WaveFormat format)
    {
        var maximumBytes = (int)(format.AverageBytesPerSecond * PreRollDuration.TotalSeconds);
        while (_preRollBytes > maximumBytes && _preRoll.TryDequeue(out var oldest))
            _preRollBytes -= oldest.Length;
    }

    private void FinalizeUtterance()
    {
        var minimumSpeechBytes = _waveFormat!.AverageBytesPerSecond / 4;
        if (_speechBytes >= minimumSpeechBytes)
            QueueUtterance(isFinal: true);
        else
            OnCaptureStatus?.Invoke("Listening ? brief noise ignored.");

        ResetUtterance();
    }

    private void QueueUtterance(bool isFinal)
    {
        var segment = new byte[_utteranceBytes];
        var offset = 0;
        foreach (var buffer in _utterance)
        {
            Buffer.BlockCopy(buffer, 0, segment, offset, buffer.Length);
            offset += buffer.Length;
        }

        _segments?.Writer.TryWrite(new AudioSegment(segment, isFinal, _utteranceId));
    }

    private void ResetUtterance()
    {
        _utterance.Clear();
        _utteranceBytes = 0;
        _speechBytes = 0;
        _inSpeech = false;
    }

    private static float CalculateRms(byte[] data, WaveFormat format)
    {
        var sumSquares = 0d;
        var sampleCount = 0;

        foreach (var sample in DecodeMonoSamples(data, format))
        {
            sumSquares += sample * sample;
            sampleCount++;
        }

        return sampleCount == 0 ? 0 : (float)Math.Sqrt(sumSquares / sampleCount);
    }

    private static float[] DecodeMonoSamples(byte[] data, WaveFormat format)
    {
        var standardFormat = format.Encoding == WaveFormatEncoding.Extensible &&
                             format is WaveFormatExtensible extensible
            ? extensible.ToStandardWaveFormat()
            : format;
        var bytesPerSample = format.BitsPerSample / 8;
        var channels = format.Channels;
        var blockAlign = format.BlockAlign;
        if (bytesPerSample == 0 || channels == 0 || blockAlign < bytesPerSample * channels)
            throw new InvalidDataException($"Unsupported audio format: {format}");

        var frameCount = data.Length / blockAlign;
        var monoSamples = new float[frameCount];
        for (var frame = 0; frame < frameCount; frame++)
        {
            double sum = 0;
            var frameOffset = frame * blockAlign;
            for (var channel = 0; channel < channels; channel++)
            {
                var sampleOffset = frameOffset + channel * bytesPerSample;
                sum += standardFormat.Encoding switch
                {
                    WaveFormatEncoding.IeeeFloat when format.BitsPerSample == 32 =>
                        BitConverter.ToSingle(data, sampleOffset),
                    WaveFormatEncoding.Pcm => format.BitsPerSample switch
                    {
                        8 => (data[sampleOffset] - 128) / 128d,
                        16 => BitConverter.ToInt16(data, sampleOffset) / 32768d,
                        24 => ReadInt24(data, sampleOffset) / 8388608d,
                        32 => BitConverter.ToInt32(data, sampleOffset) / 2147483648d,
                        _ => throw new InvalidDataException($"Unsupported PCM bit depth: {format.BitsPerSample}")
                    },
                    _ => throw new InvalidDataException($"Unsupported audio encoding: {standardFormat.Encoding}")
                };
            }

            monoSamples[frame] = (float)(sum / channels);
        }

        return monoSamples;
    }

    private static byte[] ConvertToWhisperPcm(byte[] data, WaveFormat sourceFormat)
    {
        const int targetSampleRate = 16000;
        var monoSamples = DecodeMonoSamples(data, sourceFormat);
        if (monoSamples.Length == 0)
            throw new InvalidDataException("The captured audio segment was empty.");

        var outputCount = Math.Max(1, (int)Math.Round(
            monoSamples.Length * (double)targetSampleRate / sourceFormat.SampleRate));
        var pcm = new byte[outputCount * sizeof(short)];

        for (var i = 0; i < outputCount; i++)
        {
            var sourcePosition = i * (double)sourceFormat.SampleRate / targetSampleRate;
            var leftIndex = Math.Min((int)sourcePosition, monoSamples.Length - 1);
            var rightIndex = Math.Min(leftIndex + 1, monoSamples.Length - 1);
            var fraction = sourcePosition - leftIndex;
            var sample = monoSamples[leftIndex] +
                         (monoSamples[rightIndex] - monoSamples[leftIndex]) * fraction;
            var clamped = Math.Clamp(sample, -1f, 1f);
            var pcmSample = (short)Math.Round(clamped * (clamped < 0 ? 32768 : 32767));
            BitConverter.TryWriteBytes(pcm.AsSpan(i * sizeof(short), sizeof(short)), pcmSample);
        }

        return pcm;
    }

    private static int ReadInt24(byte[] data, int offset)
    {
        var value = data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16);
        return (value & 0x800000) == 0 ? value : value | unchecked((int)0xFF000000);
    }

    private async Task ProcessSegmentsAsync(ChannelReader<AudioSegment> reader, WaveFormat format)
    {
        await foreach (var segment in reader.ReadAllAsync())
        {
            var path = Path.Combine(Path.GetTempPath(), $"InterviewOverlay-{Guid.NewGuid():N}.wav");
            try
            {
                var pcm = ConvertToWhisperPcm(segment.AudioData, format);
                using (var writer = new WaveFileWriter(path, new WaveFormat(16000, 16, 1)))
                    writer.Write(pcm, 0, pcm.Length);

                if (segment.IsFinal)
                    OnCaptureStatus?.Invoke("Question captured — transcribing...");

                var text = await _transcriber.TranscribeCurrentBufferAsync(path);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    Log($"{(segment.IsFinal ? "Final" : "Partial")} transcription completed ({text.Length} chars).");
                    if (segment.IsFinal)
                        OnTranscription?.Invoke(text);
                    else
                    {
                        var normalized = System.Text.RegularExpressions.Regex.Replace(
                            text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
                        lock (_gate)
                        {
                            if (_inSpeech && segment.UtteranceId == _utteranceId &&
                                normalized != _partialText)
                            {
                                _partialText = normalized;
                                _lastTranscriptProgressAt = DateTime.UtcNow;
                            }
                        }
                        OnPartialTranscription?.Invoke(text);
                    }
                }
                else if (segment.IsFinal)
                {
                    Log("Speech segment produced no transcription.");
                    OnCaptureStatus?.Invoke("Speech heard, but no words were recognized. Try clearer/louder playback.");
                }
            }
            catch (Exception ex)
            {
                Log($"Transcription failed: {ex}");
                OnCaptureStatus?.Invoke($"Transcription failed: {ex.Message}");
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }

    private static void Log(string message)
    {
        var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
        File.AppendAllText(path, $"[{DateTime.Now}] AUDIO: {message}{Environment.NewLine}");
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        WasapiLoopbackCapture? captureToDispose = null;
        lock (_gate)
        {
            if (sender is WasapiLoopbackCapture capture && ReferenceEquals(capture, _capture))
            {
                if (_inSpeech)
                    FinalizeUtterance();

                _silenceTimer?.Dispose();
                _silenceTimer = null;
                _segments?.Writer.TryComplete();
                _segments = null;
                _waveFormat = null;
                _capture = null;
                captureToDispose = capture;
            }
        }

        captureToDispose?.Dispose();
    }

    private sealed record AudioSegment(byte[] AudioData, bool IsFinal, int UtteranceId);

    public void Stop()
    {
        WasapiLoopbackCapture? capture;
        lock (_gate)
            capture = _capture;

        if (capture?.CaptureState == NAudio.CoreAudioApi.CaptureState.Capturing)
            capture.StopRecording();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
        }

        Stop();
    }
}
