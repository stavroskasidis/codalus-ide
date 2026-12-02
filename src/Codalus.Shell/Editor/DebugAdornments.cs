using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AvaloniaEdit.Rendering;
using Codalus.Debugging;
using Codalus.Workbench.Debugging;
using Codalus.Workbench.Localization;

namespace Codalus.Shell.Editor;

/// <summary>
/// PerfTips (ADR 0021): after a step or a breakpoint, the time since the program was resumed, in gray at the end of
/// the current statement's line. It is measured in the shell, adapter overhead included.
/// </summary>
public sealed class PerfTipRenderer(Func<int?> currentLine, Func<TimeSpan?> elapsed, Func<bool> enabled) : IBackgroundRenderer
{
    private static readonly IBrush s_brush = new ImmutableSolidColorBrush(Color.FromArgb(0xA0, 0x80, 0x80, 0x80));

    public KnownLayer Layer => KnownLayer.Background;

    /// <summary>The text shown, e.g. "≤ 12 ms elapsed" (null: nothing to show).</summary>
    public static string? Text(TimeSpan? time) => time is { } t
        ? Localizer.Format("msg.debugAdornments.msElapsed", "≤ {0} ms elapsed", Math.Max(1, (long)Math.Ceiling(t.TotalMilliseconds)).ToString(CultureInfo.InvariantCulture))
        : null;

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (!enabled() || currentLine() is not { } number || Text(elapsed()) is not { } text || !textView.VisualLinesValid)
        {
            return;
        }

        var line = textView.VisualLines.FirstOrDefault(l => l.FirstDocumentLine.LineNumber == number);
        if (line is null)
        {
            return;
        }

        var end = line.GetVisualPosition(line.VisualLengthWithEndOfLineMarker, VisualYPosition.TextTop) - textView.ScrollOffset;
        var typeface = new Typeface(textView.GetValue(TextBlock.FontFamilyProperty), FontStyle.Italic);
        var size = textView.GetValue(TextBlock.FontSizeProperty) * 0.9;
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, s_brush);
        drawingContext.DrawText(formatted, new Point(end.X + 24, end.Y + 1));
    }
}

/// <summary>One line's inline values (M62): the text drawn after it, and the names whose values changed since the last stop.</summary>
public sealed record InlineValueLine(int Line, IReadOnlyList<(string Name, string Value, bool Changed)> Values)
{
    /// <summary>Each value at most this long before it is cut with an ellipsis.</summary>
    public const int MaxValueLength = 60;

    public static string Shorten(string value)
    {
        var single = value.ReplaceLineEndings(" ");
        return single.Length > MaxValueLength ? single[..(MaxValueLength - 1)] + "…" : single;
    }
}

/// <summary>
/// Inline values while debugging (M62, ADR 0101): at a stop, each line of the stopped method up to the current statement
/// gets its values after its end, as <c>name = value</c> in the inline hints' style; a value changed since the last stop
/// gets the changed-value color. The text is cut to the editor's width. It follows the frame selected in the Call Stack
/// and clears when the program goes on.
/// </summary>
public sealed class InlineValuesRenderer(Func<IReadOnlyList<InlineValueLine>> lines, Func<int?> perfTipLine) : IBackgroundRenderer
{
    private static readonly IBrush s_brush = new ImmutableSolidColorBrush(Color.FromArgb(0xB0, 0x80, 0x80, 0x80));
    private static readonly IBrush s_changed = new ImmutableSolidColorBrush(Color.FromArgb(0xE0, 0xD0, 0x80, 0x30));

    public KnownLayer Layer => KnownLayer.Background;

    /// <summary>A line's text, e.g. "total = 12, n = 3".</summary>
    public static string Text(InlineValueLine line) => string.Join(", ", line.Values.Select(v => v.Name + " = " + InlineValueLine.Shorten(v.Value)));

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        var all = lines();
        if (all.Count == 0 || !textView.VisualLinesValid)
        {
            return;
        }

        var typeface = new Typeface(textView.GetValue(TextBlock.FontFamilyProperty), FontStyle.Italic);
        var size = textView.GetValue(TextBlock.FontSizeProperty) * 0.9;
        var width = textView.Bounds.Width;
        foreach (var visual in textView.VisualLines)
        {
            var number = visual.FirstDocumentLine.LineNumber;
            if (all.FirstOrDefault(l => l.Line == number) is not { } line)
            {
                continue;
            }

            var end = visual.GetVisualPosition(visual.VisualLengthWithEndOfLineMarker, VisualYPosition.TextTop) - textView.ScrollOffset;
            var x = end.X + 24;
            if (perfTipLine() == number)
            {
                x += 160; // after the PerfTip's text
            }

            foreach (var (value, index) in line.Values.Select((v, i) => (v, i)))
            {
                var piece = (index > 0 ? ", " : "") + value.Name + " = " + InlineValueLine.Shorten(value.Value);
                var formatted = new FormattedText(piece, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, value.Changed ? s_changed : s_brush);
                if (x + formatted.Width > width - 8)
                {
                    var ellipsis = new FormattedText("…", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, size, s_brush);
                    if (x + ellipsis.Width <= width)
                    {
                        drawingContext.DrawText(ellipsis, new Point(x, end.Y + 1));
                    }

                    break;
                }

                drawingContext.DrawText(formatted, new Point(x, end.Y + 1));
                x += formatted.Width;
            }
        }
    }
}

/// <summary>
/// The exception helper (ADR 0021): opened at the current statement when the program stops on an exception, with the
/// type, the message and the inner-exception chain, "Break when this exception type is thrown", View Details
/// (QuickWatch on <c>$exception</c>) and Copy Details.
/// </summary>
internal static class ExceptionHelper
{
    public static Control Build(StopInfo stop, ExceptionSettings settings, IEditorServices services, Action close, Control owner)
    {
        var info = stop.Exception;
        var details = info?.Details;
        var type = details?.FullTypeName ?? details?.TypeName ?? info?.ExceptionId?.Replace("CLR/", string.Empty, StringComparison.Ordinal) ?? "Exception";
        var message = details?.Message ?? info?.Description ?? stop.Description ?? string.Empty;
        var unhandled = info?.BreakMode is "unhandled" or "userUnhandled";

        // A failed binding (M64b) stops as an exception would: its own title and check box (debug.breakOnFailedBinding).
        var binding = info?.ExceptionId == ShellHost.BindingFailureExceptionId;

        var panel = new StackPanel { Spacing = 6, MaxWidth = 560 };
        panel.Children.Add(new TextBlock
        {
            Text = binding ? Localizer.Get("exceptionHelper.bindingFailed", "Binding Failed") : unhandled ? Localizer.Get("exceptionHelper.userUnhandled", "Exception User-Unhandled") : Localizer.Get("exceptionHelper.thrown", "Exception Thrown"),
            FontWeight = FontWeight.Bold,
            FontSize = 14,
        });
        panel.Children.Add(new SelectableTextBlock { Text = type, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (message.Length > 0)
        {
            panel.Children.Add(new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        }

        var inner = Chain(details).Skip(1).ToList();
        if (inner.Count > 0)
        {
            panel.Children.Add(new TextBlock { Text = Localizer.Get("exceptionHelper.innerExceptions", "Inner exceptions"), FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
            for (var i = 0; i < inner.Count; i++)
            {
                var name = inner[i].FullTypeName ?? inner[i].TypeName ?? "Exception";
                panel.Children.Add(new SelectableTextBlock
                {
                    Text = $"{new string(' ', i * 2)}↳ {name}: {inner[i].Message}",
                    TextWrapping = TextWrapping.Wrap,
                });
            }
        }

        if (binding)
        {
            var breakWhenFails = new CheckBox { Content = Localizer.Get("exceptionHelper.breakWhenBindingFails", "Break when a binding fails"), IsChecked = services.BreakOnFailedBinding };
            breakWhenFails.IsCheckedChanged += (_, _) => services.BreakOnFailedBinding = breakWhenFails.IsChecked == true;
            AutomationPropertiesName(breakWhenFails, Localizer.Get("exceptionHelper.breakWhenBindingFails", "Break when a binding fails"));
            panel.Children.Add(breakWhenFails);
        }
        else
        {
            var breakWhenThrown = new CheckBox { Content = Localizer.Get("exceptionHelper.breakWhenThrown", "Break when this exception type is thrown"), IsChecked = settings.Breaks(type) };
            breakWhenThrown.IsCheckedChanged += (_, _) => services.SetBreakOnException(type, breakWhenThrown.IsChecked == true);
            AutomationPropertiesName(breakWhenThrown, Localizer.Get("exceptionHelper.breakWhenThrown", "Break when this exception type is thrown"));
            panel.Children.Add(breakWhenThrown);
        }

        var viewDetails = new Button { Content = Localizer.Get("exceptionHelper.viewDetails", "View Details") };
        viewDetails.Click += (_, _) =>
        {
            close();
            services.ShowQuickWatch(details?.EvaluateName ?? "$exception");
        };
        var copy = new Button { Content = Localizer.Get("exceptionHelper.copyDetails", "Copy Details") };
        copy.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(owner)?.Clipboard is { } clipboard)
            {
                await Codalus.Shell.Infrastructure.SafeClipboard.TrySetTextAsync(clipboard, Describe(type, message, details)).ConfigureAwait(true);
            }
        };
        var dismiss = new Button { Content = Localizer.Get("exceptionHelper.close", "Close") };
        dismiss.Click += (_, _) => close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { viewDetails, copy, dismiss } };
        if (services.CanAskAi)
        {
            // M28b: the exception, its stack and the frame's code go to AI Chat.
            var ask = new Button { Content = Localizer.Get("exceptionHelper.askAi", "Ask AI") };
            AutomationPropertiesName(ask, Localizer.Get("exceptionHelper.askAiWhy", "Ask AI why this exception was thrown"));
            ask.Click += (_, _) =>
            {
                close();
                services.AskAiAboutException(Describe(type, message, details));
            };
            buttons.Children.Insert(2, ask);
        }

        panel.Children.Add(buttons);

        var border = new Border { Classes = { "editorHover", "exceptionHelper" }, Child = panel, Padding = new Thickness(10) };
        AutomationPropertiesName(border, Localizer.Format("exceptionHelper.name", "Exception helper: {0}", type));
        return border;
    }

    /// <summary>The exception and its inner exceptions, outermost first (netcoredbg nests one level per exception).</summary>
    public static IEnumerable<ExceptionDetails> Chain(ExceptionDetails? details)
    {
        for (var current = details; current is not null; current = current.InnerException is [var next, ..] ? next : null)
        {
            yield return current;
        }
    }

    /// <summary>The text Copy Details puts on the clipboard.</summary>
    public static string Describe(string type, string message, ExceptionDetails? details)
    {
        var text = new StringBuilder().Append(type).Append(": ").AppendLine(message);
        if (details?.StackTrace is { Length: > 0 } stack)
        {
            text.AppendLine(stack);
        }

        foreach (var inner in Chain(details).Skip(1))
        {
            text.Append("Inner exception: ").Append(inner.FullTypeName ?? inner.TypeName).Append(": ").AppendLine(inner.Message);
            if (inner.StackTrace is { Length: > 0 } innerStack)
            {
                text.AppendLine(innerStack);
            }
        }

        return text.ToString();
    }

    private static void AutomationPropertiesName(Control control, string name) => Avalonia.Automation.AutomationProperties.SetName(control, name);
}
