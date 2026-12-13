// Grid, as mitsuami's examples/grid.rs:
// - a form: labels in a column as wide as the widest, fields taking the rest,
//   each pair on its own row;
// - cells placed by line and span: a heading across the whole grid, a tile
//   two rows tall, a tile placed from the end;
// - a playground: widen a tile across one to three columns, and the others
//   flow around it.
//
// A grid is the core's layout, not a native control: it looks and lays out
// the same on every platform, and has no platform option.

using Mitsuamia;
using Container = Mitsuamia.Container;

namespace Showcase;

internal static class GridPage
{
    public static Node Build(Shell shell) => Ui.Page(Form(), Placed(), Playground());

    /// <summary>Labels and fields: the first column as wide as its widest label, the
    /// second the rest.</summary>
    private static Node Form()
    {
        static TextBlock Label(string text) => new(text) { AlignSelf = Align.Center };
        var grid = new Container(
            Label("Name"),
            new TextInput { AccessibleName = "Name" },
            Label("Email address"),
            new TextInput { AccessibleName = "Email address" },
            Label("Role"),
            new Select { Label = "Role", Options = ["Reader", "Editor", "Owner"] }
        )
        {
            GridColumns = [Length.MaxContent, Track.Fr(1)],
            Gap = Spacing.Sm,
        };
        return Ui.Section("A form", grid);
    }

    /// <summary>A tile, the platform's own card, named for where it goes.</summary>
    private static Group Tile(
        string text,
        GridPlacement row = default,
        GridPlacement column = default
    )
    {
        var tile = new Group { GridRow = row, GridColumn = column };
        tile.Add(new TextBlock(text));
        return tile;
    }

    /// <summary>Cells placed by line and span: lines count from 1, and from the end
    /// when negative; a span is how many tracks a cell takes.</summary>
    private static Node Placed()
    {
        var grid = new Container(
            Tile("Across all three columns", column: GridPlacement.Spanning(0, 3)),
            Tile("Two rows tall", row: GridPlacement.Spanning(0, 2)),
            Tile("Next in the flow"),
            Tile("In the last column", column: -2),
            Tile("Under it, in the flow")
        )
        {
            GridColumns = [Track.Fr(1), Track.Fr(1), Track.Fr(1)],
            GridRows = [Length.MaxContent, 60, 60],
            Gap = Spacing.Sm,
        };
        return Ui.Section("Placed by line and span", grid);
    }

    /// <summary>A tile widened across one to three columns, the others flowing
    /// around.</summary>
    private static Node Playground()
    {
        var span = new Slider { Label = "Columns the first tile takes" };
        span.SetRange(1, 3, 1);
        span.Value = 1;
        var widened = Tile("Widened", column: GridPlacement.Spanning(0, 1));
        span.NumberChanged += value => widened.GridColumn = GridPlacement.Spanning(0, (uint)value);
        var grid = new Container(widened, Tile("Two"), Tile("Three"), Tile("Four"), Tile("Five"))
        {
            GridColumns = [Track.Fr(1), Track.Fr(1), Track.Fr(1)],
            Gap = Spacing.Sm,
        };
        return Ui.Section("Try it", span, grid);
    }
}
