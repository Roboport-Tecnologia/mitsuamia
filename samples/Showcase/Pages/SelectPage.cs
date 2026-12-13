// Select, as mitsuami's examples/select.rs:
// - a few selects: the first option chosen, another chosen, disabled, and
//   one with a long option (AppKit sizes pop-ups for their widest option,
//   the others for the chosen one);
// - a playground: edit the options, choose one, turn it off;
// - a raw platform setting, through the platform's native tweak, since
//   selects have no semantic options past their options and choice: GTK's
//   search in the pop-up, AppKit's borderless pop-up, Qt Quick's flat combo
//   box, WinUI's Header.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class SelectPage
{
    private static readonly string[] Sizes = ["Small", "Medium", "Large"];

    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A select beside its caption: selects draw none, so the label is
    /// only the accessible name.</summary>
    private static void Labelled(Mitsuamia.Container form, string caption, Select select)
    {
        select.Label = caption;
        form.Add(new TextBlock(caption), new Row(select));
    }

    private static Node Gallery()
    {
        var form = Ui.Form();
        Labelled(form, "First option", new Select { Options = Sizes });
        Labelled(form, "Chosen", new Select { Options = Sizes, SelectedIndex = 2 });
        Labelled(
            form,
            "Disabled",
            new Select
            {
                Options = Sizes,
                SelectedIndex = 1,
                IsEnabled = false,
            }
        );
        Labelled(
            form,
            "A long option",
            new Select { Options = ["Short", "A much, much longer option"] }
        );
        return Ui.Section("Selects", form);
    }

    /// <summary>One select, and its props to change.</summary>
    private static Node Playground()
    {
        const string initial = "Red, Green, Blue";
        var text = new TextInput(initial)
        {
            AccessibleName = "Options",
            Placeholder = "Comma-separated",
        };
        var enabled = new Switch("Enabled") { IsChecked = true };
        var select = new Select { Label = "Color" };
        var caption = Ui.Caption("");
        var chosen = 0;

        void Show() =>
            caption.Text =
                chosen < select.Options.Count
                    ? $"Chosen: {select.Options[chosen]} (option {chosen + 1})"
                    : "No options";
        void SetOptions(string value)
        {
            select.Options = [.. value.Split(',').Select(o => o.Trim()).Where(o => o.Length > 0)];
            // The choice stays where it was, past the options while they're
            // fewer: the caption says there's none.
            select.SelectedIndex = chosen;
            Show();
        }
        text.TextChanged += SetOptions;
        enabled.Toggled += on => select.IsEnabled = on;
        select.SelectionChanged += i =>
        {
            chosen = i;
            Show();
        };
        SetOptions(initial);

        var form = Ui.Form();
        form.Add(
            new TextBlock("Options"),
            text,
            new TextBlock("Enabled"),
            enabled,
            new TextBlock("Color"),
            new Row(select)
        );
        return Ui.Section("Try it", form, caption);
    }

    /// <summary>A setting only this platform has, straight on the native select.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new Select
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
                    // NO.
                    popup => ObjC.SendPointer(popup, "setBordered:", 0)
                ) =>
                "AppKit: bordered off makes a borderless pop-up, as in toolbars and \"Sort by\" menus.",
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_drop_down_set_enable_search", 1) =>
                "GTK: enable-search puts a search entry in the pop-up: open it to see.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item => QtBool(item, "flat", true)) =>
                "Qt Quick: flat draws the combo box without a frame until hovered.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "Header", "Size")
                ) =>
                "WinUI: Header draws a caption above the combo box, WinUI's own way to label it.",
            _ => Ui.NotHere,
        };
        var plain = new Select
        {
            Label = "Plain",
            Options = Sizes,
            SelectedIndex = 1,
        };
        return Ui.Section(
            "A platform option",
            new Row(plain, tweaked) { Gap = Spacing.Lg, AlignItems = Align.Center },
            Ui.Caption(about)
        );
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
