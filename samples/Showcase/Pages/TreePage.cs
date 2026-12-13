// Tree, as mitsuami's examples/tree.rs:
// - the two styles: edge to edge, as in a sidebar, and framed, as inside a
//   form. The platform draws the disclosures and indents the levels;
// - a playground: open and close folders (the disclosure, the platform's
//   keys, or the buttons), add a file to the selected folder, activate a row
//   (double-click or Return), open a folder whose files take a moment to read
//   (the platform's spinner shows meanwhile), and drag rows: onto a folder to
//   put them in it, between rows to put them there. A drag resting on a
//   closed folder opens it. The tree shows nothing moved until the app moves
//   its data, as here;
// - "Select several rows" switches between selecting several rows, the
//   platform's way, and one at a time; a drag then moves the selection, or
//   the one row.
//
// An entry is its row for as long as it lives: a moved one keeps its row, and
// with it whether it's open and selected. Unlike Rust's, a folder dropped into
// one of its own folders stays where it is (Rust's loses it), as the C port's.

using Mitsuamia;

namespace Showcase;

internal static class TreePage
{
    /// <summary>A file or a folder; a folder's files are a list, empty or not.</summary>
    private sealed class Entry(string path, List<Entry>? kids = null)
    {
        public string Path { get; set; } = path;
        public List<Entry>? Kids { get; } = kids;
        public string Name => Path[(Path.LastIndexOf('/') + 1)..];
    }

    private static Entry File(string path) => new(path);

    private static Entry Folder(string path, params List<Entry> kids) => new(path, kids);

    private static List<Entry> Project() =>
        [
            Folder(
                "src",
                File("src/main.rs"),
                Folder(
                    "src/ui",
                    File("src/ui/button.rs"),
                    File("src/ui/list.rs"),
                    File("src/ui/tree.rs")
                ),
                File("src/app.rs")
            ),
            Folder("docs", File("docs/guide.md"), File("docs/faq.md")),
            Folder("assets"),
            File("Cargo.toml"),
            File("README.md"),
        ];

    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground());

    private static Row RowOf(Entry entry) =>
        new(new TextBlock(entry.Name)) { Padding = Spacing.Xs, AlignItems = Align.Center };

    private static Node Styled(string caption, ListStyle style)
    {
        var project = Project();
        var tree = new TreeView<Entry>(RowOf, e => e.Kids)
        {
            Roots = project,
            // Nothing is bound to its selection, so it has none, as in Rust.
            SelectionMode = SelectionMode.None,
            ListStyle = style,
            Height = 180,
            Grow = 1,
        };
        tree.Expand([project[0]]);
        return new Column(Ui.Caption(caption), tree) { Gap = Spacing.Sm, Grow = 1 };
    }

    private static Node Gallery() =>
        Ui.Section(
            "Styles",
            new Row(Styled("Plain", ListStyle.Plain), Styled("Framed", ListStyle.Framed))
            {
                Gap = Spacing.Lg,
            }
        );

    /// <summary>Every folder, all the way down.</summary>
    private static IEnumerable<Entry> Folders(IEnumerable<Entry> entries) =>
        entries.Where(e => e.Kids is not null).SelectMany(e => Folders(e.Kids!).Prepend(e));

    /// <summary>The list an entry is in, and the folder that holds it (null at the top).</summary>
    private static (List<Entry> Rows, Entry? Folder)? Find(
        List<Entry> rows,
        Entry entry,
        Entry? folder = null
    )
    {
        if (rows.Contains(entry))
            return (rows, folder);
        foreach (var e in rows)
            if (e.Kids is { } kids && Find(kids, entry, e) is { } found)
                return found;
        return null;
    }

    /// <summary>The entry, and everything in it, as it is in <paramref name="folder"/>:
    /// its paths change.</summary>
    private static void Rebase(Entry entry, Entry? folder)
    {
        entry.Path = folder is null ? entry.Name : $"{folder.Path}/{entry.Name}";
        foreach (var kid in entry.Kids ?? [])
            Rebase(kid, entry);
    }

    private static bool Inside(Entry entry, Entry folder) =>
        entry.Path.StartsWith(folder.Path + "/", StringComparison.Ordinal);

    /// <summary>Moves the entries where they were dropped: into a folder dropped
    /// onto (only folders take drops onto them), before a row, or at the end of
    /// the top rows. False if none moved.</summary>
    private static bool Move(
        List<Entry> entries,
        IEnumerable<Entry> moving,
        RowDrop drop,
        Entry? target
    )
    {
        var (folder, before) = (drop, target) switch
        {
            (RowDrop.OntoRow, { Kids: not null }) => (target, null),
            (RowDrop.OntoRow or RowDrop.BeforeRow, not null) => (
                Find(entries, target)?.Folder,
                target
            ),
            _ => ((Entry?)null, (Entry?)null),
        };
        var moved = new List<Entry>();
        foreach (var entry in moving)
        {
            // Not into itself, nor before itself.
            if (entry == before || entry == folder || (folder is not null && Inside(folder, entry)))
                continue;
            if (Find(entries, entry) is not { } from)
                continue;
            from.Rows.Remove(entry);
            Rebase(entry, folder);
            moved.Add(entry);
        }
        var rows = folder?.Kids ?? entries;
        var at = before is null ? -1 : rows.IndexOf(before);
        rows.InsertRange(at < 0 ? rows.Count : at, moved);
        return moved.Count > 0;
    }

    /// <summary>The remote folders, and how long each takes to read, as a folder on
    /// a network share does: one quicker than the tree's spinner waits, which
    /// shows none, and one slow.</summary>
    private static readonly (string Name, int Millis)[] Remotes =
    [
        ("fast remote", 300),
        ("slow remote", 3000),
    ];

    /// <summary>A tree to open and close, add to, activate and drag rows in, with
    /// folders read as they open.</summary>
    private static Node Playground()
    {
        var entries = Project();
        var remotes = Remotes.Select(r => (Folder: Folder(r.Name), r.Millis)).ToArray();
        // Each remote folder's files, once read, and the folders being read: a
        // folder is read the first time it opens.
        var read = new Dictionary<Entry, List<Entry>>();
        var reading = new HashSet<Entry>();
        bool Remote(Entry e) => remotes.Any(r => e == r.Folder || Inside(e, r.Folder));
        IEnumerable<Entry>? Children(Entry e) =>
            remotes.Any(r => r.Folder == e) ? read.GetValueOrDefault(e) ?? [] : e.Kids;

        // The rows open, as the user and the buttons left them.
        var open = new HashSet<Entry>();
        var next = 1;
        string? activated = null;

        var tree = new TreeView<Entry>(
            RowOf,
            Children,
            RowMoveFlags.OntoRows | RowMoveFlags.BetweenRows
        )
        {
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Height = 220,
        };
        var openAll = new Button("Open all");
        var closeAll = new Button("Close all");
        var add = new Button("Add a file to the folder") { IsEnabled = false };
        var several = new Switch("Select several rows") { IsChecked = true };
        var caption = Ui.Caption("");

        // The tree's rows, as the entries are, and the folders open in it.
        void ShowRows()
        {
            tree.Roots = [.. remotes.Select(r => r.Folder), .. entries];
            foreach (var folder in remotes.Select(r => r.Folder).Concat(Folders(entries)))
                tree.Refresh(folder);
            tree.Expand(open);
        }

        void Say()
        {
            var selected = tree.SelectedItem;
            add.IsEnabled = selected is not null && Folders(entries).Contains(selected);
            caption.Text =
                $"{open.Count} open; selected: {selected?.Path ?? "nothing"}; last activated: {activated ?? "none"}. Drag rows onto a folder, or between rows.";
        }

        // A remote folder's spinner shows while it's read, after half a
        // second: the fast one's never does.
        async Task Read(Entry folder, int millis)
        {
            reading.Add(folder);
            tree.SetLoading(folder, true);
            await Task.Delay(millis);
            if (tree.IsDestroyed)
                return;
            read[folder] =
            [
                .. Enumerable.Range(1, 3).Select(n => File($"{folder.Path}/report {n}.pdf")),
            ];
            reading.Remove(folder);
            tree.SetLoading(folder, false);
            tree.Refresh(folder);
        }
        void ReadOpened()
        {
            foreach (var (folder, millis) in remotes)
                if (open.Contains(folder) && !read.ContainsKey(folder) && !reading.Contains(folder))
                    _ = Read(folder, millis);
        }

        tree.ExpandedChanged += (entry, expanded) =>
        {
            if (expanded)
                open.Add(entry);
            else
                open.Remove(entry);
            ReadOpened();
            Say();
        };
        tree.SelectionChanged += _ => Say();
        tree.ItemActivated += entry =>
        {
            activated = entry.Path;
            Say();
        };
        tree.ItemsMoved += (moving, drop, target) =>
        {
            // The remote folders aren't ours to change.
            if (target is not null && drop != RowDrop.AtEnd && Remote(target))
                return;
            if (!Move(entries, moving.Where(e => !Remote(e)), drop, target))
                return;
            ShowRows();
            Say();
        };
        openAll.Clicked += () =>
        {
            open.UnionWith(remotes.Select(r => r.Folder));
            open.UnionWith(Folders(entries));
            tree.Expand(open);
            ReadOpened();
            Say();
        };
        closeAll.Clicked += () =>
        {
            open.Clear();
            tree.Expand(open);
            Say();
        };
        add.Clicked += () =>
        {
            if (tree.SelectedItem is not { Kids: { } kids } folder)
                return;
            kids.Add(File($"{folder.Path}/new {next++}.txt"));
            // The folder opens to show it.
            open.Add(folder);
            ShowRows();
            Say();
        };
        several.Toggled += on =>
            tree.SelectionMode = on ? SelectionMode.Multiple : SelectionMode.Single;

        ShowRows();
        Say();
        return Ui.Section(
            "Try it",
            new Row(openAll, closeAll, add, several) { Gap = Spacing.Sm },
            tree,
            caption
        );
    }
}
