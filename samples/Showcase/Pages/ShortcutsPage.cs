// Shortcuts with keys that type no character, as mitsuami's
// examples/shortcuts.rs: a folder browser's Go and File menus, in the
// window's menu bar, with the keys the platform's file manager uses. Each
// platform shows them its own way (⌘↑ on macOS, Alt+Up elsewhere), from the
// same Shortcut.
// - Go › Back, Forward and Enclosing Folder: ⌘[, ⌘] and ⌘↑ in Finder;
//   Alt+Left, Alt+Right and Alt+Up in Nautilus, Dolphin and File Explorer;
// - Go › Home: ⇧⌘H in Finder, Alt+Home elsewhere;
// - File › Move to Trash: ⌘⌫ in Finder, Delete elsewhere;
// - File › Rename: F2 off macOS; Finder has no shortcut for it;
// - File › Open has none of its own: the list opens a row on a double-click
//   or Return, as the platform's list does.
// The menus go when the page is left.

using Mitsuamia;

namespace Showcase;

internal static class ShortcutsPage
{
    /// <summary>The folders under each folder, by path.</summary>
    private static string[] Folders(IReadOnlyList<string> path) =>
        path.Count switch
        {
            0 => ["Documents", "Music", "Pictures"],
            1 => ["2025", "2026"],
            2 => ["Spring", "Autumn"],
            _ => [],
        };

    private sealed record Keys(
        Shortcut Back,
        Shortcut Forward,
        Shortcut Up,
        Shortcut Home,
        Shortcut Trash,
        Shortcut? Rename
    );

    private static Keys PlatformKeys() =>
        OperatingSystem.IsMacOS()
            ? new(
                Shortcut.Primary('['),
                Shortcut.Primary(']'),
                new(Key.Up, ShortcutModifierFlags.Primary),
                new('h', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift),
                new(Key.Backspace, ShortcutModifierFlags.Primary),
                null
            )
            : new(
                new(Key.Left, ShortcutModifierFlags.Alt),
                new(Key.Right, ShortcutModifierFlags.Alt),
                new(Key.Up, ShortcutModifierFlags.Alt),
                new(Key.Home, ShortcutModifierFlags.Alt),
                new(Key.Delete),
                Shortcut.Function(2)
            );

    public static Node Build(Shell shell)
    {
        var window = shell.Window;
        var keys = PlatformKeys();
        List<string> path = [];
        var (back, forward) = (new Stack<List<string>>(), new Stack<List<string>>());
        // The trashed folders, by their path.
        var trashed = new HashSet<string>();

        var title = Ui.Heading("");
        var log = new TextBlock("Nothing chosen yet.") { TestId = "log" };
        var list = new ListView<string>(name => new Row(new TextBlock(name))
        {
            Padding = new Edges(Spacing.Xs, Spacing.Md),
        })
        {
            AccessibleName = "Folders",
            Height = 160,
        };

        string Key(IEnumerable<string> folder) => string.Join("/", folder);
        string? Selected() => list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;

        void Show()
        {
            list.Items = [.. Folders(path).Where(name => !trashed.Contains(Key([.. path, name])))];
            title.Text = path.Count == 0 ? "Home" : $"Home › {string.Join(" › ", path)}";
            SetMenus();
        }
        void Go(List<string> to)
        {
            back.Push(path);
            forward.Clear();
            path = to;
            list.SelectedItems = [];
        }
        void Open()
        {
            if (Selected() is { } name)
                Go([.. path, name]);
            Show();
        }
        void Trash()
        {
            foreach (var name in list.SelectedItems)
                trashed.Add(Key([.. path, name]));
            list.SelectedItems = [];
            log.Text = "Moved to the Trash.";
            Show();
        }
        void Rename() => log.Text = $"Rename {string.Join(", ", list.SelectedItems)}.";
        void GoBack()
        {
            if (back.Count == 0)
                return;
            forward.Push(path);
            path = back.Pop();
            Show();
        }
        void GoForward()
        {
            if (forward.Count == 0)
                return;
            back.Push(path);
            path = forward.Pop();
            Show();
        }
        void Up()
        {
            if (path.Count > 0)
                Go(path[..^1]);
            Show();
        }
        void Home()
        {
            if (path.Count > 0)
                Go([]);
            Show();
        }

        // The window's menus, as the browser's state has them.
        void SetMenus()
        {
            var some = Selected() is not null;
            var top = path.Count == 0;
            window.MenuBar =
            [
                new Submenu(
                    "File",
                    [
                        new MenuItem("Open", Open) { IsEnabled = some },
                        new MenuItem("Move to Trash", Trash)
                        {
                            Shortcut = keys.Trash,
                            IsEnabled = some,
                        },
                        new MenuItem("Rename…", Rename)
                        {
                            Shortcut = keys.Rename,
                            IsEnabled = some,
                        },
                    ]
                ),
                new Submenu(
                    "Go",
                    [
                        new MenuItem("Back", GoBack)
                        {
                            Shortcut = keys.Back,
                            IsEnabled = back.Count > 0,
                        },
                        new MenuItem("Forward", GoForward)
                        {
                            Shortcut = keys.Forward,
                            IsEnabled = forward.Count > 0,
                        },
                        new MenuItem("Enclosing Folder", Up)
                        {
                            Shortcut = keys.Up,
                            IsEnabled = !top,
                        },
                        new MenuSeparator(),
                        new MenuItem("Home", Home) { Shortcut = keys.Home, IsEnabled = !top },
                    ]
                ),
            ];
        }

        list.SelectionChanged += _ => SetMenus();
        list.ItemActivated += name =>
        {
            Go([.. path, name]);
            Show();
        };
        Show();

        var page = Ui.Page(new Column(title, list, log) { Gap = Spacing.Md });
        // The window's menus go with the page, unless the window went first.
        page.Destroyed += () =>
        {
            if (!window.IsDestroyed)
                window.MenuBar = [];
        };
        return page;
    }
}
