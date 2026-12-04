using System.IO;

using System.Windows;
using Microsoft.Extensions.Configuration;
using InterviewOverlay.Capture;
using InterviewOverlay.Pipeline;
using InterviewOverlay.UI;
using InterviewOverlay.Win32;

namespace InterviewOverlay;

public partial class MainWindow : Window
{
    private DxgiScreenCapture _capture = null!;
    private OcrProcessor _ocr = null!;
    private AudioCapture _audio = null!;
    private WhisperTranscriber _whisper = null!;
    private AiClient _ai = null!;
    private TranscriptJournal _transcriptJournal = null!;
    private WebSearcher _searcher = null!;
    private HotkeyManager _hotkeys = null!;
    private OverlayWindow _overlay = null!;

    // Session context — accumulated screenshots + audio
    private readonly List<string> _capturedScreenshots = new();
    private string _lastAudioText = "";
    private string _latestScreenText = ""; // from background polling

    // Recording mode
    private bool _isRecording = false;
    private bool _autoAnswerEnabled;
    private bool _isSolving;
    private CancellationTokenSource? _recordingCts;
    private CancellationTokenSource? _solveCts;
    private readonly Queue<string> _pendingVoiceQuestions = new();
    private readonly System.Windows.Threading.DispatcherTimer _voiceTurnTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(1000)
    };
    private bool _voiceSpeechActive;

    private void ScheduleVoiceTurn()
    {
        _voiceTurnTimer.Stop();
        if (_autoAnswerEnabled && !_voiceSpeechActive && _pendingVoiceQuestions.Count > 0)
            _voiceTurnTimer.Start();
    }

    private void FlushVoiceTurn()
    {
        _voiceTurnTimer.Stop();
        if (!_autoAnswerEnabled || _voiceSpeechActive || _isSolving || _pendingVoiceQuestions.Count == 0)
            return;
        var parts = new List<string>();
        while (_pendingVoiceQuestions.TryDequeue(out var part)) parts.Add(part);
        _lastAudioText = VoiceTurnContext.Combine(parts);
        _ = TriggerSolveAsync(voiceAnswer: true);
    }
    private readonly VoiceQuestionGate _voiceQuestionGate = new();
    private readonly VoiceScreenFollowUp _screenFollowUp = new();
    private string _latestVoiceTranscript = "";
    private string? _pendingManualAnswer;

    private void SetVoiceActivity(string activity)
    {
        var generation = _isSolving ? "Generating answer — new speech continues below.\n" : "";
        var queued = _pendingManualAnswer is not null ? "Answer now queued.\n" : "";
        _overlay.SetLiveStatus(generation + queued + activity);
    }

    private void AnswerNow()
    {
        if (!VoiceAnswerRequest.TryBuild(_latestVoiceTranscript, out var request))
        {
            _overlay.ShowNotification("No transcript yet. Ctrl+Alt+V listens to computer audio.");
            return;
        }
        if (_isSolving)
        {
            _pendingManualAnswer = request;
            SetVoiceActivity("Manual reply queued after the current answer.");
            return;
        }
        _voiceTurnTimer.Stop();
        _pendingVoiceQuestions.Clear();
        _ = TriggerSolveAsync(voiceAnswer: true, spokenRequest: request);
    }

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");
    public MainWindow()
    {
        InitializeComponent();
        _voiceTurnTimer.Tick += (_, _) => FlushVoiceTurn();
    }

    protected override async void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);

        try
        {
            Log("Starting up...");
            Hide();

            Log("Initializing Whisper...");
            _whisper = new WhisperTranscriber();
            await _whisper.InitializeAsync();

            Log("Initializing screen capture...");
            _capture = new DxgiScreenCapture();
            _capture.Initialize();

            Log("Initializing OCR...");
            _ocr = new OcrProcessor();

            Log("Initializing audio capture...");
            _audio = new AudioCapture(_whisper);
            _audio.OnCaptureStatus += message => Dispatcher.InvokeAsync(() =>
            {
                if (_autoAnswerEnabled)
                {
                    if (message.StartsWith("Speech detected", StringComparison.Ordinal))
                    {
                        _voiceSpeechActive = true;
                        _voiceTurnTimer.Stop();
                    }
                    else if (message.Contains("no words", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("noise ignored", StringComparison.OrdinalIgnoreCase))
                    {
                        _voiceSpeechActive = false;
                        ScheduleVoiceTurn();
                    }
                    SetVoiceActivity(message);
                }
            });
            _audio.OnPartialTranscription += text => Dispatcher.InvokeAsync(() =>
            {
                if (_autoAnswerEnabled)
                {
                    _latestVoiceTranscript = text;
                    SetVoiceActivity($"Waiting for speech to finish — latest transcript:\n{text}");
                }
            });
            _audio.OnTranscription += text => Dispatcher.InvokeAsync(() =>
            {
                if (!_autoAnswerEnabled)
                    return;

                try { _transcriptJournal.Append(text, DateTimeOffset.Now); }
                catch (Exception ex)
                {
                    Log($"Transcript save failed: {ex.Message}");
                    _overlay.ShowNotification("Transcript could not be saved. Check crash.log.");
                }

                _voiceSpeechActive = false;
                // Keep even filtered speech available for the manual override.
                _latestVoiceTranscript = text;

                if (!_voiceQuestionGate.TryAccept(text, DateTimeOffset.UtcNow))
                {
                    Log($"Ignored acknowledgment, noise or duplicate voice event: {text}");
                    ScheduleVoiceTurn();
                    SetVoiceActivity("Listening ? no new request in this fragment.");
                    return;
                }

                _pendingVoiceQuestions.Enqueue(text);
                _latestVoiceTranscript = VoiceTurnContext.Combine(_pendingVoiceQuestions);
                Log($"Voice turn fragment accepted ({text.Length} chars).");
                SetVoiceActivity(_isSolving
                    ? "Added details retained ? current answer continues."
                    : "Following the conversation ? allowing a brief pause for added details...");
                ScheduleVoiceTurn();
            });

            var config = new ConfigurationBuilder()
                .SetBasePath(AppDomain.CurrentDomain.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false)
                .AddJsonFile("appsettings.local.json", optional: true)
                .Build();

            var apiKey = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
            if (string.IsNullOrWhiteSpace(apiKey))
                apiKey = config["AnthropicApiKey"];
            if (string.IsNullOrWhiteSpace(apiKey))
                throw new InvalidOperationException(
                    "Set ANTHROPIC_API_KEY or AnthropicApiKey in appsettings.local.json before requesting AI answers.");
            _ai = new AiClient(apiKey, model: config["AnthropicModel"]);
            _transcriptJournal = new TranscriptJournal(Path.GetDirectoryName(_ai.HistoryPath)!);
            _ai.ExportQuestionsAndAnswers();
            _searcher = new WebSearcher();

            Log("Showing overlay...");
            _overlay = new OverlayWindow();
            _overlay.Show();
            foreach (var (question, answer) in _ai.SavedAnswers)
            {
                _overlay.BeginAnswer(question);
                _overlay.AppendText(answer);
            }
            if (_ai.ConversationTurnCount > 0)
                _overlay.ShowNotification("Previous session restored. Ctrl+Alt+C starts a new session.");
            Log($"Conversation history: {_ai.HistoryPath}");

            _hotkeys = new HotkeyManager(_overlay);
            _hotkeys.OnCapture += async () => await CaptureScreenshotAsync();
            _hotkeys.OnSolve += async () => await TriggerSolveAsync();
            _hotkeys.OnToggle += () => _overlay.ToggleVisibility();
            _hotkeys.OnClear += () => ClearAll();
            _hotkeys.OnMove += () => _overlay.CyclePosition();
            _hotkeys.OnScrollUp += () => _overlay.ScrollUp();
            _hotkeys.OnScrollDown += () => _overlay.ScrollDown();
            _hotkeys.OnScrollLeft += () => _overlay.ScrollLeft();
            _hotkeys.OnScrollRight += () => _overlay.ScrollRight();
            _hotkeys.OnRecord += () => ToggleRecordingMode();
            _hotkeys.OnVoiceToggle += ToggleVoiceAutoAnswer;
            _hotkeys.OnLatestAnswer += () => _overlay.JumpToLatest();
            _hotkeys.OnPreviousAnswer += () => _overlay.NavigateAnswer(-1);
            _hotkeys.OnNextAnswer += () => _overlay.NavigateAnswer(1);
            _hotkeys.OnAnswerNow += AnswerNow;
            _hotkeys.OnExport += ExportSession;
            if (!_hotkeys.AnswerNowAvailable)
                _overlay.ShowNotification("Ctrl+Alt+A unavailable: shortcut is registered by another application.");
            if (!_hotkeys.ExportAvailable)
                _overlay.ShowNotification("Ctrl+Alt+E unavailable: automatic transcript and Q&A saving still active.");

            Log("Ready. Hotkeys active.");

            _ = ScreenPollingLoopAsync();
        }
        catch (Exception ex)
        {
            Log($"FATAL: {ex}");
            MessageBox.Show($"Startup failed:\n{ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Current.Shutdown(1);
        }
    }

    private static void Log(string msg)
    {
        File.AppendAllText(LogPath, $"[{DateTime.Now}] {msg}\n");
    }

    private void ExportSession()
    {
        try
        {
            var path = _transcriptJournal.Export(_ai.ExportQuestionsAndAnswers());
            _overlay.ShowNotification($"Export saved: {path}");
            Log($"Interview exported: {path}");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe", Arguments = $"/select,\"{path}\"", UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log($"Export failed: {ex}");
            _overlay.ShowNotification($"Export failed: {ex.Message}");
        }
    }

    private async Task ScreenPollingLoopAsync()
    {
        while (true)
        {
            await Task.Delay(2000);
            try
            {
                var frame = _capture.CaptureFrame();
                if (frame is null) continue;
                _latestScreenText = await _ocr.ExtractTextAsync(frame);
                frame.Dispose();
            }
            catch (Exception ex)
            {
                Log($"Screen poll error: {ex.Message}");
            }
        }
    }

    private async Task CaptureScreenshotAsync()
    {
        try
        {
            Log("Capturing screenshot...");

            // Grab a fresh frame right now
            var frame = _capture.CaptureFrame();
            string text;
            if (frame != null)
            {
                text = await _ocr.ExtractTextAsync(frame);
                frame.Dispose();
            }
            else
            {
                text = _latestScreenText; // fallback to last polled
            }

            if (!string.IsNullOrWhiteSpace(text))
            {
                _capturedScreenshots.Add(text);
                var count = _capturedScreenshots.Count;
                _overlay.ShowNotification($"Screenshot #{count} captured");
                Log($"Screenshot #{count} added to context ({text.Length} chars)");
                if (_autoAnswerEnabled)
                {
                    _screenFollowUp.Request(_latestVoiceTranscript);
                    if (_isSolving)
                        _overlay.ShowNotification("Screen coding follow-up queued after current answer");
                    else if (_screenFollowUp.TryTake(out var request))
                        _ = TriggerSolveAsync(voiceAnswer: true, spokenRequest: request);
                }
            }
            else
            {
                _overlay.ShowNotification("Capture failed - no text detected");
                Log("Screenshot capture: no text detected");
            }
        }
        catch (Exception ex)
        {
            Log($"Capture error: {ex.Message}");
        }
    }

    private async Task TriggerSolveAsync(bool voiceAnswer = false, string? spokenRequest = null)
    {
        if (_isSolving)
        {
            if (voiceAnswer)
            {
                _pendingVoiceQuestions.Enqueue(_lastAudioText);
                return;
            }

            _overlay.ShowNotification("A response is already being generated.");
            return;
        }

        var audioText = spokenRequest ?? _lastAudioText;
        var questionText = spokenRequest?.StartsWith("MANUAL ANSWER NOW:", StringComparison.Ordinal) == true
            ? "Answer now"
            : spokenRequest is not null ? "Screen coding follow-up"
            : voiceAnswer ? audioText : "Screen question";
        _isSolving = true;
        var solveCts = new CancellationTokenSource();
        _solveCts = solveCts;
        try
        {
            // Voice answers must be grounded in the detected speech, not incidental screen text.
            if (!voiceAnswer &&
                _capturedScreenshots.Count == 0 &&
                !string.IsNullOrWhiteSpace(_latestScreenText))
            {
                _capturedScreenshots.Add(_latestScreenText);
                Log("Auto-captured current screen for solve.");
            }

            if (_capturedScreenshots.Count == 0 &&
                (voiceAnswer ? string.IsNullOrWhiteSpace(audioText) : true))
            {
                _overlay.ShowNotification(voiceAnswer
                    ? "No speech question detected yet."
                    : "No screenshots captured. Press Ctrl+Alt+S first.");
                return;
            }

            var solveScreenshots = _capturedScreenshots.ToList();
            var screenCount = solveScreenshots.Count;
            _overlay.SetStatus(StatusState.Thinking);
            _overlay.SetLiveStatus(spokenRequest is not null
                ? "Generating requested follow-up..."
                : "Generating answer...");

            // Web search for context (only on first solve in session)
            string webResults = "";
            if (!voiceAnswer && _ai.ConversationTurnCount == 0 && _capturedScreenshots.Count > 0)
            {
                _overlay.ShowNotification("Searching web for context...");
                webResults = await _searcher.SearchForProblemAsync(solveScreenshots[0]);
            }

            _overlay.ShowNotification(voiceAnswer
                ? "Preparing a practice answer..."
                : $"Solving with {_capturedScreenshots.Count} screenshot(s)...");

            var receivedAnswer = false;
            await foreach (var chunk in _ai.StreamResponseAsync(
                solveScreenshots,
                audioText,
                webResults,
                voiceAnswer,
                ReadProfile("candidate-profile.md"),
                ReadProfile("company-profile.md"),
                solveCts.Token))
            {
                solveCts.Token.ThrowIfCancellationRequested();
                if (!receivedAnswer)
                    _overlay.BeginAnswer(questionText);
                _overlay.AppendText(chunk);
                receivedAnswer = true;
            }

            solveCts.Token.ThrowIfCancellationRequested();
            if (voiceAnswer && !receivedAnswer)
            {
                    _overlay.SetLiveStatus("Speech processed: no question or request detected. Listening; previous answer kept.");
                return;
            }

            _overlay.SetStatus(StatusState.Done);
            if (voiceAnswer)
                _overlay.SetLiveStatus("Answer ready. Play the next practice question when ready.");

            // Clear screenshots after solve (context is now in conversation memory)
            // User can add more screenshots for follow-up
            _capturedScreenshots.RemoveRange(0, screenCount);
        }
        catch (OperationCanceledException) when (solveCts.IsCancellationRequested)
        {
            Log("Response generation cancelled for newer context.");
        }
        catch (Exception ex)
        {
            Log($"Solve error: {ex}");
            _overlay.ShowNotification($"Error: {ex.Message}");
            _overlay.SetStatus(StatusState.Idle);
        }
        finally
        {
            solveCts.Dispose();
            _solveCts = null;
            _isSolving = false;
            if (_autoAnswerEnabled || _isRecording)
                RestoreStatus();

            if (_pendingManualAnswer is { } manualRequest)
            {
                _pendingManualAnswer = null;
                _ = TriggerSolveAsync(voiceAnswer: true, spokenRequest: manualRequest);
            }
            else if (_autoAnswerEnabled && _screenFollowUp.TryTake(out var screenRequest))
            {
                _ = TriggerSolveAsync(voiceAnswer: true, spokenRequest: screenRequest);
            }
            else
            {
                ScheduleVoiceTurn();
            }
        }
    }

    private void RestoreStatus()
    {
        _overlay.SetStatus(_isRecording
            ? StatusState.Recording
            : _autoAnswerEnabled ? StatusState.Listening : StatusState.Idle);
    }

    private static string ReadProfile(string fileName)
    {
        var profilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
        return File.Exists(profilePath) ? File.ReadAllText(profilePath) : string.Empty;
    }

    private void ToggleVoiceAutoAnswer()
    {
        if (_autoAnswerEnabled)
        {
            _autoAnswerEnabled = false;
            _voiceTurnTimer.Stop();
            _voiceSpeechActive = false;
            _pendingVoiceQuestions.Clear();
            _screenFollowUp.Clear();
            _pendingManualAnswer = null;
            _latestVoiceTranscript = "";
            _audio.Stop();
            _overlay.SetLiveStatus(null);
            RestoreStatus();
            _overlay.ShowNotification("Voice auto-answer off");
            Log("Voice auto-answer disabled.");
            return;
        }

        try
        {
            _audio.Start();
            _autoAnswerEnabled = true;
            RestoreStatus();
            _overlay.SetLiveStatus("Listening to computer audio — play a question. Ctrl+Alt+V stops.");
            Log("Voice auto-answer enabled.");
        }
        catch (Exception ex)
        {
            Log($"Could not start voice auto-answer: {ex}");
            RestoreStatus();
            _overlay.ShowNotification($"Could not start audio capture: {ex.Message}");
            _overlay.SetLiveStatus(null);
        }
    }

    private void ToggleRecordingMode()
    {
        if (_isRecording)
        {
            // Stop recording
            _isRecording = false;
            _recordingCts?.Cancel();
            _recordingCts = null;
            _overlay.ShowNotification($"Recording stopped. {_capturedScreenshots.Count} screenshots captured.");
            RestoreStatus();
            Log($"Recording stopped. Total screenshots: {_capturedScreenshots.Count}");
        }
        else
        {
            // Start recording
            _isRecording = true;
            _recordingCts = new CancellationTokenSource();
            _overlay.ShowNotification("Recording started — click through tabs...");
            _overlay.SetStatus(StatusState.Recording);
            Log("Recording started.");
            _ = RecordingLoopAsync(_recordingCts.Token);
        }
    }

    private async Task RecordingLoopAsync(CancellationToken ct)
    {
        long lastHash = 0;
        int stableFrames = 0; // count frames that match to detect "settled" screen

        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(300, ct).ConfigureAwait(false); // check ~3x per second

            try
            {
                var frame = _capture.CaptureFrame();
                if (frame is null) continue;

                var currentHash = DxgiScreenCapture.ComputeFrameHash(frame);

                if (DxgiScreenCapture.FramesAreDifferent(currentHash, lastHash))
                {
                    // Screen changed — wait for it to settle
                    lastHash = currentHash;
                    stableFrames = 0;
                }
                else
                {
                    stableFrames++;

                    // Screen has been stable for ~600ms (2 checks) — capture it
                    if (stableFrames == 2)
                    {
                        var text = await _ocr.ExtractTextAsync(frame);

                        if (!string.IsNullOrWhiteSpace(text) && !IsDuplicateText(text))
                        {
                            _capturedScreenshots.Add(text);
                            var count = _capturedScreenshots.Count;
                            _overlay.ShowNotification($"Auto-captured #{count}");
                            Log($"Recording: auto-captured #{count} ({text.Length} chars)");
                        }
                    }
                }

                frame.Dispose();
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Log($"Recording loop error: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Checks if captured text is too similar to the last screenshot (avoids near-duplicates).
    /// Uses a simple length + prefix check — fast and good enough.
    /// </summary>
    private bool IsDuplicateText(string newText)
    {
        if (_capturedScreenshots.Count == 0) return false;

        var last = _capturedScreenshots[^1];

        // If lengths are very similar and first 200 chars match, it's a duplicate
        if (Math.Abs(last.Length - newText.Length) < 50)
        {
            var compareLen = Math.Min(200, Math.Min(last.Length, newText.Length));
            if (last[..compareLen] == newText[..compareLen])
                return true;
        }

        return false;
    }

    private void ClearAll()
    {
        _screenFollowUp.Clear();
        _pendingManualAnswer = null;
        _latestVoiceTranscript = "";
        _voiceTurnTimer.Stop();
        _voiceSpeechActive = false;
        _pendingVoiceQuestions.Clear();
        _lastAudioText = string.Empty;
        _voiceQuestionGate.Clear();
        _solveCts?.Cancel();

        // Stop recording if active
        if (_isRecording)
        {
            _isRecording = false;
            _recordingCts?.Cancel();
            _recordingCts = null;
        }

        _capturedScreenshots.Clear();
        _ai.ClearConversation();
        try { _transcriptJournal.StartNewSession(DateTimeOffset.Now); }
        catch (Exception ex) { Log($"Transcript session marker failed: {ex.Message}"); }
        _overlay.ClearResponse();
        _overlay.SetLiveStatus(_autoAnswerEnabled
            ? "Listening to computer audio — play a question. Ctrl+Alt+V stops."
            : null);
        RestoreStatus();
        _overlay.ShowNotification("Previous session archived. New session started.");
        Log("Full session cleared.");
    }
}
