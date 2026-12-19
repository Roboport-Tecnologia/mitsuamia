using Mitsuamia.Interop;

namespace Mitsuamia;

public partial class Container
{
    /// <summary>A container with its children: <c>new Container(a, b) { Gap = Spacing.Md }</c>.</summary>
    public Container(params ReadOnlySpan<Node> children)
        : this() => Add(children);
}

public partial class Fragment
{
    /// <summary>Nodes laid out as its parent's own children, with no box of their own:
    /// a group to add, move or take away at once, as a view's control flow makes
    /// them.</summary>
    public Fragment(params ReadOnlySpan<Node> children)
        : this() => Add(children);
}

/// <summary>A container that lays its children out down.</summary>
public class Column : Container
{
    public Column() { }

    /// <summary>A column with its children: <c>new Column(a, b) { Gap = Spacing.Md }</c>.</summary>
    public Column(params ReadOnlySpan<Node> children) => Add(children);
}

/// <summary>A container that lays its children out across, by the text's direction.</summary>
public class Row : Container
{
    public Row() => Direction = LayoutDirection.Row;

    /// <summary>A row with its children: <c>new Row(a, b) { JustifyContent = Justify.End }</c>.</summary>
    public Row(params ReadOnlySpan<Node> children)
        : this() => Add(children);
}

public partial class Group
{
    /// <summary>A group with its title and children.</summary>
    public Group(string title, params ReadOnlySpan<Node> children)
        : this(title) => Add(children);
}

/// <summary>A view that scrolls what's added to it.</summary>
public unsafe partial class ScrollView
{
    // Null for a scroll view adopted from the raw layer, whose content the C API
    // doesn't give.
    private readonly Container? _content;

    public ScrollView(ScrollAxes axes = ScrollAxes.Vertical)
        : this(Create(axes, out var content))
    {
        _content = new Container(content);
        // Its child, as the library has it: what's in it is in the scroll view's
        // window, and goes with it.
        Took(_content);
    }

    /// <summary>A scroll view with what it scrolls.</summary>
    public ScrollView(params ReadOnlySpan<Node> children)
        : this() => Add(children);

    private static MimiNode Create(ScrollAxes axes, out MimiNode content)
    {
        Application.VerifyAccess();
        MimiNode view,
            inner;
        var info = new MimiScrollViewCreateInfo { axes = (MimiScrollAxes)axes };
        Check(Mimi.mimiCreateScrollView(Application.Instance, &info, &view, &inner));
        content = inner;
        return view;
    }

    /// <summary>The container that scrolls: lay out what's in it here.</summary>
    public Container Content =>
        _content
        ?? throw new InvalidOperationException(
            "A scroll view adopted from the raw layer has no Content here: add to its content's node."
        );

    private protected override Node ChildHost => Content;

    /// <summary>Scrolls to an offset; <see cref="ScrollOffset"/> says where it is.</summary>
    public void ScrollTo(Point offset) => Check(Mimi.mimiScrollTo(Handle, offset.ToNative()));
}
