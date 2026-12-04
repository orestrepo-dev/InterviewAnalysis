namespace InterviewOverlay.Pipeline;

// Coalesce captures made while an answer streams into one follow-up. The screen
// text itself stays in MainWindow's capture list until that request consumes it.
internal sealed class VoiceScreenFollowUp
{
    private string? _request;

    public void Request(string transcript)
    {
        _request = "Use the newly captured screen together with our conversation to provide a coding follow-up. " +
            "If an IDE, code, or a programming task is visible, provide the implementation, fix, or tests " +
            "and explain where to apply them. Do not merely repeat the previous spoken answer. " +
            "If the task is unclear, ask for the missing requirement instead of inventing code. " +
            "Latest available speech (may be incomplete):\n" + transcript;
    }

    public bool TryTake(out string request)
    {
        request = _request ?? string.Empty;
        var pending = _request is not null;
        _request = null;
        return pending;
    }

    public void Clear() => _request = null;
}
