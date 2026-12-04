namespace InterviewOverlay.Pipeline;

// Energy gate, not a semantic speech classifier. Suppresses low-level noise and
// isolated clicks; transcript progress and utterance limits bound sustained noise.
internal sealed class SpeechActivityGate
{
    private double _onsetSeconds;
    private float _noiseFloor = 0.003f;

    public bool IsActive(float rms, TimeSpan duration, bool inSpeech)
    {
        if (!float.IsFinite(rms) || rms < 0) return false;
        var threshold = Math.Max(inSpeech ? 0.009f : 0.012f,
            _noiseFloor * (inSpeech ? 1.6f : 2.4f));
        if (rms < threshold)
        {
            _onsetSeconds = 0;
            if (!inSpeech)
                _noiseFloor = Math.Clamp(_noiseFloor * 0.95f + rms * 0.05f, 0.001f, 0.012f);
            return false;
        }
        if (inSpeech) return true;
        _onsetSeconds += Math.Clamp(duration.TotalSeconds, 0, 0.1);
        return _onsetSeconds >= 0.12;
    }

    public void Reset()
    {
        _onsetSeconds = 0;
        _noiseFloor = 0.003f;
    }
}
