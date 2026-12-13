// Dragging files out, as mitsuami's examples/file_drag.rs:
// - The page makes a few files and a folder in a folder of its own and lists
//   them, in a list and in a table. Drag a row to the file manager, the
//   desktop, Mail or another app: it gets a copy of the file. Select several
//   and drag one of them to drag them all, as a file manager drags a
//   selection.
// - "Notes (no file)" has no file, so it doesn't drag.
// - Dragging isn't reachable from the keyboard or a screen reader, so Copy
//   Paths puts the selection's paths on the clipboard, as another way out.
// The table's rows don't drag out yet: TableView has no SetDragFiles, as
// ListView has. The Rust example's folder is "mitsuami drag example" in the
// user's cache folder on Linux; the showcase's is a new temporary folder of
// its own each time the page shows (made private to the user, so no one
// plants links in it), and it goes with the page.

using Mitsuamia;

namespace Showcase;

internal static class FileDragPage
{
    /// <summary>A row: its name, its kind, and what dragging it carries.</summary>
    private sealed record Item(string Name, string Kind, string? File);

    /// <summary>The items, their files made.</summary>
    private static Item[] Items(string folder)
    {
        var photos = Path.Combine(folder, "Holiday photos");
        Directory.CreateDirectory(photos);
        var files = new[]
        {
            ("Report.txt", "Plain text"),
            ("Budget.csv", "CSV document"),
            ("Draft.md", "Markdown"),
        };
        foreach (var (name, _) in files)
            File.WriteAllText(
                Path.Combine(folder, name),
                $"This is {name}, dragged out of mitsuami.\n"
            );
        return
        [
            .. files.Select(f => new Item(f.Item1, f.Item2, Path.Combine(folder, f.Item1))),
            new("Holiday photos", "Folder", photos),
            new("Notes (no file)", "Nothing to drag", null),
        ];
    }

    public static Node Build(Shell shell)
    {
        var folder = Directory.CreateTempSubdirectory("mitsuami drag example ").FullName;
        var items = Items(folder);
        var dragged = items.Where(i => i.File is not null).Select(i => (i, i.File!));

        var list = new ListView<Item>(item => new Row(new TextBlock(item.Name))
        {
            Padding = new Edges(Spacing.Xs, Spacing.Md),
        })
        {
            ItemComparer = KeyComparer.By((Item i) => i.Name),
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Height = 150,
            Items = items,
        };
        list.SetDragFiles(dragged);

        var status = new TextBlock { TestId = "status" };
        var copy = new Button("Copy Paths") { IsEnabled = false };
        list.SelectionChanged += selected => copy.IsEnabled = selected.Count > 0;
        copy.Clicked += async () =>
        {
            var paths = list
                .SelectedItems.Where(i => i.File is not null)
                .Select(i => i.File!)
                .ToList();
            string said;
            try
            {
                await Clipboard.SetTextAsync(string.Join("\n", paths));
                said = $"Copied {paths.Count} path(s).";
            }
            catch (Exception e) when (e is IOException or PlatformNotSupportedException)
            {
                said = $"Couldn't copy: {e.Message}";
            }
            if (!status.IsDestroyed)
                status.Text = said;
        };

        var table = new TableView<Item>(
            new TableColumn<Item>("Name", i => new TextBlock(i.Name))
            {
                Flags = TableColumnFlags.Expand,
            },
            new TableColumn<Item>("Kind", i => new TextBlock(i.Kind)) { Width = 140 }
        )
        {
            ItemComparer = KeyComparer.By((Item i) => i.Name),
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Height = 170,
            Items = items,
        };
        // Waits for: TableView<T>.SetDragFiles, as ListView<T> has (mimiSetRowFiles
        // takes tables and trees too).

        var page = Ui.Page(
            new TextBlock($"In {folder}") { TextColor = SemanticColor.SecondaryLabel },
            Ui.Heading("List"),
            list,
            new Row(copy, status) { Gap = Spacing.Sm, AlignItems = Align.Center },
            Ui.Heading("Table"),
            table
        );
        page.Gap = Spacing.Md;
        page.Grow = 1;
        // The folder is the page's: it goes with it.
        page.Destroyed += () =>
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        };
        return page;
    }
}
