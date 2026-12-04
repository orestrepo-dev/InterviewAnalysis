using System.IO;
using System.Net.Http;
using System.Net;
using System.Reflection;
using System.Text;
using InterviewOverlay.Pipeline;

var cases = new (string Text, bool Expected)[]
{
    ("[coughing]", false),
    ("(clears throat)", false),
    ("*throat clearing*", false),
    ("It's just a cough.... it's just a throat clear", false),
    ("He clears his throat.", false),
    ("[cough] [cough]", false),
    ("[background noise]", false),
    ("Okay, yeah, thanks.", false),
    ("", false),
    ("Perfect, awesome, thanks.", false),
    ("Absolutely. I hear you. No problem.", false),
    ("I'm with you. I follow.", false),
    ("I see what you mean. Good point.", false),
    ("That's very helpful. Thanks for that.", false),
    ("Give me a second.", false),
    ("Just one moment. Hold on.", false),
    ("Take your time.", false),
    ("Let me think about that.", false),
    ("Can you hear me?", false),
    ("You're muted.", false),
    ("Let me share my screen.", false),
    ("Let me open my IDE.", false),
    ("In your IDE implement an async Python worker with retries", true),
    ("Write a SQL query to deduplicate rows by their latest timestamp", true),
    ("Now add retries", true),
    ("Fix the function we discussed", true),
    ("Add unit tests", true),
    ("Let me open my IDE. Implement a rate limiter", true),
    ("Thank you so much.", false),
    ("Thanks for explaining. Good to know.", false),
    ("Shorter", true),
    ("Simpler", true),
    ("Summarize", true),
    ("Actually, assume the input is sorted.", true),
    ("No, use constant space.", true),
    ("Why", true),
    ("Example", true),
    ("Complexity", true),
    ("Elaborate", true),
    ("Repeat", true),
    ("Yeah, example", true),
    ("Give me a second. Explain backpressure.", true),
    ("I hear you, but how does failover work?", true),
    ("You're muted. What is the time complexity?", true),
    ("Go on", true),
    ("Can you give me a second example?", true),
    ("That's helpful. Explain the trade-offs.", true),
    ("uhu", false),
    ("uhu, yeah, mhmm, true, yes, I understand.", false),
    ("Uh-huh. Mm-hmm. Yeah.", false),
    ("Mhhhmmm, mhmmmm.", false),
    ("I understand.", false),
    ("Yes, I understand that.", false),
    ("Yeah, true.", false),
    ("True?", false),
    ("That makes sense, got it.", false),
    ("That's right. I see. Of course.", false),
    ("That\u2019s correct. Sounds good.", false),
    ("[coughing] Yeah, I understand.", false),
    ("I agree, absolutely.", false),
    ("Yeah, I understand. Why?", true),
    ("True, but what about scalability?", true),
    ("Mm-hmm, can you explain the trade-off?", true),
    ("I understand distributed systems. Explain consistency models.", true),
    ("Explain what 'I understand' means in this context.", true),
    ("[coughing] How do you handle conflicts?", true),
    ("How would you detect coughing in an audio stream?", true),
    ("Please provide a solution for this", true),
    ("Please provide a solution for this.", true),
    ("Walk me through your approach", true),
    ("I'd like you to solve this", true),
    ("We need a function that removes duplicates", true),
    ("Your task is to design a rate limiter", true),
    ("The solution should also handle empty inputs", true),
    ("Okay, please provide a solution for this", true),
    ("Tell me about yourself", true),
    ("How are you today", true),
    ("I'd like to hear about your background", true),
    ("Why?", true),
    ("What about scalability?", true)
};
foreach (var (text, expected) in cases)
    Check(VoiceTranscriptFilter.IsQuestionCandidate(text) == expected, $"Transcript: {text}");

// Exercise the real SSE parser without network calls or API credentials.
await VerifyStream(new[] { "<NO_", "QUESTION>" }, complete: true, expected: "", turns: 0);
await VerifyStream(new[] { "Use a queue", " to buffer work." }, complete: true,
    expected: "Use a queue to buffer work.", turns: 2);
await VerifyStream(new[] { "Partial answer" }, complete: false, expected: "", turns: 0);
await VerifyStream(Array.Empty<string>(), complete: true, expected: "", turns: 0);
await VerifyStream(new[] { "<ANS", "WER>", "First sentence.", " More detail." },
    complete: true, expected: "First sentence. More detail.", turns: 2);
await VerifyStream(new[] { "<ANSWER>Partial answer" }, complete: false,
    expected: "Partial answer", turns: 0);
await VerifyContextAndCancellation();
await VerifySpokenCoding();
VerifyRendering();
VerifyLiveInterviewState();
Check(VoiceTurnContext.Combine(new[] { "Design a rate limiter", "Also use Redis", "Actually per tenant" }) ==
    "Design a rate limiter\nAlso use Redis\nActually per tenant", "Conversation lost original question or added constraints");
var activity = new SpeechActivityGate();
for (var i = 0; i < 100; i++)
    Check(!activity.IsActive(0.008f, TimeSpan.FromMilliseconds(20), false), "Low background noise started speech");
activity.Reset();
Check(!activity.IsActive(0.1f, TimeSpan.FromMilliseconds(20), false), "Isolated click started speech");
Check(!activity.IsActive(0, TimeSpan.FromMilliseconds(20), false), "Silence started speech");
for (var i = 0; i < 5; i++)
    Check(!activity.IsActive(0.04f, TimeSpan.FromMilliseconds(20), false), "Speech onset was not sustained");
Check(activity.IsActive(0.04f, TimeSpan.FromMilliseconds(20), false), "Sustained speech was missed");
Check(activity.IsActive(0.011f, TimeSpan.FromMilliseconds(20), true), "Speech continuation hysteresis failed");
Check(!activity.IsActive(0, TimeSpan.FromMilliseconds(20), true), "Silence extended speech");
VerifyExports();
Console.WriteLine($"Passed {cases.Length} transcript cases, 6 stream cases, persistence/context/cancellation, rendering and live interview state checks.");

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static void VerifyExports()
{
    var directory = Path.Combine(Path.GetTempPath(), $"InterviewOverlay-export-{Guid.NewGuid():N}");
    var history = new ConversationHistory(Path.Combine(directory, "conversation.json"));
    history.Messages.Add(new() { ["role"] = "user", ["content"] = "Implement a worker" });
    history.Messages.Add(new() { ["role"] = "assistant", ["content"] = "```python\nprint('ready')\n```" });
    history.Save();
    var qaPath = history.ExportMarkdown();
    Check(File.ReadAllText(qaPath).Contains("print('ready')"), "Readable Q&A lost fenced code");
    var journal = new TranscriptJournal(directory);
    var timestamp = new DateTimeOffset(2026, 11, 23, 15, 0, 0, TimeSpan.FromHours(-5));
    journal.Append("", timestamp);
    Check(!File.Exists(journal.TranscriptPath), "Blank transcript created a fake entry");
    journal.Append("Okay", timestamp);
    journal.Append("What would you change for concurrency?", timestamp.AddSeconds(5));
    var export = journal.Export(qaPath);
    var exported = File.ReadAllText(export);
    Check(exported.Contains("Okay") && exported.Contains("concurrency?") && exported.Contains("print('ready')"),
        "Export omitted filtered speech, question, or answer");
    Check(exported.Contains("-05:00"), "Transcript lost timestamp offset");
    history.StartNewSession();
    Check(Directory.GetFiles(directory, "session-*.md").Length == 1,
        "Starting a session lost readable Q&A archive");
    Check(!File.ReadAllText(qaPath).Contains("Implement a worker"), "New session retained old Q&A");
    journal.StartNewSession(timestamp.AddMinutes(10));
    Check(File.ReadAllText(journal.TranscriptPath).Contains("Okay"), "New session erased full transcript");
    Check(File.ReadAllText(export) == exported, "Later session changes modified an exported snapshot");
}

static async Task VerifyStream(string[] chunks, bool complete, string expected, int turns)
{
    var sse = string.Concat(chunks.Select(chunk => "data: " +
        System.Text.Json.JsonSerializer.Serialize(new
        {
            type = "content_block_delta", delta = new { text = chunk }
        }) + "\n\n"));
    // New model streams interleave non-text thinking and signature events.
    sse = "data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"thinking_delta\",\"thinking\":\"reasoning\"}}\n\n" +
          "data: {\"type\":\"content_block_delta\",\"delta\":{\"type\":\"signature_delta\",\"signature\":\"opaque\"}}\n\n" + sse;
    if (complete) sse += "data: {\"type\":\"message_stop\"}\n\n";
    var historyPath = Path.Combine(Path.GetTempPath(), $"InterviewOverlay-tests-{Guid.NewGuid():N}", "conversation.json");
    var client = new AiClient("test-key", historyPath);
    typeof(AiClient).GetField("_http", BindingFlags.NonPublic | BindingFlags.Instance)!
        .SetValue(client, new HttpClient(new StubHandler(sse)));
    var displayed = "Previous reference answer";
    var output = new StringBuilder();
    try
    {
        await foreach (var chunk in client.StreamResponseAsync(new(), "test question", "",
            true, "", ""))
        {
            output.Append(chunk);
            displayed = "Previous reference answer\n" + output;
            if (chunks.Any(chunk => chunk.Contains("<ANS", StringComparison.Ordinal)))
                Check(client.ConversationTurnCount == 0, "Answer waited for stream completion before appearing");
        }
        Check(complete, "Truncated stream must fail");
    }
    catch (IOException) when (!complete) { }
    Check(output.ToString() == expected, "Unexpected committed voice output");
    Check(client.ConversationTurnCount == turns, "Ignored/failed output polluted conversation");
    Check(displayed.StartsWith("Previous reference answer", StringComparison.Ordinal),
        "Previous answer was lost");
    var restored = new AiClient("test-key", historyPath);
    Check(restored.ConversationTurnCount == turns, "Saved context did not survive restart");
    if (turns > 0)
    {
        Check(restored.SavedAnswers.Single().Answer == expected, "Saved answer differs");
        restored.ClearConversation();
        Check(new AiClient("test-key", historyPath).ConversationTurnCount == 0, "New session was not saved");
        Check(Directory.GetFiles(Path.GetDirectoryName(historyPath)!, "session-*.json").Length == 1,
            "Starting a new session lost the old archive");
    }
}

static async Task VerifyContextAndCancellation()
{
    var path = Path.Combine(Path.GetTempPath(), $"InterviewOverlay-context-{Guid.NewGuid():N}", "history.json");
    var client = new AiClient("test", path);
    var handler = new StubHandler("data: {\"type\":\"content_block_delta\",\"delta\":{\"text\":\"<ANSWER>Use a queue.\"}}\n\ndata: {\"type\":\"message_stop\"}\n\n");
    typeof(AiClient).GetField("_http", BindingFlags.NonPublic | BindingFlags.Instance)!
        .SetValue(client, new HttpClient(handler));
    await foreach (var _ in client.StreamResponseAsync(new(), "How do you buffer jobs?", "", true,
        "Unique candidate profile", "Unique company profile")) { }
    client = new AiClient("test", path);
    typeof(AiClient).GetField("_http", BindingFlags.NonPublic | BindingFlags.Instance)!
        .SetValue(client, new HttpClient(handler));
    await foreach (var _ in client.StreamResponseAsync(new(), "Why?", "", true,
        "Unique candidate profile", "Unique company profile")) { }
    using var request = System.Text.Json.JsonDocument.Parse(handler.LastRequest!);
    var messages = request.RootElement.GetProperty("messages");
    Check(messages.GetArrayLength() == 3, "Follow-up omitted saved conversation");
    Check(messages[1].GetProperty("content").GetString() == "Use a queue.", "Prior answer missing from context");
    Check(!messages[0].GetProperty("content").GetString()!.Contains("Unique candidate profile"),
        "Profiles duplicated into saved turns");
    Check(request.RootElement.GetProperty("system").GetString()!.Contains("Unique candidate profile"),
        "Current profile missing");

    using var cts = new CancellationTokenSource();
    try
    {
        await foreach (var _ in client.StreamResponseAsync(new(), "Cancelled question", "", true, "", "", cts.Token))
            cts.Cancel();
        throw new Exception("Cancelled stream should not complete");
    }
    catch (OperationCanceledException) { }
    Check(new AiClient("test", path).ConversationTurnCount == 4,
        "Cancelled answer was saved as a complete answer");
}

static async Task VerifySpokenCoding()
{
    var path = Path.Combine(Path.GetTempPath(), $"InterviewOverlay-coding-{Guid.NewGuid():N}", "history.json");
    var client = new AiClient("test", path);
    var code = "Use exponential backoff.\n```python\nasync def run():\n    return 1\n```";
    var sse = "data: " + System.Text.Json.JsonSerializer.Serialize(new
    {
        type = "content_block_delta", delta = new { text = "<ANSWER>" + code }
    }) + "\n\ndata: {\"type\":\"message_stop\"}\n\n";
    var handler = new StubHandler(sse);
    typeof(AiClient).GetField("_http", BindingFlags.NonPublic | BindingFlags.Instance)!
        .SetValue(client, new HttpClient(handler));
    var output = new StringBuilder();
    await foreach (var chunk in client.StreamResponseAsync(new(),
        "In your IDE implement an async Python worker with retries", "", true, "", ""))
        output.Append(chunk);
    Check(output.ToString() == code, "Screenshot-free voice coding lost code or exposed control markers");
    Check(new AiClient("test", path).SavedAnswers.Single().Answer == code,
        "Spoken implementation was not retained for follow-up edits");
    await foreach (var _ in client.StreamResponseAsync(new(), "Now add unit tests", "", true, "", "")) { }
    using var request = System.Text.Json.JsonDocument.Parse(handler.LastRequest!);
    Check(request.RootElement.GetProperty("max_tokens").GetInt32() >= 6144,
        "Voice implementation is still limited to a short spoken answer");
    var messages = request.RootElement.GetProperty("messages");
    Check(messages.GetArrayLength() == 3 && messages[1].GetProperty("content").GetString() == code,
        "Spoken coding follow-up lost the preceding implementation");
    Check(!messages[0].GetProperty("content").GetString()!.Contains("=== SCREENSHOT"),
        "Audio-only implementation unexpectedly requires a screenshot");
}

static void VerifyRendering()
{
    Exception? failure = null;
    var thread = new Thread(() =>
    {
        try
        {
            var box = new System.Windows.Controls.RichTextBox();
            var document = box.Document;
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, "## Answer 1\nOriginal answer");
            var original = box.Document.Blocks.FirstBlock;
            InterviewOverlay.UI.MarkdownRenderer.BeginAnswer(box);
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, "## Answer 2\nNew");
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, " answer");
            var text = new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd).Text;
            Check(text.Contains("Original answer") && text.Contains("New answer"), "Rendering lost an answer");
            Check(ReferenceEquals(original, box.Document.Blocks.FirstBlock), "Previous answer was reparsed");
            var firstSection = (System.Windows.Documents.Section)original!;
            var firstParagraph = firstSection.Blocks.FirstBlock;
            for (var answer = 3; answer <= 80; answer++)
            {
                InterviewOverlay.UI.MarkdownRenderer.BeginAnswer(box);
                foreach (var chunk in new[] { $"## Answer {answer}\n", "Streaming content\n", "```python\n", "print(1)\n", "```" })
                {
                    InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, chunk);
                    Check(ReferenceEquals(document, box.Document), "Streaming replaced the document and reset viewport layout");
                    Check(ReferenceEquals(firstParagraph, firstSection.Blocks.FirstBlock), "Streaming modified completed answer content");
                }
            }
            Check(box.Document.Blocks.Count == 80, "Long history lost or duplicated answer sections");
            var otherBox = new System.Windows.Controls.RichTextBox();
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(otherBox, "Independent answer");
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, "\nOriginal stream continues");
            Check(!new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd)
                .Text.Contains("Independent answer"), "Renderer state leaked between views");
            InterviewOverlay.UI.MarkdownRenderer.Clear(box);
            InterviewOverlay.UI.MarkdownRenderer.AppendMarkdownText(box, "New session");
            text = new System.Windows.Documents.TextRange(box.Document.ContentStart, box.Document.ContentEnd).Text;
            Check(!text.Contains("Original answer"), "Archived session leaked into new session view");
        }
        catch (Exception ex) { failure = ex; }
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join();
    if (failure is not null) throw failure;
}

static void VerifyLiveInterviewState()
{
    Check(!VoiceAnswerRequest.TryBuild("  ", out _), "Manual answer invented missing speech");
    Check(VoiceAnswerRequest.TryBuild("Okay", out var manual) && manual.Contains("MANUAL ANSWER NOW")
        && manual.EndsWith("Okay"), "Manual override lost filtered speech");
    Check(VoiceAnswerRequest.TryBuild("Implement a worker", out manual) && manual.Contains("Implement a worker"),
        "Manual override lost partial speech");
    var screenFollowUp = new VoiceScreenFollowUp();
    Check(!screenFollowUp.TryTake(out _), "Unrequested screenshot triggered a follow-up");
    screenFollowUp.Request("Implement a worker");
    screenFollowUp.Request("Implement a worker with retries");
    Check(screenFollowUp.TryTake(out var screenRequest) && screenRequest.Contains("with retries"),
        "Queued capture lost the latest spoken context");
    Check(!screenFollowUp.TryTake(out _), "Queued screenshot triggered twice");
    screenFollowUp.Request("Old task");
    screenFollowUp.Clear();
    Check(!screenFollowUp.TryTake(out _), "Stopping or clearing retained a pending coding follow-up");
    screenFollowUp.Request("");
    Check(screenFollowUp.TryTake(out screenRequest) && screenRequest.Contains("newly captured screen"),
        "Screen follow-up incorrectly required a completed voice transcript");
    var gate = new VoiceQuestionGate();
    var now = DateTimeOffset.UtcNow;
    Check(gate.TryAccept("Explain caching?", now), "First question rejected");
    Check(!gate.TryAccept("EXPLAIN caching.", now.AddSeconds(2)), "Duplicate question triggered twice");
    Check(gate.TryAccept("Explain cache invalidation?", now.AddSeconds(3)), "Changed question was suppressed");
    Check(!gate.TryAccept("Yeah, mhmm, I understand.", now.AddSeconds(4)), "Agreement became a question");
    Check(gate.TryAccept("Explain caching?", now.AddSeconds(9)), "Intentional repeat after window rejected");
    gate.Clear();
    Check(gate.TryAccept("Explain caching?", now.AddSeconds(10)), "New session retained duplicate state");

    foreach (var addition in new[] { "Also handle retries", "In Python", "Without extra memory", "A million rows", "Python", "SQL" })
        Check(VoiceTranscriptFilter.IsQuestionCandidate(addition), $"Question addition was dropped: {addition}");

    var reading = new InterviewOverlay.UI.AnswerReadingState();
    reading.AnswerArrived();
    reading.AnswerArrived();
    Check(reading.FollowLatest && reading.CurrentIndex == 1, "New answers should follow by default");
    Check(reading.Navigate(-1) == 0 && !reading.FollowLatest, "Could not browse previous answer");
    reading.AnswerArrived();
    Check(reading.CurrentIndex == 2 && reading.FollowLatest, "New question did not resume following latest");
    reading.Navigate(-1);
    reading.Navigate(-1);
    Check(reading.Navigate(-1) == 0, "History navigation crossed first answer");
    reading.Resume();
    Check(reading.CurrentIndex == 2 && reading.FollowLatest, "Jump to latest failed");
    Check(reading.Navigate(1) == 2, "History navigation crossed last answer");
    reading.Clear();
    Check(reading.Count == 0 && reading.CurrentIndex == -1 && reading.FollowLatest, "New session did not reset reading state");
}

sealed class StubHandler(string sse) : HttpMessageHandler
{
    public string? LastRequest { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LastRequest = await request.Content!.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse) };
    }
}
