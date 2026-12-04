using System.Text.RegularExpressions;

namespace InterviewOverlay.Pipeline;

internal static class VoiceTranscriptFilter
{
    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "ah", "alright", "and", "eh", "hmm", "hm", "like", "mm", "oh",
        "okay", "ok", "right", "so", "uh", "um", "yeah", "yep", "yes",
        "no", "sure", "interesting", "great", "cool", "exactly", "thanks",
        "thank", "you", "that's", "that", "very", "really", "quite",
        "uhu", "uhuh", "uhhuh", "mhm", "mhmm", "mmhm", "mmhmm", "mmm",
        "yup", "true", "correct", "agreed", "understood", "absolutely",
        "definitely", "indeed", "perfect", "nice", "awesome", "excellent",
        "totally", "certainly", "sorry", "alrighty"
    };

    // Match complete acknowledgment phrases before individual filler words. Only strip
    // them at the start, so real requests containing these words remain intact.
    private static readonly Regex AcknowledgmentPrefix = new(
        @"^(?:(?:i see what you mean|i (?:understand|see|agree|got it)|got it|that makes sense|makes sense|" +
        @"fair enough|of course|sounds (?:good|great)|that's (?:right|true|correct|fine|good|great)|" +
        @"i get it|i got you|i'm following|i am following|" +
        @"i'm with you|i am with you|i follow|i hear you|good (?:point|question|to know)|" +
        @"that's (?:very )?helpful|that sounds (?:good|great)|" +
        @"thank you (?:so much|for (?:explaining|sharing|your time))|thanks for that|" +
        @"thanks for (?:explaining|sharing)|appreciate it|no problem|no worries|" +
        @"give me (?:a|one) (?:second|moment|minute)|just (?:a|one) (?:second|moment|minute)|" +
        @"one (?:second|moment|minute)|hold on|hang on|take your time|" +
        @"let me think(?: about that)?|let's see|you know|" +
        @"can you hear me|i can hear you|you're muted|you are muted|" +
        @"let me share my screen|i'm sharing my screen|let me open my ide|" +
        @"m+h*m+|u+h+u+|uh huh|mm hmm|" +
        string.Join("|", Fillers.Select(Regex.Escape)) + @")\b\s*)+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private const string Sound = @"(?:cough(?:s|ed|ing)?|(?:throat[ -]+clear(?:s|ed|ing)?)|(?:clear(?:s|ed|ing)?\s+(?:(?:his|her|their|my|the|a)\s+)?throat)|sneez(?:e|es|ed|ing)|sigh(?:s|ed|ing)?|laugh(?:s|ed|ing|ter)?|breath(?:s|ing)?|sniff(?:s|ed|ing)?|silence|background\s+noise|music|inaudible|unintelligible)";

    private static readonly HashSet<string> ShortRequests = new(StringComparer.OrdinalIgnoreCase)
    {
        "why", "example", "examples", "complexity", "tradeoffs", "alternatives",
        "elaborate", "clarify", "continue", "repeat", "again", "code",
        "shorter", "simpler", "summarize", "python", "sql", "javascript", "typescript",
        "java", "csharp", "async", "iterative", "recursive"
    };

    public static bool IsQuestionCandidate(string transcript)
    {
        // Strip sound annotations, retaining any real question alongside them.
        var speech = Regex.Replace(transcript,
            @"\[\s*" + Sound + @"\s*\]|\(\s*" + Sound + @"\s*\)|\*\s*" + Sound + @"\s*\*",
            " ", RegexOptions.IgnoreCase);
        // Whisper can also emit plain descriptions instead of bracketed annotations.
        speech = Regex.Replace(speech, @"\b" + Sound + @"\b", " ", RegexOptions.IgnoreCase);
        var words = Regex.Split(speech.Replace('\u2019', '\''), @"[^\p{L}\p{N}']+")
            .Where(word => !string.IsNullOrWhiteSpace(word)).ToArray();

        var descriptionWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "it", "it's", "its", "is", "was", "just", "only", "a", "an", "the",
            "someone", "somebody", "person", "he", "she", "they", "his", "her", "their"
        };
        if (!string.Equals(speech, transcript, StringComparison.Ordinal) &&
            words.All(word => Fillers.Contains(word) || descriptionWords.Contains(word)))
            return false;

        var normalizedSpeech = string.Join(" ", words).Replace('\u2019', '\'');
        var remainder = AcknowledgmentPrefix.Replace(normalizedSpeech, string.Empty);
        var meaningfulCount = remainder.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Count(word => !Fillers.Contains(word));
        // Whisper frequently omits question marks on one-word follow-ups.
        return ShortRequests.Contains(remainder.Trim()) || meaningfulCount >= 2 ||
               (meaningfulCount == 1 && speech.TrimEnd().EndsWith('?'));
    }
}
