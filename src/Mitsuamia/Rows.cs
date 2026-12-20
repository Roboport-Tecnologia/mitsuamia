using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// The keys of a list's, table's or tree's items. The C API's rows are keys; here
/// they're the app's items, each given a key the first time it's shown and keeping
/// it while it stays, so a row whose item stays keeps its nodes. Items are the same
/// by <c>comparer</c>: a new object for the same thing (a commit by its SHA) keeps
/// the row, and the key gives the newest object from then on.
/// </summary>
internal sealed class RowKeys<T>(IEqualityComparer<T>? comparer)
    where T : notnull
{
    // An item's keys, one per row it has: equal items may be rows at once (a log's
    // repeated line), and keys are unique.
    private readonly Dictionary<T, List<ulong>> _keys = new(comparer);
    private readonly Dictionary<ulong, T> _items = [];
    private ulong _next;

    public IEqualityComparer<T>? Comparer => comparer;

    /// <summary>The key of the item's first row.</summary>
    public ulong Key(T item) => KeyAt(item, 0);

    /// <summary>The key of the item's row number <paramref name="occurrence"/>, 0 its first.</summary>
    public ulong KeyAt(T item, int occurrence)
    {
        if (!_keys.TryGetValue(item, out var keys))
            _keys[item] = keys = [];
        while (keys.Count <= occurrence)
        {
            keys.Add(++_next);
            _items[_next] = item;
        }
        var key = keys[occurrence];
        _items[key] = item;
        return key;
    }

    /// <summary>How many rows the item has keys for.</summary>
    public int Count(T item) => _keys.TryGetValue(item, out var keys) ? keys.Count : 0;

    /// <summary>The keys the item has, one per row.</summary>
    public IReadOnlyList<ulong> KeysOf(T item) => _keys.TryGetValue(item, out var keys) ? keys : [];

    /// <summary>Whether two items are the same row's.</summary>
    public bool Same(T a, T b) => (comparer ?? EqualityComparer<T>.Default).Equals(a, b);

    /// <summary>Gives a key the item's newest object.</summary>
    public void Update(ulong key, T item)
    {
        if (_items.ContainsKey(key))
            _items[key] = item;
    }

    public bool TryGetItem(ulong key, out T item) => _items.TryGetValue(key, out item!);

    /// <summary>The items that still have rows, each as its newest object: a selection
    /// after the items were set again.</summary>
    public IReadOnlyList<T> Current(IReadOnlyList<T> items)
    {
        var current = new List<T>(items.Count);
        foreach (var item in items)
            if (
                _keys.TryGetValue(item, out var keys) && _items.TryGetValue(keys[0], out var newest)
            )
                current.Add(newest);
        return current;
    }

    public T Item(ulong key) => _items[key];

    public IReadOnlyList<T> Items(ReadOnlySpan<ulong> keys)
    {
        var items = new List<T>(keys.Length);
        foreach (var key in keys)
            if (_items.TryGetValue(key, out var item))
                items.Add(item);
        return items;
    }

    /// <summary>Forgets the items not in <paramref name="keep"/>.</summary>
    public void Keep(HashSet<ulong> keep)
    {
        foreach (var key in _items.Keys.Where(k => !keep.Contains(k)).ToArray())
            Forget(key);
    }

    /// <summary>Forgets a row's key.</summary>
    public void Forget(ulong key)
    {
        if (!_items.Remove(key, out var item) || !_keys.TryGetValue(item, out var keys))
            return;
        keys.Remove(key);
        if (keys.Count == 0)
            _keys.Remove(item);
    }
}

/// <summary>What a list, a table and a tree share: typed items over keys, their
/// selection, and building their rows as the platform shows them.</summary>
internal static unsafe class RowViews
{
    internal interface IRowView
    {
        void BuildRow(MimiNode row, ulong key, uint column);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static void BuildRow(MimiNode view, MimiNode row, ulong key, void* userData) =>
        Build(view, row, key, 0);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static void BuildCell(
        MimiNode table,
        MimiNode cell,
        ulong key,
        uint column,
        void* userData
    ) => Build(table, cell, key, column);

    private static void Build(MimiNode view, MimiNode row, ulong key, uint column)
    {
        try
        {
            if (Node.FromHandle(view) is IRowView rows)
                rows.BuildRow(row, key, column);
        }
        catch (Exception e)
        {
            Application.Fail(e);
        }
    }

    /// <summary>Puts a row's content, made by the app's template, in the row the
    /// library made for it. The library destroys both when the row goes.</summary>
    public static void Fill(MimiNode row, Node content)
    {
        var handle = content.Handle;
        MitsuamiException.Check(Mimi.mimiAppendChildren(row, 1, &handle), "mimiAppendChildren");
    }

    /// <summary>The files rows stand for, which dragging them out of the app carries
    /// (<c>mimiSetRowFiles</c>: lists, tables and trees).</summary>
    public static void SetFiles<T>(
        MimiNode view,
        RowKeys<T> rows,
        IEnumerable<(T Item, string Path)> files
    )
        where T : notnull
    {
        var list = files.ToList();
        var keys = list.Select(f => rows.Key(f.Item)).ToArray();
        using var arena = new Arena();
        var paths = arena.Paths(list.Select(f => f.Path), out _);
        fixed (ulong* k = keys)
            MitsuamiException.Check(
                Mimi.mimiSetRowFiles(view, (uint)keys.Length, k, paths),
                "mimiSetRowFiles"
            );
    }

    /// <summary>The selection with only the items that still have rows, each as its
    /// newest object: the platform drops a removed row from its selection without
    /// saying so. False when it's the same.</summary>
    public static bool Prune<T>(ref IReadOnlyList<T> selected, RowKeys<T> keys)
        where T : notnull
    {
        if (selected.Count == 0)
            return false;
        var current = keys.Current(selected);
        if (current.Count == selected.Count && current.SequenceEqual(selected))
            return false;
        selected = current;
        return true;
    }

    /// <summary>Whether a selection set is the one there already.</summary>
    public static bool SameSelection<T>(IReadOnlyList<T> a, IReadOnlyList<T> b, RowKeys<T> keys)
        where T : notnull
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
            if (!keys.Same(a[i], b[i]))
                return false;
        return true;
    }

    public static void SetSelection(MimiNode view, ReadOnlySpan<ulong> keys)
    {
        fixed (ulong* k = keys)
            MitsuamiException.Check(
                Mimi.mimiSetRowSelection(view, (uint)keys.Length, k),
                "mimiSetRowSelection"
            );
    }

    /// <summary>Watches a collection for changes, which may come on any thread.</summary>
    public static void Watch<T>(
        IReadOnlyList<T>? old,
        IReadOnlyList<T> items,
        NotifyCollectionChangedEventHandler handler
    )
    {
        if (old is INotifyCollectionChanged o)
            o.CollectionChanged -= handler;
        if (items is INotifyCollectionChanged n)
            n.CollectionChanged += handler;
    }
}

/// <summary>
/// A list's or table's items as its rows. Setting them sets every row
/// (<c>mimiSetRows</c>); an <see cref="INotifyCollectionChanged"/>'s adds and removes
/// cross alone (<c>mimiInsertRows</c>, <c>mimiRemoveRows</c>), as a log or a chat
/// grows, and anything else sets them all again.
/// </summary>
internal sealed unsafe class RowList<T>(Node view, IEqualityComparer<T>? comparer) : IDisposable
    where T : notnull
{
    private readonly HashSet<ulong> _shown = [];
    private IReadOnlyList<T> _items = [];

    // 1 while a sync posted from another thread waits: changes coming meanwhile
    // need no other, and the app's thread's own wait for it.
    private int _syncPending;

    public RowKeys<T> Keys { get; } = new(comparer);

    /// <summary>Its rows changed (set, added, removed): the view's selection may
    /// have lost some.</summary>
    public Action? RowsChanged { get; set; }

    public IReadOnlyList<T> Items
    {
        get => _items;
        set
        {
            // A destroyed view listens to nothing.
            RowViews.Watch(_items, view.IsDestroyed ? [] : value, OnChanged);
            _items = value;
            Sync();
        }
    }

    private void OnChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // From another thread, the collection may have changed again by the
        // time the app's thread runs: only its whole state is sure then.
        if (!Application.IsUiThread)
        {
            if (Interlocked.Exchange(ref _syncPending, 1) == 0 && !Application.TryPost(Sync))
                Volatile.Write(ref _syncPending, 0);
        }
        // The rows shown are behind the collection until that sync: an index
        // would be wrong.
        else if (Volatile.Read(ref _syncPending) == 1 || !Apply(e))
            Sync();
        else
            RowsChanged?.Invoke();
    }

    /// <summary>Applies one change on its own; false when it has to be all of them.</summary>
    private bool Apply(NotifyCollectionChangedEventArgs e)
    {
        if (view.IsDestroyed)
            return true;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add
                when e.NewItems is { } added && e.NewStartingIndex >= 0:
            {
                var keys = added.Cast<T>().Select(Keys.Key).ToArray();
                // An item already shown can't be a second row.
                if (keys.Any(_shown.Contains) || keys.Distinct().Count() != keys.Length)
                    return false;
                fixed (ulong* k = keys)
                    MitsuamiException.Check(
                        Mimi.mimiInsertRows(
                            view.Handle,
                            (uint)e.NewStartingIndex,
                            (uint)keys.Length,
                            k
                        ),
                        "mimiInsertRows"
                    );
                _shown.UnionWith(keys);
                return true;
            }
            case NotifyCollectionChangedAction.Remove when e.OldItems is { } removed:
            {
                // Which of an item's rows went, the index would have to say.
                if (removed.Cast<T>().Any(item => Keys.Count(item) > 1))
                    return false;
                var keys = removed.Cast<T>().Select(Keys.Key).Distinct().ToArray();
                if (!keys.All(_shown.Contains))
                    return false;
                fixed (ulong* k = keys)
                    MitsuamiException.Check(
                        Mimi.mimiRemoveRows(view.Handle, (uint)keys.Length, k),
                        "mimiRemoveRows"
                    );
                _shown.ExceptWith(keys);
                foreach (var key in keys)
                    Keys.Forget(key);
                return true;
            }
            // The same item, a new object (a commit refreshed): its row stays, and
            // its key gives the new one. Built rows aren't built again either way.
            case NotifyCollectionChangedAction.Replace
                when e.OldItems is [T before]
                    && e.NewItems is [T after]
                    && Keys.Same(before, after)
                    && Keys.Count(before) == 1:
                Keys.KeyAt(after, 0);
                return true;
            default:
                return false;
        }
    }

    private void Sync()
    {
        Volatile.Write(ref _syncPending, 0);
        if (view.IsDestroyed)
            return;
        // Another thread may be changing them: a copy it changed under is
        // taken again on the next turn.
        T[] items;
        try
        {
            items = [.. _items];
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            if (Interlocked.Exchange(ref _syncPending, 1) == 0 && !Application.TryPost(Sync))
                Volatile.Write(ref _syncPending, 0);
            return;
        }
        // Equal items each have a row: the first, the second…
        var seen = new Dictionary<T, int>(Keys.Comparer);
        var keys = new ulong[items.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            var item = items[i];
            ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(seen, item, out _);
            keys[i] = Keys.KeyAt(item, count++);
        }
        fixed (ulong* k = keys)
            MitsuamiException.Check(
                Mimi.mimiSetRows(view.Handle, (uint)keys.Length, k),
                "mimiSetRows"
            );
        _shown.Clear();
        _shown.UnionWith(keys);
        Keys.Keep(_shown);
        RowsChanged?.Invoke();
    }

    public void Dispose() => RowViews.Watch<T>(_items, [], OnChanged);
}

/// <summary>
/// The platform's list of <typeparamref name="T"/>: it scrolls, recycles and draws
/// its rows, and makes each with <c>template</c> only as it shows it. Its items are
/// any list; an <see cref="System.Collections.ObjectModel.ObservableCollection{T}"/> is
/// followed as it changes.
/// </summary>
public sealed unsafe class ListView<T> : ListView, RowViews.IRowView
    where T : notnull
{
    private readonly Func<T, Node> _template;
    private RowList<T>? _rowList;
    private RowList<T> Rows => _rowList ??= new(this, ItemComparer) { RowsChanged = OnRowsChanged };

    private void OnRowsChanged()
    {
        if (!RowViews.Prune(ref _selected, _keys))
            return;
        Changed(nameof(SelectedItems));
        Changed(nameof(SelectedItem));
    }

    internal ulong KeyOf(T item) => _keys.Key(item);

    private RowKeys<T> _keys => Rows.Keys;

    /// <summary>Which items are the same row; the items' own equality without one.
    /// Set it as the view is made, before its items: <c>KeyComparer.By(c =&gt; c.SHA)</c>
    /// keeps a commit's row, its selection with it, when a refresh gives a new object.</summary>
    public IEqualityComparer<T>? ItemComparer { get; init; }

    /// <summary>A list: <paramref name="estimatedRowHeight"/> sizes its scroll bar
    /// before its rows are built (0: the platform's), for a long one;
    /// <paramref name="flags"/> say how it shows them
    /// (<see cref="RowsCreateFlags.NoRowAnimations"/> for one set again whole).</summary>
    public ListView(
        Func<T, Node> template,
        RowMoveFlags moves = RowMoveFlags.None,
        RowsCreateFlags flags = RowsCreateFlags.None,
        float estimatedRowHeight = 0
    )
        : base(Create(moves, flags, estimatedRowHeight)) => _template = template;

    private static MimiNode Create(
        RowMoveFlags moves,
        RowsCreateFlags flags,
        float estimatedRowHeight
    )
    {
        Application.VerifyAccess();
        var info = new MimiListCreateInfo
        {
            moveFlags = (MimiRowMoveFlags)moves,
            flags = (MimiRowsCreateFlags)flags,
            estimatedRowHeight = estimatedRowHeight,
            pfnBuildRow = &RowViews.BuildRow,
        };
        MimiNode list;
        Check(Mimi.mimiCreateList(Application.Instance, &info, &list));
        return list;
    }

    /// <summary>Its items, in order.</summary>
    public IReadOnlyList<T> Items
    {
        get => Rows.Items;
        set => Rows.Items = value;
    }

    /// <summary>The items selected: by the user, or set here.</summary>
    public IReadOnlyList<T> SelectedItems
    {
        get => _selected;
        set
        {
            // The one there already: a two-way binding's echo, which would collapse a
            // selection of several to its first.
            if (RowViews.SameSelection(_selected, value, _keys))
                return;
            RowViews.SetSelection(Handle, value.Select(KeyOf).ToArray());
            _selected = value;
            Changed(nameof(SelectedItems));
            Changed(nameof(SelectedItem));
        }
    }
    private IReadOnlyList<T> _selected = [];

    /// <summary>The first item selected, or none.</summary>
    public T? SelectedItem
    {
        get => _selected.Count > 0 ? _selected[0] : default;
        // Already the first of several selected: the selection stays.
        set
        {
            if (value is not null && _selected.Count > 0 && _keys.Same(_selected[0], value))
                return;
            SelectedItems = value is null ? [] : [value];
        }
    }

    /// <summary>The user changed the selection.</summary>
    public event Action<IReadOnlyList<T>>? SelectionChanged;

    /// <summary>The user activated an item: a double-click, or Return.</summary>
    public event Action<T>? ItemActivated;

    /// <summary>The user dragged items (with <c>moves</c>) and dropped them: onto
    /// an item, or before or after it. Nothing moved: move them in
    /// <see cref="Items"/>.</summary>
    public event Action<IReadOnlyList<T>, RowDrop, T?>? ItemsMoved;

    /// <summary>Scrolls until the item shows.</summary>
    public void ScrollTo(T item) => Check(Mimi.mimiScrollToRow(Handle, KeyOf(item)));

    /// <summary>What dragging items out of the app carries: the file each stands for.</summary>
    public void SetDragFiles(IEnumerable<(T Item, string Path)> files) =>
        RowViews.SetFiles(Handle, _keys, files);

    void RowViews.IRowView.BuildRow(MimiNode row, ulong key, uint column)
    {
        if (_keys.TryGetItem(key, out var item))
            RowViews.Fill(row, _template(item));
    }

    private protected override void DispatchMore(MimiEventDataBaseHeader* e)
    {
        switch (e->type)
        {
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_SELECTION_CHANGED:
            {
                var changed = (MimiEventDataRowSelectionChanged*)e;
                _selected = _keys.Items(
                    new ReadOnlySpan<ulong>(changed->rows, (int)changed->rowCount)
                );
                Changed(nameof(SelectedItems));
                Changed(nameof(SelectedItem));
                SelectionChanged?.Invoke(_selected);
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_ACTIVATED:
                if (_keys.TryGetItem(((MimiEventDataRowActivated*)e)->row, out var item))
                    ItemActivated?.Invoke(item);
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROWS_MOVED:
            {
                var moved = (MimiEventDataRowsMoved*)e;
                _keys.TryGetItem(moved->targetRow, out var target);
                ItemsMoved?.Invoke(
                    _keys.Items(new ReadOnlySpan<ulong>(moved->rows, (int)moved->rowCount)),
                    (RowDrop)moved->drop,
                    target
                );
                break;
            }
        }
    }

    private protected override void OnDestroying() => _rowList?.Dispose();
}

/// <summary>A table's column: its title, and the template of its cells.</summary>
public sealed record TableColumn<T>(string Title, Func<T, Node> Cell)
{
    /// <summary>Its width, in points; 0: the platform's.</summary>
    public float Width { get; init; }
    public TableColumnFlags Flags { get; init; }
}

/// <summary>
/// The platform's table of <typeparamref name="T"/>, with a header over its columns;
/// each column's template makes a cell only as its row shows. Sorting is the app's:
/// <see cref="SortChanged"/> says how the user asked, and the app sorts
/// <see cref="Items"/>.
/// </summary>
public sealed unsafe class TableView<T> : TableView, RowViews.IRowView
    where T : notnull
{
    private readonly IReadOnlyList<TableColumn<T>> _columns;
    private RowList<T>? _rowList;
    private RowList<T> Rows => _rowList ??= new(this, ItemComparer) { RowsChanged = OnRowsChanged };

    private void OnRowsChanged()
    {
        if (!RowViews.Prune(ref _selected, _keys))
            return;
        Changed(nameof(SelectedItems));
        Changed(nameof(SelectedItem));
    }

    private ulong KeyOf(T item) => _keys.Key(item);

    private RowKeys<T> _keys => Rows.Keys;

    /// <summary>Which items are the same row; the items' own equality without one.
    /// Set it as the view is made, before its items: <c>KeyComparer.By(c =&gt; c.SHA)</c>
    /// keeps a commit's row, its selection with it, when a refresh gives a new object.</summary>
    public IEqualityComparer<T>? ItemComparer { get; init; }

    public TableView(params IReadOnlyList<TableColumn<T>> columns)
        : this(columns, RowsCreateFlags.None) { }

    /// <summary>A table: <paramref name="estimatedRowHeight"/> and
    /// <paramref name="flags"/> as a list's.</summary>
    public TableView(
        IReadOnlyList<TableColumn<T>> columns,
        RowsCreateFlags flags,
        float estimatedRowHeight = 0
    )
        : base(Create(columns, flags, estimatedRowHeight)) => _columns = columns;

    private static MimiNode Create(
        IReadOnlyList<TableColumn<T>> columns,
        RowsCreateFlags flags,
        float estimatedRowHeight
    )
    {
        Application.VerifyAccess();
        using var arena = new Arena();
        var native = arena.Array<MimiTableColumn>(columns.Count);
        for (var i = 0; i < columns.Count; i++)
            native[i] = new MimiTableColumn
            {
                title = arena.String(columns[i].Title),
                width = columns[i].Width,
                flags = (MimiTableColumnFlags)columns[i].Flags,
            };
        var info = new MimiTableCreateInfo
        {
            columnCount = (uint)columns.Count,
            columns = native,
            flags = (MimiRowsCreateFlags)flags,
            estimatedRowHeight = estimatedRowHeight,
            pfnBuildCell = &RowViews.BuildCell,
        };
        MimiNode table;
        Check(Mimi.mimiCreateTable(Application.Instance, &info, &table));
        return table;
    }

    public IReadOnlyList<TableColumn<T>> Columns => _columns;

    /// <summary>Its items, in order: the rows.</summary>
    public IReadOnlyList<T> Items
    {
        get => Rows.Items;
        set => Rows.Items = value;
    }

    public IReadOnlyList<T> SelectedItems
    {
        get => _selected;
        set
        {
            // The one there already: a two-way binding's echo, which would collapse a
            // selection of several to its first.
            if (RowViews.SameSelection(_selected, value, _keys))
                return;
            RowViews.SetSelection(Handle, value.Select(KeyOf).ToArray());
            _selected = value;
            Changed(nameof(SelectedItems));
            Changed(nameof(SelectedItem));
        }
    }
    private IReadOnlyList<T> _selected = [];

    public T? SelectedItem
    {
        get => _selected.Count > 0 ? _selected[0] : default;
        // Already the first of several selected: the selection stays.
        set
        {
            if (value is not null && _selected.Count > 0 && _keys.Same(_selected[0], value))
                return;
            SelectedItems = value is null ? [] : [value];
        }
    }

    public event Action<IReadOnlyList<T>>? SelectionChanged;

    public event Action<T>? ItemActivated;

    /// <summary>The user sorted by a sortable column (its index), or the other way.</summary>
    public event Action<int, SortOrder>? SortChanged;

    /// <summary>Shows it sorted by a column, without sorting anything.</summary>
    public void SetSort(int column, SortOrder order) =>
        Check(Mimi.mimiSetTableSort(Handle, (uint)column, (MimiSortOrder)order));

    /// <summary>Shows it unsorted again.</summary>
    public void ClearSort() =>
        Check(Mimi.mimiSetTableSort(Handle, 0, MimiSortOrder.MIMI_SORT_ORDER_NONE));

    /// <summary>The column it shows sorted by, and which way, as the app or the user
    /// last left it; null while it's shown unsorted.</summary>
    public (int Column, SortOrder Order)? Sort
    {
        get
        {
            MimiBool32 sorted;
            uint column;
            MimiSortOrder order;
            Check(Mimi.mimiGetTableSort(Handle, &sorted, &column, &order));
            return sorted ? ((int)column, (SortOrder)order) : null;
        }
    }

    /// <summary>Changes a column's title.</summary>
    public void SetColumnTitle(int column, string title)
    {
        fixed (byte* t = Utf8.Bytes(title))
            Check(Mimi.mimiSetTableColumnTitle(Handle, (uint)column, t));
    }

    public void ScrollTo(T item) => Check(Mimi.mimiScrollToRow(Handle, KeyOf(item)));

    /// <summary>What dragging items out of the app carries: the file each stands for.</summary>
    public void SetDragFiles(IEnumerable<(T Item, string Path)> files) =>
        RowViews.SetFiles(Handle, _keys, files);

    void RowViews.IRowView.BuildRow(MimiNode cell, ulong key, uint column)
    {
        if (_keys.TryGetItem(key, out var item) && column < _columns.Count)
            RowViews.Fill(cell, _columns[(int)column].Cell(item));
    }

    private protected override void DispatchMore(MimiEventDataBaseHeader* e)
    {
        switch (e->type)
        {
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_SELECTION_CHANGED:
            {
                var changed = (MimiEventDataRowSelectionChanged*)e;
                _selected = _keys.Items(
                    new ReadOnlySpan<ulong>(changed->rows, (int)changed->rowCount)
                );
                Changed(nameof(SelectedItems));
                Changed(nameof(SelectedItem));
                SelectionChanged?.Invoke(_selected);
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_ACTIVATED:
                if (_keys.TryGetItem(((MimiEventDataRowActivated*)e)->row, out var item))
                    ItemActivated?.Invoke(item);
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_TABLE_SORT_CHANGED:
            {
                var sort = (MimiEventDataTableSortChanged*)e;
                SortChanged?.Invoke((int)sort->column, (SortOrder)sort->order);
                break;
            }
        }
    }

    private protected override void OnDestroying() => _rowList?.Dispose();
}

/// <summary>
/// The platform's tree of <typeparamref name="T"/>. <c>children</c> gives an item's
/// children, read when the user first opens it, or null for an item that never
/// opens (a file); return a lazy sequence, as it's asked of each item shown.
/// </summary>
public sealed unsafe class TreeView<T> : TreeView, RowViews.IRowView
    where T : notnull
{
    private readonly Func<T, Node> _template;
    private readonly Func<T, IEnumerable<T>?> _children;
    private RowKeys<T>? _rowKeys;
    private RowKeys<T> _keys => _rowKeys ??= new(ItemComparer);
    private readonly HashSet<ulong> _read = [];
    private IReadOnlyList<T> _roots = [];

    // The tree as the platform has it, to forget the items no longer in it.
    // Each row's key is its own: an item under two folders (a README in each) is
    // two rows, and a key never moves from one parent to another, as the
    // platform would move its row.
    private ulong[] _rootKeys = [];
    private readonly Dictionary<ulong, ulong[]> _childKeys = [];
    private readonly Dictionary<ulong, ulong> _parentOf = [];

    /// <summary>No parent: the roots'.</summary>
    private const ulong Top = 0;

    // The rows open, by the user or by Expand.
    private readonly HashSet<ulong> _expanded = [];

    /// <summary>Which items are the same row; the items' own equality without one.
    /// Set it as the view is made, before its items: <c>KeyComparer.By(c =&gt; c.SHA)</c>
    /// keeps a commit's row, its selection with it, when a refresh gives a new object.</summary>
    public IEqualityComparer<T>? ItemComparer { get; init; }

    public TreeView(
        Func<T, Node> template,
        Func<T, IEnumerable<T>?> children,
        RowMoveFlags moves = RowMoveFlags.None,
        RowsCreateFlags flags = RowsCreateFlags.None,
        float estimatedRowHeight = 0
    )
        : base(Create(moves, flags, estimatedRowHeight))
    {
        _template = template;
        _children = children;
    }

    private static MimiNode Create(
        RowMoveFlags moves,
        RowsCreateFlags flags,
        float estimatedRowHeight
    )
    {
        Application.VerifyAccess();
        var info = new MimiTreeCreateInfo
        {
            moveFlags = (MimiRowMoveFlags)moves,
            flags = (MimiRowsCreateFlags)flags,
            estimatedRowHeight = estimatedRowHeight,
            pfnBuildRow = &RowViews.BuildRow,
        };
        MimiNode tree;
        Check(Mimi.mimiCreateTree(Application.Instance, &info, &tree));
        return tree;
    }

    /// <summary>Its top items.</summary>
    public IReadOnlyList<T> Roots
    {
        get => _roots;
        set
        {
            _roots = value;
            var wasRead = new HashSet<ulong>(_read);
            _read.Clear();
            var items = Place(Top, value);
            fixed (MimiTreeItem* i = items)
                Check(Mimi.mimiSetTreeRoots(Handle, (uint)items.Length, i));
            _rootKeys = Array.ConvertAll(items, item => item.key);
            // The rows that stayed keep what's under them, as the platform does:
            // what was read is read again, so an open folder shows its new children.
            var again = new Queue<ulong>(_rootKeys.Where(wasRead.Contains));
            while (again.TryDequeue(out var key))
            {
                if (!_keys.TryGetItem(key, out var item) || _children(item) is not { } children)
                    continue;
                SetChildren(key, children);
                foreach (var child in _childKeys[key].Where(wasRead.Contains))
                    again.Enqueue(child);
            }
            Prune();
        }
    }

    /// <summary>Forgets the items no longer in the tree: rows that stayed keep what
    /// was under them, as the platform does.</summary>
    private void Prune()
    {
        var reachable = new HashSet<ulong>();
        var stack = new Stack<ulong>(_rootKeys);
        while (stack.TryPop(out var key))
            if (reachable.Add(key) && _childKeys.TryGetValue(key, out var children))
                foreach (var child in children)
                    stack.Push(child);
        foreach (var key in _childKeys.Keys.Where(k => !reachable.Contains(k)).ToArray())
        {
            _childKeys.Remove(key);
            _read.Remove(key);
        }
        foreach (var key in _parentOf.Keys.Where(k => !reachable.Contains(k)).ToArray())
            _parentOf.Remove(key);
        _expanded.IntersectWith(reachable);
        _keys.Keep(reachable);
        SelectionLeft();
    }

    /// <summary>The selection loses the rows that went: the platform doesn't say.</summary>
    private void SelectionLeft()
    {
        if (!RowViews.Prune(ref _selected, _keys))
            return;
        Changed(nameof(SelectedItems));
        Changed(nameof(SelectedItem));
    }

    /// <summary>Reads an item's children again, as when it changed.</summary>
    public void Refresh(T item)
    {
        // Each row the item has: an item under two folders is two.
        foreach (var key in Placed(item).ToArray())
        {
            if (!_keys.TryGetItem(key, out var newest) || _children(newest) is not { } children)
                continue;
            var old = _childKeys.GetValueOrDefault(key) ?? [];
            SetChildren(key, children);
            // The children that went, and what was under them: no key of theirs
            // is anywhere else.
            var stays = _childKeys[key].ToHashSet();
            var gone = new Stack<ulong>(old.Where(k => !stays.Contains(k)));
            while (gone.TryPop(out var k))
            {
                if (_childKeys.Remove(k, out var under))
                    foreach (var child in under)
                        gone.Push(child);
                _parentOf.Remove(k);
                _read.Remove(k);
                _expanded.Remove(k);
                _keys.Forget(k);
            }
        }
        SelectionLeft();
    }

    /// <summary>Says an item's children are being read (a folder on a network share):
    /// after half a second the platform shows its spinner there. Set it back once
    /// <see cref="Refresh"/> has them.</summary>
    public void SetLoading(T item, bool loading) =>
        Check(Mimi.mimiSetTreeRowLoading(Handle, KeyOf(item), loading));

    /// <summary>Opens these items, closing the others.</summary>
    public void Expand(IEnumerable<T> items)
    {
        var keys = items.Select(KeyOf).ToArray();
        foreach (var key in keys)
            EnsureRead(key);
        fixed (ulong* k = keys)
            Check(Mimi.mimiSetTreeExpanded(Handle, (uint)keys.Length, k));
        _expanded.Clear();
        _expanded.UnionWith(keys);
        Changed(nameof(ExpandedItems));
    }

    /// <summary>The items open, as the user left them or <see cref="Expand"/> set them;
    /// setting it opens these and closes the others.</summary>
    public IReadOnlyList<T> ExpandedItems
    {
        get => _keys.Items([.. _expanded]);
        set => Expand(value);
    }

    public IReadOnlyList<T> SelectedItems
    {
        get => _selected;
        set
        {
            // The one there already: a two-way binding's echo, which would collapse a
            // selection of several to its first.
            if (RowViews.SameSelection(_selected, value, _keys))
                return;
            RowViews.SetSelection(Handle, value.Select(KeyOf).ToArray());
            _selected = value;
            Changed(nameof(SelectedItems));
            Changed(nameof(SelectedItem));
        }
    }
    private IReadOnlyList<T> _selected = [];

    public T? SelectedItem
    {
        get => _selected.Count > 0 ? _selected[0] : default;
        // Already the first of several selected: the selection stays.
        set
        {
            if (value is not null && _selected.Count > 0 && _keys.Same(_selected[0], value))
                return;
            SelectedItems = value is null ? [] : [value];
        }
    }

    public event Action<IReadOnlyList<T>>? SelectionChanged;

    public event Action<T>? ItemActivated;

    /// <summary>The user opened an item, or closed it.</summary>
    public event Action<T, bool>? ExpandedChanged;

    /// <summary>The user dragged items and dropped them onto, before or after another.</summary>
    public event Action<IReadOnlyList<T>, RowDrop, T?>? ItemsMoved;

    public void ScrollTo(T item) => Check(Mimi.mimiScrollToRow(Handle, KeyOf(item)));

    /// <summary>What dragging items out of the app carries: the file each stands for.</summary>
    public void SetDragFiles(IEnumerable<(T Item, string Path)> files) =>
        RowViews.SetFiles(Handle, _keys, files);

    /// <summary>
    /// The rows for a parent's items. Its rows that stay keep their keys: an item
    /// equal to one it had, the first such not taken yet, gets that one's key. A
    /// new one gets a key no other row has.
    /// </summary>
    private MimiTreeItem[] Place(ulong parent, IEnumerable<T> items)
    {
        var had = new List<ulong>(
            parent == Top ? _rootKeys : _childKeys.GetValueOrDefault(parent) ?? []
        );
        var taken = new HashSet<ulong>();
        var result = new List<MimiTreeItem>();
        foreach (var item in items)
        {
            ulong key = 0;
            for (var i = 0; i < had.Count; i++)
                if (_keys.TryGetItem(had[i], out var was) && _keys.Same(was, item))
                {
                    key = had[i];
                    had.RemoveAt(i);
                    _keys.Update(key, item);
                    break;
                }
            if (key == 0)
                for (var occurrence = 0; ; occurrence++)
                {
                    key = _keys.KeyAt(item, occurrence);
                    if (!_parentOf.ContainsKey(key) && !taken.Contains(key))
                        break;
                }
            taken.Add(key);
            _parentOf[key] = parent;
            result.Add(
                new MimiTreeItem
                {
                    key = key,
                    flags = _children(item) is null
                        ? 0
                        : MimiTreeItemFlags.MIMI_TREE_ITEM_OPENS_BIT,
                }
            );
        }
        return [.. result];
    }

    /// <summary>The keys of the rows an item has in the tree now.</summary>
    private IEnumerable<ulong> Placed(T item) => _keys.KeysOf(item).Where(_parentOf.ContainsKey);

    /// <summary>The item's row: its first in the tree, or its first key.</summary>
    internal ulong KeyOf(T item) => Placed(item).DefaultIfEmpty(_keys.Key(item)).First();

    private void EnsureRead(ulong key)
    {
        if (_read.Contains(key) || !_keys.TryGetItem(key, out var item))
            return;
        if (_children(item) is { } children)
            SetChildren(key, children);
    }

    private void SetChildren(ulong key, IEnumerable<T> children)
    {
        var items = Place(key, children);
        fixed (MimiTreeItem* i = items)
            Check(Mimi.mimiSetTreeChildren(Handle, key, (uint)items.Length, i));
        _childKeys[key] = Array.ConvertAll(items, item => item.key);
        _read.Add(key);
    }

    void RowViews.IRowView.BuildRow(MimiNode row, ulong key, uint column)
    {
        if (_keys.TryGetItem(key, out var item))
            RowViews.Fill(row, _template(item));
    }

    private protected override void DispatchMore(MimiEventDataBaseHeader* e)
    {
        switch (e->type)
        {
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_TREE_ROW_EXPANDED_CHANGED:
            {
                var changed = (MimiEventDataTreeRowExpandedChanged*)e;
                if (changed->expanded)
                {
                    EnsureRead(changed->row);
                    _expanded.Add(changed->row);
                }
                else
                    _expanded.Remove(changed->row);
                Changed(nameof(ExpandedItems));
                if (_keys.TryGetItem(changed->row, out var item))
                    ExpandedChanged?.Invoke(item, changed->expanded);
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_SELECTION_CHANGED:
            {
                var selection = (MimiEventDataRowSelectionChanged*)e;
                _selected = _keys.Items(
                    new ReadOnlySpan<ulong>(selection->rows, (int)selection->rowCount)
                );
                Changed(nameof(SelectedItems));
                Changed(nameof(SelectedItem));
                SelectionChanged?.Invoke(_selected);
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROW_ACTIVATED:
                if (_keys.TryGetItem(((MimiEventDataRowActivated*)e)->row, out var activated))
                    ItemActivated?.Invoke(activated);
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_ROWS_MOVED:
            {
                var moved = (MimiEventDataRowsMoved*)e;
                _keys.TryGetItem(moved->targetRow, out var target);
                ItemsMoved?.Invoke(
                    _keys.Items(new ReadOnlySpan<ulong>(moved->rows, (int)moved->rowCount)),
                    (RowDrop)moved->drop,
                    target
                );
                break;
            }
        }
    }
}

/// <summary>An <see cref="IEqualityComparer{T}"/> by a key of each item, for a row
/// view's <c>ItemComparer</c>.</summary>
public static class KeyComparer
{
    /// <summary>Items are equal when their keys are: <c>KeyComparer.By((Commit c) =&gt; c.SHA)</c>.</summary>
    public static IEqualityComparer<T> By<T, TKey>(Func<T, TKey> key) =>
        EqualityComparer<T>.Create(
            (a, b) =>
                ReferenceEquals(a, b)
                || (
                    a is not null
                    && b is not null
                    && EqualityComparer<TKey>.Default.Equals(key(a), key(b))
                ),
            item => item is null ? 0 : key(item)?.GetHashCode() ?? 0
        );
}
