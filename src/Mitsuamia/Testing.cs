using Mitsuamia.Interop;

namespace Mitsuamia.Testing;

/// <summary>What assistive technology reads of a node, its text aside: its role,
/// what it is now (shown, enabled, checked…), its level in a tree, and where it is in
/// its window, in points.</summary>
public sealed record AccessibleState(A11yRole Role, A11yStateFlagsROP Flags, int Level, Rect Frame)
{
    public bool IsShown => Flags.HasFlag(A11yStateFlagsROP.Shown);
    public bool IsEnabled => Flags.HasFlag(A11yStateFlagsROP.Enabled);
    public bool IsFocused => Flags.HasFlag(A11yStateFlagsROP.Focused);
    public bool IsChecked => Flags.HasFlag(A11yStateFlagsROP.Checked);
    public bool IsSelected => Flags.HasFlag(A11yStateFlagsROP.Selected);
    public bool IsExpanded => Flags.HasFlag(A11yStateFlagsROP.Expanded);
}

/// <summary>
/// Drives an app as its user does, for its tests: finds nodes as a screen reader's
/// search does (by role, text, label or test id), and acts on them through the
/// platform's own accessibility and input, so the app hears what the user's doing it
/// would send, during the call. The app enables <c>MIMI_ROP_testing</c>
/// (<c>ApplicationOptions.Extensions</c>), which a test build of libmitsuami has.
/// </summary>
/// <remarks>
/// Its members are extensions, in their own namespace: an app sees them only where
/// it says <c>using Mitsuamia.Testing;</c>.
/// </remarks>
public static unsafe class Driver
{
    private const string Extension = "MIMI_ROP_testing";

    private static void Check(MimiResult result, string function)
    {
        if (result == MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED)
            throw new InvalidOperationException(
                $"{function} is {Extension}'s: enable it in ApplicationOptions.Extensions."
            );
        MitsuamiException.Check(result, function);
    }

    // ── Finding ─────────────────────────────────────────────────────────────

    /// <summary>The nodes with a role, in reading order; with a name, only those named
    /// so: <c>window.ByRole(A11yRole.Button, "Save")</c>, a list's row by its text
    /// (<c>A11yRole.ListItem</c>).</summary>
    public static IReadOnlyList<Node> ByRole(
        this Window window,
        A11yRole role,
        string? name = null
    ) => Query(window, MimiNodeQueryKindROP.MIMI_NODE_QUERY_KIND_ROLE_ROP, role, name);

    /// <summary>The nodes that show a text: a text, a heading, a control's caption.</summary>
    public static IReadOnlyList<Node> ByText(this Window window, string text) =>
        Query(window, MimiNodeQueryKindROP.MIMI_NODE_QUERY_KIND_TEXT_ROP, default, text);

    /// <summary>The nodes assistive technology names so, but texts: form fields.</summary>
    public static IReadOnlyList<Node> ByLabel(this Window window, string label) =>
        Query(window, MimiNodeQueryKindROP.MIMI_NODE_QUERY_KIND_LABEL_ROP, default, label);

    /// <summary>The nodes with a test id (<see cref="Node.TestId"/>): the last resort.</summary>
    public static IReadOnlyList<Node> ByTestId(this Window window, string id) =>
        Query(window, MimiNodeQueryKindROP.MIMI_NODE_QUERY_KIND_TEST_ID_ROP, default, id);

    /// <summary>The one node a query finds: none or several is the test's failure.</summary>
    public static Node One(this IReadOnlyList<Node> found) =>
        found.Count == 1
            ? found[0]
            : throw new InvalidOperationException(
                found.Count == 0 ? "No node found." : $"{found.Count} nodes found, not one."
            );

    private static IReadOnlyList<Node> Query(
        Window window,
        MimiNodeQueryKindROP kind,
        A11yRole role,
        string? text
    )
    {
        Application.VerifyAccess();
        fixed (byte* t = Utf8.Bytes(text))
        {
            var query = new MimiNodeQueryROP
            {
                kind = kind,
                role = (MimiA11yRole)role,
                text = t,
            };
            while (true)
            {
                uint count;
                Check(
                    Mimi.mimiQueryNodesROP(window.Handle, &query, 0, &count, null),
                    "mimiQueryNodesROP"
                );
                var nodes = new MimiNode[count];
                fixed (MimiNode* n = nodes)
                {
                    var result = Mimi.mimiQueryNodesROP(window.Handle, &query, count, &count, n);
                    if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                        continue;
                    Check(result, "mimiQueryNodesROP");
                }
                return [.. nodes.Take((int)count).Select(Node.Adopt)];
            }
        }
    }

    // ── Reading ─────────────────────────────────────────────────────────────

    /// <summary>What assistive technology reads of it, its text aside.</summary>
    public static AccessibleState AccessibleState(this Node node)
    {
        Application.VerifyAccess();
        var state = new MimiA11yStateROP();
        Check(Mimi.mimiGetA11yStateROP(node.Handle, &state), "mimiGetA11yStateROP");
        return new AccessibleState(
            (A11yRole)state.role,
            (A11yStateFlagsROP)state.flags,
            (int)state.level,
            Rect.From(state.frame)
        );
    }

    /// <summary>Its name as assistive technology reads it: empty when it has none, or
    /// isn't shown.</summary>
    public static string AccessibleNameRead(this Node node) =>
        Text(node, MimiA11yTextROP.MIMI_A11Y_TEXT_NAME_ROP);

    /// <summary>Its value as assistive technology reads it ("3 of 5", a field's text).</summary>
    public static string AccessibleValueRead(this Node node) =>
        Text(node, MimiA11yTextROP.MIMI_A11Y_TEXT_VALUE_ROP);

    private static string Text(Node node, MimiA11yTextROP which)
    {
        Application.VerifyAccess();
        while (true)
        {
            uint count;
            Check(
                Mimi.mimiGetA11yTextROP(node.Handle, which, 0, &count, null),
                "mimiGetA11yTextROP"
            );
            if (count == 0)
                return "";
            var buffer = new byte[count];
            fixed (byte* b = buffer)
            {
                var result = Mimi.mimiGetA11yTextROP(node.Handle, which, count, &count, b);
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                Check(result, "mimiGetA11yTextROP");
                return Utf8.Read(b);
            }
        }
    }

    // ── Acting, as the user does ────────────────────────────────────────────

    private static void Act(
        Node node,
        MimiA11yActionROP action,
        uint index = 0,
        string? value = null
    )
    {
        Application.VerifyAccess();
        fixed (byte* v = Utf8.Bytes(value))
            Check(
                Mimi.mimiPerformA11yActionROP(node.Handle, action, index, v),
                "mimiPerformA11yActionROP"
            );
    }

    /// <summary>Presses, clicks or toggles it: the control's own action.</summary>
    public static void Activate(this Node node) =>
        Act(node, MimiA11yActionROP.MIMI_A11Y_ACTION_ACTIVATE_ROP);

    /// <summary>Gives it the focus, as the user's Tab or click does.</summary>
    public static void FocusAsUser(this Node node) =>
        Act(node, MimiA11yActionROP.MIMI_A11Y_ACTION_FOCUS_ROP);

    /// <summary>Enters a value as the user does: a field's whole text, an option or a
    /// tab by its text, a slider's or number's value, a colour as <c>#rrggbb</c>.</summary>
    public static void Enter(this Node node, string value) =>
        Act(node, MimiA11yActionROP.MIMI_A11Y_ACTION_SET_VALUE_ROP, value: value);

    /// <summary>Steps a slider or number input up a step.</summary>
    public static void StepUp(this Node node) =>
        Act(node, MimiA11yActionROP.MIMI_A11Y_ACTION_INCREMENT_ROP);

    /// <summary>Steps a slider or number input down a step.</summary>
    public static void StepDown(this Node node) =>
        Act(node, MimiA11yActionROP.MIMI_A11Y_ACTION_DECREMENT_ROP);

    /// <summary>Opens a tree's row.</summary>
    public static void ExpandRow(this Node row) =>
        Act(row, MimiA11yActionROP.MIMI_A11Y_ACTION_EXPAND_ROP);

    /// <summary>Closes a tree's row.</summary>
    public static void CollapseRow(this Node row) =>
        Act(row, MimiA11yActionROP.MIMI_A11Y_ACTION_COLLAPSE_ROP);

    /// <summary>Selects a list's, table's or tree's row.</summary>
    public static void SelectRow(this Node row) =>
        Act(row, MimiA11yActionROP.MIMI_A11Y_ACTION_SELECT_ROP);

    /// <summary>Presses the header of a table's column.</summary>
    public static void PressHeader(this Node table, int column) =>
        Act(table, MimiA11yActionROP.MIMI_A11Y_ACTION_PRESS_HEADER_ROP, (uint)column);

    /// <summary>Closes one of its document tabs, as its close button does.</summary>
    public static void CloseTab(this Node tabs, int index) =>
        Act(tabs, MimiA11yActionROP.MIMI_A11Y_ACTION_CLOSE_TAB_ROP, (uint)index);

    /// <summary>Chooses one of a search field's suggestions.</summary>
    public static void ChooseSuggestion(this Node search, int index) =>
        Act(search, MimiA11yActionROP.MIMI_A11Y_ACTION_CHOOSE_SUGGESTION_ROP, (uint)index);

    /// <summary>Chooses an item of a menu button's or split button's menu, by its title,
    /// without the menu opening. A menu built as it opens (<c>MenuBuilder</c>) is built
    /// once to find the title, then again as the choice opens it.</summary>
    public static void ChooseMenuItem(this Node button, string title) =>
        Act(
            button,
            MimiA11yActionROP.MIMI_A11Y_ACTION_MENU_ITEM_ROP,
            MenuId(button, MimiMenuTarget.MIMI_MENU_TARGET_BUTTON_MENU, title, title)
        );

    /// <summary>Chooses an item of its context menu, by its title, without the menu
    /// opening.</summary>
    public static void ChooseContextMenuItem(this Node node, string title) =>
        Act(
            node,
            MimiA11yActionROP.MIMI_A11Y_ACTION_CONTEXT_MENU_ITEM_ROP,
            MenuId(node, MimiMenuTarget.MIMI_MENU_TARGET_CONTEXT_MENU, title, title)
        );

    /// <summary>Chooses an item of one of a sidebar's items' menus, by the sidebar
    /// item's title and its own.</summary>
    public static void ChooseItemMenuItem(this Sidebar sidebar, string item, string title) =>
        Act(
            sidebar,
            MimiA11yActionROP.MIMI_A11Y_ACTION_SIDEBAR_ITEM_MENU_ITEM_ROP,
            MenuId(
                sidebar,
                MimiMenuTarget.MIMI_MENU_TARGET_SIDEBAR_ITEM,
                item + "\0" + title,
                title
            )
        );

    private static uint MenuId(Node node, MimiMenuTarget target, string key, string title) =>
        node.MenuItemId(target, key)
        ?? throw new InvalidOperationException($"{node} has no menu item \"{title}\".");

    /// <summary>Presses a key, with its modifiers, as the keyboard does: shortcuts
    /// first, then the focused control.</summary>
    public static void PressKey(this Node node, Shortcut key)
    {
        Application.VerifyAccess();
        var native = key.ToNative();
        Check(Mimi.mimiPressKeyROP(node.Handle, &native), "mimiPressKeyROP");
    }

    /// <summary>Types a text a key at a time, where the caret is.</summary>
    public static void Type(this Node node, string text)
    {
        Application.VerifyAccess();
        fixed (byte* t = Utf8.Bytes(text))
            Check(Mimi.mimiTypeTextROP(node.Handle, t), "mimiTypeTextROP");
    }

    /// <summary>Scrolls as the wheel or trackpad does, by points.</summary>
    public static void ScrollBy(this Node node, float dx, float dy)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiScrollByROP(node.Handle, dx, dy), "mimiScrollByROP");
    }

    /// <summary>The pointer comes over a node that reports hover, or leaves it.</summary>
    public static void Hover(this Node node, bool over = true)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiSetPointerOverROP(node.Handle, over), "mimiSetPointerOverROP");
    }

    /// <summary>Clicks a drawn view at a point, in its own coordinates.</summary>
    public static void ClickAt(this Node drawn, Point point)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiClickAtROP(drawn.Handle, point.X, point.Y), "mimiClickAtROP");
    }

    /// <summary>Double-clicks a node that reports double clicks.</summary>
    public static void DoubleClick(this Node node)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiDoubleClickROP(node.Handle), "mimiDoubleClickROP");
    }

    /// <summary>Drops files from the file manager on a node that takes them.</summary>
    public static void DropFiles(this Node node, params IReadOnlyList<string> paths)
    {
        Application.VerifyAccess();
        using var arena = new Arena();
        var native = arena.Paths(paths, out var count);
        Check(
            Mimi.mimiDragFilesROP(
                node.Handle,
                MimiFileDragROP.MIMI_FILE_DRAG_ENTER_ROP,
                count,
                native
            ),
            "mimiDragFilesROP"
        );
        Check(
            Mimi.mimiDragFilesROP(
                node.Handle,
                MimiFileDragROP.MIMI_FILE_DRAG_DROP_ROP,
                count,
                native
            ),
            "mimiDragFilesROP"
        );
    }

    /// <summary>Drags a list's items and drops them onto an item, before one, or at
    /// the end (where the target isn't read), through the list's own drop handling:
    /// it hears <c>ItemsMoved</c> where the platform takes the drop.</summary>
    public static void MoveRows<T>(
        this ListView<T> list,
        IReadOnlyList<T> items,
        RowDrop drop,
        T? target = default
    )
        where T : notnull =>
        MoveRows(list, items.Select(list.KeyOf), drop, Target(drop, target, list.KeyOf));

    /// <summary>Drags a tree's items and drops them, as a list's: onto a folder,
    /// before a row, or at the end of the top rows.</summary>
    public static void MoveRows<T>(
        this TreeView<T> tree,
        IReadOnlyList<T> items,
        RowDrop drop,
        T? target = default
    )
        where T : notnull =>
        MoveRows(tree, items.Select(tree.KeyOf), drop, Target(drop, target, tree.KeyOf));

    /// <summary>The target's key: at the end there's none, so an item of a value type
    /// (whose default is an item too) can drop there.</summary>
    private static ulong Target<T>(RowDrop drop, T? target, Func<T, ulong> keyOf)
        where T : notnull =>
        drop == RowDrop.AtEnd ? 0
        : target is null
            ? throw new ArgumentNullException(nameof(target), $"{drop} needs a target row.")
        : keyOf(target);

    private static void MoveRows(Node view, IEnumerable<ulong> keys, RowDrop drop, ulong target)
    {
        Application.VerifyAccess();
        var rows = keys.ToArray();
        fixed (ulong* r = rows)
            Check(
                Mimi.mimiMoveRowsROP(view.Handle, (uint)rows.Length, r, (MimiRowDrop)drop, target),
                "mimiMoveRowsROP"
            );
    }

    /// <summary>Asks a window to close, as its close button does: it hears
    /// <c>Closing</c>, and decides.</summary>
    public static void RequestClose(this Window window)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiRequestWindowCloseROP(window.Handle), "mimiRequestWindowCloseROP");
    }
}
