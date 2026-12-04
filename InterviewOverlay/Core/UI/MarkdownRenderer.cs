using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace InterviewOverlay.UI;

public static class MarkdownRenderer
{
    private sealed class RenderState
    {
        public StringBuilder Buffer { get; } = new();
        public Section? ActiveAnswer { get; set; }
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RichTextBox, RenderState> States = new();

    public static Section BeginAnswer(RichTextBox richTextBox)
    {
        var state = States.GetOrCreateValue(richTextBox);
        if (state.ActiveAnswer is null)
            richTextBox.Document.Blocks.Clear(); // discard RichTextBox's initial empty paragraph
        state.Buffer.Clear();
        state.ActiveAnswer = new Section();
        richTextBox.Document.Blocks.Add(state.ActiveAnswer);
        return state.ActiveAnswer;
    }

    private static readonly SolidColorBrush TextColor = new(Color.FromRgb(0xE6, 0xED, 0xF3));
    private static readonly SolidColorBrush HeadingColor = new(Color.FromRgb(0x58, 0xA6, 0xFF));
    private static readonly SolidColorBrush CodeBlockBg = new(Color.FromRgb(0x16, 0x1B, 0x22));
    private static readonly SolidColorBrush CodeColor = new(Color.FromRgb(0x7E, 0xE7, 0x87));
    private static readonly SolidColorBrush InlineCodeBg = new(Color.FromRgb(0x24, 0x2B, 0x35));
    private static readonly SolidColorBrush BoldColor = new(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BulletColor = new(Color.FromRgb(0xD2, 0x9B, 0x22));
    private static readonly FontFamily MonoFont = new("Cascadia Code, Consolas, Courier New");
    private static readonly FontFamily SansFont = new("Segoe UI, Cascadia Code, Consolas");

    public static void AppendMarkdownText(RichTextBox richTextBox, string text)
    {
        var state = States.GetOrCreateValue(richTextBox);
        if (state.ActiveAnswer is null) BeginAnswer(richTextBox);
        state.Buffer.Append(text);
        RenderMarkdown(richTextBox, state.Buffer.ToString());
    }

    public static void Clear(RichTextBox richTextBox)
    {
        States.Remove(richTextBox);
        richTextBox.Document.Blocks.Clear();
    }

    private static void RenderMarkdown(RichTextBox richTextBox, string markdown)
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(12),
            LineHeight = 1
        };

        var lines = markdown.Split('\n');
        bool inCodeBlock = false;
        StringBuilder codeBuffer = new();

        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i];

            // Code block toggle
            if (line.TrimStart().StartsWith("```"))
            {
                if (!inCodeBlock)
                {
                    inCodeBlock = true;
                    codeBuffer.Clear();
                }
                else
                {
                    inCodeBlock = false;
                    doc.Blocks.Add(CreateCodeBlock(codeBuffer.ToString().TrimEnd()));
                }
                continue;
            }

            if (inCodeBlock)
            {
                if (codeBuffer.Length > 0) codeBuffer.AppendLine();
                codeBuffer.Append(line);
                continue;
            }

            // Empty line
            if (string.IsNullOrWhiteSpace(line))
            {
                doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 4, 0, 4) });
                continue;
            }

            // Headings
            if (line.StartsWith("## "))
            {
                var p = new Paragraph
                {
                    Margin = new Thickness(0, 12, 0, 4),
                    FontSize = 16,
                    FontWeight = FontWeights.Bold,
                    FontFamily = SansFont
                };
                p.Inlines.Add(new Run(line[3..]) { Foreground = HeadingColor });
                doc.Blocks.Add(p);
                continue;
            }
            if (line.StartsWith("# "))
            {
                var p = new Paragraph
                {
                    Margin = new Thickness(0, 14, 0, 6),
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    FontFamily = SansFont
                };
                p.Inlines.Add(new Run(line[2..]) { Foreground = HeadingColor });
                doc.Blocks.Add(p);
                continue;
            }

            // Bullet points
            if (line.TrimStart().StartsWith("- ") || line.TrimStart().StartsWith("* "))
            {
                var indent = line.Length - line.TrimStart().Length;
                var content = line.TrimStart()[2..];
                var p = new Paragraph
                {
                    Margin = new Thickness(12 + indent * 8, 2, 0, 2),
                    FontFamily = SansFont,
                    FontSize = 13,
                    TextAlignment = TextAlignment.Left
                };
                p.Inlines.Add(new Run("•  ") { Foreground = BulletColor, FontWeight = FontWeights.Bold });
                AddFormattedInlines(p, content);
                doc.Blocks.Add(p);
                continue;
            }

            // Regular paragraph
            var para = new Paragraph
            {
                Margin = new Thickness(0, 2, 0, 2),
                FontFamily = SansFont,
                FontSize = 13,
                TextAlignment = TextAlignment.Left
            };
            AddFormattedInlines(para, line);
            doc.Blocks.Add(para);
        }

        // Still in code block (streaming), render what we have so far
        if (inCodeBlock && codeBuffer.Length > 0)
        {
            doc.Blocks.Add(CreateCodeBlock(codeBuffer.ToString()));
        }

        // Keep the FlowDocument and completed sections attached. Replacing the whole
        // document on every token resets WPF layout/selection and causes scroll jumps.
        var active = States.GetOrCreateValue(richTextBox).ActiveAnswer!;
        active.Blocks.Clear();
        while (doc.Blocks.FirstBlock is { } block)
        {
            doc.Blocks.Remove(block);
            active.Blocks.Add(block);
        }
    }

    private static Block CreateCodeBlock(string code)
    {
        // Use a Section containing a non-wrapping paragraph inside a BlockUIContainer
        // so code lines never wrap — preserving Python indentation
        var textBlock = new TextBlock
        {
            Text = code,
            FontFamily = MonoFont,
            FontSize = 12.5,
            Foreground = CodeColor,
            Background = CodeBlockBg,
            Padding = new Thickness(12, 8, 12, 8),
            TextWrapping = TextWrapping.NoWrap  // CRITICAL: no wrapping for code
        };

        // Wrap in a ScrollViewer for horizontal scroll on long lines
        var scrollViewer = new ScrollViewer
        {
            Content = textBlock,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = CodeBlockBg,
            Padding = new Thickness(0),
            Margin = new Thickness(0)
        };

        var container = new BlockUIContainer(scrollViewer)
        {
            Margin = new Thickness(0, 6, 0, 6)
        };

        return container;
    }

    private static void AddFormattedInlines(Paragraph paragraph, string text)
    {
        var pattern = @"(`[^`]+`|\*\*[^*]+\*\*)";
        var parts = Regex.Split(text, pattern);

        foreach (var part in parts)
        {
            if (string.IsNullOrEmpty(part)) continue;

            if (part.StartsWith('`') && part.EndsWith('`') && part.Length > 1)
            {
                var code = part[1..^1];
                var run = new Run(code)
                {
                    FontFamily = MonoFont,
                    Foreground = CodeColor,
                    Background = InlineCodeBg,
                    FontSize = 12
                };
                paragraph.Inlines.Add(run);
            }
            else if (part.StartsWith("**") && part.EndsWith("**") && part.Length > 4)
            {
                var bold = part[2..^2];
                paragraph.Inlines.Add(new Run(bold)
                {
                    Foreground = BoldColor,
                    FontWeight = FontWeights.Bold
                });
            }
            else
            {
                paragraph.Inlines.Add(new Run(part) { Foreground = TextColor });
            }
        }
    }
}
