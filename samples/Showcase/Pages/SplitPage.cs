// Split, as mitsuami's examples/split.rs: a Git client's window, the branches
// beside the history, and the history over a commit's details, each split by
// the platform's divider.
// - Drag a divider: the label under the branches follows it.
// - The branches are at least 160 wide and the history 200: the divider stops
//   there.
// - "Reset" puts the sidebar back at 220, which isn't reported as a move.
// - "Hide Branches" hides the sidebar: its pane collapses with the divider,
//   and the history fills the window. Shown again, it comes back at the width
//   it had.
// - The branches are a sidebar pane (IsSidebarPane): on Windows, under tabs in
//   the title bar, it's on the layer WinUI puts navigation on. Elsewhere it's
//   as it was.
// - The history pane is a scroll view: dragged smaller than its content, it
//   scrolls. A pane is cut at its divider on every platform; what doesn't fit
//   scrolls only if the app puts it in a scroll view (or a list).

using Mitsuamia;

namespace Showcase;

internal static class SplitPage
{
    private static TextBlock Secondary(string text) =>
        new(text) { TextColor = SemanticColor.SecondaryLabel };

    /// <summary>The split fills the page, at least as tall as the window has room
    /// for, as the Rust page's does.</summary>
    public static Node Build(Shell shell)
    {
        var outer = new SplitView { Value = 220, Grow = 1 };
        var width = Secondary("220 wide");
        void ShowWidth(double value) => width.Text = $"{value:F0} wide";
        outer.NumberChanged += ShowWidth;
        var reset = new Button("Reset");
        reset.Clicked += () =>
        {
            outer.Value = 220;
            ShowWidth(220);
        };
        var branches = new Column(
            new TextBlock("LOCAL BRANCHES")
            {
                TextStyle = TextStyle.Caption,
                TextColor = SemanticColor.SecondaryLabel,
            },
            new TextBlock("main"),
            new TextBlock("feature/split"),
            width,
            reset
        )
        {
            IsSidebarPane = true,
            Padding = 12,
            Gap = 6,
            MinWidth = 160,
        };

        var toggle = new Button("Hide Branches");
        toggle.Clicked += () =>
        {
            branches.IsHidden = !branches.IsHidden;
            toggle.Label = branches.IsHidden ? "Show Branches" : "Hide Branches";
        };
        var history = new ScrollView(
            new Column(
                new Row(toggle),
                new TextBlock("Add splits"),
                new TextBlock("Colour buttons' and toggle buttons' icons"),
                new TextBlock("Send every node's first frame")
            )
            {
                Padding = 12,
                Gap = 6,
            }
        )
        {
            MinHeight = 80,
        };
        var details = new Column(Secondary("Commit 54b9153")) { Padding = 12, MinHeight = 80 };
        var inner = new SplitView
        {
            Orientation = Orientation.Vertical,
            Value = 260,
            MinWidth = 200,
        };
        inner.Add(history, details);
        outer.Add(branches, inner);
        return outer;
    }
}
