namespace InterviewOverlay.Models;

public class AiResponse
{
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string Prompt { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public bool IsComplete { get; set; }
}
