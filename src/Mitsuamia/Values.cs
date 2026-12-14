using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>A length: points (from a number), one of the platform's spacings
/// (from a <see cref="Spacing"/>), a percentage, a grid's fraction, or auto.</summary>
public readonly record struct Length(LengthUnit Unit, float Value)
{
    /// <summary>What the layout works out: the default.</summary>
    public static Length Auto => default;

    /// <summary>As long as its content at its widest.</summary>
    public static Length MaxContent => new(LengthUnit.MaxContent, 0);

    /// <summary>As short as its content can be (its longest word, for text): a grid
    /// track's only, as both its least and its most.</summary>
    public static Length MinContent => new(LengthUnit.MinContent, 0);

    /// <summary>A percentage of its window's content: its width, its height, the
    /// shorter of the two, the longer.</summary>
    public static Length Vw(float percent) => new(LengthUnit.Vw, percent);

    /// <inheritdoc cref="Vw"/>
    public static Length Vh(float percent) => new(LengthUnit.Vh, percent);

    /// <inheritdoc cref="Vw"/>
    public static Length Vmin(float percent) => new(LengthUnit.Vmin, percent);

    /// <inheritdoc cref="Vw"/>
    public static Length Vmax(float percent) => new(LengthUnit.Vmax, percent);

    public static Length Points(float points) => new(LengthUnit.Points, points);

    public static Length Percent(float percent) => new(LengthUnit.Percent, percent);

    /// <summary>A fraction of a grid's free space.</summary>
    public static Length Fr(float fraction) => new(LengthUnit.Fr, fraction);

    /// <summary>In the text's font size.</summary>
    public static Length Em(float em) => new(LengthUnit.Em, em);

    /// <summary>In the platform's body font size.</summary>
    public static Length Rem(float rem) => new(LengthUnit.Rem, rem);

    public static implicit operator Length(float points) => Points(points);

    public static implicit operator Length(double points) => Points((float)points);

    public static implicit operator Length(int points) => Points(points);

    public static implicit operator Length(Spacing spacing) =>
        new(LengthUnit.Spacing, (float)spacing);

    internal MimiLength ToNative() => new() { unit = (MimiLengthUnit)Unit, value = Value };

    internal static Length From(MimiLength l) => new((LengthUnit)l.unit, l.value);

    public override string ToString() =>
        Unit switch
        {
            LengthUnit.Auto => "auto",
            LengthUnit.Points => $"{Value}pt",
            LengthUnit.Spacing => ((Spacing)(int)Value).ToString(),
            LengthUnit.Percent => $"{Value}%",
            LengthUnit.Fr => $"{Value}fr",
            LengthUnit.MaxContent => "max-content",
            LengthUnit.MinContent => "min-content",
            LengthUnit.Vw => $"{Value}vw",
            LengthUnit.Vh => $"{Value}vh",
            LengthUnit.Vmin => $"{Value}vmin",
            LengthUnit.Vmax => $"{Value}vmax",
            _ => $"{Value}{Unit}",
        };
}

/// <summary>A box's sides, by where text starts and ends, so they follow its
/// direction. A single length is every side's.</summary>
public readonly record struct Edges(Length Top, Length End, Length Bottom, Length Start)
{
    /// <summary>The same on every side.</summary>
    public Edges(Length all)
        : this(all, all, all, all) { }

    /// <summary>Top and bottom, then start and end.</summary>
    public Edges(Length vertical, Length horizontal)
        : this(vertical, horizontal, vertical, horizontal) { }

    public static implicit operator Edges(Length all) => new(all);

    public static implicit operator Edges(float points) => new(points);

    public static implicit operator Edges(double points) => new(points);

    public static implicit operator Edges(int points) => new(points);

    public static implicit operator Edges(Spacing spacing) => new(spacing);

    internal MimiEdges ToNative() =>
        new()
        {
            top = Top.ToNative(),
            end = End.ToNative(),
            bottom = Bottom.ToNative(),
            start = Start.ToNative(),
        };

    internal static Edges From(MimiEdges e) =>
        new(Length.From(e.top), Length.From(e.end), Length.From(e.bottom), Length.From(e.start));
}

/// <summary>Where a grid's child goes along one axis, as CSS's <c>grid-row</c> and
/// <c>grid-column</c>: from line <paramref name="Start"/> (1 is the first; a negative one
/// counts from the end; 0: where the grid's flow puts it), across <paramref name="Span"/>
/// tracks (0: one). A number is its line: <c>GridColumn = 2</c>.</summary>
public readonly record struct GridPlacement(int Start, uint Span = 1)
{
    /// <summary>Line <paramref name="line"/>, one track.</summary>
    public static implicit operator GridPlacement(int line) => new(line);

    /// <summary>From line <paramref name="start"/> across <paramref name="span"/> tracks.</summary>
    public static GridPlacement Spanning(int start, uint span) => new(start, span);

    public static explicit operator MimiGridPlacement(GridPlacement placement) =>
        new() { start = placement.Start, span = placement.Span };

    public static explicit operator GridPlacement(MimiGridPlacement placement) =>
        new(placement.start, placement.span);
}

/// <summary>A grid's row or column: between its least and its most. A single
/// length is both.</summary>
public readonly record struct Track(Length Min, Length Max)
{
    public static implicit operator Track(Length length) => new(length, length);

    public static implicit operator Track(int points) => new(points, points);

    public static implicit operator Track(float points) => new(points, points);

    /// <summary>A fraction of the free space, never under its content.</summary>
    public static Track Fr(float fraction) => new(Length.Auto, Length.Fr(fraction));

    internal static Track From(MimiTrack track) =>
        new(Length.From(track.min), Length.From(track.max));

    internal static MimiTrack[] ToNative(IReadOnlyList<Track> tracks)
    {
        var result = new MimiTrack[tracks.Count];
        for (var i = 0; i < result.Length; i++)
            result[i] = new MimiTrack
            {
                min = tracks[i].Min.ToNative(),
                max = tracks[i].Max.ToNative(),
            };
        return result;
    }
}

/// <summary>A colour: one of the platform's, which follow dark mode and the
/// accent, or a fixed one.</summary>
public readonly record struct Color(SemanticColor Semantic, byte R, byte G, byte B, byte A)
{
    public static Color FromRgb(byte r, byte g, byte b, byte a = 255) => new(default, r, g, b, a);

    /// <summary>From <c>#rgb</c>, <c>#rrggbb</c> or <c>#rrggbbaa</c>.</summary>
    public static Color FromHex(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 3)
            h = string.Concat(h.Select(c => $"{c}{c}"));
        var v = Convert.FromHexString(h.Length == 6 ? h + "ff" : h);
        return FromRgb(v[0], v[1], v[2], v[3]);
    }

    public static implicit operator Color(SemanticColor semantic) => new(semantic, 0, 0, 0, 0);

    internal MimiColor ToNative() =>
        new()
        {
            semantic = (MimiSemanticColor)Semantic,
            r = R,
            g = G,
            b = B,
            a = A,
        };

    internal static Color From(MimiColor c) => new((SemanticColor)c.semantic, c.r, c.g, c.b, c.a);
}

/// <summary>A position, in points.</summary>
public readonly record struct Point(float X, float Y)
{
    internal MimiOffset2Df ToNative() => new() { x = X, y = Y };

    internal static Point From(MimiOffset2Df o) => new(o.x, o.y);
}

/// <summary>A size, in points.</summary>
public readonly record struct Size(float Width, float Height)
{
    internal MimiExtent2Df ToNative() => new() { width = Width, height = Height };

    internal static Size From(MimiExtent2Df e) => new(e.width, e.height);
}

/// <summary>A rectangle, in points.</summary>
public readonly record struct Rect(float X, float Y, float Width, float Height)
{
    public Rect(Point position, Size size)
        : this(position.X, position.Y, size.Width, size.Height) { }

    public Point Position => new(X, Y);
    public Size Size => new(Width, Height);

    internal MimiRect2Df ToNative() =>
        new() { offset = Position.ToNative(), extent = Size.ToNative() };

    internal static Rect From(MimiRect2Df r) =>
        new(r.offset.x, r.offset.y, r.extent.width, r.extent.height);
}

/// <summary>A GPU surface's size in pixels, and its pixels to the point.</summary>
public readonly record struct SurfaceSize(int Width, int Height, float Scale)
{
    internal static SurfaceSize From(MimiSurfaceSize s) =>
        new((int)s.width, (int)s.height, s.scale);
}
