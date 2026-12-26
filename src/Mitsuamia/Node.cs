using System.Buffers;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// A node of mitsuami's tree: a widget or a window. A node is made in no tree
/// and shows once it's added to one in a window. Kinds that hold children take
/// them as a collection does (<c>column.Add(button)</c>, <c>new Column(a, b)</c>). The tree owns
/// it: it lives, its handlers too, until it's destroyed, by <see cref="Destroy"/>,
/// with its parent or with the app, and then <see cref="Destroyed"/> comes.
/// </summary>
/// <remarks>
/// Properties read back what was last set, or what the user changed where an
/// event reports it (a field's text, a checkbox's state); the C API has no
/// getters. Every node raises <see cref="PropertyChanged"/>, so nodes bind as
/// view models do. A call the library refuses throws a
/// <see cref="MitsuamiException"/> that says why.
/// </remarks>
public abstract unsafe partial class Node : INotifyPropertyChanged
{
    /// <summary>The nodes alive, by handle: events find their node here, and it
    /// keeps them, and their handlers, alive as long as the tree has them.</summary>
    private static readonly Dictionary<ulong, Node> Live = [];

    private protected Node(MimiNode handle)
    {
        Handle = handle;
        Live[handle.Value] = this;
    }

    /// <summary>The C API's handle, for <c>Mitsuamia.Interop</c> calls.</summary>
    public MimiNode Handle { get; }

    /// <summary>Whether it was destroyed: every call on it fails now.</summary>
    public bool IsDestroyed
    {
        get =>
            _destroyed
            // The library's answer: it counts a node gone with a window the user or
            // the platform closed, before its NODE_DESTROYED reaches this layer.
            // Asked on the app's thread only: elsewhere it answers false.
            || (Application.IsUiThread && !Mimi.mimiIsNodeValid(Handle));
        private set => _destroyed = value;
    }
    private bool _destroyed;

    // The tree is the library's: parents and children are read from it, so they
    // are in its order (content, then toolbar items, then a sidebar) and hold what
    // its own calls placed (a scroll view's content, an extension's parts).

    /// <summary>The node it's in, or null while it's in no tree.</summary>
    public Node? Parent
    {
        get
        {
            if (IsDestroyed)
                return null;
            MimiNode parent;
            Check(Mimi.mimiGetParent(Handle, &parent));
            return parent.IsNull ? null : Adopt(parent);
        }
    }

    /// <summary>The nodes in it, in order.</summary>
    public IReadOnlyList<Node> Children =>
        IsDestroyed ? [] : Array.ConvertAll(ChildHandles(Handle), Adopt);

    /// <summary>A node's children's handles, by the two-call idiom.</summary>
    private static MimiNode[] ChildHandles(MimiNode node)
    {
        while (true)
        {
            uint count;
            Check(Mimi.mimiEnumerateChildren(node, 0, &count, null));
            var children = new MimiNode[count];
            fixed (MimiNode* c = children)
            {
                var result = Mimi.mimiEnumerateChildren(node, count, &count, c);
                // Children came between the calls: ask again.
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                Check(result);
            }
            return count == children.Length ? children : children[..(int)count];
        }
    }

    /// <summary>The window it's in, if it's in one.</summary>
    public Window? Window
    {
        get
        {
            for (var n = this; n is not null; n = n.Parent)
                if (n is Window w)
                    return w;
            return null;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>It's gone: the last thing it hears.</summary>
    public event Action? Destroyed;

    /// <summary>The node behind a handle, if it's alive.</summary>
    public static Node? FromHandle(MimiNode handle) => Live.GetValueOrDefault(handle.Value);

    /// <summary>The node children are added to: a scroll view's content, for one.</summary>
    private protected virtual Node ChildHost => this;

    // Children, for the kinds that hold them (the generated Add, Insert, Clear).

    private protected void AddChild(Node child)
    {
        var host = ChildHost;
        if (host != this)
        {
            host.AddChild(child);
            return;
        }
        var handle = child.Handle;
        Check(Mimi.mimiAppendChildren(Handle, 1, &handle));
    }

    private protected void InsertChild(int index, Node child)
    {
        var host = ChildHost;
        if (host != this)
        {
            host.InsertChild(index, child);
            return;
        }
        Check(Mimi.mimiInsertChild(Handle, child.Handle, (uint)index));
    }

    private protected void SetChildrenCore(ReadOnlySpan<Node> children)
    {
        var host = ChildHost;
        if (host != this)
        {
            host.SetChildrenCore(children);
            return;
        }
        var handles = new MimiNode[children.Length];
        for (var i = 0; i < handles.Length; i++)
            handles[i] = children[i].Handle;
        fixed (MimiNode* h = handles)
            Check(Mimi.mimiSetChildren(Handle, (uint)handles.Length, h));
    }

    private protected void ClearChildren()
    {
        // From the last: the library takes each out without moving the others.
        var children = ChildHost.Children;
        for (var i = children.Count - 1; i >= 0; i--)
            children[i].Destroy();
    }

    private protected void DetachCore() => Check(Mimi.mimiDetachNode(Handle));

    /// <summary>Destroys it, and everything in it. It's out of the tree when this
    /// returns; each node's <see cref="Destroyed"/> comes after. One gone already
    /// (with a window the user closed) is left as it is.</summary>
    public void Destroy()
    {
        if (IsDestroyed)
            return;
        // What goes with it, read while it's there: each says so at once, though
        // its Destroyed comes later.
        var going = new List<Node>();
        Subtree(Handle, going);
        Check(Mimi.mimiDestroyNode(Handle));
        foreach (var node in going)
            node.IsDestroyed = true;
    }

    /// <summary>The nodes of this layer's in a subtree, through the library's nodes
    /// too (a list's rows).</summary>
    private static void Subtree(MimiNode handle, List<Node> into)
    {
        if (FromHandle(handle) is { } node)
            into.Add(node);
        foreach (var child in ChildHandles(handle))
            Subtree(child, into);
    }

    private protected IEnumerator<Node> EnumerateChildren() =>
        ((IEnumerable<Node>)ChildHost.Children).GetEnumerator();

    private protected Point ScrollOffsetCore
    {
        get
        {
            MimiOffset2Df offset;
            Check(Mimi.mimiGetScrollOffset(Handle, &offset));
            return Point.From(offset);
        }
    }

    private protected Rect VisibleRectCore
    {
        get
        {
            MimiRect2Df rect;
            Check(Mimi.mimiGetVisibleRect(Handle, &rect));
            return Rect.From(rect);
        }
    }

    /// <summary>Gives it the keyboard focus.</summary>
    public void Focus() => Check(Mimi.mimiFocusNode(Handle));

    /// <summary>Scrolls the scroll views it's in until it shows.</summary>
    public void ScrollIntoView() => Check(Mimi.mimiScrollIntoView(Handle));

    /// <summary>Where it was laid out, in points from its parent's top left (in a
    /// scroll view, its content's; in a tab view, its page's), as of the last turn.
    /// <see cref="VisibleRect"/> says where it shows in its window.</summary>
    public Rect Frame
    {
        get
        {
            MimiRect2Df frame;
            Check(Mimi.mimiGetNodeFrame(Handle, &frame));
            return Rect.From(frame);
        }
    }

    /// <summary>A name for the library's messages, which then say which node.</summary>
    public string? DebugName
    {
        get => _debugName;
        set
        {
            fixed (byte* name = Utf8.Bytes(value))
                Check(Mimi.mimiSetNodeDebugName(Handle, name));
            _debugName = value;
        }
    }
    private string? _debugName;

    /// <summary>What it is to assistive technology, for a control made of others.</summary>
    public A11yRole AccessibleRole
    {
        get => _accessibleRole;
        set
        {
            Check(Mimi.mimiSetA11yRole(Handle, (MimiA11yRole)value));
            Set(ref _accessibleRole, value);
        }
    }
    private A11yRole _accessibleRole;

    /// <summary>The node whose text names this one to assistive technology.</summary>
    public Node? AccessibleLabelledBy
    {
        get => _labelledBy;
        set
        {
            Check(Mimi.mimiSetA11yLabelledBy(Handle, value?.Handle ?? default));
            Set(ref _labelledBy, value);
        }
    }
    private Node? _labelledBy;

    /// <summary>Moves it ahead in the Tab order: nodes with an index come first, lowest
    /// first, then the rest in tree order; -1 puts it back among them.</summary>
    public int TabIndex
    {
        get => _tabIndex;
        set
        {
            Check(Mimi.mimiSetTabIndex(Handle, value));
            Set(ref _tabIndex, value);
        }
    }
    private int _tabIndex = -1;

    public override string ToString() =>
        _debugName is null
            ? $"{GetType().Name}({Handle.Value})"
            : $"{GetType().Name}({_debugName})";

    // ── For the generated classes ───────────────────────────────────────────

    private protected static MimiNode CreateNode(MimiNodeKind kind, string? text, bool path = false)
    {
        Application.VerifyAccess();
        MimiNode node;
        // A path (a file icon's) is in the platform's encoding, as SetPath's.
        fixed (byte* t = path ? Utf8.PathBytes(text) : Utf8.Bytes(text))
        {
            var info = new MimiNodeCreateInfo { kind = kind, text = t };
            Check(Mimi.mimiCreateNode(Application.Instance, &info, &node));
        }
        return node;
    }

    private protected static void Check(
        MimiResult result,
        [CallerMemberName] string? caller = null
    ) => MitsuamiException.Check(result, caller);

    /// <summary>A text property that's a path: in the platform's encoding.</summary>
    private protected void SetPath(MimiTextProperty property, string? value)
    {
        fixed (byte* v = Utf8.PathBytes(value))
            Check(Mimi.mimiSetTextProperty(Handle, property, v));
    }

    private protected void SetText(MimiTextProperty property, string? value)
    {
        fixed (byte* v = Utf8.Bytes(value))
            Check(Mimi.mimiSetTextProperty(Handle, property, v));
    }

    private protected void SetBool(MimiBoolProperty property, bool value) =>
        Check(Mimi.mimiSetBoolProperty(Handle, property, value));

    private protected void SetNumber(MimiNumberProperty property, double value) =>
        Check(Mimi.mimiSetNumberProperty(Handle, property, value));

    private protected void SetEnum(MimiEnumProperty property, int value) =>
        Check(Mimi.mimiSetEnumProperty(Handle, property, value));

    private protected void SetColor(MimiColorProperty property, Color value) =>
        Check(Mimi.mimiSetColorProperty(Handle, property, value.ToNative()));

    private protected void SetIndex(MimiIndexProperty property, int value) =>
        Check(Mimi.mimiSetIndexProperty(Handle, property, value));

    private protected void SetStrings(MimiStringsProperty property, IReadOnlyList<string>? values)
    {
        using var strings = new Utf8Array(values ?? []);
        Check(Mimi.mimiSetStringsProperty(Handle, property, (uint)strings.Count, strings.Pointer));
    }

    // The getters, one per setter: what the node holds, as the platform shows it.
    // The scalar ones also say whether the node has a value of its own; without
    // one it shows the property's default.

    private protected string GetText(MimiTextProperty property) => ReadText(property, path: false);

    private protected string GetPath(MimiTextProperty property) => ReadText(property, path: true);

    /// <summary>Whether anything listens to its changes: a setter reads the value it
    /// replaces only to say whether it changed, which the library already knows
    /// for itself (an equal value it skips).</summary>
    private protected bool Listened => PropertyChanged is not null;

    // Strings by the two-call idiom: the size, then the bytes, NUL included; one
    // that changed between the calls (too small a buffer) is asked for again. A
    // short one is read on the stack.
    private const int StackString = 256;

    private string ReadText(MimiTextProperty property, bool path)
    {
        var small = stackalloc byte[StackString];
        while (true)
        {
            uint count;
            Check(Mimi.mimiGetTextProperty(Handle, property, 0, &count, null));
            if (count == 0)
                return "";
            var rented = count > StackString ? ArrayPool<byte>.Shared.Rent((int)count) : null;
            try
            {
                fixed (byte* pooled = rented)
                {
                    var buffer = rented is null ? small : pooled;
                    var result = Mimi.mimiGetTextProperty(Handle, property, count, &count, buffer);
                    if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                        continue;
                    Check(result);
                    return path ? Utf8.ReadPath(buffer) : Utf8.Read(buffer);
                }
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    /// <summary>How many strings a strings property has.</summary>
    private uint StringCount(MimiStringsProperty property)
    {
        uint count,
            length;
        Check(
            Mimi.mimiGetStringsProperty(Handle, property, uint.MaxValue, &count, 0, &length, null)
        );
        return count;
    }

    private string ReadString(MimiStringsProperty property, uint index)
    {
        var small = stackalloc byte[StackString];
        while (true)
        {
            uint values,
                count;
            Check(Mimi.mimiGetStringsProperty(Handle, property, index, &values, 0, &count, null));
            if (count == 0)
                return "";
            var rented = count > StackString ? ArrayPool<byte>.Shared.Rent((int)count) : null;
            try
            {
                fixed (byte* pooled = rented)
                {
                    var buffer = rented is null ? small : pooled;
                    var result = Mimi.mimiGetStringsProperty(
                        Handle,
                        property,
                        index,
                        &values,
                        count,
                        &count,
                        buffer
                    );
                    if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                        continue;
                    Check(result);
                    return Utf8.Read(buffer);
                }
            }
            finally
            {
                if (rented is not null)
                    ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }

    private protected bool OwnBool(MimiBoolProperty property, out bool value)
    {
        MimiBool32 set,
            v;
        Check(Mimi.mimiGetBoolProperty(Handle, property, &set, &v));
        value = v;
        return set;
    }

    private protected bool OwnNumber(MimiNumberProperty property, out double value)
    {
        MimiBool32 set;
        double v;
        Check(Mimi.mimiGetNumberProperty(Handle, property, &set, &v));
        value = v;
        return set;
    }

    private protected bool OwnEnum(MimiEnumProperty property, out int value)
    {
        MimiBool32 set;
        int v;
        Check(Mimi.mimiGetEnumProperty(Handle, property, &set, &v));
        value = v;
        return set;
    }

    private protected bool OwnColor(MimiColorProperty property, out Color value)
    {
        MimiBool32 set;
        MimiColor v;
        Check(Mimi.mimiGetColorProperty(Handle, property, &set, &v));
        value = Color.From(v);
        return set;
    }

    private protected bool OwnIndex(MimiIndexProperty property, out int value)
    {
        MimiBool32 set;
        int v;
        Check(Mimi.mimiGetIndexProperty(Handle, property, &set, &v));
        value = v;
        return set;
    }

    private protected bool GetBool(MimiBoolProperty property)
    {
        OwnBool(property, out var v);
        return v;
    }

    private protected double GetNumber(MimiNumberProperty property)
    {
        OwnNumber(property, out var v);
        return v;
    }

    private protected int GetEnum(MimiEnumProperty property)
    {
        OwnEnum(property, out var v);
        return v;
    }

    private protected Color GetColor(MimiColorProperty property)
    {
        OwnColor(property, out var v);
        return v;
    }

    private protected int GetIndex(MimiIndexProperty property)
    {
        OwnIndex(property, out var v);
        return v;
    }

    private protected IReadOnlyList<string> GetStrings(MimiStringsProperty property)
    {
        var values = new string[StringCount(property)];
        for (uint i = 0; i < values.Length; i++)
            values[i] = ReadString(property, i);
        return values;
    }

    /// <summary>Whether a strings property holds these: its count first, then each
    /// string until one differs.</summary>
    private protected bool StringsEqual(MimiStringsProperty property, IReadOnlyList<string>? value)
    {
        value ??= [];
        if (StringCount(property) != value.Count)
            return false;
        for (var i = 0; i < value.Count; i++)
            if (ReadString(property, (uint)i) != value[i])
                return false;
        return true;
    }

    // The layout, as the library holds it: the generated layout properties read
    // and change it a member at a time.

    private MimiLayoutInfo GetLayoutInfo()
    {
        var info = new MimiLayoutInfo();
        Check(Mimi.mimiGetLayout(Handle, &info));
        return info;
    }

    /// <summary>Sets one member (or the members one bit covers, as position and inset
    /// share theirs) of the layout <see cref="GetLayoutInfo"/> gave: the others are
    /// as the library has them.</summary>
    private void SetLayout(MimiLayoutInfo info, MimiLayoutFlags bit)
    {
        info.mask = bit;
        Check(Mimi.mimiSetLayout(Handle, &info));
    }

    private IReadOnlyList<Track> GetTracks(MimiLayoutFlags axis)
    {
        while (true)
        {
            uint count;
            Check(Mimi.mimiGetGridTracks(Handle, axis, 0, &count, null));
            var tracks = new MimiTrack[count];
            fixed (MimiTrack* t = tracks)
            {
                var result = Mimi.mimiGetGridTracks(Handle, axis, count, &count, t);
                // The tracks changed between the calls: ask again.
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                Check(result);
            }
            return [.. tracks.Take((int)count).Select(Track.From)];
        }
    }

    private void SetTracks(MimiLayoutFlags axis, IReadOnlyList<Track> tracks)
    {
        var native = Track.ToNative(tracks);
        var info = new MimiLayoutInfo { mask = axis };
        fixed (MimiTrack* t = native)
        {
            if (axis == MimiLayoutFlags.MIMI_LAYOUT_GRID_ROWS_BIT)
            {
                info.gridRowCount = (uint)native.Length;
                info.gridRows = t;
            }
            else
            {
                info.gridColumnCount = (uint)native.Length;
                info.gridColumns = t;
            }
            Check(Mimi.mimiSetLayout(Handle, &info));
        }
    }

    /// <summary>Keeps a property's value and says it changed, if it did.</summary>
    private protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Changed(name);
        return true;
    }

    private protected void Changed(string? name)
    {
        if (PropertyChanged is { } handler)
            handler(
                this,
                ChangedArgs.GetOrAdd(name ?? "", static n => new PropertyChangedEventArgs(n))
            );
    }

    // One per property name, for every node: they say only which property changed.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        PropertyChangedEventArgs
    > ChangedArgs = new();

    // ── Events ──────────────────────────────────────────────────────────────

    /// <summary>An event about a node, from the instance's callback, to its node.</summary>
    internal static void Dispatch(MimiNode handle, MimiEventDataBaseHeader* e)
    {
        if (!Live.TryGetValue(handle.Value, out var node))
            return;
        if (e->type == MimiStructureType.MIMI_TYPE_EVENT_DATA_NODE_DESTROYED)
        {
            node.OnDestroyed();
            return;
        }
        if (node.DispatchCommon(e) || node.DispatchKind(e))
            return;
        node.DispatchMore(e);
        node.RawEventReceived?.Invoke(e);
    }

    /// <summary>
    /// An event about this node that its class has no member for: an extension's
    /// (<c>made=</c> on the event), read through the app's own bindings for it
    /// (mitsuamia-gen). It's valid only while the handler runs. The node is the one
    /// <see cref="Adopt"/> gives for the extension's handle, so code on
    /// <c>Mitsuamia.Interop</c> and on this layer meet on one object.
    /// </summary>
    public event RawEventCallback? RawEventReceived;

    /// <summary>What every node hears, whatever its kind: menus, keys and drops.</summary>
    private bool DispatchCommon(MimiEventDataBaseHeader* e)
    {
        switch (e->type)
        {
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_MENU_ITEM_CHOSEN:
            {
                var chosen = (MimiEventDataMenuItemChosen*)e;
                if (
                    _menuActions
                        ?.GetValueOrDefault(chosen->menu)
                        ?.GetValueOrDefault(chosen->itemId) is
                    { } action
                )
                    action();
                else
                    Menus.Chosen(chosen);
                return true;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_MENU_OPENING:
            {
                var opening = (MimiEventDataMenuOpening*)e;
                if (_menuBuilders?.GetValueOrDefault(opening->menu) is { } build)
                    SetMenu(opening->menu, build());
                return true;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_KEY_PRESSED:
            {
                var index = (int)((MimiEventDataKeyPressed*)e)->index;
                if (index < _keys.Count)
                    _keyPressed?.Invoke(_keys[index]);
                return true;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_FILES_DROPPED:
            {
                var dropped = (MimiEventDataFilesDropped*)e;
                _filesDropped?.Invoke(Utf8.ReadPaths(dropped->paths, dropped->pathCount));
                return true;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_FILE_DROP_HOVER_CHANGED:
                _fileDropHoverChanged?.Invoke(((MimiEventDataFileDropHoverChanged*)e)->hovering);
                return true;
            default:
                return false;
        }
    }

    /// <summary>A subclass's own events, that the generated dispatch leaves.</summary>
    private protected virtual void DispatchMore(MimiEventDataBaseHeader* e) { }

    private void OnDestroyed()
    {
        IsDestroyed = true;
        if (!Live.Remove(Handle.Value))
            return;
        OnDestroying();
        // Its tweak isn't called once it's gone.
        ForgetTweak();
        Destroyed?.Invoke();
    }

    /// <summary>Lets go of what the node kept: menus' actions, a list's items.</summary>
    private protected virtual void OnDestroying() { }

    /// <summary>The app ended: every node left goes.</summary>
    internal static void ForgetAll()
    {
        foreach (var node in Live.Values.ToArray())
            node.OnDestroyed();
    }
}

/// <summary>An event as the C API gives it, for <see cref="Node.RawEventReceived"/>:
/// cast it to the struct its <c>type</c> names.</summary>
public unsafe delegate void RawEventCallback(MimiEventDataBaseHeader* e);
