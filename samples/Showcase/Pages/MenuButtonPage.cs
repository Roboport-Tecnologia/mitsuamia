// Menu buttons, as mitsuami's examples/menu_button.rs. Click a button to open
// its menu, as the platform shows it (a pull-down on macOS, a popover on
// GNOME, a flyout on Windows, a menu on KDE).
// - A gallery: a caption, an icon before it, the icon alone, borderless, and
//   disabled. Each platform draws its own arrow.
// - A machine's actions: items that change with its state (Start or Stop, a
//   disabled Reset while it's off), a submenu of radio items, a check item
//   and separators. The log under it says what was chosen.
// - A menu built as it opens, as a Git client's Git-Flow menu: Finish names
//   the branch chosen beside it when the menu opens, and isn't there on main.
// - A raw platform setting, through the platform's native tweak: GTK's
//   direction up, AppKit's large control size, Qt Quick's flat button,
//   WinUI's corner radius.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class MenuButtonPage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Machine(), GitFlow(), PlatformOption());

    private static string Plus => Ui.Icon("plus", "list-add-symbolic", "list-add", "");

    private static Node Gallery()
    {
        MenuButton Add() =>
            new("Add")
            {
                Menu =
                [
                    new MenuItem("Disc image…"),
                    new MenuItem("Folder…"),
                    new MenuSeparator(),
                    new MenuItem("Guest tools"),
                ],
            };
        var iconOnly = Add();
        iconOnly.Icon = Plus;
        iconOnly.IsIconOnly = true;
        iconOnly.ToolTip = "Add";
        var withIcon = Add();
        withIcon.Icon = Plus;
        var borderless = Add();
        borderless.Icon = Plus;
        borderless.Style = ButtonStyle.Borderless;
        var disabled = Add();
        disabled.IsEnabled = false;
        return Ui.Section("Menu buttons", Ui.Row(Add(), withIcon, iconOnly, borderless, disabled));
    }

    private enum Speed
    {
        Slow,
        Normal,
        Fast,
    }

    /// <summary>A machine's actions, which follow its state.</summary>
    private static Node Machine()
    {
        var (running, speed, sound) = (false, Speed.Normal, true);
        var said = "Nothing chosen yet";
        var state = new TextBlock { Grow = 1 };
        var button = new MenuButton("Actions");
        var log = Ui.Caption("");

        // The menu as the machine's state has it: set again whenever it changes.
        void Show()
        {
            MenuItem SpeedItem(Speed s) =>
                new(s.ToString(), () => Choose(() => speed = s))
                {
                    IsChecked = speed == s,
                    IsRadio = true,
                };
            button.Menu =
            [
                new MenuItem(running ? "Stop" : "Start", () =>
                    Choose(() =>
                    {
                        running = !running;
                        said = running ? "Started" : "Stopped";
                    })
                ),
                new MenuItem("Reset", () => Choose(() => said = "Reset")) { IsEnabled = running },
                new MenuSeparator(),
                new Submenu(
                    "Speed",
                    [SpeedItem(Speed.Slow), SpeedItem(Speed.Normal), SpeedItem(Speed.Fast)]
                ),
                new MenuItem("Sound", () => Choose(() => sound = !sound)) { IsChecked = sound },
            ];
            state.Text = running ? "Windows 98 is running" : "Windows 98 is off";
            log.Text = $"{said} · speed {speed} · sound {(sound ? "on" : "off")}";
        }
        void Choose(Action change)
        {
            change();
            Show();
        }
        Show();
        return Ui.Section("A machine", Ui.Row(state, button), log);
    }

    private static readonly string[] Branches = ["main", "feature/login", "release/2.0"];

    /// <summary>A menu that depends on the moment it opens: the branch chosen then.
    /// What it reads is read then, not followed.</summary>
    private static Node GitFlow()
    {
        var branch = new Select
        {
            Label = "Branch",
            Options = Branches,
            SelectedIndex = 0,
        };
        var log = Ui.Caption("Nothing chosen yet");
        var button = new MenuButton("Git-Flow")
        {
            MenuBuilder = () =>
            {
                var name = Branches[branch.SelectedIndex];
                List<MenuEntry> menu =
                [
                    new MenuItem("Start Feature…", () => log.Text = "Started a feature"),
                ];
                if (name != "main")
                    menu.Add(new MenuItem($"Finish {name}", () => log.Text = $"Finished {name}"));
                return menu;
            },
        };
        return Ui.Section("Built as it opens", Ui.Row(branch, button), log);
    }

    /// <summary>A setting only this platform has, straight on the native button.</summary>
    private static Node PlatformOption()
    {
        IReadOnlyList<MenuEntry> menu = [new MenuItem("Disc image…"), new MenuItem("Folder…")];
        var tweaked = new MenuButton("Tweaked") { Menu = menu };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSControlSizeLarge.
                    popup => ObjC.SendPointer(popup, "setControlSize:", 3)
                ) => "AppKit: a large control size, as prominent toolbar and sheet buttons use.",
            // GTK_ARROW_UP.
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_menu_button_set_direction", 0) =>
                "GTK: direction up opens the popover above the button, and turns its arrow.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item => QtBool(item, "flat", true)) =>
                "Qt Quick: flat draws the button without a frame until hovered.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "CornerRadius", "16")
                ) => "WinUI: CornerRadius rounds the button into a pill.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new Row(new MenuButton("Plain") { Menu = menu }, tweaked)
            {
                Gap = Spacing.Lg,
                AlignItems = Align.Center,
            },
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
