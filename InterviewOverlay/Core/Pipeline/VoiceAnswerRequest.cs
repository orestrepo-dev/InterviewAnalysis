namespace InterviewOverlay.Pipeline;

internal static class VoiceAnswerRequest
{
    public static bool TryBuild(string transcript, out string request)
    {
        request = string.Empty;
        if (string.IsNullOrWhiteSpace(transcript)) return false;
        request = "MANUAL ANSWER NOW: The user explicitly requests a useful reply to the latest " +
            "speech below, even if it is conversational or was previously filtered. Begin with <ANSWER>; " +
            "do not return <NO_QUESTION>. Use prior context. If this is only an acknowledgment or " +
            "incomplete speech, offer a brief natural response or ask a focused clarification; " +
            "do not invent a technical task. For a code change, show the actual changed code.\n\n" +
            transcript.Trim();
        return true;
    }
}
