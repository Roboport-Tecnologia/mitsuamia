// Progress, as mitsuami's examples/progress.rs:
// - bars at a few values, and one for work of unknown length;
// - a playground: set the value, or make it indeterminate, or run a pretend
//   download that connects first;
// - a raw platform setting, on the native bar: progress bars have no semantic
//   options past the value, so what platforms offer is each one's own: GTK's
//   show-text, AppKit's small control size, Qt Quick's palette.highlight,
//   WinUI's ShowPaused.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class ProgressPage
{
    public static Node Build(Shell shell)
    {
        var page = Ui.Page();
        page.Add(Gallery(), Playground(page), PlatformOption());
        return page;
    }

    private static Node Gallery()
    {
        var form = Ui.Form();
        form.RowGap = Spacing.Md;
        form.Add(
            new TextBlock("Not started"),
            new ProgressBar { Label = "Not started", Value = 0 },
            new TextBlock("A third"),
            new ProgressBar { Label = "A third", Value = 1.0 / 3.0 },
            new TextBlock("Done"),
            new ProgressBar { Label = "Done", Value = 1 },
            // Animated as the platform animates it.
            new TextBlock("Unknown"),
            new ProgressBar { Label = "Unknown", Value = double.NaN }
        );
        return Ui.Section("Values", form);
    }

    /// <summary>One bar, its props to change, and a task to drive it.</summary>
    private static Node Playground(Node page)
    {
        var (value, indeterminate, running) = (40.0, false, false);
        var label = new TextBlock();
        var slider = new Slider { Label = "Value" };
        slider.SetRange(0, 100);
        var toggle = new Switch("Indeterminate");
        var bar = new ProgressBar { Label = "Download", Grow = 1 };
        var download = new Button("Download");
        void Show()
        {
            bar.Value = indeterminate ? double.NaN : value / 100;
            label.Text = $"Value ({value:F0}%)";
            slider.Value = value;
            toggle.IsChecked = indeterminate;
            slider.IsEnabled = toggle.IsEnabled = download.IsEnabled = !running;
        }
        slider.NumberChanged += v =>
        {
            value = v;
            Show();
        };
        toggle.Toggled += on =>
        {
            indeterminate = on;
            Show();
        };

        // A second connecting, then twenty steps of a tenth of a second. Its
        // timer stops with the page.
        IDisposable? timer = null;
        page.Destroyed += () => timer?.Dispose();
        download.Clicked += () =>
        {
            (running, indeterminate, value) = (true, true, 0);
            timer = Application.After(TimeSpan.FromSeconds(1), () =>
            {
                indeterminate = false;
                var step = 0;
                timer = Application.Every(TimeSpan.FromMilliseconds(100), () =>
                {
                    value = ++step * 5.0;
                    if (step == 20)
                    {
                        timer?.Dispose();
                        timer = null;
                        running = false;
                    }
                    Show();
                });
                Show();
            });
            Show();
        };
        Show();

        var form = Ui.Form();
        form.Add(label, slider, new TextBlock("Indeterminate"), toggle);
        return Ui.Section("Try it", form, Ui.Row(bar, download));
    }

    /// <summary>A setting only this platform has, straight on the native bar.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new ProgressBar { Label = "Tweaked", Value = 0.6 };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSControlSizeSmall.
                    bar => ObjC.SendPointer(bar, "setControlSize:", 1)
                ) =>
                "AppKit: controlSize small draws a thinner bar, as in a status bar or a list row.",
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_progress_bar_set_show_text", 1) =>
                "GTK: show-text draws the percentage with the bar.",
            NativeToolkit.Qt when tweaked.SetNativeTweak(NativeToolkit.Qt, Highlight) =>
                "Qt Quick: palette.highlight colours the filled part, in styles that draw it with the palette.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, bar =>
                    Ui.WinUiProperty(bar, "ShowPaused", "True")
                ) => "WinUI: ShowPaused draws the bar in its paused state.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new ProgressBar { Label = "Plain", Value = 0.6 },
            tweaked,
            Ui.Caption(about)
        );
    }

    /// <summary>Qt Quick's bar, its palette's highlight purple.</summary>
    private static unsafe void Highlight(nint bar)
    {
        void* palette = null;
        fixed (byte* name = Utf8.Bytes("palette"))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiGetQtObjectPropertyROP((void*)bar, name, &palette),
                "mimiGetQtObjectPropertyROP"
            );
        if (palette == null)
            return;
        fixed (byte* name = Utf8.Bytes("highlight"))
        fixed (byte* colour = Utf8.Bytes("#8e44ad"))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtStringPropertyROP(palette, name, colour),
                "mimiSetQtStringPropertyROP"
            );
    }
}
