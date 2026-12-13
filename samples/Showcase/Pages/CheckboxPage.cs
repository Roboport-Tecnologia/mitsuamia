// Checkbox, as mitsuami's examples/checkbox.rs:
// - every state, enabled and disabled: what the semantic props look like on
//   this platform;
// - a playground: pick the label, and whether it's checked, mixed and
//   enabled; click the box to see where it lands from the mixed state;
// - "Select all": what the mixed state is for;
// - a raw platform setting, through the platform's native tweak: GTK's
//   selection-mode style class, AppKit's box after its label, Qt Quick's
//   spacing, WinUI's corner radius.

using Mitsuamia;

namespace Showcase;

internal static class CheckboxPage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Playground(), SelectAll(), PlatformOption());

    /// <summary>Unchecked, checked and mixed, then the same disabled.</summary>
    private static Node Gallery()
    {
        static Row States(bool enabled) =>
            new(
                new CheckBox("Unchecked") { IsEnabled = enabled },
                new CheckBox("Checked") { IsChecked = true, IsEnabled = enabled },
                new CheckBox("Mixed") { IsMixed = true, IsEnabled = enabled }
            )
            {
                Gap = Spacing.Lg,
            };
        return Ui.Section("States", States(true), States(false));
    }

    /// <summary>One checkbox, and its props to change.</summary>
    private static Node Playground()
    {
        var label = new TextInput("Show hidden files") { AccessibleName = "Label" };
        var isChecked = new Switch("Checked");
        var mixed = new Switch("Mixed") { IsChecked = true };
        var enabled = new Switch("Enabled") { IsChecked = true };

        var box = new CheckBox("Show hidden files") { IsMixed = true };
        var last = Ui.Caption("Not clicked yet");
        label.TextChanged += text => box.Label = text;
        isChecked.Toggled += on => box.IsChecked = on;
        mixed.Toggled += on => box.IsMixed = on;
        enabled.Toggled += on => box.IsEnabled = on;
        // A click leaves the mixed state wherever the platform lands.
        box.Toggled += on =>
        {
            isChecked.IsChecked = on;
            mixed.IsChecked = false;
            box.IsMixed = false;
            last.Text = on ? "Last click checked it" : "Last click unchecked it";
        };

        var form = Ui.Form();
        form.Add(
            new TextBlock("Label"),
            label,
            new TextBlock("Checked"),
            isChecked,
            new TextBlock("Mixed"),
            mixed,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, Ui.Row(box, last));
    }

    /// <summary>A box that checks the others: mixed while only some are.</summary>
    private static Node SelectAll()
    {
        var all = new CheckBox("All fruit");
        var fruit = new[]
        {
            new CheckBox("Apples") { IsChecked = true },
            new CheckBox("Pears"),
            new CheckBox("Plums"),
        };
        void Show()
        {
            var every = fruit.All(f => f.IsChecked);
            all.IsChecked = every;
            all.IsMixed = !every && fruit.Any(f => f.IsChecked);
        }
        all.Toggled += on =>
        {
            foreach (var f in fruit)
                f.IsChecked = on;
            Show();
        };
        foreach (var f in fruit)
            f.Toggled += _ => Show();
        Show();

        var list = new Column(fruit) { Gap = Spacing.Sm, Padding = new Edges(0, Spacing.Xl) };
        return new Column(Ui.Heading("Select all"), all, list) { Gap = Spacing.Sm };
    }

    /// <summary>A setting only this platform has, straight on the native checkbox.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new CheckBox("Tweaked") { IsChecked = true };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSImageTrailing: the box after its label.
                    button => ObjC.SendPointer(button, "setImagePosition:", 8)
                ) => "AppKit: imagePosition trailing puts the box after its label.",
            NativeToolkit.Gtk when Ui.GtkAddClass(tweaked, "selection-mode") =>
                "GTK: the selection-mode style class, which themes draw as a round check.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    Ui.QtReal(item, "spacing", 24)
                ) => "Qt Quick: a spacing of 24 puts more room between the box and its label.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, box =>
                    Ui.WinUiProperty(box, "CornerRadius", "10")
                ) => "WinUI: a CornerRadius of 10 makes the box round.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new Row(new CheckBox("Plain") { IsChecked = true }, tweaked)
            {
                Gap = Spacing.Lg,
                AlignItems = Align.Center,
            },
            Ui.Caption(about)
        );
    }
}
