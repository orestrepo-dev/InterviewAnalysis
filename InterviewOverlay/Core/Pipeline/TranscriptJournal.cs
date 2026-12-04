using System.IO;
using System.Text;

namespace InterviewOverlay.Pipeline;

internal sealed class TranscriptJournal
{
    private readonly string _directory;
    public string TranscriptPath => Path.Combine(_directory, "transcript.md");

    public TranscriptJournal(string directory) => _directory = directory;

    public void Append(string text, DateTimeOffset timestamp)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Directory.CreateDirectory(_directory);
        if (!File.Exists(TranscriptPath))
            File.WriteAllText(TranscriptPath,
                "# Computer audio transcript\n\nFinalized speech captured while voice listening is enabled, including filtered speech. " +
                "This is automatic transcription, not an audio recording; recognition may be imperfect. " +
                "Microphone speech is not captured. Timestamps include the local UTC offset.\n\n", Encoding.UTF8);
        File.AppendAllText(TranscriptPath, $"## {timestamp:yyyy-MM-dd HH:mm:ss zzz}\n\n{text.Trim()}\n\n", Encoding.UTF8);
    }

    public void StartNewSession(DateTimeOffset timestamp)
    {
        Directory.CreateDirectory(_directory);
        File.AppendAllText(TranscriptPath, $"\n---\n\nNew session: {timestamp:yyyy-MM-dd HH:mm:ss zzz}\n\n", Encoding.UTF8);
    }

    public string Export(string questionsAndAnswersPath)
    {
        var exportDirectory = Path.Combine(_directory, "exports");
        Directory.CreateDirectory(exportDirectory);
        var path = Path.Combine(exportDirectory, $"interview-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.md");
        var qa = File.Exists(questionsAndAnswersPath) ? File.ReadAllText(questionsAndAnswersPath) : "No completed answers yet.";
        var transcript = File.Exists(TranscriptPath) ? File.ReadAllText(TranscriptPath) : "No transcript recorded yet.";
        File.WriteAllText(path, qa + "\n\n---\n\n" + transcript, Encoding.UTF8);
        return path;
    }
}
