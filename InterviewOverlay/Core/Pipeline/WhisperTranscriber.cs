using System.IO;
using System.Text;
using Whisper.net;
using Whisper.net.Ggml;

namespace InterviewOverlay.Pipeline;

public class WhisperTranscriber : IDisposable
{
    private WhisperFactory? _factory;
    private WhisperProcessor? _processor;

    public async Task InitializeAsync()
    {
        var modelPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ggml-tiny.bin");
        if (!File.Exists(modelPath))
        {
            await using var modelStream = await WhisperGgmlDownloader.GetGgmlModelAsync(GgmlType.Tiny);
            await using var fileStream = File.OpenWrite(modelPath);
            await modelStream.CopyToAsync(fileStream);
        }

        _factory = WhisperFactory.FromPath(modelPath);
        _processor = _factory.CreateBuilder()
            .WithLanguage("en")
            .Build();
    }

    public async Task<string> TranscribeCurrentBufferAsync(string wavPath)
    {
        if (_processor is null)
            throw new InvalidOperationException("Whisper has not been initialized.");

        await using var fileStream = File.OpenRead(wavPath);
        var sb = new StringBuilder();

        await foreach (var segment in _processor.ProcessAsync(fileStream))
        {
            sb.Append(segment.Text);
        }

        return sb.ToString().Trim();
    }

    public void Dispose()
    {
        _processor?.Dispose();
        _factory?.Dispose();
    }
}
