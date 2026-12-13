using System.ComponentModel;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// A window. It shows once made, with its <see cref="Content"/>; the user's close
/// raises <see cref="Closing"/>, and unless a handler cancels it the window is
/// destroyed. The app ends when its last window goes.
/// </summary>
public unsafe partial class Window
{
    /// <summary>A window: <paramref name="size"/> is its content's, in points, and
    /// <paramref name="sizing"/> how that follows the content.</summary>
    public Window(
        string title,
        Size size,
        WindowSizing sizing = WindowSizing.Fixed,
        WindowCreateFlags flags = WindowCreateFlags.None
    )
        : base(Create(title, size, sizing, flags))
    {
        _title = title;
    }

    private static MimiNode Create(
        string title,
        Size size,
        WindowSizing sizing,
        WindowCreateFlags flags
    )
    {
        Application.VerifyAccess();
        MimiNode window;
        fixed (byte* t = Utf8.Bytes(title))
        {
            var info = new MimiWindowCreateInfo
            {
                flags = (MimiWindowCreateFlags)flags,
                title = t,
                size = size.ToNative(),
                sizing = (MimiWindowSizing)sizing,
            };
            Check(Mimi.mimiCreateWindow(Application.Instance, &info, &window));
        }
        return window;
    }

    /// <summary>What it shows. Set again, the old content is destroyed. Its sidebar
    /// and toolbar items are added beside it (<see cref="Add(Node)"/>).</summary>
    public Node? Content
    {
        get => _content is { IsDestroyed: false } ? _content : null;
        set
        {
            if (value == Content)
                return;
            Content?.Destroy();
            if (value is not null)
                InsertChild(0, value);
            _content = value;
            Changed(nameof(Content));
        }
    }
    private Node? _content;

    /// <summary>The user asked to close it: set <c>Cancel</c> to keep it open
    /// (to ask about unsaved work first, then <see cref="Close"/>).</summary>
    public event Action<CancelEventArgs>? Closing;

    /// <summary>It closed: the last thing it hears.</summary>
    public event Action? Closed
    {
        add => Destroyed += value;
        remove => Destroyed -= value;
    }

    /// <summary>Closes it now, without <see cref="Closing"/>.</summary>
    public void Close() => Destroy();

    private protected override void DispatchMore(MimiEventDataBaseHeader* e)
    {
        if (e->type != MimiStructureType.MIMI_TYPE_EVENT_DATA_WINDOW_CLOSE_REQUESTED)
            return;
        var args = new CancelEventArgs();
        Closing?.Invoke(args);
        if (!args.Cancel)
            Destroy();
    }

    /// <summary>Its content's size, in points.</summary>
    public Size Size
    {
        get
        {
            MimiExtent2Df size;
            Check(Mimi.mimiGetWindowSize(Handle, &size));
            return Size.From(size);
        }
        set => Check(Mimi.mimiSetWindowSize(Handle, value.ToNative()));
    }

    /// <summary>The least its content may be resized to.</summary>
    public Size MinSize
    {
        get => _minSize;
        set
        {
            Check(Mimi.mimiSetWindowMinSize(Handle, value.ToNative()));
            Set(ref _minSize, value);
        }
    }
    private Size _minSize;

    /// <summary>Its frame on the screen, restored (not maximized), and whether the
    /// platform says where it is (Wayland doesn't).</summary>
    public (Rect Frame, bool HasPosition) ScreenFrame
    {
        get
        {
            MimiRect2Df frame;
            MimiBool32 hasPosition;
            Check(Mimi.mimiGetWindowFrame(Handle, &frame, &hasPosition));
            return (Rect.From(frame), hasPosition);
        }
        set => Check(Mimi.mimiSetWindowFrame(Handle, value.Frame.ToNative(), value.HasPosition));
    }

    /// <summary>The screen's room for windows, where this one is.</summary>
    public Size WorkArea
    {
        get
        {
            MimiExtent2Df area;
            Check(Mimi.mimiGetWorkArea(Application.Instance, Handle, &area));
            return Size.From(area);
        }
    }

    /// <summary>The node with the keyboard focus in it, if one.</summary>
    public Node? FocusedNode
    {
        get
        {
            MimiNode focused;
            Check(Mimi.mimiGetFocusedNode(Handle, &focused));
            return FromHandle(focused);
        }
    }

    /// <summary>Brings it to the front and gives it the keys.</summary>
    public void Present() => Check(Mimi.mimiPresentWindow(Handle));

    /// <summary>Centres it on its screen, or over its owner.</summary>
    public void Center() => Check(Mimi.mimiCenterWindow(Handle));

    /// <summary>Makes it modal over <paramref name="owner"/>, as a dialog.</summary>
    public void ShowModal(Window owner, Modality modality = default) =>
        Check(Mimi.mimiSetWindowModal(Handle, owner.Handle, (MimiModality)modality));

    /// <summary>Its menu bar, where the platform gives windows one; macOS shows the
    /// app's (<see cref="Application.MenuBar"/>).</summary>
    public IReadOnlyList<MenuEntry> MenuBar
    {
        get => _menuBar;
        set
        {
            var actions = Menus.Set(
                value,
                (count, items) =>
                    Mimi.mimiSetMenuBar(Application.Instance, Handle, count, (MimiMenuItem*)items),
                "mimiSetMenuBar"
            );
            Menus.SetGlobal(this, MimiMenuTarget.MIMI_MENU_TARGET_MENU_BAR, actions);
            _menuBar = value;
        }
    }
    private IReadOnlyList<MenuEntry> _menuBar = [];

    /// <summary>Writes its content as a PNG, as shown.</summary>
    public Task CaptureAsync(string path, CancellationToken token = default) =>
        Requests.Start(
            (userData, request) =>
            {
                fixed (byte* p = Utf8.Bytes(path))
                    return Mimi.mimiCaptureWindow(Handle, p, userData, request);
            },
            static _ => true,
            token: token
        );

    /// <summary>An alert over this window: the index of the button chosen.</summary>
    public Task<int> AlertAsync(
        string title,
        string? message = null,
        AlertStyle style = AlertStyle.Info,
        IReadOnlyList<AlertButton>? buttons = null,
        CancellationToken token = default
    ) => Dialogs.AlertAsync(title, message, style, buttons, this, token);
}

public partial class Container
{
    /// <summary>A container with its children: <c>new Container(a, b) { Gap = Spacing.Md }</c>.</summary>
    public Container(params ReadOnlySpan<Node> children)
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
    private readonly Container _content = null!;

    public ScrollView(ScrollAxes axes = ScrollAxes.Vertical)
        : this(Create(axes, out var content)) => _content = new Container(content);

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
    public Container Content => _content;

    private protected override Node ChildHost => _content;

    /// <summary>Scrolls to an offset; <see cref="ScrollOffset"/> says where it is.</summary>
    public void ScrollTo(Point offset) => Check(Mimi.mimiScrollTo(Handle, offset.ToNative()));
}
