// The sidebar's Containers.

using System.Globalization;
using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] Containers =
    [
        new("Group", "Total Annihilation (1997)", p =>
        {
            // Headings off: the boxes stay, their titles go. A group is named by
            // its title.
            bool Titled() => p.Window.ByRole(A11yRole.Group, "CD drive").Count == 1;
            Expect.True(Titled(), "the CD drive's group has its title");
            p.Role(A11yRole.Switch, "Show headings").Activate();
            Expect.False(Titled(), "the CD drive's group has its title");
            p.Role(A11yRole.Switch, "Show headings").Activate();
            Expect.True(Titled(), "the CD drive's group has its title again");
            var memory = p.Label("Memory");
            memory.StepUp();
            Expect.Equal("80", memory.AccessibleValueRead());
            var sound = p.Role(A11yRole.Checkbox, "Start with sound");
            sound.Activate();
            Expect.True(sound.AccessibleState().IsChecked, "sound is on");
            return Task.CompletedTask;
        }),
        new("Grid", "A form", p =>
        {
            var name = p.Label("Name");
            name.Enter("Ada");
            Expect.Equal("Ada", name.AccessibleValueRead());
            var role = p.Label("Role");
            role.Enter("Owner");
            Expect.Equal("Owner", role.AccessibleValueRead());
            // The tile takes more columns as the slider moves: its card widens.
            var tile = p.Text("Widened").Parent!;
            var narrow = tile.AccessibleState().Frame.Width;
            p.Label("Columns the first tile takes").StepUp();
            Expect.True(
                tile.AccessibleState().Frame.Width > narrow * 1.5,
                "the tile is about two columns wide"
            );
            return Task.CompletedTask;
        }),
        new("Separator", "Between groups", p =>
        {
            // The bar turns from a row to a column.
            var (back, forward) = (p.Button("Back"), p.Button("Forward"));
            Expect.Equal(back.AccessibleState().Frame.Y, forward.AccessibleState().Frame.Y);
            p.Role(A11yRole.Switch, "Buttons in a column").Activate();
            Expect.True(
                forward.AccessibleState().Frame.Y > back.AccessibleState().Frame.Y,
                "Forward under Back"
            );
            return Task.CompletedTask;
        }),
        new("List", "Styles", async p =>
        {
            const string None = "last activated: none";
            p.Says($"0 of 20 selected; {None}");
            await Built(p, A11yRole.ListItem, "Row 3");
            p.Role(A11yRole.ListItem, "Row 3").SelectRow();
            p.Says($"1 of 20 selected; {None}");
            p.Button("Remove selected").Activate();
            p.Says($"0 of 19 selected; {None}");
            Expect.False(p.Has("Row 3"), "Row 3 is still there");
            p.Button("Add").Activate();
            p.Says($"0 of 20 selected; {None}");
            // As a double-click or Return does.
            p.Role(A11yRole.ListItem, "Row 2").Activate();
            p.Says("0 of 20 selected; last activated: Row 2");
            // The row added last is far down: it's built once scrolled to. AppKit
            // builds rows ahead of those it shows, and in this short list that's all.
            if (Application.Toolkit != Toolkit.AppKit)
                Expect.False(p.Has("Row 21"), "Row 21 is built before it shows");
            p.Button("Scroll to last").Activate();
            await Built(p, A11yRole.ListItem, "Row 21");
            var several = p.Role(A11yRole.Switch, "Select several");
            several.Activate();
            Expect.False(several.AccessibleState().IsChecked, "selecting several");
        }),
        new("Moving rows", "Playlist", async p =>
        {
            var lists = p.Window.ByRole(A11yRole.List).OfType<ListView<string>>().ToArray();
            var (groups, playlist) = (lists[0], lists[1]);
            await Built(p, A11yRole.ListItem, "dotfiles");
            // Onto a group: into it.
            groups.MoveRows(["dotfiles"], RowDrop.OntoRow, "Personal");
            p.Says("Moved dotfiles to Personal");
            // Onto a repository: into its group.
            groups.MoveRows(["2ksbox"], RowDrop.OntoRow, "mitsuami");
            p.Says("Moved 2ksbox to Work");
            // The empty part: out of every group.
            groups.MoveRows(["mitsuami"], RowDrop.AtEnd);
            p.Says("Moved mitsuami to no group");

            float Y(string song) => p.Role(A11yRole.ListItem, song).AccessibleState().Frame.Y;
            playlist.MoveRows(["Take Five"], RowDrop.BeforeRow, "Intro");
            await Page.Until(() => Y("Take Five") < Y("Intro"), "Take Five first");
            playlist.MoveRows(["Intro"], RowDrop.AtEnd);
            await Page.Until(() => Y("Intro") > Y("Naima"), "Intro last");
            // The keyboard's way: Move Up the selected song.
            Expect.False(p.Button("Move Up").AccessibleState().IsEnabled, "Move Up enabled");
            p.Role(A11yRole.ListItem, "Naima").SelectRow();
            p.Button("Move Up").Activate();
            await Page.Until(() => Y("Naima") < Y("So What"), "Naima before So What");
        }),
        // The caption: the section's heading, "Files", is also the sidebar's.
        new(
            "Table",
            "Sorted by Name, Ascending; 0 of 200 selected; last activated: none",
            async p =>
            {
                string Says(string sort, int selected, int of, string activated = "none") =>
                    $"Sorted by {sort}; {selected} of {of} selected; last activated: {activated}";
                var table = p.Window.ByRole(A11yRole.Table)[0];
                table.PressHeader(1);
                p.Says(Says("Name, Descending", 0, 200));
                table.PressHeader(2);
                p.Says(Says("Size, Ascending", 0, 200));
                // Kind isn't sortable: the extension refuses a press on its header
                // (FEATURE_UNSUPPORTED), so that step is left out.
                // The smallest file comes first; both tables have it.
                const string first = "File 0.txt 300 bytes Plain Text Today";
                // This table's: WinUI builds its rows again after the sort, a turn
                // later, and the other table's is there all along.
                Node? First() =>
                    p.Window.ByRole(A11yRole.Row, first).FirstOrDefault(r => r.Parent == table);
                await Page.Until(() => First() is not null, "the smallest file's row");
                var row = First()!;
                row.SelectRow();
                p.Says(Says("Size, Ascending", 1, 200));
                row.Activate();
                p.Says(Says("Size, Ascending", 1, 200, "File 0.txt"));
                p.Button("Remove selected").Activate();
                p.Says(Says("Size, Ascending", 0, 199, "File 0.txt"));
                // A file added is selected.
                p.Button("Add").Activate();
                p.Says(Says("Size, Ascending", 1, 200, "File 0.txt"));
                // By name, the added file is last: built once scrolled to.
                table.PressHeader(1);
                // Its size is written as the user's region writes numbers.
                var added = string.Create(
                    CultureInfo.CurrentCulture,
                    $"File 200.txt {3.9:F1} MB Plain Text Today"
                );
                Expect.False(p.Has(added), "the added file is built before it shows");
                p.Button("Scroll to last").Activate();
                await Built(p, A11yRole.Row, added);
            }
        ),
        new("Tree", "Styles", async p =>
        {
            static string Says(int open, string selected, string activated = "none") =>
                $"{open} open; selected: {selected}; last activated: {activated}. Drag rows onto a folder, or between rows.";
            // The playground's rows come after both styles' trees.
            Node Row(string name) => p.Window.ByRole(A11yRole.TreeItem, name)[^1];
            p.Says(Says(0, "nothing"));
            await Built(p, A11yRole.TreeItem, "fast remote");
            var add = p.Button("Add a file to the folder");
            Expect.False(add.AccessibleState().IsEnabled, "Add enabled");
            Row("docs").ExpandRow();
            p.Says(Says(1, "nothing"));
            await Built(p, A11yRole.TreeItem, "guide.md");
            Row("docs").SelectRow();
            p.Says(Says(1, "docs"));
            add.Activate();
            await Built(p, A11yRole.TreeItem, "new 1.txt");
            Row("new 1.txt").Activate();
            p.Says(Says(1, "docs", "docs/new 1.txt"));
            // A remote folder is read as it opens.
            Row("fast remote").ExpandRow();
            await Built(p, A11yRole.TreeItem, "report 1.pdf");
            p.Button("Close all").Activate();
            p.Says(Says(0, "docs", "docs/new 1.txt"));
            p.Button("Open all").Activate();
            // Its deepest rows are past the tree's bottom: Kirigami builds them only
            // once scrolled to.
            p.Window.ByRole(A11yRole.Tree)[^1].ScrollBy(0, 1000);
            await Built(p, A11yRole.TreeItem, "button.rs");
            // Dragging rows is left out: MoveRows takes the tree's items, and
            // they're of the page's own type.
        }),
        new("Scroll view", "Axes", async p =>
        {
            // The playground's view: the one with 40 rows.
            Node? view = p.Text("Row 40");
            while (view is not ScrollView)
                view = view!.Parent;
            p.Says("Scrolled to 0");
            view.ScrollBy(0, 100);
            await Page.Until(() => !p.Has("Scrolled to 0"), "the offset to move");
            // Without scroll bars it still scrolls.
            p.Role(A11yRole.Switch, "Scroll bars").Activate();
            var before = Offset(p);
            view.ScrollBy(0, 100);
            await Page.Until(() => Offset(p) != before, "the offset to move again");
        }),
        new("Split", "LOCAL BRANCHES", p =>
        {
            // The divider, as the user drags it: the outer split's value.
            var split = p.Button("Reset").Parent!.Parent!;
            split.Enter("300");
            p.Says("300 wide");
            p.Button("Reset").Activate();
            p.Says("220 wide");
            p.Button("Hide Branches").Activate();
            Expect.False(p.Has("main"), "the branches show");
            p.Button("Show Branches").Activate();
            p.Says("main");
            return Task.CompletedTask;
        }),
        new("Tabs", "Next tab", p =>
        {
            var tabs = p.Window.ByRole(A11yRole.Tab)[0];
            p.Says("Showing General");
            // A name typed stays while another tab is shown.
            p.Label("Untitled").Enter("Ada");
            tabs.Enter("Appearance");
            p.Says("Showing Appearance");
            p.Role(A11yRole.Switch, "Dark mode").Activate();
            tabs.Enter("General");
            Expect.Equal("Ada", p.Label("Untitled").AccessibleValueRead());
            // From the app's side.
            p.Button("Next tab").Activate();
            p.Says("Showing Appearance");
            Expect.True(
                p.Role(A11yRole.Switch, "Dark mode").AccessibleState().IsChecked,
                "dark mode is on"
            );
            p.Button("Next tab").Activate();
            p.Says("Showing Advanced");
            // The other way to show tabs, and back: the page shown stays. Only
            // GNOME and KDE have two ways, so the page asks only there.
            if (OperatingSystem.IsLinux())
            {
                var style = p.Role(A11yRole.ComboBox, "Tabs");
                style.Enter("Tab bar");
                p.Says("Showing Advanced");
                style.Enter("Navigation tabs");
            }
            p.Role(A11yRole.Switch, "Icons").Activate();
            return Task.CompletedTask;
        }),
        new("Document tabs", "Tabs", async p =>
        {
            var tabs = p.Window.ByRole(A11yRole.TabList).OfType<DocumentTabs>().Single();
            var note = p.Label("Note");
            Expect.Equal("Milk\nEggs\nBread\n", note.AccessibleValueRead());
            tabs.Enter("Ideas");
            Expect.Equal("A notepad with tabs.\n", note.AccessibleValueRead());
            // Typed in, the note's tab is marked, and keeps the text.
            note.Enter("A notepad with tabs, typed in.\n");
            await Page.Until(() => HasTab(p, "• Ideas"), "Ideas marked as changed");
            tabs.Enter("Groceries");
            tabs.Enter("• Ideas");
            Expect.Equal("A notepad with tabs, typed in.\n", note.AccessibleValueRead());
            // A note with changes asks first, then goes.
            tabs.CloseTab(1);
            await Page.Until(() => HasTab(p, "Ideas (close again to discard)"), "Ideas to ask");
            tabs.CloseTab(1);
            await Page.Until(() => !HasTab(p, "Ideas (close again to discard)"), "Ideas to go");
            Expect.True(HasTab(p, "Todo"), "Todo is open");
            // A note without changes goes at once.
            tabs.CloseTab(0);
            await Page.Until(() => !HasTab(p, "Groceries"), "Groceries to go");
            Expect.Equal("Write the docs.\n", note.AccessibleValueRead());
            // Another place for the tabs, and back.
            var style = p.Role(A11yRole.ComboBox, "Tabs");
            style.Enter("A strip");
            Expect.Equal("A strip", style.AccessibleValueRead());
            style.Enter("The platform's place");
        }),
        new("Measurements", "Panel", async p =>
        {
            Task Says(string end, string what) =>
                Page.Until(() => AnyText(p, t => t.EndsWith(end, StringComparison.Ordinal)), what);
            await Says(": sidebar beside", "the sidebar beside");
            await Says(" wide: 3 columns", "three columns");
            // A narrower window: the sidebar moves above the content.
            var size = p.Window.Size;
            p.Window.Size = new Size(size.Width - 300, size.Height);
            try
            {
                await Says(": sidebar above", "the sidebar above");
            }
            finally
            {
                p.Window.Size = size;
            }
            await Says(": sidebar beside", "the sidebar beside again");
        }),
    ];

    /// <summary>Whether a document tab has that title: tabs aren't nodes, the query
    /// finds their strip.</summary>
    private static bool HasTab(Page p, string title) =>
        p.Window.ByRole(A11yRole.Tab, title).Count > 0;

    /// <summary>The scroll view playground's offset, as its caption says it.</summary>
    private static string? Offset(Page p) =>
        p
            .Window.ByRole(A11yRole.StaticText)
            .Select(t => t.AccessibleNameRead())
            .FirstOrDefault(t => t.StartsWith("Scrolled to ", StringComparison.Ordinal));

    /// <summary>Whether a text on the page is so: for one that says a size.</summary>
    private static bool AnyText(Page p, Func<string, bool> match) =>
        p.Window.ByRole(A11yRole.StaticText).Any(t => match(t.AccessibleNameRead()));

    /// <summary>Waits for a row the platform builds as it shows it.</summary>
    private static Task Built(Page p, A11yRole role, string name) =>
        Page.Until(() => p.Window.ByRole(role, name).Count > 0, $"the row \"{name}\"");
}
