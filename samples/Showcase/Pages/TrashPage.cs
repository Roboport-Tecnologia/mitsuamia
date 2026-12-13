// Moving files to the trash, as mitsuami's examples/trash.rs:
// - The page makes a few files and a folder in a folder of its own and lists
//   them. Select some and press Move to Trash: they go to the platform's
//   trash, as its file manager's would, and Finder's Put Back, Files' and
//   Dolphin's Restore, or the Recycle Bin's Restore bring them back. Refresh
//   lists what's there again; Make Files puts back any that are missing.
// - Where the disk has no trash, the app asks whether to delete them right
//   away, as Finder and Files do.
// - On Windows the shell asks first when the Recycle Bin's settings say so,
//   as Explorer's Delete does. Saying no moves nothing.
// The Rust example's folder is "mitsuami trash example" in the user's cache
// folder on Linux; the showcase's is a new temporary folder of its own each
// time the page shows (made private to the user, so no one plants links in
// it), and it goes with the page. Where the temporary folder is a tmpfs, as
// on most Linux systems, it has no trash: that shows the second case.

using Mitsuamia;

namespace Showcase;

internal static class TrashPage
{
    private static string Items(int count) => count == 1 ? "1 item" : $"{count} items";

    /// <summary>What's in the folder, by name.</summary>
    private static string[] Listing(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Puts back the files and the folder the page starts with.</summary>
    private static void MakeFiles(string folder)
    {
        foreach (var name in new[] { "Notes.txt", "Shopping list.txt", "Draft.md" })
        {
            var path = Path.Combine(folder, name);
            if (!Path.Exists(path))
                File.WriteAllText(path, $"This is {name}.\n");
        }
        Directory.CreateDirectory(Path.Combine(folder, "Old photos"));
    }

    /// <summary>Moves <paramref name="paths"/> to the trash, or deletes them for good
    /// if their disk has none and the user agrees. Says what happened.</summary>
    private static async Task<string> MoveToTrash(IReadOnlyList<string> paths, Window window)
    {
        try
        {
            await Launcher.MoveToTrashAsync(paths, window);
            return $"Moved {Items(paths.Count)} to the trash.";
        }
        catch (OperationCanceledException)
        {
            return "Nothing was moved.";
        }
        catch (PlatformNotSupportedException)
        {
            // Those before the one that failed are in the trash already.
            var left = paths.Where(Path.Exists).ToArray();
            int answer;
            try
            {
                answer = await window.AlertAsync(
                    $"Delete {Items(left.Length)} immediately?",
                    "This disk has no trash. You can't undo this action.",
                    AlertStyle.Warning,
                    [new AlertButton("Delete", IsDestructive: true), "Cancel"]
                );
            }
            catch (OperationCanceledException)
            {
                // The window went before it was answered.
                answer = -1;
            }
            if (answer != 0)
                return "Nothing was deleted.";
            try
            {
                await Task.Run(() =>
                {
                    foreach (var path in left)
                        if (Directory.Exists(path))
                            Directory.Delete(path, recursive: true);
                        else
                            File.Delete(path);
                });
                return "Deleted them.";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return $"Couldn't delete them: {e.Message}";
            }
        }
        catch (IOException e)
        {
            return $"Couldn't move them to the trash: {e.Message}";
        }
    }

    public static Node Build(Shell shell)
    {
        var folder = Directory.CreateTempSubdirectory("mitsuami trash example ").FullName;
        MakeFiles(folder);
        var status = new TextBlock { TestId = "status" };
        var trash = new Button("Move to Trash") { IsEnabled = false };
        var list = new ListView<string>(path => new Row(new TextBlock(Path.GetFileName(path)))
        {
            Padding = new Edges(Spacing.Xs, Spacing.Md),
        })
        {
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Grow = 1,
            MinHeight = 120,
            Items = Listing(folder),
        };
        list.SelectionChanged += selected => trash.IsEnabled = selected.Count > 0;

        void Refresh()
        {
            if (list.IsDestroyed)
                return;
            list.Items = Listing(folder);
            trash.IsEnabled = list.SelectedItems.Count > 0;
        }
        trash.Clicked += async () =>
        {
            var said = await MoveToTrash(list.SelectedItems, shell.Window);
            if (status.IsDestroyed)
                return;
            status.Text = said;
            Refresh();
        };
        var refresh = new Button("Refresh");
        refresh.Clicked += Refresh;
        var make = new Button("Make Files");
        make.Clicked += () =>
        {
            MakeFiles(folder);
            Refresh();
        };

        var page = Ui.Page(
            new TextBlock($"In {folder}") { TextColor = SemanticColor.SecondaryLabel },
            list,
            new Row(trash, refresh, make) { Gap = Spacing.Sm },
            status
        );
        page.Gap = Spacing.Md;
        page.Grow = 1;
        // The folder is the page's: it goes with it, with what's left in it.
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
