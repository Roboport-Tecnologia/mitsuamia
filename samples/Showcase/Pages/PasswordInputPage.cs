// Password input, as mitsuami's examples/password_input.rs:
// - a sign-in form: Return in the password field signs in;
// - a playground: a new password and its confirmation, which must match
//   (the confirmation has an error while they don't, marked red on GTK), and
//   a switch to turn the fields off;
// - a raw platform setting, through the platform's native tweak, since
//   password fields have no semantic options past a text field's: GTK's peek
//   icon, AppKit's field that echoes no bullets, Kirigami's showPassword,
//   WinUI's PasswordChar.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class PasswordInputPage
{
    public static Node Build(Shell shell) => Ui.Page(SignIn(), Playground(), PlatformOption());

    private static Node SignIn()
    {
        var user = new TextInput { AccessibleName = "User", Placeholder = "Name or email" };
        var password = new PasswordInput { AccessibleName = "Password", Placeholder = "Required" };
        var caption = new TextBlock("Press Return in the password field to sign in")
        {
            TextStyle = TextStyle.Caption,
            Grow = 1,
        };
        var button = new Button("Sign in") { Role = ButtonRole.Default, IsEnabled = false };
        void Submit()
        {
            if (password.Text.Length == 0)
                return;
            caption.Text = user.Text.Length > 0 ? $"Signed in as {user.Text}" : "Signed in";
        }
        password.TextChanged += text => button.IsEnabled = text.Length > 0;
        password.Submitted += Submit;
        button.Clicked += Submit;

        var form = Ui.Form();
        form.Add(new TextBlock("User"), user, new TextBlock("Password"), password);
        return Ui.Section("Sign in", form, Ui.Row(caption, button));
    }

    /// <summary>Two fields, and what they say together.</summary>
    private static Node Playground()
    {
        var fresh = new PasswordInput { AccessibleName = "New password" };
        var confirm = new PasswordInput { AccessibleName = "Confirm password" };
        var enabled = new Switch("Enabled") { IsChecked = true };
        var caption = Ui.Caption("");

        void Show()
        {
            var (typed, again) = (fresh.Text, confirm.Text);
            var length = typed.EnumerateRunes().Count();
            confirm.Error = again.Length > 0 && typed != again ? "The passwords don't match" : "";
            caption.Text =
                typed.Length == 0 ? "Type a new password"
                : again.Length == 0 ? $"{length} characters; now confirm it"
                : typed == again ? $"{length} characters; they match"
                : $"{length} characters; they don't match";
        }
        fresh.TextChanged += _ => Show();
        confirm.TextChanged += _ => Show();
        enabled.Toggled += on =>
        {
            fresh.IsEnabled = on;
            confirm.IsEnabled = on;
        };
        Show();

        var form = Ui.Form();
        form.Add(
            new TextBlock("New"),
            fresh,
            new TextBlock("Confirm"),
            confirm,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, caption);
    }

    /// <summary>A setting only this platform has, straight on the native field.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new PasswordInput("correct horse") { AccessibleName = "Tweaked" };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit when tweaked.SetNativeTweak(NativeToolkit.AppKit, NoBullets) =>
                "AppKit: echosBullets off shows nothing as you type, not even bullets.",
            NativeToolkit.Gtk
                when Ui.GtkSetInt(tweaked, "gtk_password_entry_set_show_peek_icon", 1) =>
                "GTK: show-peek-icon adds the eye button that shows the password.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    QtBool(item, "showPassword", true)
                ) =>
                "Kirigami: showPassword starts with the password shown; the eye button hides it.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "PasswordChar", "*")
                ) => "WinUI: PasswordChar hides the text behind asterisks instead of dots.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new PasswordInput("correct horse") { AccessibleName = "Plain" },
            tweaked,
            Ui.Caption(about)
        );
    }

    /// <summary>The secure field's cell echoes nothing as the user types.</summary>
    private static void NoBullets(nint field)
    {
        var cell = ObjC.Send(field, "cell");
        if (cell != 0 && ObjC.IsKindOf(cell, "NSSecureTextFieldCell"))
            // NO.
            ObjC.SendPointer(cell, "setEchosBullets:", 0);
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
