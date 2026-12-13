// Spinner, as mitsuami's examples/spinner.rs:
// - a spinner running and one stopped: stopped, it shows nothing but keeps its
//   place;
// - a playground: start and stop it, or run a pretend load;
// - a raw platform setting, on the native spinner: a 32 px size request on
//   GTK, the small control size on AppKit, a larger implicit size on Qt Quick,
//   a ProgressRing showing a value on WinUI.

using Mitsuamia;

namespace Showcase;

internal static class SpinnerPage
{
    public static Node Build(Shell shell)
    {
        var page = Ui.Page();
        page.Add(Gallery(), Playground(page), PlatformOption());
        return page;
    }

    /// <summary>A spinner beside what it's for, as apps show them.</summary>
    private static Row Beside(Spinner spinner, TextBlock text) =>
        new(spinner, text) { Gap = Spacing.Sm, AlignItems = Align.Center };

    private static Node Gallery() =>
        Ui.Section(
            "States",
            Beside(new Spinner { Label = "Running", IsRunning = true }, new TextBlock("Running")),
            Beside(
                new Spinner { Label = "Stopped", IsRunning = false },
                new TextBlock("Stopped: nothing shows, and the text stays put")
            )
        );

    /// <summary>One spinner, started and stopped by hand or by a task.</summary>
    private static Node Playground(Node page)
    {
        var (running, loading) = (true, false);
        var toggle = new Switch("Running");
        var load = new Button("Load for two seconds");
        var spinner = new Spinner { Label = "Photos" };
        var text = new TextBlock();
        void Show()
        {
            spinner.IsRunning = running;
            toggle.IsChecked = running;
            toggle.IsEnabled = load.IsEnabled = !loading;
            text.Text = running ? "Loading photos…" : "Photos loaded";
        }
        toggle.Toggled += on =>
        {
            running = on;
            Show();
        };
        // Its timer, if it's loading, stops with the page.
        IDisposable? timer = null;
        page.Destroyed += () => timer?.Dispose();
        load.Clicked += () =>
        {
            running = loading = true;
            timer = Application.After(TimeSpan.FromSeconds(2), () =>
            {
                running = loading = false;
                Show();
            });
            Show();
        };
        Show();
        return Ui.Section(
            "Try it",
            Ui.Row(new TextBlock("Running"), toggle, load),
            Beside(spinner, text)
        );
    }

    /// <summary>A setting only this platform has, straight on the native spinner.</summary>
    private static unsafe Node PlatformOption()
    {
        var tweaked = new Spinner { Label = "Tweaked", IsRunning = true };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSControlSizeSmall.
                    spinner => ObjC.SendPointer(spinner, "setControlSize:", 1)
                ) => "AppKit: controlSize small, as in a text field or a list row.",
            NativeToolkit.Gtk
                when Ui.GtkFunction("gtk_widget_set_size_request") is var request and not 0
                    && tweaked.SetNativeTweak(NativeToolkit.Gtk, widget =>
                        ((delegate* unmanaged[Cdecl]<nint, int, int, void>)request)(widget, 32, 32)
                    ) => "GTK: a 32 px size request, as GNOME shows a page that's loading.",
            NativeToolkit.Qt when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                {
                    Ui.QtReal(item, "implicitWidth", 48);
                    Ui.QtReal(item, "implicitHeight", 48);
                }) => "Qt Quick: a larger implicit size, as Kirigami pages show one while loading.",
            NativeToolkit.WinUI when tweaked.SetNativeTweak(NativeToolkit.WinUI, ring =>
                {
                    Ui.WinUiProperty(ring, "IsIndeterminate", "False");
                    Ui.WinUiProperty(ring, "Value", "60");
                }) => "WinUI: a ProgressRing can show a value: IsIndeterminate off, at 60 %.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            Beside(new Spinner { Label = "Plain", IsRunning = true }, new TextBlock("Plain")),
            Beside(tweaked, new TextBlock("Tweaked")),
            Ui.Caption(about)
        );
    }
}
