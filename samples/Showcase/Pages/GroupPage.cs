// Group, as mitsuami's examples/group.rs: a machine's settings in groups, as
// each platform groups settings: a card under a heading on macOS, GNOME and
// Windows, a box with its heading inside on KDE.
// - "Show headings" takes the headings away: the boxes stay, and their content
//   moves up into the room the heading had;
// - a raw platform setting on the last group: GTK's activatable class,
//   AppKit's title at the bottom, Qt Quick's hidden background, WinUI's square corners.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class GroupPage
{
    public static Node Build(Shell shell)
    {
        var cd = new Group(
            "CD drive",
            Ui.Row(
                new Column(
                    Ui.Heading("Total Annihilation (1997)"),
                    new TextBlock("ISO image") { TextColor = SemanticColor.SecondaryLabel }
                )
                {
                    Grow = 1,
                },
                new Button("Eject")
            )
        );

        var memory = new NumberInput { Label = "Memory" };
        memory.SetRange(16, 512, 16);
        memory.Value = 64;
        var machine = new Group(
            "Machine",
            Ui.Row(new TextBlock("Memory (MB)") { Grow = 1 }, memory),
            new CheckBox("Start with sound"),
            new CheckBox("Pause in the background")
        )
        {
            Gap = Spacing.Sm,
        };

        var option = new Group("A platform option");
        var about = Ui.Toolkit switch
        {
            Toolkit.AppKit
                when option.SetNativeTweak(
                    Toolkit.AppKit,
                    // NSAtBottom.
                    box => ObjC.SendPointer(box, "setTitlePosition:", 5)
                ) => "AppKit: titlePosition puts the heading under the card.",
            Toolkit.Gtk when Ui.GtkAddClass(option, "activatable") =>
                "GTK: the activatable class highlights the card under the pointer.",
            Toolkit.Qt when option.SetNativeTweak(Toolkit.Qt, HideFrame) =>
                "Qt Quick: hiding its background draws the group box without its frame.",
            Toolkit.WinUI
                when option.SetNativeTweak(Toolkit.WinUI, card =>
                    Ui.WinUiProperty(card, "CornerRadius", "0")
                ) => "WinUI: CornerRadius squares the card's corners.",
            _ => Ui.NotHere,
        };
        option.Add(new TextBlock(about));

        // The switch alone: its label is its accessible name.
        var show = new Switch("Show headings") { IsChecked = true };
        (Group Group, string Title)[] titled =
        [
            (cd, "CD drive"),
            (machine, "Machine"),
            (option, "A platform option"),
        ];
        show.Toggled += on =>
        {
            foreach (var (group, title) in titled)
                group.Title = on ? title : "";
        };

        var page = Ui.Page(show, cd, machine, option);
        page.Gap = Spacing.Lg;
        return page;
    }

    /// <summary>A GroupBox's frame is its background: it has no flat of its own, as a
    /// button has.</summary>
    private static unsafe void HideFrame(nint box)
    {
        void* background = null;
        fixed (byte* property = Utf8.Bytes("background"))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiGetQtObjectPropertyROP((void*)box, property, &background),
                "mimiGetQtObjectPropertyROP"
            );
        if (background != null)
            Ui.QtBool((nint)background, "visible", false);
    }
}
