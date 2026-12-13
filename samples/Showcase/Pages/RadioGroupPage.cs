// Radio group, as mitsuami's examples/radio_group.rs:
// - a few groups: none chosen, one chosen, and disabled;
// - a playground: edit the options, choose one, clear the choice, turn it
//   off;
// - a raw platform setting, through the platform's native tweak, since radio
//   groups have no semantic options past their options and choice: a
//   horizontal box on GTK, a horizontal stack view on AppKit, no spacing in
//   Qt Quick's column, WinUI's Header.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class RadioGroupPage
{
    private static readonly string[] Sizes = ["Small", "Medium", "Large"];

    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A group of the sizes under its caption: groups draw none, so the
    /// label is only the accessible name.</summary>
    private static Column Labelled(string caption, int chosen, bool enabled = true) =>
        new(
            new TextBlock(caption),
            new RadioGroup
            {
                Label = caption,
                Options = Sizes,
                SelectedIndex = chosen,
                IsEnabled = enabled,
            }
        )
        {
            Gap = Spacing.Xs,
        };

    private static Node Gallery() =>
        Ui.Section(
            "Radio groups",
            new Row(
                Labelled("None chosen", -1),
                Labelled("Chosen", 1),
                Labelled("Disabled", 2, enabled: false)
            )
            {
                Gap = Spacing.Xl,
                AlignItems = Align.Start,
            }
        );

    /// <summary>One group, and its props to change.</summary>
    private static Node Playground()
    {
        const string initial = "Red, Green, Blue";
        var text = new TextInput(initial)
        {
            AccessibleName = "Options",
            Placeholder = "Comma-separated",
        };
        var enabled = new Switch("Enabled") { IsChecked = true };
        var group = new RadioGroup { Label = "Color" };
        var clear = new Button("Clear");
        var caption = Ui.Caption("");
        var chosen = -1;

        void Show() =>
            caption.Text =
                chosen >= 0 && chosen < group.Options.Count
                    ? $"Chosen: {group.Options[chosen]}"
                    : "None chosen";
        void Choose(int index)
        {
            chosen = index;
            group.SelectedIndex = index;
            Show();
        }
        void SetOptions(string value)
        {
            group.Options = [.. value.Split(',').Select(o => o.Trim()).Where(o => o.Length > 0)];
            // The choice stays where it was, past the options while they're
            // fewer: the caption says none is chosen.
            Choose(chosen);
        }
        text.TextChanged += SetOptions;
        enabled.Toggled += on => group.IsEnabled = on;
        group.SelectionChanged += i =>
        {
            chosen = i;
            Show();
        };
        clear.Clicked += () => Choose(-1);
        SetOptions(initial);

        var form = Ui.Form();
        form.Add(new TextBlock("Options"), text, new TextBlock("Enabled"), enabled);
        return Ui.Section("Try it", form, group, Ui.Row(clear, caption));
    }

    /// <summary>A setting only this platform has, straight on the native group.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new RadioGroup
        {
            Label = "Tweaked",
            Options = Sizes,
            SelectedIndex = 1,
        };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSUserInterfaceLayoutOrientationHorizontal.
                    stack => ObjC.SendPointer(stack, "setOrientation:", 0)
                ) => "AppKit: a horizontal stack view puts the buttons side by side.",
            // GTK_ORIENTATION_HORIZONTAL: the group's GtkBox is a GtkOrientable.
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_orientable_set_orientation", 0) =>
                "GTK: a horizontal box puts the buttons side by side.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item => QtInt(item, "spacing", 0)) =>
                "Qt Quick: the column's spacing, here none.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "Header", "Size")
                ) =>
                "WinUI: Header draws a caption above the buttons, WinUI's own way to label them.",
            _ => Ui.NotHere,
        };
        var plain = new RadioGroup
        {
            Label = "Plain",
            Options = Sizes,
            SelectedIndex = 1,
        };
        return Ui.Section(
            "A platform option",
            new Row(plain, tweaked) { Gap = Spacing.Xl, AlignItems = Align.Start },
            Ui.Caption(about)
        );
    }

    /// <summary>Sets a QML int property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> sets a number.</summary>
    private static void QtInt(nint qobject, string name, int value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtIntPropertyROP((void*)qobject, n, value),
                "mimiSetQtIntPropertyROP"
            );
    }
}
