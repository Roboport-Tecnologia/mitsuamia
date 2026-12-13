// Text input, as mitsuami's examples/text_input.rs:
// - a few fields: empty with a placeholder, with text, read-only, disabled,
//   and one with more text than fits;
// - checked fields: an email address and a port, each with an error while
//   what's typed isn't one, the message under it. GTK marks the field red;
//   elsewhere the message is the mark, and assistive technology reads the
//   field as invalid everywhere;
// - a playground: type, change the placeholder, say what it's for, make it
//   read-only or turn it off, press Return to submit;
// - a raw platform setting, through the platform's native tweak, past
//   read-only and what it's for, which every platform's field has: a search
//   icon in GTK's entry, AppKit's field without its bezel, Qt Quick's
//   maximumLength, WinUI's Header.

using System.Globalization;
using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class TextInputPage
{
    /// <summary>What a field can be for: the purposes every platform has, which
    /// pick an on-screen keyboard (GTK, WinUI, Qt) or autofill (AppKit).</summary>
    private static readonly (string Name, InputPurpose Purpose)[] Purposes =
    [
        ("Text", InputPurpose.Text),
        ("Email", InputPurpose.Email),
        ("URL", InputPurpose.Url),
        ("Phone", InputPurpose.Phone),
    ];

    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Checked(), Playground(), PlatformOption());

    private static Node Gallery()
    {
        var form = Ui.Form();
        form.Add(
            new TextBlock("Empty"),
            new TextInput { AccessibleName = "Empty", Placeholder = "A placeholder" },
            new TextBlock("With text"),
            new TextInput("Ada Lovelace") { AccessibleName = "With text" },
            // Selectable and copyable, and read as usual.
            new TextBlock("Read-only"),
            new TextInput("ABCD-1234-EFGH") { AccessibleName = "Read-only", IsReadOnly = true },
            new TextBlock("Disabled"),
            new TextInput("Can't edit this") { AccessibleName = "Disabled", IsEnabled = false },
            // Scrolls as the platform scrolls it.
            new TextBlock("Long"),
            new TextInput("A line of text much longer than the field is wide, to scroll through")
            {
                AccessibleName = "Long",
            }
        );
        return Ui.Section("Fields", form);
    }

    /// <summary>What's wrong with an email address, if anything: an empty field
    /// isn't wrong yet.</summary>
    private static string? EmailError(string text)
    {
        var at = text.IndexOf('@', StringComparison.Ordinal);
        var valid = at > 0 && text.AsSpan(at + 1).Contains('.');
        return text.Length > 0 && !valid ? "An email address has a name, an @ and a domain" : null;
    }

    /// <summary>As Rust's <c>str::parse::&lt;u16&gt;</c>: an optional +, then digits
    /// only, at most 65535; and a port isn't 0.</summary>
    private static string? PortError(string text)
    {
        var digits = text.StartsWith('+') ? text[1..] : text;
        var valid =
            ushort.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var port)
            && port > 0;
        return text.Length > 0 && !valid ? "A port is a number from 1 to 65535" : null;
    }

    /// <summary>Fields that say what's wrong with what's typed.</summary>
    private static Node Checked()
    {
        var form = Ui.Form();
        void Row(TextInput field, string label, Func<string, string?> check)
        {
            field.AccessibleName = label;
            // The message under the field, while there's one.
            var spacer = new TextBlock();
            var message = Ui.Caption("");
            void Check(string text)
            {
                var error = check(text);
                field.Error = error ?? "";
                message.Text = error ?? "";
                spacer.IsHidden = error is null;
                message.IsHidden = error is null;
            }
            field.TextChanged += Check;
            Check(field.Text);
            form.Add(new TextBlock(label), field, spacer, message);
        }
        Row(
            new TextInput { Placeholder = "name@example.com", InputPurpose = InputPurpose.Email },
            "Email",
            EmailError
        );
        Row(new TextInput("8080x"), "Port", PortError);
        return Ui.Section("Checked", form);
    }

    /// <summary>One field, and its props to change.</summary>
    private static Node Playground()
    {
        var placeholder = new TextInput("Your name") { AccessibleName = "Placeholder" };
        var purpose = new Select
        {
            Label = "For",
            Options = [.. Purposes.Select(p => p.Name)],
            SelectedIndex = 0,
        };
        var readOnly = new Switch("Read-only");
        var enabled = new Switch("Enabled") { IsChecked = true };
        var name = new TextInput { AccessibleName = "Name", Placeholder = "Your name" };
        var caption = Ui.Caption("");
        string? submitted = null;

        void Show()
        {
            var typed = $"{name.Text.EnumerateRunes().Count()} characters";
            caption.Text = submitted is null
                ? $"{typed}; press Return to submit"
                : $"{typed}; submitted \"{submitted}\"";
        }
        placeholder.TextChanged += text => name.Placeholder = text;
        purpose.SelectionChanged += i => name.InputPurpose = Purposes[i].Purpose;
        readOnly.Toggled += on => name.IsReadOnly = on;
        enabled.Toggled += on => name.IsEnabled = on;
        name.TextChanged += _ => Show();
        name.Submitted += () =>
        {
            submitted = name.Text;
            Show();
        };
        Show();

        var form = Ui.Form();
        form.Add(
            new TextBlock("Placeholder"),
            placeholder,
            new TextBlock("For"),
            new Row(purpose),
            new TextBlock("Read-only"),
            readOnly,
            new TextBlock("Enabled"),
            enabled,
            new TextBlock("Name"),
            name
        );
        return Ui.Section("Try it", form, caption);
    }

    /// <summary>A setting only this platform has, straight on the native field.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new TextInput { AccessibleName = "Tweaked", Placeholder = "Tweaked" };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NO.
                    field => ObjC.SendPointer(field, "setBezeled:", 0)
                ) =>
                "AppKit: bezeled off draws the field without its border, as fields edited in place are.",
            NativeToolkit.Gtk when SearchIcon(tweaked) =>
                "GTK: an entry can show icons at either end; this one a search icon.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    QtInt(item, "maximumLength", 8)
                ) => "Qt Quick: maximumLength stops the field at 8 characters: type to see.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "Header", "Name")
                ) =>
                "WinUI: Header draws a caption above the text box, WinUI's own way to label it.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new TextInput { AccessibleName = "Plain", Placeholder = "Plain" },
            tweaked,
            Ui.Caption(about)
        );
    }

    /// <summary>A search icon at the entry's start. Setting the same again changes
    /// nothing, as a tweak that runs again needs.</summary>
    private static bool SearchIcon(TextInput input)
    {
        var setIcon = Ui.GtkFunction("gtk_entry_set_icon_from_icon_name");
        return setIcon != 0 && input.SetNativeTweak(NativeToolkit.Gtk, entry =>
            {
                // GTK_ENTRY_ICON_PRIMARY.
                fixed (byte* icon = "system-search-symbolic"u8)
                    ((delegate* unmanaged[Cdecl]<nint, int, byte*, void>)setIcon)(entry, 0, icon);
            });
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
