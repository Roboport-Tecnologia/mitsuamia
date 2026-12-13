// Document tabs, as mitsuami's examples/document_tabs.rs (its notepad()): a
// notepad with a tab for each open note, and one text area that shows the
// chosen note, as a terminal draws its sessions on one surface: the tabs have
// no pages.
// - Pick a tab: the area shows its note. Type in it, pick another and come
//   back: the note kept what was typed.
// - Close a tab with its close button (or a middle click, where the platform
//   has one): a note with changes asks first, here by marking its tab, and
//   goes on the second close.
// - Drag a tab to another place: the notes' order follows.
// - The new-tab button opens an empty note, and chooses it.
// - "Tabs" picks where they show: the platform's place, a strip above the
//   area everywhere, the window's, or the title's row.
// - In a title bar, WinUI puts the tabs on Mica Alt, as File Explorer has
//   them.
// - A raw platform setting, through the platform's native tweak: on WinUI,
//   "Chosen tab in the content's colour" merges theme resources into the
//   TabView, giving the chosen tab and the strip Mica's solid colour, as
//   Terminal's takes its terminal's. The tabs are made again to change it,
//   as Rust makes them again. Colours are each platform's own.

using Mitsuamia;
using Mitsuamia.Interop;
using TextArea = Mitsuamia.TextArea;

namespace Showcase;

internal static class DocumentTabsPage
{
    private sealed class Note(int id, string name, string text)
    {
        public int Id { get; } = id;
        public string Name { get; } = name;
        public string Text { get; set; } = text;

        /// <summary>Changed since it was opened.</summary>
        public bool Edited { get; set; }

        /// <summary>Asked to close once with changes: the next close goes.</summary>
        public bool Asked { get; set; }

        /// <summary>Its tab's title: marked while it has changes, as editors mark them.</summary>
        public string Title =>
            Asked ? $"{Name} (close again to discard)"
            : Edited ? $"• {Name}"
            : Name;
    }

    private static readonly string[] Styles =
    [
        "The platform's place",
        "A strip",
        "The window's",
        "The title's row",
    ];

    public static Node Build(Shell shell)
    {
        var notes = new List<Note>
        {
            new(1, "Groceries", "Milk\nEggs\nBread\n"),
            new(2, "Ideas", "A notepad with tabs.\n"),
            new(3, "Todo", "Write the docs.\n"),
        };
        var current = 0;
        var next = 4;
        var style = DocumentTabsStyle.Automatic;

        // No gap after the tabs: where they're the window's, they take no
        // room here.
        var page = new Column { Grow = 1 };
        var area = new TextArea { AccessibleName = "Note", Grow = 1 };
        var empty = new TextBlock("No notes open: the new-tab button opens one.");
        DocumentTabs tabs = null!;

        void Show()
        {
            tabs.TabTitles = [.. notes.Select(n => n.Title)];
            if (current >= notes.Count && notes.Count > 0)
                current = notes.Count - 1;
            tabs.SelectedIndex = notes.Count > 0 ? current : -1;
            area.IsHidden = notes.Count == 0;
            empty.IsHidden = notes.Count != 0;
            if (notes.Count > 0)
                area.Text = notes[current].Text;
        }

        // The tabs, first in the page: made again when their tweak changes, as
        // tweaks apply as a node is made.
        void MakeTabs(bool tweaked)
        {
            tabs?.Destroy();
            tabs = new DocumentTabs
            {
                CanCloseTabs = true,
                CanReorderTabs = true,
                ShowsNewTabButton = true,
                DocumentTabsStyle = style,
            };
            tabs.SelectionChanged += i =>
            {
                current = i;
                Show();
            };
            tabs.TabCloseRequested += i =>
            {
                if (i >= notes.Count)
                    return;
                var note = notes[i];
                if (note.Edited && !note.Asked)
                    note.Asked = true;
                else
                {
                    notes.RemoveAt(i);
                    if (current > i)
                        current--;
                }
                Show();
            };
            tabs.TabMoved += (from, to) =>
            {
                if (from >= notes.Count || to >= notes.Count)
                    return;
                var chosen = notes[current];
                var note = notes[from];
                notes.RemoveAt(from);
                notes.Insert(to, note);
                current = notes.IndexOf(chosen);
                Show();
            };
            tabs.NewTabRequested += () =>
            {
                notes.Add(new Note(next, $"Untitled {next - 3}", ""));
                next++;
                current = notes.Count - 1;
                Show();
            };
            if (tweaked)
                InContentColour(tabs);
            page.Insert(0, tabs);
        }

        MakeTabs(false);
        area.TextChanged += typed =>
        {
            if (current >= notes.Count)
                return;
            var note = notes[current];
            if (note.Text == typed)
                return;
            note.Text = typed;
            var was = note.Edited && !note.Asked;
            note.Edited = true;
            note.Asked = false;
            if (!was)
                Show();
        };

        var styleSelect = new Select
        {
            Label = "Tabs",
            Options = Styles,
            SelectedIndex = 0,
        };
        styleSelect.SelectionChanged += i =>
        {
            style = (DocumentTabsStyle)i;
            tabs.DocumentTabsStyle = style;
        };
        var row = Ui.Row(new TextBlock("Tabs"), styleSelect);
        var body = new Column(area, empty, row) { Gap = Spacing.Md, Grow = 1 };
        if (Ui.Toolkit == NativeToolkit.WinUI)
        {
            const string chosen = "Chosen tab in the content's colour";
            var tweak = new Switch(chosen);
            var about = Ui.Caption(
                "WinUI: the chosen tab and the title bar in the window's background, as Terminal's tab takes its terminal's colour."
            );
            about.IsHidden = true;
            tweak.Toggled += on =>
            {
                MakeTabs(on);
                Show();
                about.IsHidden = !on;
            };
            row.Add(
                new Row(new TextBlock(chosen), tweak)
                {
                    Gap = Spacing.Sm,
                    AlignItems = Align.Center,
                }
            );
            body.Add(about);
        }
        page.Add(body);
        Show();
        return page;
    }

    /// <summary>The chosen tab's and the strip's theme resources in Mica's solid
    /// colour (an inactive window's background), light and dark, on WinUI. The
    /// others keep theirs.</summary>
    private static void InContentColour(DocumentTabs tabs)
    {
        const string selected =
            "<StaticResource x:Key=\"TabViewItemHeaderBackgroundSelected\" ResourceKey=\"SolidBackgroundFillColorBaseBrush\"/>"
            + "<StaticResource x:Key=\"TabViewBackground\" ResourceKey=\"SolidBackgroundFillColorBaseBrush\"/>";
        const string colours =
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" "
            + "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">"
            + "<ResourceDictionary.ThemeDictionaries>"
            + "<ResourceDictionary x:Key=\"Default\">"
            + selected
            + "</ResourceDictionary>"
            + "<ResourceDictionary x:Key=\"Light\">"
            + selected
            + "</ResourceDictionary>"
            + "</ResourceDictionary.ThemeDictionaries>"
            + "</ResourceDictionary>";
        // A tweak runs again after each property change: merge once.
        nint merged = 0;
        tabs.SetNativeTweak(NativeToolkit.WinUI, view =>
        {
            if (view == merged)
                return;
            WinUiMergeResources(view, colours);
            merged = view;
        });
    }

    /// <summary>Merges a XAML resource dictionary into an element's resources.</summary>
    private static unsafe void WinUiMergeResources(nint element, string xaml)
    {
        fixed (byte* x = Utf8.Bytes(xaml))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiMergeWinUiResourcesROP((void*)element, x),
                "mimiMergeWinUiResourcesROP"
            );
    }
}
