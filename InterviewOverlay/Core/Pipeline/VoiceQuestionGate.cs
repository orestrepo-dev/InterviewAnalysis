using System.Text.RegularExpressions;

namespace InterviewOverlay.Pipeline;

internal sealed class VoiceQuestionGate
{
    private static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(8);
    private readonly Dictionary<string, DateTimeOffset> _recent = new();

    public bool TryAccept(string transcript, DateTimeOffset now)
    {
        if (!VoiceTranscriptFilter.IsQuestionCandidate(transcript))
            return false;

        foreach (var key in _recent.Where(entry => now - entry.Value >= DuplicateWindow)
                     .Select(entry => entry.Key).ToArray())
            _recent.Remove(key);

        // Ignore punctuation/casing differences; preserve changed technical details.
        var keyText = Regex.Replace(transcript.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();
        if (_recent.ContainsKey(keyText))
            return false;
        _recent[keyText] = now;
        return true;
    }

    public void Clear() => _recent.Clear();
}
