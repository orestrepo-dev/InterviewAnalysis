namespace InterviewOverlay.Pipeline;

internal static class VoiceTurnContext
{
    public static string Combine(IEnumerable<string> fragments) =>
        string.Join("\n", fragments.Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => part.Trim()));
}
