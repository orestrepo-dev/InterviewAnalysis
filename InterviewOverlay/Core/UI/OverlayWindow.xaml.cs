using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Documents;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using InterviewOverlay.Win32;

namespace InterviewOverlay.UI;

public enum StatusState
{
    Idle,
    Thinking,
    Done,
    Recording,
    Listening
}

public partial class OverlayWindow : Window
{
    private bool _isVisible = true;
    private int _positionIndex = 0; // 0=right, 1=left, 2=center

    private static readonly string LogPath = Path.Combine(
        AppDomain.CurrentDomain.BaseDirectory, "crash.log");

    private static void Log(string msg)
    {
        File.AppendAllText(LogPath, $"[{DateTime.Now}] OVERLAY: {msg}\n");
    }

    public OverlayWindow()
    {
        InitializeComponent();
        // RichTextBox selection/layout can request implicit scrolling while streaming.
        // Only our explicit reading/navigation commands should move the outer viewport.
        ResponseBox.AddHandler(FrameworkElement.RequestBringIntoViewEvent,
            new RequestBringIntoViewEventHandler((_, e) => e.Handled = true));

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;

        Left = SystemParameters.WorkArea.Left;
        Top = SystemParameters.WorkArea.Top;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        Log($"Window handle: {hwnd}");
        Log($"Window size: {Width}x{Height} at ({Left},{Top})");
        Log($"IsVisible: {IsVisible}, Topmost: {Topmost}");
        Log($"StatusDot visibility: {StatusDot.Visibility}, fill: {StatusDot.Fill}");
        Log($"ResponsePanel visibility: {ResponsePanel.Visibility}");

        Log("Applying stealth...");
        WindowStealth.ApplyAllStealthMeasures(this);
        Log("Applying click-through...");
        WindowStealth.MakeClickThrough(this);
        Log("Overlay fully loaded.");
    }

    public void CyclePosition()
    {
        Dispatcher.Invoke(() =>
        {
            _positionIndex = (_positionIndex + 1) % 3;
            switch (_positionIndex)
            {
                case 0: // Right
                    ResponsePanel.HorizontalAlignment = HorizontalAlignment.Right;
                    ResponsePanel.Margin = new Thickness(0, 40, 20, 0);
                    break;
                case 1: // Left
                    ResponsePanel.HorizontalAlignment = HorizontalAlignment.Left;
                    ResponsePanel.Margin = new Thickness(20, 40, 0, 0);
                    break;
                case 2: // Center
                    ResponsePanel.HorizontalAlignment = HorizontalAlignment.Center;
                    ResponsePanel.Margin = new Thickness(0, 40, 0, 0);
                    break;
            }
        });
    }

    public void ToggleVisibility()
    {
        _isVisible = !_isVisible;
        Dispatcher.Invoke(() =>
        {
            ResponsePanel.Visibility = _isVisible ? Visibility.Visible : Visibility.Collapsed;
            StatusDot.Visibility = _isVisible ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    private readonly AnswerReadingState _reading = new();
    private readonly List<Section> _answerSections = new();

    public void BeginAnswer(string question)
    {
        // Extract only the spoken question from saved request context.
        question = question.Replace("\r\n", "\n");
        const string marker = "=== INTERVIEWER AUDIO TRANSCRIPT ===";
        if (question.Contains(marker, StringComparison.Ordinal))
            question = question.Split(marker, 2)[1].Trim().Split("\n\n", 2)[0];
        else if (question.Contains("=== SCREENSHOT", StringComparison.Ordinal))
            question = "Screen question";
        question = question.Replace('\r', ' ').Replace('\n', ' ');
        Dispatcher.Invoke(() =>
        {
            _answerSections.Add(MarkdownRenderer.BeginAnswer(ResponseBox));
            _reading.AnswerArrived();
            AppendText($"\n\n## Answer {_reading.Count}\n{question}\n\n");
        });
    }

    public void AppendText(string text)
    {
        Dispatcher.Invoke(() =>
        {
            var verticalOffset = ResponseScroller.VerticalOffset;
            MarkdownRenderer.AppendMarkdownText(ResponseBox, text);
            ResponseScroller.UpdateLayout();
            if (_reading.FollowLatest)
            {
                ResponseScroller.ScrollToEnd();
                // WPF can revise the extent after markdown wrapping and layout finish.
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
                    new Action(() =>
                    {
                        if (_reading.FollowLatest)
                        {
                            ResponseScroller.UpdateLayout();
                            ResponseScroller.ScrollToEnd();
                        }
                    }));
            }
            else
            {
                ResponseScroller.UpdateLayout();
                ResponseScroller.ScrollToVerticalOffset(verticalOffset);
            }
        });
    }

    public void ClearResponse()
    {
        Dispatcher.Invoke(() =>
        {
            MarkdownRenderer.Clear(ResponseBox);
            _answerSections.Clear();
            _reading.Clear();
        });
    }

    public void SetLiveStatus(string? text)
    {
        Dispatcher.Invoke(() =>
        {
            LiveStatusText.Text = text ?? string.Empty;
            LiveStatusBorder.Visibility = string.IsNullOrWhiteSpace(text)
                ? Visibility.Collapsed
                : Visibility.Visible;
        });
    }

    public void ScrollUp()
    {
        Dispatcher.Invoke(() =>
        {
            _reading.Pause();
            ResponseScroller.ScrollToVerticalOffset(ResponseScroller.VerticalOffset - 150);
        });
    }

    public void ScrollDown()
    {
        Dispatcher.Invoke(() =>
        {
            _reading.Pause();
            var nextOffset = ResponseScroller.VerticalOffset + 150;
            ResponseScroller.ScrollToVerticalOffset(nextOffset);
        });
    }

    public void JumpToLatest()
    {
        Dispatcher.Invoke(() =>
        {
            _reading.Resume();
            ResponseScroller.ScrollToEnd();
            ShowNotification("Following latest answer");
        });
    }

    public void NavigateAnswer(int direction)
    {
        Dispatcher.Invoke(() =>
        {
            var index = _reading.Navigate(direction);
            if (index < 0) return;
            ResponseScroller.UpdateLayout();
            if (index < _answerSections.Count)
            {
                var rect = _answerSections[index].ContentStart.GetCharacterRect(LogicalDirection.Forward);
                if (!rect.IsEmpty)
                {
                    var point = ResponseBox.TranslatePoint(rect.TopLeft, ResponseScroller);
                    ResponseScroller.ScrollToVerticalOffset(ResponseScroller.VerticalOffset + point.Y - 16);
                }
            }
            ShowNotification($"Reading answer {index + 1} of {_reading.Count}. Ctrl+Alt+End returns to live.");
        });
    }

    public void ScrollLeft()
    {
        Dispatcher.Invoke(() =>
        {
            ResponseScroller.ScrollToHorizontalOffset(ResponseScroller.HorizontalOffset - 150);
        });
    }

    public void ScrollRight()
    {
        Dispatcher.Invoke(() =>
        {
            ResponseScroller.ScrollToHorizontalOffset(ResponseScroller.HorizontalOffset + 150);
        });
    }

    public void ShowNotification(string message)
    {
        Dispatcher.Invoke(() =>
        {
            NotificationText.Text = message;

            // Fade in, hold, fade out
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200));
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(500))
            {
                BeginTime = TimeSpan.FromSeconds(2)
            };

            NotificationBorder.BeginAnimation(OpacityProperty, null);
            NotificationBorder.Opacity = 0;

            var storyboard = new Storyboard();
            Storyboard.SetTarget(fadeIn, NotificationBorder);
            Storyboard.SetTargetProperty(fadeIn, new PropertyPath(OpacityProperty));
            Storyboard.SetTarget(fadeOut, NotificationBorder);
            Storyboard.SetTargetProperty(fadeOut, new PropertyPath(OpacityProperty));

            storyboard.Children.Add(fadeIn);
            storyboard.Children.Add(fadeOut);
            storyboard.Begin();
        });
    }

    public void SetStatus(StatusState state)
    {
        Dispatcher.Invoke(() =>
        {
            StatusDot.Fill = state switch
            {
                StatusState.Idle => new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43)),
                StatusState.Thinking => new SolidColorBrush(Color.FromRgb(0xD2, 0x9B, 0x22)),
                StatusState.Done => new SolidColorBrush(Color.FromRgb(0x58, 0xA6, 0xFF)),
                StatusState.Recording => new SolidColorBrush(Color.FromRgb(0xF8, 0x54, 0x49)), // red
                StatusState.Listening => new SolidColorBrush(Color.FromRgb(0xA3, 0x71, 0xF7)),
                _ => new SolidColorBrush(Color.FromRgb(0x2E, 0xA0, 0x43))
            };
            StatusDot.ToolTip = state switch
            {
                StatusState.Listening => "Listening to computer audio for a mock-interview question",
                StatusState.Recording => "Recording screen changes",
                StatusState.Thinking => "Generating a response",
                StatusState.Done => "Response ready",
                _ => "Voice auto-answer is off"
            };
        });
    }
}
