// Slider, as mitsuami's examples/slider.rs:
// - horizontal sliders (without a step, with one, disabled) and vertical
//   ones, as each platform draws them;
// - a playground: pick the orientation and whether it's enabled, and move
//   it;
// - GTK's wheel step: a notch moves the slider by its page increment, set
//   through a native tweak;
// - a raw platform setting, through the platform's native tweak: GTK's
//   draw-value, AppKit's circular dial, Qt Quick's snapMode, WinUI's tick
//   marks.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class SliderPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A slider over a range, at a value: the range goes first, as it
    /// clamps the value.</summary>
    private static Slider Make(
        string label,
        double value,
        double step = 0,
        double min = 0,
        double max = 100
    )
    {
        var slider = new Slider { Label = label };
        slider.SetRange(min, max, step);
        slider.Value = value;
        return slider;
    }

    /// <summary>How far a wheel notch moves the slider on GTK: its page increment,
    /// which the backend makes ten steps, the whole range without a step. Qt,
    /// WinUI and AppKit's wheels are their own.</summary>
    private static Slider Wheel(Slider slider, double page, bool drawValue = false)
    {
        if (Ui.Toolkit == NativeToolkit.Gtk)
            SetPage(slider, page, drawValue);
        return slider;
    }

    private static bool SetPage(Slider slider, double page, bool drawValue)
    {
        var adjustment = Ui.GtkFunction("gtk_range_get_adjustment");
        var setIncrement = Ui.GtkFunction("gtk_adjustment_set_page_increment");
        var draw = Ui.GtkFunction("gtk_scale_set_draw_value");
        return adjustment != 0
            && setIncrement != 0
            && draw != 0
            && slider.SetNativeTweak(NativeToolkit.Gtk, scale =>
            {
                ((delegate* unmanaged[Cdecl]<nint, double, void>)setIncrement)(
                    ((delegate* unmanaged[Cdecl]<nint, nint>)adjustment)(scale),
                    page
                );
                if (drawValue)
                    ((delegate* unmanaged[Cdecl]<nint, int, void>)draw)(scale, 1);
            });
    }

    private static Node Gallery()
    {
        var form = Ui.Form();
        // What a step does is the platform's: tick marks the knob stops at on
        // AppKit, snapping on WinUI, keyboard moves on GTK and Qt.
        form.Add(
            new TextBlock("No step"),
            Wheel(Make("No step", 30), 1),
            new TextBlock("A step of 20"),
            Wheel(Make("A step of 20", 40, step: 20), 20),
            new TextBlock("Disabled")
        );
        var disabled = Make("Disabled", 70);
        disabled.IsEnabled = false;
        form.Add(disabled);

        Slider Vertical(string name, double value)
        {
            var slider = Make(name, value);
            slider.Orientation = Orientation.Vertical;
            return Wheel(slider, 1);
        }
        var vertical = new Row(Vertical("Bass", 20), Vertical("Mid", 50), Vertical("Treble", 80))
        {
            Gap = Spacing.Xl,
            Height = 140,
            AlignItems = Align.Stretch,
        };
        return Ui.Section("Horizontal", form, Ui.Heading("Vertical"), vertical);
    }

    /// <summary>One slider, and its props to change.</summary>
    private static Node Playground()
    {
        var orientation = new Select
        {
            Label = "Orientation",
            Options = ["Horizontal", "Vertical"],
            SelectedIndex = 0,
        };
        var enabled = new Switch("Enabled") { IsChecked = true };

        var slider = Wheel(Make("Value", 50), 1);
        slider.Grow = 1;
        var value = new TextBlock("50");
        slider.NumberChanged += v => value.Text = $"{v:F0}";
        // Tall when vertical, as wide as the row when horizontal: sliders take
        // their length from the layout.
        orientation.SelectionChanged += i =>
        {
            var isVertical = i == 1;
            slider.Orientation = isVertical ? Orientation.Vertical : Orientation.Horizontal;
            slider.Height = isVertical ? 140 : Length.Auto;
            slider.Grow = isVertical ? 0 : 1;
        };
        enabled.Toggled += on => slider.IsEnabled = on;

        var form = Ui.Form();
        form.Add(
            new TextBlock("Orientation"),
            new Row(orientation),
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, Ui.Row(slider, value));
    }

    /// <summary>A setting only this platform has, straight on the native slider.</summary>
    private static Node PlatformOption()
    {
        var tweaked = Make("Tweaked", 4, step: 1, max: 10);
        // As wide as the row, as sliders take their length from the layout;
        // AppKit's dial has a size of its own.
        tweaked.Grow = Ui.Toolkit == NativeToolkit.AppKit ? 0 : 1;
        var value = new TextBlock("4");
        tweaked.NumberChanged += v => value.Text = $"{v:F0}";
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSSliderTypeCircular.
                    slider => ObjC.SendPointer(slider, "setSliderType:", 1)
                ) => "AppKit: sliderType circular makes a dial, turned around its centre.",
            // A step per wheel notch too, as the others have.
            NativeToolkit.Gtk when SetPage(tweaked, 1, drawValue: true) =>
                "GTK: draw-value shows the value beside the scale.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(
                    NativeToolkit.Qt,
                    // Slider.SnapAlways.
                    item => QtInt(item, "snapMode", 1)
                ) =>
                "Qt Quick: snapMode SnapAlways makes the handle jump from step to step while dragged.",
            NativeToolkit.WinUI when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                {
                    Ui.WinUiProperty(element, "TickFrequency", "1");
                    Ui.WinUiProperty(element, "TickPlacement", "Outside");
                }) => "WinUI: TickFrequency and TickPlacement draw tick marks at every step.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", Ui.Row(tweaked, value), Ui.Caption(about));
    }

    /// <summary>Sets a QML int or enum property on a node's Qt object, as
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
