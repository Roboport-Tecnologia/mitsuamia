// Split buttons, as mitsuami's examples/split_button.rs. Click a button for
// its own action, or its arrow for a menu of others, as the platform shows
// them (a combo button on macOS, a split button on GNOME and Windows, a
// button with an arrow button joined to it on KDE).
// - A gallery: a caption, an icon before it, the icon alone, borderless, and
//   disabled. Each platform draws its own arrow.
// - A rebase stopped at a commit: Continue applies the next one; its menu
//   commits the message typed as the commit to edit (only once there's
//   one), skips the commit, or aborts. The log under it says what happened.
// - A raw platform setting, through the platform's native tweak: GTK's
//   direction up, AppKit's unified combo button, Qt Quick's flat buttons,
//   WinUI's corner radius.

using System.Runtime.InteropServices;
using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class SplitButtonPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Rebase(), PlatformOption());

    private static string Plus => Ui.Icon("plus", "list-add-symbolic", "list-add", "");

    /// <summary>A split button with the gallery's and the platform option's menu.</summary>
    private static SplitButton Split(string label) =>
        new(label) { Menu = [new MenuItem("Folder…"), new MenuItem("Disc image…")] };

    private static Node Gallery()
    {
        var withIcon = Split("Add");
        withIcon.Icon = Plus;
        var iconOnly = Split("Add");
        iconOnly.Icon = Plus;
        iconOnly.IsIconOnly = true;
        iconOnly.ToolTip = "Add";
        var borderless = Split("Add");
        borderless.Icon = Plus;
        borderless.Style = ButtonStyle.Borderless;
        var disabled = Split("Add");
        disabled.IsEnabled = false;
        return Ui.Section(
            "Split buttons",
            Ui.Row(Split("Add"), withIcon, iconOnly, borderless, disabled)
        );
    }

    /// <summary>The commits the rebase applies, in order.</summary>
    private static readonly string[] Commits =
    [
        "Add the parser",
        "Fix a typo",
        "Speed up the lexer",
        "Update the docs",
    ];

    /// <summary>A rebase stopped at a commit, as a Git client shows one.</summary>
    private static Node Rebase()
    {
        // The commit it stopped at; past the end, it's done.
        var at = 1;
        var status = new TextBlock();
        var field = new TextInput { Grow = 1, Placeholder = "A new message for this commit" };
        var button = new SplitButton("Continue");
        var log = Ui.Caption($"Stopped at “{Commits[1]}”");

        void Show()
        {
            var done = at >= Commits.Length;
            status.Text = done
                ? "The rebase is done"
                : $"Rebasing: commit {at + 1} of {Commits.Length}, “{Commits[at]}”";
            field.IsEnabled = !done;
            button.IsEnabled = !done;
            button.Menu = [new MenuItem("Commit to Edit", () =>
                {
                    log.Text = $"Committed “{field.Text.Trim()}”";
                    at++;
                    field.Text = "";
                    Show();
                }) { IsEnabled = field.Text.Trim().Length > 0 }, new MenuItem("Skip", () =>
                {
                    log.Text = $"Skipped “{Commits[at]}”";
                    at++;
                    Show();
                }), new MenuSeparator(), new MenuItem("Abort", () =>
                {
                    at = 1;
                    field.Text = "";
                    log.Text = $"Aborted, and started again at “{Commits[1]}”";
                    Show();
                })];
        }
        field.TextChanged += _ => Show();
        button.Clicked += () =>
        {
            log.Text = $"Applied “{Commits[at]}”";
            at++;
            Show();
        };
        Show();
        return Ui.Section("A rebase", status, Ui.Row(field, button), log);
    }

    /// <summary>A setting only this platform has, straight on the native button.</summary>
    private static Node PlatformOption()
    {
        var tweaked = Split("Tweaked");
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit when tweaked.SetNativeTweak(NativeToolkit.AppKit, control =>
                {
                    // Only an NSComboButton has the style (macOS 13 on).
                    if (ObjC.IsKindOf(control, "NSComboButton"))
                        // NSComboButtonStyleUnified.
                        ObjC.SendPointer(control, "setStyle:", 1);
                }) => "AppKit: the unified style, one segment whose menu opens when it's held down.",
            // GTK_ARROW_UP, on libadwaita's AdwSplitButton.
            NativeToolkit.Gtk when AdwSetInt(tweaked, "adw_split_button_set_direction", 0) =>
                "GTK: direction up opens the popover above the button, and turns its arrow.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item => QtBool(item, "flat", true)) =>
                "Qt Quick: flat draws the buttons without a frame until hovered.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "CornerRadius", "16")
                ) => "WinUI: CornerRadius rounds the button into a pill.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new Row(Split("Plain"), tweaked) { Gap = Spacing.Lg, AlignItems = Align.Center },
            Ui.Caption(about)
        );
    }

    /// <summary>libadwaita's <c>function(widget, value)</c>, as
    /// <see cref="Ui.GtkSetInt"/> calls GTK's: libadwaita is a library of its own,
    /// found in the process.</summary>
    private static bool AdwSetInt(Node node, string function, int value) =>
        OperatingSystem.IsLinux()
        && NativeLibrary.TryLoad("libadwaita-1.so.0", out var adw)
        && NativeLibrary.TryGetExport(adw, function, out var set)
        && node.SetNativeTweak(NativeToolkit.Gtk, widget =>
            ((delegate* unmanaged[Cdecl]<nint, int, void>)set)(widget, value)
        );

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
