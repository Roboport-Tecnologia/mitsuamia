// Toolbar, as mitsuami's examples/toolbar.rs: 2ksbox's launcher header, at the
// bar's trailing end a download's progress (only while it runs) and a status
// line cut off at one line.
// - Start and stop the download: its item comes and goes.
// - Make the status long: it's cut off, and its tooltip has all of it.
// - The toolbar's button works like any other.
// The items are the showcase window's, so they go when the page is left.

using Mitsuamia;

namespace Showcase;

internal static class ToolbarPage
{
    private const string Long =
        "Couldn't start the player: /Applications/2ksbox.app/Contents/MacOS/player "
        + "exited with status 1 before its window opened.";

    public static Node Build(Shell shell)
    {
        var window = shell.Window;
        var busy = false;
        var machines = 0;

        var status = new TextBlock("Ready")
        {
            MaxLines = 1,
            MaxWidth = 320,
            ToolTip = "Ready",
        };
        var statusItem = new ToolbarItem { status };
        var newMachine = new Button("New machine");
        var buttonItem = new ToolbarItem { newMachine };
        window.Add(statusItem, buttonItem);
        ToolbarItem? download = null;

        var said = new TextBlock("No machines yet.");
        newMachine.Clicked += () =>
            said.Text = ++machines switch
            {
                1 => "1 machine.",
                var n => $"{n} machines.",
            };

        void SetStatus(string text)
        {
            status.Text = text;
            status.ToolTip = text;
        }

        var toggle = new Button("Start a download");
        toggle.Clicked += () =>
        {
            busy = !busy;
            toggle.Label = busy ? "Stop the download" : "Start a download";
            if (!busy)
            {
                download?.Destroy();
                download = null;
                return;
            }
            // Before the status's item, as it comes.
            download = new ToolbarItem
            {
                new Row(
                    new Spinner { Label = "Downloading presets", IsRunning = true },
                    new TextBlock("Downloading presets… 12 MB")
                )
                {
                    Gap = Spacing.Sm,
                    AlignItems = Align.Center,
                },
            };
            window.Insert(window.Children.ToList().IndexOf(statusItem), download);
        };
        var longStatus = new Button("Long status");
        longStatus.Clicked += () => SetStatus(Long);
        var shortStatus = new Button("Short status");
        shortStatus.Clicked += () => SetStatus("Ready");

        var page = Ui.Page(said, new Row(toggle, longStatus, shortStatus) { Gap = Spacing.Md });
        page.Gap = Spacing.Lg;
        // The page is gone: its items go from the window, unless the window
        // went first and took them.
        page.Destroyed += () =>
        {
            download?.Destroy();
            statusItem.Destroy();
            buttonItem.Destroy();
        };
        return page;
    }
}
