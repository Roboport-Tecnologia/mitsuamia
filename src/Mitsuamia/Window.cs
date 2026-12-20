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
        : base(Create(title, size, sizing, flags)) { }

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
        // Not once it's destroyed, or taken out (Detach).
        get => _content is { IsDestroyed: false } c && c.Parent == this ? c : null;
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
            var titles = new Dictionary<string, uint>();
            var actions = Menus.SetBar(
                value,
                (count, items) =>
                    Mimi.mimiSetMenuBar(Application.Instance, Handle, count, (MimiMenuItem*)items),
                titles
            );
            Menus.SetGlobal(this, MimiMenuTarget.MIMI_MENU_TARGET_MENU_BAR, actions, titles);
            _menuBar = value;
        }
    }
    private IReadOnlyList<MenuEntry> _menuBar = [];

    private protected override void OnDestroying() => Menus.Forget(this);

    /// <summary>Writes its content as a PNG, as shown.</summary>
    public Task CaptureAsync(string path, CancellationToken token = default) =>
        Requests.Start(
            (userData, request) =>
            {
                fixed (byte* p = Utf8.PathBytes(path))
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
