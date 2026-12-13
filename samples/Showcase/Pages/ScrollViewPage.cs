// Scroll view, as mitsuami's examples/scroll_view.rs:
// - scroll views along each axis: a vertical list of rows, a horizontal
//   strip, and a grid that scrolls both ways;
// - a playground: hide the scroll bars (it still scrolls), and watch the
//   offset as it scrolls;
// - a raw platform setting, through the platform's native tweak: classic
//   scroll bars on GTK, a bezel border on AppKit, a wheel notch of one line
//   on Kirigami, no scroll inertia on WinUI. Scroll bars are the one option
//   every platform shares: the rest is each one's own.

using Mitsuamia;
using Mitsuamia.Interop;
using Container = Mitsuamia.Container;

namespace Showcase;

internal static class ScrollViewPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    private static Column Rows(int count)
    {
        var column = new Column { Gap = Spacing.Xs };
        for (var i = 1; i <= count; i++)
            column.Add(new TextBlock($"Row {i}"));
        return column;
    }

    /// <summary>A scroll view of <paramref name="count"/> rows.</summary>
    private static ScrollView RowsView(int count, float width, float height)
    {
        var view = new ScrollView(Rows(count)) { Height = height };
        if (width > 0)
            view.Width = width;
        return view;
    }

    /// <summary>A tile for the horizontal and two-way scroll views.</summary>
    private static Column Tile(string label) =>
        new(new TextBlock(label))
        {
            Width = 72,
            Height = 48,
            JustifyContent = Justify.Center,
            AlignItems = Align.Center,
        };

    private static Node Gallery()
    {
        var strip = new Row { Gap = Spacing.Sm, AlignItems = Align.Center };
        for (var i = 1; i <= 12; i++)
            strip.Add(Tile($"{i}"));
        var horizontal = new ScrollView(ScrollAxes.Horizontal) { Height = 56 };
        horizontal.Add(strip);

        var grid = new Container
        {
            GridColumns = [.. Enumerable.Repeat<Track>(72, 8)],
            Gap = Spacing.Sm,
        };
        for (var i = 0; i < 48; i++)
            grid.Add(Tile($"{i / 8 + 1},{i % 8 + 1}"));
        var both = new ScrollView(ScrollAxes.Both) { Height = 120 };
        both.Add(grid);

        return Ui.Section(
            "Axes",
            new Row(
                new Column(Ui.Caption("Vertical"), RowsView(20, 160, 120)) { Gap = Spacing.Sm },
                // Without a least width of 0, the column is as wide as the
                // widest content in it (as in CSS), and the scroll views in it
                // with it: they'd have nothing to scroll.
                new Column(Ui.Caption("Horizontal"), horizontal, Ui.Caption("Both"), both)
                {
                    Gap = Spacing.Sm,
                    Grow = 1,
                    MinWidth = 0,
                }
            )
            {
                Gap = Spacing.Lg,
                AlignItems = Align.Start,
            }
        );
    }

    /// <summary>One scroll view, its scroll bars to turn off, and its offset.</summary>
    private static Node Playground()
    {
        var bars = new Switch("Scroll bars") { IsChecked = true };
        var offset = Ui.Caption("Scrolled to 0");
        var view = RowsView(40, 0, 120);
        bars.Toggled += on => view.ShowsScrollBars = on;
        view.Scrolled += p => offset.Text = $"Scrolled to {p.Y:F0}";
        return Ui.Section("Try it", Ui.Row(new TextBlock("Scroll bars"), bars, offset), view);
    }

    /// <summary>A setting only this platform has, straight on the native scroll view.</summary>
    private static Node PlatformOption()
    {
        var tweaked = RowsView(20, 160, 120);
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSBezelBorder.
                    view => ObjC.SendPointer(view, "setBorderType:", 2)
                ) => "AppKit: borderType bezel draws a sunken border around the scroll view.",
            NativeToolkit.Gtk
                when Ui.GtkSetInt(tweaked, "gtk_scrolled_window_set_overlay_scrolling", 0) =>
                "GTK: overlay-scrolling off gives classic scroll bars, beside the content and always shown.",
            NativeToolkit.Qt when tweaked.SetNativeTweak(NativeToolkit.Qt, OneLine) =>
                "Kirigami: WheelHandler's verticalStepSize sets how far a wheel notch scrolls: one line here, instead of the system's three.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, view =>
                    Ui.WinUiProperty(view, "ScrollViewer.IsScrollInertiaEnabled", "False")
                ) =>
                "WinUI: IsScrollInertiaEnabled off stops a touch or touchpad scroll as soon as you let go.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new Row(RowsView(20, 160, 120), tweaked) { Gap = Spacing.Lg },
            Ui.Caption(about)
        );
    }

    /// <summary>The desktop style's Kirigami.WheelHandler, the one object with
    /// this property, scrolls a line a notch.</summary>
    private static unsafe void OneLine(nint view)
    {
        void* wheel = null;
        fixed (byte* property = Utf8.Bytes("scrollFlickableTarget"))
        fixed (byte* value = Utf8.Bytes("true"))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiFindQtObjectROP((void*)view, property, value, &wheel),
                "mimiFindQtObjectROP"
            );
        if (wheel != null)
            Ui.QtReal((nint)wheel, "verticalStepSize", 20);
    }
}
