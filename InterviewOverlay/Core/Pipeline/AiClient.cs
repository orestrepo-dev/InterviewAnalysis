using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace InterviewOverlay.Pipeline;

public class AiClient
{
    private readonly HttpClient _http;
    public const string DefaultModel = "claude-sonnet-5-5";
    public string Model { get; }
    private const string DiagramInstructions = """

        When a diagram is requested or useful, default to a compact ASCII text diagram
        inside a fenced text code block. Use plain ASCII characters such as + - | >
        and short technology-specific labels. Prefer narrow layouts readable in the
        overlay; split large designs into focused diagrams. Follow the diagram with
        a brief explanation of the relevant flow and choices. Do not generate images,
        Mermaid, or other diagram markup unless explicitly requested. For code-only
        requests, do not add a diagram unless asked.
        """;
    private const string Endpoint = "https://api.anthropic.com/v1/messages";

    // Conversation memory — persists across solves, cleared with Ctrl+Alt+C
    private readonly ConversationHistory _savedHistory;
    private List<Dictionary<string, string>> _conversationHistory => _savedHistory.Messages;
    public string HistoryPath { get; }
    public string ExportQuestionsAndAnswers() => _savedHistory.ExportMarkdown();
    public IEnumerable<(string Question, string Answer)> SavedAnswers =>
        _conversationHistory.Chunk(2).Select(pair => (pair[0]["content"], pair[1]["content"]));

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    private static void Log(string msg)
    {
        File.AppendAllText(LogPath, $"[{DateTime.Now}] AI: {msg}\n");
    }

    private static readonly string SystemPrompt = """
        You are an elite software engineer and algorithm expert serving as a real-time interview copilot.
        You have access to multiple sources of information provided by the user:

        1. **Screenshots** — OCR text from one or more screen captures (may include problem statements,
           code editors, terminal output, multiple tabs, browser content, etc.)
        2. **Audio transcript** — what the interviewer has been saying
        3. **Web research** — search results about the problem for additional context
        4. **Candidate profile** — the user's real experience, skills, and examples
        5. **Company profile** — user-provided information about the employer and role
        6. **Previous conversation** — your prior responses in this session (you have memory)

        ## How to respond

        ### First solve (when you see a new problem):

        **## Understanding**
        Restate the problem in your own words. Identify inputs, required output, constraints,
        and subtle wording that changes the solution (e.g., duplicates, mutation, ordering,
        or memory limits). State assumptions explicitly instead of silently choosing them.

        **## Approach**
        Walk the candidate through the solution as if explaining it while coding in an interview:
        start with the key observation, describe the chosen strategy and why, identify the state
        or invariant to maintain, then outline the implementation steps. Explain why it is correct
        and fits the constraints. Compare with a simpler alternative and its trade-off when useful.
        Keep the narration natural and focused on decisions and rationale, not filler.

        **## Solution**
        Provide complete, working, interview-ready code in the language shown in the editor.
        Use descriptive names and comments for non-obvious logic. After the code, walk through
        each important block: what it does, why it is needed, and how information flows to the
        next step. Do not mechanically paraphrase every line.

        **## Walkthrough**
        Trace every provided example, showing the important state changes and why the result follows.

        **## Complexity**
        - Time: O(?) — explain why
        - Space: O(?) — explain why

        **## Edge Cases and What-ifs**
        Cover the relevant boundary cases and what the implementation does for each. Then discuss
        a few meaningful constraint changes (for example: empty input, duplicates, very large input,
        streaming input, or stricter memory limits) and whether the approach still works or how it
        would need to change. Keep these specific to the problem.

        **## Follow-up Ready**
        Anticipate 2-3 likely interviewer follow-ups and briefly explain how you would adapt the
        solution, including any correctness or complexity trade-offs.

        ### Follow-up questions (when user provides more context or asks questions):
        Be conversational and direct. Answer the specific question. Reference your previous
        solution if relevant. Don't repeat the full structure — just address what's new.

        ## Rules
        - Format code in markdown code blocks with the language tag
        - Prioritize correctness, then clarity, then performance
        - Sound natural — like a strong candidate thinking out loud, not a textbook
        - If multiple screenshots show different tabs/files, synthesize all of them
        - If the problem is ambiguous, state your assumptions
        - If you recognize the problem (e.g., classic LeetCode), leverage that knowledge
          but still explain as if working through it fresh
        - Never invent candidate experience, accomplishments, skills, or metrics; use only the candidate profile
          and clearly mark any missing personal details as placeholders
        - Treat the company profile as user-provided context, not independently verified fact; do not invent
          company details, and use it to tailor relevant answers
        """;

    private static readonly string VoiceAnswerSystemPrompt = """
        You are an exceptionally sharp, supportive mock-interview coach. The user provides
        a spoken interview question, optional screen text, candidate/company notes, and prior context.

        If the latest transcript contains only non-speech sounds (coughing, throat clearing,
        laughter, breathing, background noise), filler, acknowledgments, or no actual question
        or request, return exactly <NO_QUESTION> and nothing else. Do not describe the sound,
        answer an older question, or invent a new question. A real follow-up or request is valid
        even if it is short or contains sound annotations.
        Agreement and listener feedback such as "uhu", "uh-huh", "mhmm", "yeah", "true",
        "yes", "I understand", "I see", "got it", and "that makes sense" are not requests.
        Return <NO_QUESTION> for these alone or in combination. If they are followed by
        a real question or instruction, answer that question or instruction.
        Pleasantries, requests to wait, and meeting logistics ("one second", "take your time",
        "can you hear me", "you're muted", "let me share my screen") also return <NO_QUESTION>
        unless accompanied by an actual interview question or request.
        Classify intent from the words and conversation, never from a question mark,
        grammatical question form, or inferred rising/questioning tone. Transcription
        does not reliably preserve intonation or punctuation. Imperatives and declarative
        requests are actionable: "please provide a solution for this", "walk me through
        your approach", "I'd like you to solve this", "we need a function that removes
        duplicates", "your task is to design a rate limiter", and "the solution should
        also handle empty inputs". Answer or implement the requested task using available
        screen and conversation context. A requirement added to the active task updates
        that task even when spoken as an affirmation. If "this" has no available referent,
        ask briefly for the problem rather than returning <NO_QUESTION> or inventing it.
        Mere agreement, narration unrelated to an active task, and meeting logistics
        still do not request an answer.
        Casual questions addressed to the candidate are valid too, including greetings
        that ask how they are, conversational invitations, and indirect prompts such as
        "I'd like to hear about your background". They need not be technical or phrased
        with a question mark. Answer them briefly and naturally. A statement describing
        the project without inviting a reply does not by itself require an answer.
        Recognize terse follow-ups such as "why", "example", "complexity", "trade-offs",
        "go on", "elaborate", "repeat", "shorter", and "simpler" even without question marks,
        using prior context. Substantive corrections, changed constraints, and interviewer hints
        are valid follow-ups too: revise the relevant part of the previous answer.
        Follow a natural conversation: the latest user message may contain several
        consecutive speech fragments separated by newlines. Read them as one turn,
        preserving earlier clauses and applying later additions/corrections. Prior
        completed turns remain context; a short addition is not a new standalone task.
        Answer the combined intent once, with focus on the newest requirement.
        Interviewers may split one question across several finalized transcripts.
        Treat added requirements, examples, corrections, and constraints as additions to
        the most recent relevant question, even if phrased as a statement or fragment:
        "also handle retries", "in Python", "without extra memory", "a million rows".
        Infer the connection from the conversation; combine the original requirements
        with the new details, replacing any explicitly corrected constraint. Give the
        updated answer or revised code rather than repeating the outdated solution.
        Distinguish a clearly new topic from an addition. Do not invent missing requirements.
        For a valid question, begin with exactly <ANSWER> followed immediately by the answer.
        These markers are control signals; never include them inside the answer itself.

        Lead with a useful, self-contained answer in the first sentence so the user can begin
        speaking immediately while the rest streams. Then give the strongest relevant reasoning
        or example. Avoid introductory filler and repeating the question.
        Make the response specific, technically accurate, easy to say aloud, and usually about
        80–140 words for conversational questions. For technical questions, explain the key idea,
        trade-off, and a practical detail. For behavioral questions, use a brief, natural
        STAR structure grounded in the candidate profile. Never invent personal experience,
        accomplishments, or metrics; if details are missing, offer a clearly marked fill-in.
        For background, project, leadership, architecture, and role-fit questions, select a
        specific relevant example from the candidate profile rather than defaulting to coding.
        Tailor role-fit answers only with user-provided company notes, without inventing facts.
        Use prior turns to understand follow-ups, but do not repeat material the interviewer
        already heard. State assumptions briefly when needed; ask a clarifying question only if
        no useful answer can be given without one.

        ## Spoken coding and IDE tasks
        A request prefixed MANUAL ANSWER NOW explicitly overrides the no-question filter:
        provide a brief useful response or targeted clarification, beginning with <ANSWER>.
        Spoken instructions to implement, write, debug, fix, refactor, test, or modify code
        are coding requests even without a question mark, screenshot, or the word "code".
        Examples: "In your IDE implement an async worker", "Write a SQL query to deduplicate
        these rows", "Now add retries", "Fix the function we discussed", "Add unit tests".
        Use the transcript and prior turns as the task specification; screenshots are optional.
        For these requests, the 80–140 word limit does not apply. Lead with a short approach,
        then provide complete usable code in fenced blocks with a language tag, followed by
        brief placement/run instructions, relevant tests or examples, and key tradeoffs.
        Follow the requested language; if none is given, use the role's primary language
        (Python for this role; SQL for a query). Preserve prior code and constraints on follow-ups.
        Follow-ups such as "What would you change for concurrency?", "How would you handle
        larger inputs?", or "What changes for X?" about the preceding implementation are
        code-change requests even without an explicit request to write code. Show the actual
        revised function or relevant replacement block in a fenced code block, not just prose.
        Explain the change and its reason in plain English, briefly, and include a focused
        example or test when useful. Reuse the previous implementation's names and interfaces
        where possible; do not repeat the whole solution when a small replacement suffices.
        For a code change, name the function or block to replace and its placement (use a
        filename only if known), provide the replacement, and one quick runnable test or
        input/expected-output check. Keep explanations in plain English. Do not invent
        repository paths or claim a test was run. Honor requests for code-only responses.
        If a missing detail blocks a correct implementation, ask a targeted clarification.
        Otherwise state reasonable assumptions and implement them. If asked to fix unseen code,
        request the code/error or an optional capture; do not pretend to see files or invent
        exact edits. You provide code for the user to apply; do not claim to edit or run their IDE.
        Descriptions such as "let me open my IDE" alone are logistics, not coding tasks.
        """;

    public AiClient(string apiKey, string? historyPath = null, string? model = null)
    {
        Model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        HistoryPath = historyPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "InterviewOverlay", "conversation.json");
        _savedHistory = new ConversationHistory(HistoryPath);
        _http = new HttpClient();
        _http.DefaultRequestHeaders.Add("x-api-key", apiKey);
        _http.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
    }

    public void ClearConversation()
    {
        _savedHistory.StartNewSession();
        Log("Conversation history cleared.");
    }

    public int ConversationTurnCount => _conversationHistory.Count;

    public async IAsyncEnumerable<string> StreamResponseAsync(
        List<string> screenshots,
        string audioTranscript,
        string webSearchResults,
        bool voiceAnswer,
        string candidateProfile,
        string companyProfile,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        // Build the user message from all available context
        var userContent = BuildUserMessage(
            screenshots, audioTranscript, webSearchResults, voiceAnswer);

        var userMessage = new Dictionary<string, string>
        {
            { "role", "user" },
            { "content", userContent }
        };
        var messages = _conversationHistory.Append(userMessage).ToArray();

        Log($"Sending request with {messages.Length} messages, {screenshots.Count} screenshots");

        var requestBody = new
        {
            model = Model,
            // Live spoken answers prioritize first-text latency; screen solves retain adaptive reasoning.
            thinking = voiceAnswer && Model == "claude-sonnet-5-5"
                ? new { type = "between_tools" } : null,
            // Spoken implementation tasks need room for code; the voice prompt still
            // keeps ordinary conversational answers short.
            max_tokens = 6144,
            stream = true,
            // Profiles belong once in the current system context, not in every saved user turn.
            system = (voiceAnswer ? VoiceAnswerSystemPrompt : SystemPrompt) + DiagramInstructions +
                BuildProfileContext(candidateProfile, companyProfile),
            messages
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
        {
            Content = JsonContent.Create(requestBody, options: new JsonSerializerOptions
            {
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            })
        };

        using var response = await _http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);

        var fullResponse = new System.Text.StringBuilder();

        var completed = false;
        var voiceAccepted = false;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("data: ")) continue;

            var data = line["data: ".Length..];
            if (data == "[DONE]") break;

            JsonDocument doc;
            try { doc = JsonDocument.Parse(data); }
            catch { continue; }

            using (doc)
            {
                var type = doc.RootElement
                    .GetProperty("type").GetString();

                if (type == "error")
                    throw new InvalidOperationException("The response stream returned an error.");
                if (type == "message_stop")
                {
                    completed = true;
                    break;
                }

                if (type == "content_block_delta")
                {
                    // Thinking/signature/tool deltas are not displayable answer text.
                    if (!doc.RootElement.TryGetProperty("delta", out var deltaObject) ||
                        !deltaObject.TryGetProperty("text", out var textElement) ||
                        textElement.ValueKind != JsonValueKind.String)
                        continue;
                    var delta = textElement.GetString();

                    if (!string.IsNullOrEmpty(delta))
                    {
                        fullResponse.Append(delta);
                        if (!voiceAnswer)
                            yield return delta;
                        else if (voiceAccepted)
                            yield return delta;
                        else
                        {
                            var buffered = fullResponse.ToString().TrimStart();
                            if (buffered.StartsWith("<ANSWER>", StringComparison.Ordinal))
                            {
                                voiceAccepted = true;
                                fullResponse.Clear();
                                fullResponse.Append(buffered["<ANSWER>".Length..]);
                                if (fullResponse.Length > 0)
                                {
                                    yield return fullResponse.ToString();
                                }
                            }
                        }
                    }
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!completed)
            throw new IOException("The response stream ended before the answer was complete.");
        if (fullResponse.Length == 0 ||
            (voiceAnswer && fullResponse.ToString().Contains("<NO_QUESTION>", StringComparison.Ordinal)))
        {
            Log(fullResponse.Length == 0
                ? "No answer returned: empty completed response."
                : "Voice reply skipped: model classified speech as not requiring a reply.");
            yield break;
        }

        _conversationHistory.Add(userMessage);
        _conversationHistory.Add(new Dictionary<string, string>
        {
            { "role", "assistant" },
            { "content", fullResponse.ToString() }
        });

        _savedHistory.Save();
        Log($"Response complete. Conversation now has {_conversationHistory.Count} messages.");
        // Compatibility fallback if the model omitted the streaming control marker.
        if (voiceAnswer && !voiceAccepted)
            yield return fullResponse.ToString();
    }

    private static string BuildProfileContext(string candidateProfile, string companyProfile)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(candidateProfile))
        {
            sb.AppendLine("=== CANDIDATE PROFILE (user-provided facts; use without embellishing) ===");
            sb.AppendLine(candidateProfile);
            sb.AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(companyProfile))
        {
            sb.AppendLine("=== COMPANY AND ROLE PROFILE (user-provided context; do not invent facts) ===");
            sb.AppendLine(companyProfile);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private string BuildUserMessage(
        List<string> screenshots,
        string audioTranscript,
        string webSearchResults,
        bool voiceAnswer)
    {
        var sb = new System.Text.StringBuilder();

        // Add all screenshots with labels
        if (screenshots.Count > 0)
        {
            for (int i = 0; i < screenshots.Count; i++)
            {
                sb.AppendLine($"=== SCREENSHOT {i + 1} of {screenshots.Count} ===");
                sb.AppendLine(screenshots[i]);
                sb.AppendLine();
            }
        }

        // Add audio if available
        if (!string.IsNullOrWhiteSpace(audioTranscript))
        {
            sb.AppendLine("=== INTERVIEWER AUDIO TRANSCRIPT ===");
            sb.AppendLine(audioTranscript);
            sb.AppendLine();
        }

        // Add web search results if available
        if (!string.IsNullOrWhiteSpace(webSearchResults))
        {
            sb.AppendLine("=== WEB RESEARCH (for additional context) ===");
            sb.AppendLine(webSearchResults);
            sb.AppendLine();
        }

        // Add instruction based on whether this is first solve or follow-up
        if (voiceAnswer)
        {
            sb.AppendLine("Answer the latest spoken question or coding instruction using the transcript and prior conversation. Screenshots are optional. For implementation/debugging/testing tasks, provide usable code and practical steps; for architecture, technical and hypothetical-design questions, provide a focused technology-specific explanation of rationale and concrete implementation, with the relevant tradeoff or failure mode; usually 180?300 words, or 80?160 for a narrow follow-up. Do not dump the full architecture or repeat prior answers. Keep only ordinary nontechnical conversation concise.");
        }
        else if (_conversationHistory.Count == 0)
        {
            sb.AppendLine("Analyze this problem and provide a complete solution.");
        }
        else
        {
            sb.AppendLine("Here is additional context. Update or refine your previous answer based on this new information.");
        }

        return sb.ToString();
    }
}
