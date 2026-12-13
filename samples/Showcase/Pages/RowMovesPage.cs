// Moving rows, as mitsuami's examples/row_moves.rs:
// - Groups: repositories under groups, as SourceGit's welcome page has them.
//   Drag a repository onto a group to put it in, onto another repository to
//   put it in that one's group, or onto the empty part of the list to take it
//   out of every group. The list takes drops onto rows only.
// - Playlist: songs that reorder. Drag one between two others, or to the
//   empty part for the end. The list takes drops between rows only.
// - Select several songs and drag one to move them all.
// - Repositories in a group are indented as the platform indents a tree's
//   levels (Spacing.Indent).
// - Rows don't animate in on WinUI (RowsCreateFlags.NoRowAnimations), so a
//   moved row just takes its place.
// - Dragging isn't reachable from the keyboard or a screen reader, so Move Up
//   and Move Down move the selected songs too.

using Mitsuamia;

namespace Showcase;

internal static class RowMovesPage
{
    private static readonly string[] GroupNames = ["Work", "Personal"];

    /// <summary>The page is a row: the two lists side by side, filling the window
    /// and growing with it.</summary>
    public static Node Build(Shell shell) =>
        new Row(Groups(), Playlist())
        {
            Padding = Spacing.Xl,
            Gap = Spacing.Xl,
            AlignItems = Align.Stretch,
            Grow = 1,
        };

    private static Row Padded(Node content) =>
        new(content) { Padding = new Edges(Spacing.Xs, Spacing.Md), AlignItems = Align.Center };

    private static Column Side(string heading, params ReadOnlySpan<Node> content)
    {
        var column = Ui.Section(heading, content);
        column.Gap = Spacing.Sm;
        column.Grow = 1;
        column.Basis = 0;
        return column;
    }

    private static Node Groups()
    {
        // Each repository's group, or null.
        var repositories = new List<(string Name, string? Group)>
        {
            ("mitsuami", "Work"),
            ("sourcegit", "Work"),
            ("2ksbox", "Personal"),
            ("dotfiles", null),
        };
        string? GroupOf(string name) => repositories.Find(r => r.Name == name).Group;

        // Each group and its repositories under it, then those in none.
        IReadOnlyList<string> Rows() =>
            [
                .. GroupNames.SelectMany(g =>
                    repositories.Where(r => r.Group == g).Select(r => r.Name).Prepend(g)
                ),
                .. repositories.Where(r => r.Group is null).Select(r => r.Name),
            ];

        // A row stays while its item does, so its indent follows the data:
        // each repository's name hears when the groups change.
        Action? regrouped = null;
        Node Row(string name)
        {
            if (GroupNames.Contains(name))
                return Padded(new TextBlock(name) { FontWeight = FontWeight.Bold });
            var text = new TextBlock(name);
            void Indent() =>
                text.Margin = new Edges(
                    0,
                    0,
                    0,
                    GroupOf(name) is null ? Length.Points(0) : Spacing.Indent
                );
            Indent();
            regrouped += Indent;
            text.Destroyed += () => regrouped -= Indent;
            return Padded(text);
        }

        // Moved rows just take their new places: XAML's list view slid and
        // faded every row in again after each move.
        var list = new ListView<string>(Row, RowMoveFlags.OntoRows, RowsCreateFlags.NoRowAnimations)
        {
            Items = Rows(),
            ListStyle = ListStyle.Framed,
            Grow = 1,
        };
        var status = new TextBlock("Drag a repository onto a group.")
        {
            TextColor = SemanticColor.SecondaryLabel,
        };
        list.ItemsMoved += (names, drop, target) =>
        {
            // Onto a group: into it; onto a repository: into its group; the
            // empty part: out of every group.
            var group = drop switch
            {
                RowDrop.OntoRow when target is not null && GroupNames.Contains(target) => target,
                RowDrop.OntoRow when target is not null => GroupOf(target),
                _ => null,
            };
            var moved = names.Where(n => !GroupNames.Contains(n)).ToList();
            for (var i = 0; i < repositories.Count; i++)
                if (moved.Contains(repositories[i].Name))
                    repositories[i] = (repositories[i].Name, group);
            status.Text = $"Moved {string.Join(", ", moved)} to {group ?? "no group"}";
            list.Items = Rows();
            regrouped?.Invoke();
        };
        return Side("Groups", list, status);
    }

    private static Node Playlist()
    {
        var songs = new List<string> { "Intro", "Blue Train", "So What", "Naima", "Take Five" };
        var list = new ListView<string>(
            song => Padded(new TextBlock(song)),
            RowMoveFlags.BetweenRows,
            RowsCreateFlags.NoRowAnimations
        )
        {
            Items = [.. songs],
            SelectionMode = SelectionMode.Multiple,
            ListStyle = ListStyle.Framed,
            Grow = 1,
        };
        var up = new Button("Move Up") { IsEnabled = false };
        var down = new Button("Move Down") { IsEnabled = false };
        void Show()
        {
            list.Items = [.. songs];
            up.IsEnabled = down.IsEnabled = list.SelectedItems.Count > 0;
        }

        // The dragged songs, in the order they're given, go before the one
        // they're dropped before, or at the end.
        list.ItemsMoved += (moving, drop, target) =>
        {
            songs.RemoveAll(moving.Contains);
            var at = drop != RowDrop.AtEnd && target is not null ? songs.IndexOf(target) : -1;
            songs.InsertRange(at < 0 ? songs.Count : at, moving);
            Show();
        };
        list.SelectionChanged += _ => Show();

        // The keyboard's way: the selected songs one step up or down.
        void Step(bool downwards)
        {
            var chosen = list.SelectedItems;
            var order = Enumerable.Range(0, songs.Count).Where(i => chosen.Contains(songs[i]));
            foreach (var i in downwards ? order.Reverse().ToList() : order.ToList())
            {
                var j = downwards ? i + 1 : i - 1;
                if (j >= 0 && j < songs.Count && !chosen.Contains(songs[j]))
                    (songs[i], songs[j]) = (songs[j], songs[i]);
            }
            Show();
        }
        up.Clicked += () => Step(false);
        down.Clicked += () => Step(true);

        return Side("Playlist", list, new Row(up, down) { Gap = Spacing.Sm });
    }
}
