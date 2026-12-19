using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// A control the app draws: <c>draw</c> paints it on a <see cref="Canvas"/> whenever
/// the platform needs a frame (its size or the look changed, or <see cref="Redraw"/>).
/// Its role, label and value for assistive technology are any node's
/// (<see cref="Node.AccessibleRole"/>…); the actions it takes come as
/// <see cref="AccessibilityAction"/>.
/// </summary>
public sealed unsafe partial class DrawnView
{
    private readonly Action<Canvas, Size> _draw = null!;

    public DrawnView(
        Size size,
        Action<Canvas, Size> draw,
        DrawnActionFlags actions = DrawnActionFlags.None
    )
        : this(Create(size, actions)) => _draw = draw;

    private static MimiNode Create(Size size, DrawnActionFlags actions)
    {
        Application.VerifyAccess();
        var info = new MimiDrawnCreateInfo
        {
            size = size.ToNative(),
            actionFlags = (MimiDrawnActionFlags)actions,
            pfnDraw = &Draw,
        };
        MimiNode node;
        Check(Mimi.mimiCreateDrawn(Application.Instance, &info, &node));
        return node;
    }

    /// <summary>Its natural size, which its layout may change.</summary>
    public Size NaturalSize
    {
        set => Check(Mimi.mimiSetDrawnSize(Handle, value.ToNative()));
    }

    /// <summary>Asks for a new frame: what it draws changed.</summary>
    public void Redraw() => Check(Mimi.mimiRedraw(Handle));

    [System.Runtime.InteropServices.UnmanagedCallersOnly(
        CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)]
    )]
    private static void Draw(MimiNode node, MimiCanvas canvas, MimiExtent2Df size, void* userData)
    {
        try
        {
            if (FromHandle(node) is DrawnView view)
                view._draw(new Canvas(canvas), Size.From(size));
        }
        catch (Exception e)
        {
            Application.Fail(e);
        }
    }
}

/// <summary>A drawn view's canvas while it draws: valid only in its draw callback.</summary>
public readonly unsafe ref struct Canvas
{
    private readonly MimiCanvas _canvas;

    internal Canvas(MimiCanvas canvas) => _canvas = canvas;

    /// <summary>Fills a rectangle, its corners rounded <paramref name="cornerRadius"/>.</summary>
    public void FillRect(Rect rect, Color color, float cornerRadius = 0) =>
        Rect(rect, color, cornerRadius, 0);

    /// <summary>Outlines a rectangle, <paramref name="width"/> wide.</summary>
    public void StrokeRect(Rect rect, Color color, float width = 1, float cornerRadius = 0) =>
        Rect(rect, color, cornerRadius, width);

    public void FillEllipse(Rect bounds, Color color) => Ellipse(bounds, color, 0);

    public void StrokeEllipse(Rect bounds, Color color, float width = 1) =>
        Ellipse(bounds, color, width);

    public void FillPath(VectorPath path, Color color) => DrawPath(path, color, 0);

    public void StrokePath(VectorPath path, Color color, float width = 1) =>
        DrawPath(path, color, width);

    private void Rect(Rect rect, Color color, float cornerRadius, float stroke)
    {
        var r = rect.ToNative();
        MitsuamiException.Check(
            Mimi.mimiCanvasDrawRect(_canvas, &r, cornerRadius, color.ToNative(), stroke),
            "mimiCanvasDrawRect"
        );
    }

    private void Ellipse(Rect bounds, Color color, float stroke)
    {
        var r = bounds.ToNative();
        MitsuamiException.Check(
            Mimi.mimiCanvasDrawEllipse(_canvas, &r, color.ToNative(), stroke),
            "mimiCanvasDrawEllipse"
        );
    }

    private void DrawPath(VectorPath path, Color color, float stroke)
    {
        // Its own list, not a copy per draw: the call reads it and keeps nothing.
        var elements = path.Elements;
        fixed (MimiPathElement* e = elements)
            MitsuamiException.Check(
                Mimi.mimiCanvasDrawPath(
                    _canvas,
                    (uint)elements.Length,
                    e,
                    color.ToNative(),
                    stroke
                ),
                "mimiCanvasDrawPath"
            );
    }
}

/// <summary>A path to draw: lines and curves, in the view's points.</summary>
public sealed class VectorPath
{
    private readonly List<MimiPathElement> _elements = [];

    internal ReadOnlySpan<MimiPathElement> Elements =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_elements);

    public VectorPath MoveTo(float x, float y) =>
        Add(MimiPathVerb.MIMI_PATH_VERB_MOVE_TO, new(x, y));

    public VectorPath LineTo(float x, float y) =>
        Add(MimiPathVerb.MIMI_PATH_VERB_LINE_TO, new(x, y));

    /// <summary>A cubic Bézier: two control points, then its end.</summary>
    public VectorPath CubicTo(Point control1, Point control2, Point end) =>
        Add(MimiPathVerb.MIMI_PATH_VERB_CUBIC_TO, control1, control2, end);

    public VectorPath Close() => Add(MimiPathVerb.MIMI_PATH_VERB_CLOSE);

    private VectorPath Add(
        MimiPathVerb verb,
        Point a = default,
        Point b = default,
        Point c = default
    )
    {
        var element = new MimiPathElement { verb = verb };
        element.points[0] = a.ToNative();
        element.points[1] = b.ToNative();
        element.points[2] = c.ToNative();
        _elements.Add(element);
        return this;
    }
}
