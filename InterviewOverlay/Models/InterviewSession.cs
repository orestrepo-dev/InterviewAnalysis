namespace InterviewOverlay.Models;

public class InterviewSession
{
    public string SessionId { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public string ScreenText { get; set; } = string.Empty;
    public string AudioTranscript { get; set; } = string.Empty;
    public List<AiResponse> Responses { get; set; } = new();
    public bool IsActive { get; set; }
}
