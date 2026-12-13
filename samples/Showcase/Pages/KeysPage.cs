// Keys on lists and containers, as mitsuami's examples/keys.rs: a folder's
// files in a list. Focus the list (click a row, or Tab) and press the keys the
// platform's file manager uses:
// - Move to Trash, on the list: ⌘⌫ on macOS, Delete elsewhere;
// - Quick Look on Space, on macOS only: GTK's and XAML's lists keep Space, as
//   it selects the focused row there;
// - Rename with F2 and Refresh with F5, off macOS, on the column around the
//   list: the list doesn't use them, so they go up to it.
// The focused control's own keys stay its own: the arrows move the selection,
// and in the Filter field Space and Delete edit the text. Nothing shows keys
// taken this way, so each command has a button too.

using Mitsuamia;

namespace Showcase;

internal static class KeysPage
{
    private static string[] Start() =>
        ["Notes.txt", "Photo.png", "Report.pdf", "Todo.md", "Budget.numbers"];

    /// <summary>The keys the platform's file manager has for these commands:
    /// Finder's, and those Nautilus, Dolphin and File Explorer agree on.</summary>
    private static (
        Shortcut Trash,
        Shortcut? Preview,
        Shortcut? Rename,
        Shortcut? Refresh
    ) PlatformKeys() =>
        OperatingSystem.IsMacOS()
            // Finder renames with Return and has no Refresh.
            ? (new(Key.Backspace, ShortcutModifierFlags.Primary), new(' '), null, null)
            : (new(Key.Delete), null, Shortcut.Function(2), Shortcut.Function(5));

    public static Node Build(Shell shell)
    {
        var files = Start();
        var filterText = "";
        var log = new TextBlock("Focus the list and press a key.") { TestId = "log" };
        var filter = new SearchInput { AccessibleName = "Filter", Placeholder = "Filter" };
        var list = new ListView<string>(name => new Row(new TextBlock(name))
        {
            Padding = new Edges(Spacing.Xs, Spacing.Md),
        })
        {
            SelectionMode = SelectionMode.Multiple,
            AccessibleName = "Files",
            Height = 180,
        };
        var trashButton = new Button("Move to Trash");
        var previewButton = new Button("Quick Look");
        var renameButton = new Button("Rename");
        var refreshButton = new Button("Refresh");

        void ShowRows() =>
            list.Items = [
                .. files.Where(f => f.Contains(filterText, StringComparison.OrdinalIgnoreCase)),
            ];
        void ShowButtons() =>
            trashButton.IsEnabled =
                previewButton.IsEnabled =
                renameButton.IsEnabled =
                    list.SelectedItems.Count > 0;
        string Names() => string.Join(", ", list.SelectedItems);

        void Trash()
        {
            var gone = list.SelectedItems;
            if (gone.Count == 0)
                return;
            files = [.. files.Except(gone)];
            list.SelectedItems = [];
            ShowRows();
            log.Text = $"Moved {string.Join(", ", gone)} to the Trash.";
            ShowButtons();
        }
        void Preview() => log.Text = $"Quick Look: {Names()}.";
        void Rename() => log.Text = $"Rename {Names()}.";
        void Refresh()
        {
            files = Start();
            ShowRows();
            log.Text = "Refreshed.";
            ShowButtons();
        }

        filter.TextChanged += text =>
        {
            filterText = text;
            ShowRows();
            ShowButtons();
        };
        list.SelectionChanged += _ => ShowButtons();
        trashButton.Clicked += Trash;
        previewButton.Clicked += Preview;
        renameButton.Clicked += Rename;
        refreshButton.Clicked += Refresh;

        var column = new Column(
            filter,
            list,
            new Row(trashButton, previewButton, renameButton, refreshButton) { Gap = Spacing.Sm },
            log
        )
        {
            Gap = Spacing.Md,
        };

        var keys = PlatformKeys();
        list.Keys = keys.Preview is { } preview ? [keys.Trash, preview] : [keys.Trash];
        list.KeyPressed += key =>
        {
            if (key == keys.Trash)
                Trash();
            else if (key == keys.Preview)
                Preview();
        };
        if (keys is { Rename: { } rename, Refresh: { } refresh })
        {
            column.Keys = [rename, refresh];
            column.KeyPressed += key =>
            {
                if (key == rename)
                    Rename();
                else if (key == refresh)
                    Refresh();
            };
        }

        ShowRows();
        ShowButtons();
        return Ui.Page(column);
    }
}
