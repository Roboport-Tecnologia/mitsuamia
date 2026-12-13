// Menus, as mitsuami's examples/menus.rs: 2ksbox's launcher with a menu bar:
// the app's menus (File, Help), and each window's own (the Launcher's Machine
// and View, the Editor's Format). Where they show is the platform's: macOS's
// menu bar, GNOME's primary menu, a menu bar in each window on Windows, and
// KDE's hamburger menu.
// - Machine › Start becomes Pause while it runs, and Reset appears.
// - View › Show Sidebar and the zoom choices show check marks.
// - File › Open Recent grows as machines are started.
// - Settings… and About go where the platform puts them (the app menu on
//   macOS, the end of the menu on GNOME and KDE); Quit asks first.
// - File › Edit Notes… opens the Editor, which shows the app's menus and its
//   own Format menu.
// - Settings… opens a dialog: on Windows, GNOME and KDE it has no menus, as
//   dialogs there don't.
// The page's menus and windows go when it's left. On Windows, the standalone
// Rust example picks the menu bar's place from its command line before it
// runs; the showcase, like Rust's, keeps WinUI's default, a row under the
// title bar.

using Mitsuamia;

namespace Showcase;

internal static class MenusPage
{
    public static Node Build(Shell shell)
    {
        var window = shell.Window;
        var (running, sidebar, large, exiting) = (false, true, false, false);
        var recent = new List<string>();
        Window? editor = null;
        Window? settings = null;

        var state = new TextBlock();
        var view = new TextBlock();
        var log = new TextBlock("Nothing chosen yet.");
        void Say(string what) => log.Text = $"Chose {what}.";

        // Every choice changes what the menus and the texts show.
        void Show()
        {
            Application.MenuBar = AppMenus();
            window.MenuBar = WindowMenus();
            state.Text = running ? "Running." : "Stopped.";
            view.Text =
                $"Sidebar {(sidebar ? "shown" : "hidden")}, zoom {(large ? "large" : "small")}.";
        }

        // The app's menus, in every window but dialogs.
        IReadOnlyList<MenuEntry> AppMenus()
        {
            var file = new List<MenuEntry>
            {
                new MenuItem("Edit Notes…", Then(OpenEditor)) { Shortcut = Shortcut.Primary('e') },
            };
            if (recent.Count > 0)
                file.Add(new Submenu("Open Recent", [.. recent.Select(r => new MenuItem(r))]));
            file.Add(new MenuSeparator());
            file.Add(new MenuItem("Settings…", Then(OpenSettings)) { Role = MenuRole.Settings });
            file.Add(new MenuItem("Exit", () => _ = Quit()) { Role = MenuRole.Quit });
            return
            [
                new Submenu("File", file),
                new Submenu(
                    "Help",
                    [
                        new MenuItem("About the Launcher", Then(() => Say("About")))
                        {
                            Role = MenuRole.About,
                        },
                    ]
                ),
            ];
        }

        // The Launcher's own menus.
        IReadOnlyList<MenuEntry> WindowMenus()
        {
            var machine = new List<MenuEntry>
            {
                new MenuItem(running ? "Pause" : "Start", Then(Start))
                {
                    Shortcut = Shortcut.Primary('r'),
                },
            };
            if (running)
                machine.Add(new MenuItem("Reset", Then(() => Say("Reset"))));
            return
            [
                new Submenu("Machine", machine),
                new Submenu(
                    "View",
                    [
                        new MenuItem("Show Sidebar", Then(() => sidebar = !sidebar))
                        {
                            IsChecked = sidebar,
                        },
                        new MenuSeparator(),
                        new MenuItem("Small", Then(() => large = false))
                        {
                            IsChecked = !large,
                            IsRadio = true,
                        },
                        new MenuItem("Large", Then(() => large = true))
                        {
                            IsChecked = large,
                            IsRadio = true,
                        },
                    ]
                ),
            ];
        }

        // An item's action, then the menus and texts as it left them.
        Action Then(Action action) =>
            () =>
            {
                action();
                Show();
            };

        void Start()
        {
            running = !running;
            if (running)
                recent.Insert(0, $"Machine {recent.Count + 1}");
        }

        async Task Quit()
        {
            var answer = await window.AlertAsync("Quit the launcher?", buttons: ["Quit", "Cancel"]);
            if (answer != 0)
                return;
            exiting = true;
            Application.Exit();
        }

        void OpenEditor()
        {
            if (editor is not null)
                return;
            editor = Dialog("Editor");
            editor.Content = new Column(
                new TextInput { AccessibleName = "Notes", Placeholder = "Notes" }
            )
            {
                Gap = Spacing.Md,
                Padding = Spacing.Xl,
            };
            editor.MenuBar =
            [
                new Submenu(
                    "Format",
                    [
                        new MenuItem("Bold", Then(() => Say("Bold")))
                        {
                            Shortcut = Shortcut.Primary('b'),
                        },
                    ]
                ),
            ];
            editor.Closed += () => editor = null;
        }

        void OpenSettings()
        {
            if (settings is not null)
                return;
            settings = Dialog("Settings");
            settings.ShowModal(window, Modality.Application);
            var close = new Button("Close") { Role = ButtonRole.Cancel };
            close.Clicked += () => settings?.Close();
            settings.Content = new Column(
                new TextBlock("No menus here on Windows, GNOME and KDE."),
                close
            )
            {
                Gap = Spacing.Md,
                Padding = Spacing.Xl,
            };
            settings.Closed += () => settings = null;
        }

        var page = Ui.Page(state, view, log);
        page.Gap = Spacing.Md;
        Show();
        // The page is gone: so are its menus and its windows. Unless the app is
        // ending, which takes them all; a window closed is gone before its
        // page, with its menus.
        page.Destroyed += () =>
        {
            if (exiting)
                return;
            Application.MenuBar = [];
            if (!window.IsDestroyed)
                window.MenuBar = [];
            editor?.Close();
            settings?.Close();
        };
        return page;
    }

    private static Window Dialog(string title) =>
        new(
            title,
            new Size(360, 0),
            WindowSizing.FollowContentHeight,
            WindowCreateFlags.DestroyOnClose
        );
}
