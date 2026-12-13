// Measurements, as mitsuami's examples/measurements.rs (its content()). Resize
// the window and watch the layout adapt:
// - a media query: the window's content size. Below 640 wide, the sidebar
//   moves above the content. The page stands for the Rust page's window: it's
//   measured itself, as tall as the showcase's window and as wide as the room
//   beside the sidebar;
// - a container query: the panel's size. Its cards go in as many columns as
//   it has room for, whatever the window's width, so they change when the
//   sidebar moves too.

using Mitsuamia;
using Container = Mitsuamia.Container;

namespace Showcase;

internal static class MeasurementsPage
{
    private const int Cards = 6;

    public static Node Build(Shell shell)
    {
        var windowText = Ui.Caption("");

        // A column beside the content, or a row above it.
        var sidebar = new Column
        {
            Gap = Spacing.Sm,
            AlignItems = Align.Start,
            Shrink = 0,
        };
        foreach (var name in new[] { "Inbox", "Drafts", "Sent", "Archive" })
            sidebar.Add(new Button(name));

        var panelText = Ui.Caption("");
        var cards = new Row { Wrap = true };
        var cardNodes = new Column[Cards];
        for (var i = 0; i < Cards; i++)
        {
            cardNodes[i] = new Column(
                new TextBlock($"Card {i + 1}"),
                new ProgressBar { Label = "Progress", Value = (i + 1) / (double)Cards }
            )
            {
                Gap = Spacing.Xs,
                Padding = Spacing.Sm,
            };
            cards.Add(cardNodes[i]);
        }
        // No wider than the room left, whatever its cards' width.
        var panel = new Column(Ui.Heading("Panel"), panelText, cards)
        {
            Gap = Spacing.Sm,
            Grow = 1,
            MinWidth = 0,
        };
        var layout = new Container(sidebar, panel) { Gap = Spacing.Lg };

        var wide = false;
        void SetWide(bool value)
        {
            wide = value;
            layout.Direction = wide ? LayoutDirection.Row : LayoutDirection.Column;
            sidebar.Direction = wide ? LayoutDirection.Column : LayoutDirection.Row;
            sidebar.Width = wide ? 160 : Length.Auto;
        }
        SetWide(true);

        // As tall as the window, as the Rust page's window.
        var page = Ui.Page(windowText, layout);
        page.Gap = Spacing.Lg;
        page.Grow = 1;
        // The page's size, as the Rust page's window's.
        page.SizeChanged += size =>
        {
            // Not laid out yet, or no longer.
            if (size.Width <= 0)
                return;
            if (size.Width >= 640 != wide)
                SetWide(size.Width >= 640);
            var where = wide ? "sidebar beside" : "sidebar above";
            windowText.Text = $"Window {size.Width:F0} × {size.Height:F0}: {where}";
        };

        var columns = 0;
        panel.SizeChanged += size =>
        {
            // Not laid out yet, or no longer: it's 0 wide before its first
            // layout, and once more as it goes.
            if (size.Width <= 0)
                return;
            var now =
                size.Width >= 480 ? 3
                : size.Width >= 300 ? 2
                : 1;
            if (now != columns)
            {
                columns = now;
                foreach (var card in cardNodes)
                    card.Width = Length.Percent(100f / columns);
            }
            panelText.Text = $"{size.Width:F0} wide: {columns} columns";
        };
        return page;
    }
}
