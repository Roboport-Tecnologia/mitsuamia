// Group, as mitsuami's examples/group.rs: a machine's settings in groups, as
// each platform groups settings: a box with its heading inside on macOS and
// KDE, a card under a heading on GNOME and Windows.
// - "Show headings" takes the headings away: the boxes stay, and their content
//   moves up into the room the heading had;
// - the CD drive's group has padding of the app's, on top of the platform's
//   margins;
// - a raw platform setting on the last group: GTK's activatable class,
//   AppKit's title at the bottom, Qt Quick's flat, WinUI's square corners.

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
        )
        {
            Padding = Spacing.Sm,
        };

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
            NativeToolkit.AppKit
                when option.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSAtBottom.
                    box => ObjC.SendPointer(box, "setTitlePosition:", 5)
                ) => "AppKit: titlePosition puts the heading at the bottom of the box.",
            NativeToolkit.Gtk when Ui.GtkAddClass(option, "activatable") =>
                "GTK: the activatable class highlights the card under the pointer.",
            NativeToolkit.Qt
                when option.SetNativeTweak(NativeToolkit.Qt, box => QtBool(box, "flat", true)) =>
                "Qt Quick: flat draws the group box without its frame.",
            NativeToolkit.WinUI
                when option.SetNativeTweak(NativeToolkit.WinUI, card =>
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

    /// <summary>Sets a QML bool property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> does a real.</summary>
    private static unsafe void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }
}
