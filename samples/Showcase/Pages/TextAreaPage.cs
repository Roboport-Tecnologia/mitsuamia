// Text area, as mitsuami's examples/text_area.rs:
// - a feedback form: Return starts a new line in the message, and the button
//   sends it. Past 280 characters the message has an error, and can't be sent;
// - a build log, in the monospace text style: Start adds a line every quarter
//   second, and the log keeps its end in view. Scroll up and it stays where
//   you are, as a terminal does. "Save…" opens the platform's save dialog,
//   named build.log, with log files first and every file as a second filter,
//   in the folder it last saved to, and writes the log there;
// - a playground: how many lines tall it is, whether its lines wrap,
//   read-only, enabled, and what the text holds;
// - a raw platform setting, on the native text view: GTK's monospace,
//   AppKit's continuous spell checking, Qt Quick's wrapMode, WinUI's Header.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class TextAreaPage
{
    /// <summary>What a message can hold, as a short form's limit.</summary>
    private const int Limit = 280;

    public static Node Build(Shell shell)
    {
        var page = Ui.Page();
        page.Add(Feedback(), BuildLog(shell, page), Playground(), PlatformOption());
        return page;
    }

    /// <summary>Characters as Rust's <c>chars().count()</c>: Unicode scalars.</summary>
    private static int Chars(string text) => text.EnumerateRunes().Count();

    /// <summary>Lines as Rust's <c>str::lines</c>: a last line without its newline
    /// counts, an empty one after it doesn't.</summary>
    private static int Lines(string text) =>
        text.Length == 0 ? 0 : text.Split('\n').Length - (text.EndsWith('\n') ? 1 : 0);

    /// <summary>A caption that takes a row's free width.</summary>
    private static TextBlock GrowingCaption()
    {
        var caption = Ui.Caption("");
        caption.Grow = 1;
        return caption;
    }

    private static Node Feedback()
    {
        var subject = new TextInput { AccessibleName = "Subject", Placeholder = "Subject" };
        var message = new TextArea
        {
            AccessibleName = "Message",
            Placeholder = "What happened?",
            Lines = 5,
        };
        var caption = GrowingCaption();
        var send = new Button("Send") { Role = ButtonRole.Default };
        string? sent = null;
        void Show()
        {
            var over = Math.Max(Chars(message.Text) - Limit, 0);
            var error = over > 0 ? $"{over} characters over the {Limit} a message can have" : "";
            message.Error = error;
            caption.Text = (error, sent) switch
            {
                ({ Length: > 0 }, _) => error,
                (_, { Length: > 0 }) => $"Sent “{sent}”",
                (_, not null) => "Sent",
                _ => "Return starts a new line; the button sends it",
            };
            send.IsEnabled = !string.IsNullOrWhiteSpace(message.Text) && over == 0;
        }
        message.TextChanged += _ => Show();
        send.Clicked += () =>
        {
            sent = subject.Text;
            message.Text = "";
            Show();
        };
        Show();
        return Ui.Section(
            "Feedback",
            subject,
            message,
            new Row(caption, send) { Gap = Spacing.Md, AlignItems = Align.Center }
        );
    }

    /// <summary>A log that grows while it runs, in the fixed-width font.</summary>
    private static Node BuildLog(Shell shell, Node page)
    {
        string[] steps = ["Resolving", "Downloading", "Compiling", "Linking", "Testing"];
        var log = new TextArea
        {
            AccessibleName = "Build log",
            Lines = 6,
            IsReadOnly = true,
            WrapsLines = false,
            TextStyle = TextStyle.Monospace,
            FollowsEnd = true,
        };
        var count = GrowingCaption();
        count.MaxLines = 1;
        var clear = new Button("Clear");
        var save = new Button("Save…");
        var start = new Button("Start");
        IDisposable? running = null;
        var line = 0;
        // Where it was last saved, and what came of it.
        string? savedIn = null;
        var saved = "";
        void Show()
        {
            var lines = Lines(log.Text);
            count.Text = saved.Length == 0 ? $"{lines} lines" : $"{lines} lines. {saved}";
            clear.IsEnabled = running is null;
            save.IsEnabled = running is null && log.Text.Length > 0;
            start.Label = running is null ? "Start" : "Stop";
        }
        void Stop()
        {
            running?.Dispose();
            running = null;
        }
        // The log's timer goes with the page.
        page.Destroyed += Stop;
        start.Clicked += () =>
        {
            if (running is not null)
                Stop();
            else
            {
                line = 0;
                running = Application.Every(TimeSpan.FromMilliseconds(250), () =>
                {
                    if (++line > 60)
                    {
                        log.Text += "     Finished\n";
                        Stop();
                    }
                    else
                    {
                        var step = steps[(line - 1) * steps.Length / 60];
                        log.Text += $"{line, 3}  {step} unit {line}\n";
                    }
                    Show();
                });
            }
            Show();
        };
        clear.Clicked += () =>
        {
            log.Text = "";
            Show();
        };
        save.Clicked += async () =>
        {
            var path = await Dialogs.SaveFileAsync(
                title: "Save build log",
                name: "build.log",
                filters: [new("Log files", "log", "txt"), new("All files")],
                startFolder: savedIn,
                owner: shell.Window
            );
            if (path is null || log.IsDestroyed)
                return;
            try
            {
                await File.WriteAllTextAsync(path, log.Text);
                saved = $"Saved to {path}";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                saved = $"Not saved: {e.Message}";
            }
            savedIn = Path.GetDirectoryName(path);
            if (!log.IsDestroyed)
                Show();
        };
        Show();
        return Ui.Section(
            "Build log",
            log,
            new Row(count, clear, save, start) { Gap = Spacing.Md, AlignItems = Align.Center }
        );
    }

    /// <summary>One area, and switches for what it can be.</summary>
    private static Node Playground()
    {
        var area = new TextArea(
            "Edit me.\nEach line ends in a newline, and a line longer than the area is wide wraps, unless it's told not to."
        )
        {
            AccessibleName = "Playground",
            Lines = 3,
        };
        var lines = new NumberInput { Label = "Lines" };
        lines.SetRange(1, 12);
        lines.Value = 3;
        var wraps = new Switch("Wraps") { IsChecked = true };
        var readOnly = new Switch("Read-only");
        var enabled = new Switch("Enabled") { IsChecked = true };
        var caption = Ui.Caption("");
        void Count(string text) =>
            caption.Text =
                $"{Lines(text)} lines, {text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length} words, {Chars(text)} characters";
        area.TextChanged += Count;
        lines.NumberChanged += n => area.Lines = n;
        wraps.Toggled += on => area.WrapsLines = on;
        readOnly.Toggled += on => area.IsReadOnly = on;
        enabled.Toggled += on => area.IsEnabled = on;
        Count(area.Text);

        var form = Ui.Form();
        form.Add(
            new TextBlock("Lines"),
            new Row(lines),
            new TextBlock("Wraps"),
            wraps,
            new TextBlock("Read-only"),
            readOnly,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", area, form, caption);
    }

    private const string Sample =
        "A line long enough to wrap, or not, as the platform sets it: recieve, teh.\nA second line.";

    /// <summary>A setting only this platform has, straight on the native text area.</summary>
    private static Node PlatformOption()
    {
        var plain = new TextArea(Sample) { AccessibleName = "Plain" };
        var tweaked = new TextArea(Sample) { AccessibleName = "Tweaked" };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(NativeToolkit.AppKit, view =>
                    ObjC.SendPointer(view, "setContinuousSpellCheckingEnabled:", 1)
                ) => "AppKit: continuous spell checking underlines words as you type.",
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_text_view_set_monospace", 1) =>
                "GTK: monospace sets the text in the fixed-width font.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(
                    NativeToolkit.Qt,
                    // TextEdit.WrapAnywhere.
                    item => QtInt(item, "wrapMode", 3)
                ) =>
                "Qt Quick: wrapMode WrapAnywhere breaks lines anywhere, even inside a word, instead of between words.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, box =>
                    Ui.WinUiProperty(box, "Header", "Message")
                ) =>
                "WinUI: Header draws a caption above the text box, WinUI's own way to label it.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", plain, tweaked, Ui.Caption(about));
    }

    /// <summary>Sets a QML int property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> does a real.</summary>
    private static unsafe void QtInt(nint qobject, string name, int value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtIntPropertyROP((void*)qobject, n, value),
                "mimiSetQtIntPropertyROP"
            );
    }
}
