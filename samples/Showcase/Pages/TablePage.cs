// Table, as mitsuami's examples/table.rs:
// - files under column headers: a lane, Name (with an icon, taking the room
//   left), Size, Kind and Modified. Resize the columns by their headers'
//   edges, as the platform lets you;
// - press a header to sort by it; again, the other way round. Kind isn't
//   sortable, so its header doesn't sort. The app sorts the data: the header
//   shows how;
// - select one or several rows (a switch changes the selection mode),
//   activate one (double-click or Return), add and remove rows, and scroll to
//   the last;
// - the lane is drawn by the app, as a Git client draws its commit graph: a
//   line through every row and a dot in the kind's colour. Its cells fill
//   their rows (TableColumnFlags.FillsRow), without the room the platform
//   puts around a cell, so the line joins from row to row;
// - a raw platform setting, on a second table of eight files, through the
//   platform's native tweak: GTK's column separators, AppKit's and Qt
//   Quick's alternating rows, WinUI's SingleSelectionFollowsFocus off.
//
// Left out: the lane is 1 rem square, where Rust rounds the platform's body
// font size, which Mitsuamia doesn't give yet.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class TablePage
{
    private sealed record File(int Id)
    {
        private static readonly (string Extension, string Kind)[] Kinds =
        [
            ("txt", "Plain Text"),
            ("png", "PNG Image"),
            ("pdf", "PDF Document"),
            ("zip", "ZIP Archive"),
        ];

        public string Name => $"File {Id}.{Kinds[Id % Kinds.Length].Extension}";

        /// <summary>In bytes.</summary>
        public long Size => (Id * 7919L % 5000) * 1024 + 300;

        public string Kind => Kinds[Id % Kinds.Length].Kind;

        /// <summary>Days ago.</summary>
        public int Modified => Id * 13 % 40;
    }

    // The columns the header sorts by: Name, Size and Modified.
    private const int Name = 1;
    private const int Size = 2;
    private const int Modified = 4;

    public static Node Build(Shell shell) => Ui.Page(Playground(), PlatformOption());

    private static string HumanSize(long bytes) =>
        bytes switch
        {
            < 1_000 => $"{bytes} bytes",
            < 1_000_000 => $"{bytes / 1e3:F0} KB",
            _ => $"{bytes / 1e6:F1} MB",
        };

    private static string IconFor(string kind) =>
        kind.StartsWith("PNG", StringComparison.Ordinal)
            ? Ui.Icon("photo", "image-x-generic", "image-x-generic", "")
            : Ui.Icon("doc", "text-x-generic", "text-x-generic", "");

    /// <summary>Each kind's dot in the lane.</summary>
    private static Color ColorFor(string kind) =>
        kind switch
        {
            "Plain Text" => Color.FromRgb(50, 120, 230),
            "PNG Image" => Color.FromRgb(50, 170, 80),
            "PDF Document" => Color.FromRgb(230, 60, 60),
            _ => Color.FromRgb(240, 150, 30),
        };

    /// <summary>A lane through the rows, drawn to the cell's size: the row is as
    /// high as the platform makes it.</summary>
    private static DrawnView Lane(Color dot) =>
        new(default, (canvas, size) =>
        {
            var x = size.Width / 2;
            canvas.StrokePath(
                new VectorPath().MoveTo(x, 0).LineTo(x, size.Height),
                SemanticColor.SecondaryLabel,
                2
            );
            const float d = 8;
            canvas.FillEllipse(new Rect(x - d / 2, size.Height / 2 - d / 2, d, d), dot);
        })
        {
            // Waits for: the platform's metrics (its body font size, which
            // Rust rounds for the lane's side); 1 rem is that size unrounded.
            MinWidth = Length.Rem(1),
            MinHeight = Length.Rem(1),
            Grow = 1,
            AlignSelf = Align.Stretch,
            AccessibleRole = A11yRole.Image,
        };

    private static TextBlock CellText(string text) => new(text) { MaxLines = 1 };

    private static TableColumn<File>[] Columns() =>
        [
            // WinUI's header pads its title more than the others and keeps
            // room for the sort glyph.
            new("Lane", f => Lane(ColorFor(f.Kind)))
            {
                Width = Ui.Toolkit == NativeToolkit.WinUI ? 72 : 44,
                Flags = TableColumnFlags.FillsRow,
            },
            new("Name", f => new Row(
                new SymbolIcon(IconFor(f.Kind)) { IsAccessibilityHidden = true },
                new TextBlock(f.Name)
                {
                    MaxLines = 1,
                    Grow = 1,
                    Shrink = 1,
                    Basis = 0,
                }
            )
            {
                Gap = Spacing.Sm,
                AlignItems = Align.Center,
            }) { Flags = TableColumnFlags.Expand | TableColumnFlags.Sortable },
            new("Size", f => new TextBlock(HumanSize(f.Size))
            {
                TextAlign = TextAlign.End,
                MaxLines = 1,
            })
            {
                Width = 80,
                Flags = TableColumnFlags.Sortable,
            },
            new("Kind", f => CellText(f.Kind)) { Width = 110 },
            new("Modified", f =>
                CellText(
                    f.Modified switch
                    {
                        0 => "Today",
                        1 => "Yesterday",
                        var n => $"{n} days ago",
                    }
                )
            )
            {
                Width = 100,
                Flags = TableColumnFlags.Sortable,
            },
        ];

    /// <summary>A table of the columns, sorted by Name, that sorts its files as its
    /// header asks.</summary>
    private sealed class Files
    {
        public Files(IEnumerable<File> files)
        {
            All = [.. files];
            Table = new TableView<File>(Columns())
            {
                ItemComparer = KeyComparer.By((File f) => f.Id),
            };
            Table.SetSort(Name, SortOrder.Ascending);
            Table.SortChanged += (column, order) =>
            {
                (By, Order) = (column, order);
                Show();
            };
            Show();
        }

        public List<File> All { get; }
        public TableView<File> Table { get; }
        public int By { get; private set; } = Name;
        public SortOrder Order { get; private set; } = SortOrder.Ascending;

        /// <summary>Sorted as the header shows.</summary>
        public IReadOnlyList<File> Sorted()
        {
            var sorted = By switch
            {
                Size => All.OrderBy(f => f.Size).ThenBy(f => f.Id),
                Modified => All.OrderBy(f => f.Modified).ThenBy(f => f.Id),
                _ => All.OrderBy(f => f.Id),
            };
            return Order == SortOrder.Descending ? [.. sorted.Reverse()] : [.. sorted];
        }

        public event Action? Shown;

        public void Show()
        {
            Table.Items = Sorted();
            Shown?.Invoke();
        }
    }

    private static Node Playground()
    {
        var files = new Files(Enumerable.Range(0, 200).Select(id => new File(id)));
        var table = files.Table;
        table.SelectionMode = SelectionMode.Multiple;
        table.ListStyle = ListStyle.Framed;
        table.Height = 300;
        table.Grow = 1;
        var next = 200;
        var activated = "none";

        var add = new Button("Add");
        var remove = new Button("Remove selected") { IsEnabled = false };
        var scroll = new Button("Scroll to last");
        var several = new Switch("Select several") { IsChecked = true };
        var caption = Ui.Caption("");
        void Say()
        {
            remove.IsEnabled = table.SelectedItems.Count > 0;
            var by = files.By switch
            {
                Size => "Size",
                Modified => "Modified",
                _ => "Name",
            };
            caption.Text =
                $"Sorted by {by}, {files.Order}; {table.SelectedItems.Count} of {files.All.Count} selected; last activated: {activated}";
        }
        files.Shown += Say;

        add.Clicked += () =>
        {
            var file = new File(next++);
            files.All.Add(file);
            files.Show();
            table.SelectedItem = file;
            Say();
        };
        remove.Clicked += () =>
        {
            var gone = table.SelectedItems.ToHashSet();
            files.All.RemoveAll(gone.Contains);
            table.SelectedItems = [];
            files.Show();
        };
        scroll.Clicked += () =>
        {
            if (files.Sorted() is [.., var last])
                table.ScrollTo(last);
        };
        several.Toggled += on =>
            table.SelectionMode = on ? SelectionMode.Multiple : SelectionMode.Single;
        table.SelectionChanged += _ => Say();
        table.ItemActivated += f =>
        {
            activated = f.Name;
            Say();
        };
        Say();

        var section = Ui.Section(
            "Files",
            new Row(add, remove, scroll, new TextBlock("Select several"), several)
            {
                Gap = Spacing.Sm,
                AlignItems = Align.Center,
            },
            table,
            caption
        );
        section.Grow = 1;
        return section;
    }

    /// <summary>A setting only this platform has, straight on the native table view.</summary>
    private static Node PlatformOption()
    {
        var table = new Files(Enumerable.Range(0, 8).Select(id => new File(id))).Table;
        table.Height = 180;
        // Nothing is bound to its selection, so it has none, as in Rust.
        table.SelectionMode = SelectionMode.None;
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit when table.SetNativeTweak(NativeToolkit.AppKit, view =>
                {
                    if (ObjC.IsKindOf(view, "NSTableView"))
                        ObjC.SendPointer(view, "setUsesAlternatingRowBackgroundColors:", 1);
                }) => "AppKit: usesAlternatingRowBackgroundColors stripes the rows.",
            NativeToolkit.Gtk
                when Ui.GtkSetInt(table, "gtk_column_view_set_show_column_separators", 1) =>
                "GTK: show-column-separators draws a line between columns.",
            NativeToolkit.Qt
                when table.SetNativeTweak(NativeToolkit.Qt, view =>
                    QtBool(view, "alternatingRows", true)
                ) => "Qt Quick: alternatingRows stripes the rows.",
            NativeToolkit.WinUI
                when table.SetNativeTweak(NativeToolkit.WinUI, view =>
                    Ui.WinUiProperty(view, "SingleSelectionFollowsFocus", "False")
                ) =>
                "WinUI: SingleSelectionFollowsFocus off lets the arrow keys move without selecting; Space selects.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", table, Ui.Caption(about));
    }

    /// <summary>Sets a boolean QML property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> sets a real one.</summary>
    private static unsafe void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }
}
