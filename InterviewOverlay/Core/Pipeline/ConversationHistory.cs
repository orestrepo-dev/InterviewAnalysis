using System.IO;
using System.Text.Json;

namespace InterviewOverlay.Pipeline;

internal sealed class ConversationHistory
{
    private readonly string _path;
    public List<Dictionary<string, string>> Messages { get; }

    public ConversationHistory(string path)
    {
        _path = path;
        Messages = File.Exists(path)
            ? JsonSerializer.Deserialize<List<Dictionary<string, string>>>(File.ReadAllText(path))
                ?? throw new InvalidDataException("Saved conversation is empty or invalid.")
            : new();
        if (Messages.Count % 2 != 0 || Messages.Where((message, index) =>
                !message.TryGetValue("role", out var role) ||
                role != (index % 2 == 0 ? "user" : "assistant") ||
                !message.ContainsKey("content")).Any())
            throw new InvalidDataException("Saved conversation has invalid turns.");
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temporaryPath = _path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Messages));
        File.Move(temporaryPath, _path, overwrite: true);
        ExportMarkdown();
    }

    public string ExportMarkdown()
    {
        var path = Path.ChangeExtension(_path, ".md");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var text = new System.Text.StringBuilder("# Questions and answers\n\nCompleted answers in the current session. Requests include any supplied screen context.\n\n");
        for (var index = 0; index + 1 < Messages.Count; index += 2)
        {
            text.AppendLine($"## Question / request {index / 2 + 1}\n");
            text.AppendLine(Messages[index]["content"]);
            text.AppendLine("\n### Answer\n");
            text.AppendLine(Messages[index + 1]["content"]);
            text.AppendLine();
        }
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, text.ToString());
        File.Move(temporaryPath, path, overwrite: true);
        return path;
    }

    public void StartNewSession()
    {
        if (Messages.Count > 0)
        {
            Save();
            var archive = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_path))!,
                $"session-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
            File.Copy(_path, archive);
            File.Copy(Path.ChangeExtension(_path, ".md"), Path.ChangeExtension(archive, ".md"));
        }
        Messages.Clear();
        Save();
    }
}
