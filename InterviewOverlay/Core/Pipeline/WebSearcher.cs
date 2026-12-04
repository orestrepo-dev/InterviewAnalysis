using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace InterviewOverlay.Pipeline;

public class WebSearcher
{
    private readonly HttpClient _http;

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    private static void Log(string msg)
    {
        File.AppendAllText(LogPath, $"[{DateTime.Now}] SEARCH: {msg}\n");
    }

    public WebSearcher()
    {
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
    }

    public async Task<string> SearchForProblemAsync(string screenText)
    {
        try
        {
            // Extract a likely problem title from the OCR text
            var query = ExtractSearchQuery(screenText);
            if (string.IsNullOrWhiteSpace(query))
                return string.Empty;

            Log($"Searching for: {query}");

            // Use DuckDuckGo HTML search (no API key needed)
            var encodedQuery = Uri.EscapeDataString(query + " solution explanation");
            var url = $"https://html.duckduckgo.com/html/?q={encodedQuery}";

            var response = await _http.GetStringAsync(url);

            // Extract snippets from the HTML results
            var snippets = ExtractSnippets(response);
            var result = string.Join("\n\n", snippets.Take(5));

            Log($"Found {snippets.Count} snippets");
            return result;
        }
        catch (Exception ex)
        {
            Log($"Search failed: {ex.Message}");
            return string.Empty;
        }
    }

    private static string ExtractSearchQuery(string screenText)
    {
        // Try to find a problem title like "2. Add Two Numbers" or "Two Sum"
        // Look for numbered problem titles (LeetCode style)
        var numberedMatch = Regex.Match(screenText, @"(\d+)\.\s+([A-Z][A-Za-z\s\-]+)");
        if (numberedMatch.Success)
            return numberedMatch.Groups[2].Value.Trim() + " leetcode";

        // Look for lines that look like titles (short, capitalized)
        var lines = screenText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 5 && trimmed.Length < 80 &&
                char.IsUpper(trimmed[0]) &&
                !trimmed.Contains("Example") &&
                !trimmed.Contains("Input") &&
                !trimmed.Contains("Output") &&
                !trimmed.Contains("Constraint"))
            {
                return trimmed + " coding interview solution";
            }
        }

        // Fallback: use first 100 chars
        var fallback = screenText.Length > 100 ? screenText[..100] : screenText;
        return fallback + " coding solution";
    }

    private static List<string> ExtractSnippets(string html)
    {
        var snippets = new List<string>();

        // Extract text from result snippets in DuckDuckGo HTML
        var matches = Regex.Matches(html, @"<a class=""result__snippet""[^>]*>(.*?)</a>", RegexOptions.Singleline);
        foreach (Match match in matches)
        {
            var text = Regex.Replace(match.Groups[1].Value, @"<[^>]+>", "").Trim();
            text = System.Net.WebUtility.HtmlDecode(text);
            if (!string.IsNullOrWhiteSpace(text))
                snippets.Add(text);
        }

        // Also try to grab result titles for context
        var titleMatches = Regex.Matches(html, @"<a class=""result__a""[^>]*>(.*?)</a>", RegexOptions.Singleline);
        var titles = new List<string>();
        foreach (Match match in titleMatches)
        {
            var text = Regex.Replace(match.Groups[1].Value, @"<[^>]+>", "").Trim();
            text = System.Net.WebUtility.HtmlDecode(text);
            if (!string.IsNullOrWhiteSpace(text))
                titles.Add(text);
        }

        // Combine titles and snippets
        var combined = new List<string>();
        for (int i = 0; i < Math.Min(titles.Count, snippets.Count); i++)
        {
            combined.Add($"**{titles[i]}**: {snippets[i]}");
        }

        return combined.Count > 0 ? combined : snippets;
    }
}
