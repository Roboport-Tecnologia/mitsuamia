// NumberInput, as mitsuami's examples/number_input.rs:
// - spin boxes (small and large ranges, a step, disabled), as each platform
//   draws them;
// - a playground: set the range and step, whether it's enabled and whether
//   it wraps round;
// - a raw platform setting, through the platform's native tweak: a vertical
//   spin button on GTK, a rounded bezel on AppKit's field, Qt Quick's
//   wheelEnabled, WinUI's compact spin buttons.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class NumberInputPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A spin box over a range, at a value: the range goes first, as it
    /// clamps the value.</summary>
    private static NumberInput Make(
        string label,
        double min,
        double max,
        double value,
        double step = 0
    )
    {
        var spin = new NumberInput { Label = label };
        spin.SetRange(min, max, step);
        spin.Value = value;
        return spin;
    }

    private static Node Gallery()
    {
        var disabled = Make("Disabled", 0, 100, 7);
        disabled.IsEnabled = false;
        var grid = Ui.Grid(2);
        // GTK sizes a spin box for its range's widest number.
        grid.Add(
            new TextBlock("Copies (1 to 99)"),
            Make("Copies", 1, 99, 2),
            new TextBlock("Memory, MB (16 to 4096, by 16)"),
            Make("Memory", 16, 4096, 512, step: 16),
            new TextBlock("Disabled"),
            disabled
        );
        return Ui.Section("Spin boxes", grid);
    }

    /// <summary>One spin box, and its props to change.</summary>
    private static Node Playground()
    {
        var (max, step, now) = (100.0, 1.0, 10.0);
        var maximum = Make("Maximum", 1, 100_000, max);
        var stepInput = Make("Step", 1, 1000, step);
        var enabled = new Switch("Enabled") { IsChecked = true };
        var wraps = new Switch("Wraps round");
        var value = Make("Value", 0, max, now, step);
        var text = new TextBlock();

        void Show() => text.Text = $"The app has {now:F0}";
        void SetRange()
        {
            value.SetRange(0, max, step);
            // The range clamps it: the app follows.
            if (now > max)
            {
                now = max;
                Show();
            }
        }
        maximum.NumberChanged += v =>
        {
            max = v;
            SetRange();
        };
        stepInput.NumberChanged += v =>
        {
            step = v;
            SetRange();
        };
        enabled.Toggled += on => value.IsEnabled = on;
        wraps.Toggled += on => value.WrapsAround = on;
        value.NumberChanged += v =>
        {
            now = v;
            Show();
        };
        Show();

        var grid = Ui.Grid(2);
        grid.Add(
            new TextBlock("Maximum"),
            maximum,
            new TextBlock("Step"),
            stepInput,
            new TextBlock("Enabled"),
            enabled,
            new TextBlock("Wraps round"),
            wraps,
            new TextBlock("Value"),
            value
        );
        return Ui.Section("Try it", grid, text);
    }

    /// <summary>A setting only this platform has, straight on the native spin box.</summary>
    private static Node PlatformOption()
    {
        var tweaked = Make("Tweaked", 1, 10, 5, step: 1);
        var value = new TextBlock("5");
        tweaked.NumberChanged += v => value.Text = $"{v:F0}";
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit when tweaked.SetNativeTweak(NativeToolkit.AppKit, Rounded) =>
                "AppKit: the rounded bezel style gives the field round ends.",
            // GTK_ORIENTATION_VERTICAL.
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_orientable_set_orientation", 1) =>
                "GTK: a vertical spin button puts its buttons above and below the number.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    QtBool(item, "wheelEnabled", true)
                ) =>
                "Qt Quick: wheelEnabled lets the mouse wheel change the number under the pointer.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "SpinButtonPlacementMode", "Compact")
                ) => "WinUI: compact spin buttons show in a pop-up while the box has focus.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", Ui.Row(tweaked, value), Ui.Caption(about));
    }

    /// <summary>The number field's text field, one of its two subviews (the other
    /// is its stepper), takes the rounded bezel.</summary>
    private static void Rounded(nint view)
    {
        var subviews = ObjC.Send(view, "subviews");
        foreach (var end in new[] { "firstObject", "lastObject" })
        {
            var sub = ObjC.Send(subviews, end);
            if (sub == 0 || !ObjC.IsKindOf(sub, "NSTextField"))
                continue;
            // NSTextFieldRoundedBezel.
            ObjC.SendPointer(sub, "setBezelStyle:", 1);
            return;
        }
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
