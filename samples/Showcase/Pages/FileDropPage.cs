// Dropping files, as mitsuami's examples/file_drop.rs. Drag files and folders
// from Finder, Files, Dolphin or Explorer onto the page's groups.
// - "Disc images" takes .iso and .cue files and folders: while they're over
//   it the platform shows it'll copy them, and its heading says so; other
//   files are refused, and it doesn't light up for them.
// - "Anything" takes any file, but no folders.
// - What was dropped is listed under them, newest first. Dragging isn't
//   reachable from the keyboard or a screen reader, so "Add…" opens the
//   platform's file dialog as the other way in: disc images first, and every
//   file as a second filter, so one the types miss can still be chosen. It
//   opens in the folder the last files came from.

using Mitsuamia;

namespace Showcase;

internal static class FileDropPage
{
    public static Node Build(Shell shell)
    {
        var nothing = new TextBlock("Nothing yet") { TextColor = SemanticColor.SecondaryLabel };
        // The lines, after "Nothing yet": the newest first.
        var lines = new Column(nothing) { Gap = Spacing.Xs };
        void Dropped(string from, IReadOnlyList<string> paths)
        {
            foreach (var path in paths.Reverse())
                lines.Insert(1, new TextBlock($"{from}: {path}") { MaxLines = 1 });
            nothing.IsHidden = lines.Children.Count > 1;
        }

        Group Zone(string title, string hint, FileDropFlags flags, params string[] extensions)
        {
            var zone = new Group(
                title,
                new TextBlock(hint) { TextColor = SemanticColor.SecondaryLabel }
            )
            {
                Grow = 1,
            };
            zone.AcceptFiles(flags, extensions);
            zone.FilesDropped += paths => Dropped(title, paths);
            zone.FileDropHoverChanged += over =>
                zone.Title = over ? $"{title}: release to add" : title;
            return zone;
        }

        // Where the last files chosen were: the dialog opens there next.
        string? lastFolder = null;
        var add = new Button("Add…");
        add.Clicked += async () =>
        {
            var files = await Dialogs.OpenFilesAsync(
                "Add disc images",
                [new FileFilter("Disc images", "iso", "cue"), new FileFilter("All files")],
                lastFolder,
                shell.Window
            );
            if (files.Count == 0 || lines.IsDestroyed)
                return;
            lastFolder = Path.GetDirectoryName(files[0]);
            Dropped("Added", files);
        };

        var page = Ui.Page(
            new Row(
                Zone(
                    "Disc images",
                    "Drop .iso, .cue files or folders here",
                    FileDropFlags.Folders,
                    "iso",
                    "cue"
                ),
                Zone("Anything", "Drop any file here", FileDropFlags.AnyFile)
            )
            {
                Gap = Spacing.Lg,
            },
            Ui.Row(new TextBlock("Dropped") { TextStyle = TextStyle.Headline, Grow = 1 }, add),
            new ScrollView(lines) { Grow = 1 }
        );
        page.Gap = Spacing.Lg;
        page.Grow = 1;
        return page;
    }
}
