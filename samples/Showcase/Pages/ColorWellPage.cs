// ColorWell, as mitsuami's examples/color_well.rs:
// - colour wells (a few colours, disabled), as each platform draws them;
// - a playground: pick a colour, or set one from the app (which reports
//   nothing), and turn the well off;
// - a raw platform setting, through the platform's native tweak: the colour
//   dialog's title on GTK, the expanded well on AppKit, a flat button on Qt
//   Quick, WinUI's corner radius.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class ColorWellPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    private static string Hex(Color c) => $"#{c.R:x2}{c.G:x2}{c.B:x2}";

    private static Node Gallery()
    {
        var grid = Ui.Grid(2);
        grid.Add(
            new TextBlock("Blue"),
            new ColorWell { Label = "Blue", Color = Color.FromRgb(0, 120, 215) },
            new TextBlock("Orange"),
            new ColorWell { Label = "Orange", Color = Color.FromRgb(255, 140, 0) },
            new TextBlock("Disabled"),
            new ColorWell
            {
                Label = "Disabled",
                Color = Color.FromRgb(16, 124, 16),
                IsEnabled = false,
            }
        );
        return Ui.Section("Colour wells", grid);
    }

    /// <summary>One well, the app's colour, which the buttons set.</summary>
    private static Node Playground()
    {
        var well = new ColorWell { Label = "Colour", Color = Color.FromRgb(0, 120, 215) };
        var hex = new TextBlock { FontWeight = FontWeight.Bold };
        var picks = 0;
        var said = Ui.Caption("Picked 0 time(s)");
        // The colour as the app has it: its hex, in that colour.
        void Show(Color c)
        {
            hex.Text = Hex(c);
            hex.TextColor = c;
        }
        well.ColorChanged += c =>
        {
            Show(c);
            said.Text = $"Picked {++picks} time(s)";
        };
        Show(well.Color);

        var buttons = Ui.Row(new TextBlock("Set from the app:"));
        buttons.Gap = Spacing.Sm;
        foreach (
            var (name, color) in new[]
            {
                ("Red", Color.FromRgb(232, 17, 35)),
                ("Green", Color.FromRgb(0, 204, 106)),
                ("Purple", Color.FromRgb(107, 105, 214)),
            }
        )
        {
            var button = new Button(name);
            // The app's sets aren't picks: only the user's count.
            button.Clicked += () =>
            {
                well.Color = color;
                Show(color);
            };
            buttons.Add(button);
        }
        var enabled = new Switch("Enabled") { IsChecked = true };
        enabled.Toggled += on => well.IsEnabled = on;
        return Ui.Section("Try it", Ui.Row(well, hex), buttons, new Row(enabled), said);
    }

    /// <summary>A setting only this platform has, straight on the native well.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new ColorWell { Label = "Highlight", Color = Color.FromRgb(255, 185, 0) };
        var hex = new TextBlock(Hex(tweaked.Color));
        tweaked.ColorChanged += c => hex.Text = Hex(c);
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSColorWellStyleExpanded.
                    view => ObjC.SendPointer(view, "setColorWellStyle:", 2)
                ) =>
                "AppKit: the expanded style adds a button for the colour panel beside the swatch.",
            NativeToolkit.Gtk when DialogTitle(tweaked, "Pick a Highlight") =>
                "GTK: the colour dialog takes the app's title.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item => QtBool(item, "flat", true)) =>
                "Qt Quick: a flat button shows only its swatch until the pointer is over it.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "CornerRadius", "16")
                ) => "WinUI: a corner radius makes the button a pill.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", Ui.Row(tweaked, hex), Ui.Caption(about));
    }

    /// <summary>The title of the colour dialog a GTK colour dialog button opens.</summary>
    private static bool DialogTitle(ColorWell well, string title)
    {
        var getDialog = Ui.GtkFunction("gtk_color_dialog_button_get_dialog");
        var setTitle = Ui.GtkFunction("gtk_color_dialog_set_title");
        return getDialog != 0 && setTitle != 0 && well.SetNativeTweak(NativeToolkit.Gtk, button =>
            {
                var dialog = ((delegate* unmanaged[Cdecl]<nint, nint>)getDialog)(button);
                if (dialog == 0)
                    return;
                fixed (byte* t = Utf8.Bytes(title))
                    ((delegate* unmanaged[Cdecl]<nint, byte*, void>)setTitle)(dialog, t);
            });
    }

    /// <summary>Sets a QML bool property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> sets a number.</summary>
    private static void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }
}
