// Tooltips, as mitsuami's examples/tooltip.rs. Rest the pointer on anything
// here: each shows its tooltip as the platform shows them (its delay,
// placement and look).
// - A status line cut off at one line, whose tooltip has the whole text.
// - Tooltips on controls, an image and a whole box.
// - A tooltip that changes, and one that goes away.

using Mitsuamia;

namespace Showcase;

internal static class TooltipPage
{
    private const string Status =
        "Couldn't start the player: /Applications/2ksbox.app/Contents/MacOS/player "
        + "exited with status 1 before its window opened.";

    public static Node Build(Shell shell) => Ui.Page(LongStatus(), Controls(), Changing());

    private static Node LongStatus() =>
        Ui.Section(
            "A long status",
            // Cut off at one line; the whole of it is in the tooltip.
            new TextBlock(Status)
            {
                MaxLines = 1,
                ToolTip = Status,
                Width = 320,
            }
        );

    private static Node Controls()
    {
        var memory = new NumberInput { Label = "Memory", ToolTip = "Memory in MB" };
        memory.SetRange(16, 512, 16);
        memory.Value = 64;
        // 2 × 2 blue pixels at a tenth of a pixel to a point: 20 points.
        var blue = new byte[16];
        for (var i = 0; i < blue.Length; i += 4)
            (blue[i], blue[i + 1], blue[i + 2], blue[i + 3]) = (40, 90, 200, 255);
        var image = new Image { Label = "A blue square", ToolTip = "An image" };
        image.SetPixels(2, 2, blue, scale: 0.1f);
        return Ui.Section(
            "On controls",
            Ui.Row(
                new Button("Play") { ToolTip = "Starts the machine" },
                new CheckBox("Sound") { ToolTip = "Emulates a Sound Blaster 16" },
                memory,
                image
            ),
            new Column(new TextBlock("A box"), new TextBlock("with two lines"))
            {
                Padding = Spacing.Md,
                Gap = Spacing.Xs,
                ToolTip = "The whole box has a tooltip, where its children have none",
            }
        );
    }

    private static Node Changing()
    {
        var running = false;
        var play = new Button("Play") { ToolTip = "Starts the machine" };
        play.Clicked += () =>
        {
            running = !running;
            play.Label = running ? "Stop" : "Play";
            play.ToolTip = running ? "Stops the machine" : "Starts the machine";
        };
        var shown = new Switch("Tooltip") { IsChecked = true };
        var hoverMe = new TextBlock("Hover me") { ToolTip = "Here I am" };
        shown.Toggled += on => hoverMe.ToolTip = on ? "Here I am" : "";
        return Ui.Section("Changing", Ui.Row(play, shown, hoverMe));
    }
}
