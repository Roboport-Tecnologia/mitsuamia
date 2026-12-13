// Separator, as mitsuami's examples/separator.rs:
// - lines between groups of settings, across the column;
// - vertical lines between groups of buttons in a row;
// - a playground: turn a bar of buttons from a row to a column, and its
//   separators with it;
// - a raw platform setting, on the native separator: GTK's spacer class,
//   AppKit's transparent, Kirigami's light weight; WinUI has none, as Fluent's
//   divider is a plain line.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class SeparatorPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    private static Node Gallery() =>
        Ui.Section(
            "Between groups",
            new CheckBox("Start with sound"),
            new CheckBox("Pause in the background"),
            new Separator(),
            new CheckBox("Check for updates"),
            new Separator(),
            // Stretched, so the vertical line runs the row's height.
            new Row(
                new Button("Cut"),
                new Button("Copy"),
                new Button("Paste"),
                new Separator { Orientation = Orientation.Vertical },
                new Button("Undo"),
                new Button("Redo")
            )
            {
                Gap = Spacing.Sm,
                AlignItems = Align.Stretch,
            }
        );

    /// <summary>A bar of buttons that turns, and its separators with it.</summary>
    private static Node Playground()
    {
        // The switch alone: its label is its accessible name.
        var vertical = new Switch("Buttons in a column");
        var line = new Separator { Orientation = Orientation.Vertical };
        var bar = new Row(new Button("Back"), new Button("Forward"), line, new Button("Reload"))
        {
            Gap = Spacing.Sm,
            AlignSelf = Align.Start,
        };
        vertical.Toggled += on =>
        {
            bar.Direction = on ? LayoutDirection.Column : LayoutDirection.Row;
            line.Orientation = on ? Orientation.Horizontal : Orientation.Vertical;
        };
        return Ui.Section("Try it", vertical, bar);
    }

    /// <summary>A setting only this platform has, straight on the native separator.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new Separator();
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(NativeToolkit.AppKit, box =>
                    ObjC.SendPointer(box, "setTransparent:", 1)
                ) => "AppKit: transparent keeps the separator's room but draws nothing.",
            NativeToolkit.Gtk when Ui.GtkAddClass(tweaked, "spacer") =>
                "GTK: the spacer class keeps the separator's room but draws nothing, as libadwaita spaces groups.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(
                    NativeToolkit.Qt,
                    // Kirigami.Separator.Weight.Light.
                    separator => QtInt(separator, "weight", 0)
                ) => "Kirigami: the light weight, as inside lists and cards.",
            NativeToolkit.WinUI => "WinUI: none; Fluent's divider is a plain line.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new TextBlock("Plain"),
            new Separator(),
            new TextBlock("Tweaked"),
            tweaked,
            Ui.Caption(about)
        );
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
