# InterviewOverlay

## Windows executable

Run the build command below to generate the portable app, then double-click
`Start InterviewOverlay.cmd` in the repository root to launch it. Build outputs
are excluded from the repository. You can create a Windows shortcut to the EXE
for your desktop.

AI answers default to Claude Sonnet 5.5 (verified November 30, 2026), the latest
Sonnet release: https://platform.claude.com/docs/en/models/sonnet-5-5/overview .
Change `AnthropicModel` in the adjacent `appsettings.json` to select another model
without rebuilding, then restart. Future model generations require updating this
setting; the app does not silently switch models.


Build the portable Windows x64 app with the .NET 8 SDK:

```powershell
powershell -ExecutionPolicy Bypass -File .\InterviewOverlay\Build-Windows.ps1
```

Open `InterviewOverlay\dist\InterviewOverlay-win-x64` and double-click
`Start InterviewOverlay.cmd` or `InterviewOverlay.exe`. The package includes the
.NET runtime; the destination computer does not need the SDK or a separate .NET
installation. Keep the entire folder together when copying the app. Windows 11
x64 is the target platform (Windows SDK 10.0.22621).

Set the `ANTHROPIC_API_KEY` environment variable before launching the app, or
create an `appsettings.local.json` beside `appsettings.json` with your
`AnthropicApiKey`. The local settings file is gitignored; never put a real key in
the tracked `appsettings.json` or share it. Personal candidate and company
profiles are also gitignored. To use them, copy
`InterviewOverlay/Core/candidate-profile.example.md` to
`InterviewOverlay/Core/candidate-profile.md` and
`InterviewOverlay/Core/company-profile.example.md` to
`InterviewOverlay/Core/company-profile.md`, then edit them. They are copied to
the app when building; without them, the app uses no profile.
The first launch downloads the Whisper Tiny speech model and requires internet
access; startup can take longer until that download finishes. Run from a writable
folder because the app saves its model and `crash.log` beside the executable.
AI requests also require internet access. Settings and profiles are copied from
`InterviewOverlay\Core` during publishing; review these files before sharing the
package.

The app runs without a taskbar button. Find InterviewOverlay in the system tray
(next to the clock, possibly under the hidden-icons arrow). Double-click its icon
to show/hide the overlay, or right-click for **Show / hide overlay** and **Quit**.

## Quick start

From the repository root, build the Windows app, set your API key in the current
PowerShell session, then launch it:

```powershell
powershell -ExecutionPolicy Bypass -File .\InterviewOverlay\Build-Windows.ps1
$env:ANTHROPIC_API_KEY = "your-Anthropic-API-key"
.\Start InterviewOverlay.cmd
```

The environment variable applies to the current PowerShell window and the app
launched from it. Replace the example value with your own key; do not put a real
key in a committed file.

Use **Ctrl+Alt+V** to start listening to computer audio. Play the interviewer’s
question through the computer; the app transcribes it and automatically answers
when it detects a question or actionable request. Use **Ctrl+Alt+A** to request
an answer immediately from the latest transcript. **Ctrl+Alt+S** captures screen
text for context (and, while voice mode is on, requests a screen-related coding
follow-up). **Ctrl+Alt+H** toggles the overlay, and **Ctrl+Alt+C** archives the
current session and starts a new one. Press **Ctrl+Alt+V** again to stop listening.

## Using voice answers

**Ctrl+Alt+A** requests an answer now using the latest available transcript,
including partial or filtered speech. It bypasses the automatic no-question filter.
If an answer is streaming, the manual request queues until it finishes; repeated
presses replace that pending manual request with the latest speech. No transcript
means no request is sent. Stopping voice or starting a new session clears pending
manual requests. A startup notification reports if another app owns the shortcut.

Status text distinguishes listening, waiting for speech to finish, generating,
queued work, and speech that did not require a reply. While generating, live
transcripts retain a generating indicator. Code-change answers identify the block
to replace and provide focused replacement code plus a quick test/example.

Press **Ctrl+Alt+V** to start or stop listening to computer audio. Stopping listening lets an answer already in progress finish; queued questions are discarded. Listening captures system playback, not the microphone.

The local filter ignores common agreement, filler, pleasantries, requests to wait, and meeting logistics. Examples include "mhmm", "I understand", "good point", "one second", "take your time", "can you hear me", and "let me share my screen". These do not generate a new answer. A real question following an acknowledgment still goes through. The AI also checks whether the transcript calls for an answer.

Short follow-ups such as "why", "example", "complexity", "repeat", and "shorter" work without question marks. Equivalent transcripts differing only in punctuation or capitalization are ignored for eight seconds after their first acceptance. Changed questions and later deliberate repetitions remain eligible.

Answers stream as soon as the model accepts a question. Later questions queue while the current answer finishes. The model is instructed to put a usable answer in its first sentence, then supporting detail.

Voice recognizes requests from their meaning, without requiring questioning tone or
a question mark. Instructions such as "please provide a solution for this", "walk me
through your approach", and "we need a function that removes duplicates" are
actionable. Added requirements update the active task using conversation context.

Voice also accepts coding instructions without screenshots: for example, "Implement
an async Python worker with retries", "Write a SQL query to deduplicate these rows",
or "Now add unit tests". Coding tasks can return full code and practical run/test
steps instead of a short spoken answer. Follow-ups use previous code in the session.
Specify inputs, outputs, constraints and language verbally; Python is the default
for this role, and queries use SQL. Missing essential code or error details prompt
clarification. The app suggests code to apply in your IDE; it does not edit IDE files.

While voice mode is on, **Ctrl+Alt+S** also requests a screen coding follow-up using
the captured text, latest available transcript (including partial speech), and
conversation history. It appears as a new answer section. If an answer is streaming,
the follow-up waits until it finishes; repeated captures during that answer are
combined into one follow-up. No Ctrl+Alt+D is needed. Outside voice mode, Ctrl+Alt+S
only collects context for a later solve. Captures use OCR text, so text must be legible.

## Reading previous answers

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Up | Scroll up and stop automatic scrolling |
| Ctrl+Alt+Down | Scroll down and keep automatic scrolling paused |
| Ctrl+Alt+PageUp | Previous answer |
| Ctrl+Alt+PageDown | Next answer |
| Ctrl+Alt+End | Jump to latest and resume automatic scrolling |
| Ctrl+Alt+H | Show or hide the overlay |
| Ctrl+Alt+C | Archive the current session and start a new one |

Reading older answers holds your position during the current answer. Each new answer
automatically returns to the latest question and resumes following streamed text. Answers remain in the scrollable history.
Both manual scroll directions hold your position, including at the bottom. **Ctrl+Alt+End** resumes following immediately; a new answer also resumes it. Streaming retains the same document
and completed answer sections to avoid layout resets as history grows.

## Saved context

### Transcript and readable exports

While voice mode is enabled, every finalized transcription is appended to
`%LOCALAPPDATA%\InterviewOverlay\transcript.md`, including acknowledgments and
speech that does not generate an answer. Partial updates are not saved as separate
entries. This saves recognized computer-playback speech, not microphone audio or
an audio recording; recognition can be incomplete or inaccurate. Earlier filtered
speech cannot be recovered retroactively.

Completed questions and answers automatically save as readable Markdown in
`%LOCALAPPDATA%\InterviewOverlay\conversation.md`, alongside `conversation.json`.
Code blocks and supplied request/screen context are preserved. Starting a new
session archives both JSON and Markdown; the transcript remains append-only with
a session divider. Exported files are local and are not added to AI request context.

**Ctrl+Alt+E** exports a snapshot of current completed Q&A plus the accumulated
transcript to `%LOCALAPPDATA%\InterviewOverlay\exports` and selects the file in
Explorer. An answer still streaming will appear in Q&A only after it completes.

Completed question/answer pairs save to `%LOCALAPPDATA%/InterviewOverlay/conversation.json` and restore on startup. Future requests include those completed turns. Candidate and company profiles are included once in the current system context rather than repeated in every saved turn. Failed or interrupted partial answers are not treated as completed context.

Starting a new session archives the previous JSON beside the active file. Archives remain on disk and are not included in the new session. Screenshots captured during generation remain available for the next request.

## Verification

```powershell
dotnet build .\InterviewOverlay\InterviewOverlay.sln
dotnet run --project .\InterviewOverlay\Tests\InterviewOverlay.RegressionTests.csproj
```

Regression checks cover acknowledgments, noise, short follow-ups, duplicate suppression, history persistence, request context, interrupted streams, rendering, and reading/navigation state. These checks do not substitute for testing actual audio playback and network latency in a call.

Voice capture uses an adaptive energy gate with sustained onset to reduce quiet
background noise and isolated clicks. Silence finalizes after about 800 ms;
unchanged partial transcripts finalize after 4.5 seconds without text progress.
Segments without recognized partial text are capped at 6 seconds, and continuous
segments at 20 seconds. These are noise safeguards, not perfect speech recognition;
very quiet playback may need a higher output volume.

Natural voice turns collect finalized fragments and allow a one-second handoff
pause after transcription. New speech delays the handoff. Added details received
during generation are combined into a follow-up with prior conversation context,
rather than generating a separate answer for every queued fragment. Stopping voice
or clearing the session cancels the pending handoff.
