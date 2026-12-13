// List, as mitsuami's examples/list.rs:
// - the two styles: edge to edge, as in a sidebar or a window's main content,
//   and framed, as inside a form;
// - a playground: add and remove rows, select one or several (a switch
//   changes the selection mode), activate one (double-click or Return), and
//   scroll to the last;
// - a raw platform setting, through the platform's native tweak: GTK's
//   separators between rows, AppKit's alternating row colours, Qt Quick's
//   keyNavigationWraps, WinUI's SingleSelectionFollowsFocus off.

using System.Collections.ObjectModel;
using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class ListPage
{
    private static readonly string[] Fruit =
    [
        "Apple",
        "Banana",
        "Cherry",
        "Date",
        "Elderberry",
        "Fig",
        "Grape",
        "Honeydew",
        "Kiwi",
        "Lemon",
        "Mango",
        "Nectarine",
    ];

    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A row's content, padded as the Rust page's rows are.</summary>
    private static Row RowOf(string text) =>
        new(new TextBlock(text))
        {
            Padding = new Edges(Spacing.Xs, Spacing.Md),
            AlignItems = Align.Center,
        };

    private static ListView<string> FruitList(ListStyle style) =>
        new(RowOf)
        {
            Items = Fruit,
            ListStyle = style,
            Height = 140,
        };

    private static Node Styled(string caption, ListStyle style)
    {
        // Nothing is bound to its selection, so it has none, as in Rust.
        var list = FruitList(style);
        list.SelectionMode = SelectionMode.None;
        list.Grow = 1;
        return new Column(Ui.Caption(caption), list) { Gap = Spacing.Sm, Grow = 1 };
    }

    private static Node Gallery() =>
        Ui.Section(
            "Styles",
            new Row(Styled("Plain", ListStyle.Plain), Styled("Framed", ListStyle.Framed))
            {
                Gap = Spacing.Lg,
            }
        );

    /// <summary>A list of numbered rows to add to, select in, remove from and scroll.</summary>
    private static Node Playground()
    {
        var rows = new ObservableCollection<int>(Enumerable.Range(1, 20));
        var next = 21;
        var activated = "none";
        var list = new ListView<int>(n => RowOf($"Row {n}"))
        {
            Items = rows,
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Height = 160,
        };
        var add = new Button("Add");
        var remove = new Button("Remove selected") { IsEnabled = false };
        var scroll = new Button("Scroll to last");
        var several = new Switch("Select several") { IsChecked = true };
        var caption = Ui.Caption("");
        void Show()
        {
            remove.IsEnabled = list.SelectedItems.Count > 0;
            caption.Text =
                $"{list.SelectedItems.Count} of {rows.Count} selected; last activated: {activated}";
        }

        add.Clicked += () =>
        {
            rows.Add(next++);
            Show();
        };
        remove.Clicked += () =>
        {
            foreach (var n in list.SelectedItems.ToArray())
                rows.Remove(n);
            list.SelectedItems = [];
            Show();
        };
        scroll.Clicked += () =>
        {
            if (rows.Count > 0)
                list.ScrollTo(rows[^1]);
        };
        several.Toggled += on =>
            list.SelectionMode = on ? SelectionMode.Multiple : SelectionMode.Single;
        list.SelectionChanged += _ => Show();
        list.ItemActivated += n =>
        {
            activated = $"Row {n}";
            Show();
        };
        Show();
        return Ui.Section(
            "Try it",
            new Row(add, remove, scroll) { Gap = Spacing.Sm },
            Ui.Row(new TextBlock("Select several"), several),
            list,
            caption
        );
    }

    /// <summary>A setting only this platform has, straight on the native list view.</summary>
    private static Node PlatformOption()
    {
        // Its selection is bound in Rust: one row at a time.
        var list = FruitList(ListStyle.Framed);
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit when list.SetNativeTweak(NativeToolkit.AppKit, view =>
                {
                    if (ObjC.IsKindOf(view, "NSTableView"))
                        ObjC.SendPointer(view, "setUsesAlternatingRowBackgroundColors:", 1);
                }) => "AppKit: usesAlternatingRowBackgroundColors stripes the rows.",
            NativeToolkit.Gtk when Ui.GtkSetInt(list, "gtk_list_view_set_show_separators", 1) =>
                "GTK: show-separators draws a line between rows.",
            NativeToolkit.Qt
                when list.SetNativeTweak(NativeToolkit.Qt, view =>
                    QtBool(view, "keyNavigationWraps", true)
                ) =>
                "Qt Quick: keyNavigationWraps moves from the last row to the first with the arrow keys, and back.",
            NativeToolkit.WinUI
                when list.SetNativeTweak(NativeToolkit.WinUI, view =>
                    Ui.WinUiProperty(view, "SingleSelectionFollowsFocus", "False")
                ) =>
                "WinUI: SingleSelectionFollowsFocus off lets the arrow keys move without selecting; Space selects.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", list, Ui.Caption(about));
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
