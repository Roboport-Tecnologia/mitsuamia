// Files' icons, as mitsuami's examples/file_icon.rs:
// - A folder's items (the home folder's to start with, or SHOWCASE_FOLDER's
//   as the C port's captures have it; Choose Folder… picks another), each
//   with the icon the platform's file manager gives it: an app's own, a
//   folder's (a custom one too), a document's by its type. On Linux they're
//   the icon theme's, by the file's content type.
// - Size makes them larger, as a file manager's zoom does.
// - Thumbnails shows previews of what's in the files (pictures, PDFs,
//   documents) where the platform makes them: QuickLook's on macOS, the
//   shell's on Windows, and on GNOME those the desktop has made already. KDE's
//   are KIO's, which a Qt Quick app doesn't have, so there it shows icons.
// - By Name shows each item's icon from its name alone (a plain folder's for
//   folders), as for files that aren't on disk: nothing is read, so apps and
//   custom folder icons turn generic.
// The options change each row's icon where it is, as Rust's do. The page only
// reads the folder.

using Mitsuamia;

namespace Showcase;

internal static class FileIconPage
{
    private static readonly (string Name, double Size)[] Sizes =
    [
        ("Small", 16),
        ("Medium", 32),
        ("Large", 64),
        ("Huge", 128),
    ];

    /// <summary>The folder's items, by name, dot files left out.</summary>
    private static string[] Listing(string folder)
    {
        try
        {
            return
            [
                .. Directory
                    .EnumerateFileSystemEntries(folder)
                    .Where(p => !Path.GetFileName(p).StartsWith('.'))
                    .OrderBy(p => Path.GetFileName(p).ToLowerInvariant(), StringComparer.Ordinal),
            ];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    public static Node Build(Shell shell)
    {
        var folder = Environment.GetEnvironmentVariable("SHOWCASE_FOLDER") is { Length: > 0 } start
            ? start
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (folder.Length == 0)
            folder = "/";
        var (size, thumbnails, byName) = (1, false, false);
        // The icons of the rows shown, and whether each is a folder's.
        var icons = new Dictionary<FileIcon, bool>();

        void Set(FileIcon icon, bool isFolder)
        {
            icon.IconSize = Sizes[size].Size;
            icon.ShowsThumbnail = thumbnails;
            icon.FileLookup = (byName, isFolder) switch
            {
                (false, _) => FileLookup.Disk,
                (true, false) => FileLookup.FileName,
                (true, true) => FileLookup.Folder,
            };
        }
        void SetAll()
        {
            foreach (var (icon, isFolder) in icons)
                Set(icon, isFolder);
        }

        var list = new ListView<string>(path =>
        {
            var icon = new FileIcon(path);
            var isFolder = Directory.Exists(path);
            Set(icon, isFolder);
            icons[icon] = isFolder;
            icon.Destroyed += () => icons.Remove(icon);
            return new Row(icon, new TextBlock(Path.GetFileName(path)) { MaxLines = 1 })
            {
                Padding = new Edges(Spacing.Xs, Spacing.Md),
                Gap = Spacing.Sm,
                AlignItems = Align.Center,
            };
        })
        {
            ListStyle = ListStyle.Framed,
            Grow = 1,
            MinHeight = 160,
            Items = Listing(folder),
        };

        var shown = new TextBlock(folder)
        {
            Grow = 1,
            MaxLines = 1,
            MinWidth = 0,
        };
        var choose = new Button("Choose Folder…");
        choose.Clicked += async () =>
        {
            if (
                await Dialogs.OpenFolderAsync(startFolder: folder, owner: shell.Window)
                is not { } chosen
            )
                return;
            folder = chosen;
            if (list.IsDestroyed)
                return;
            shown.Text = folder;
            list.Items = Listing(folder);
        };

        var sizes = new Select
        {
            Label = "Size",
            Options = [.. Sizes.Select(s => s.Name)],
            SelectedIndex = size,
        };
        sizes.SelectionChanged += i =>
        {
            size = i;
            SetAll();
        };
        var thumbs = new Switch("Thumbnails");
        thumbs.Toggled += on =>
        {
            thumbnails = on;
            SetAll();
        };
        var names = new Switch("By Name");
        names.Toggled += on =>
        {
            byName = on;
            SetAll();
        };

        var page = Ui.Page(Ui.Row(shown, choose), Ui.Row(sizes, thumbs, names), list);
        page.Gap = Spacing.Md;
        page.Grow = 1;
        return page;
    }
}
