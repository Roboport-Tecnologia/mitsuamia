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
public static unsafe partial class Driver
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
    public static T One<T>(this IReadOnlyList<T> found)
        where T : Node =>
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

    /// <summary>Selects a list's, table's or tree's row: the selection is it alone.</summary>
    public static void SelectRow(this Node row) =>
        Act(row, MimiA11yActionROP.MIMI_A11Y_ACTION_SELECT_ROP);

    /// <summary>Adds a row to the selection, keeping the rows selected, as a Ctrl or
    /// Cmd click does: only where several can be selected.</summary>
    public static void AddRowToSelection(this Node row) =>
        Act(row, MimiA11yActionROP.MIMI_A11Y_ACTION_ADD_TO_SELECTION_ROP);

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

    /// <summary>Clicks a container or group that hears clicks (its <c>Clicked</c> has a
    /// handler, or it has a <c>Command</c>), as the mouse does: a box isn't a control
    /// that <see cref="Activate"/> presses.</summary>
    public static void Click(this Node box)
    {
        Application.VerifyAccess();
        Check(Mimi.mimiClickROP(box.Handle), "mimiClickROP");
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

    // ── The app's windows ───────────────────────────────────────────────────

    /// <summary>Every open window, oldest first: the app's, and those it opened and
    /// keeps to itself (a dialog, an About window).</summary>
    public static IReadOnlyList<Window> Windows()
    {
        Application.VerifyAccess();
        while (true)
        {
            uint count;
            Check(
                Mimi.mimiEnumerateWindowsROP(Application.Instance, 0, &count, null),
                "mimiEnumerateWindowsROP"
            );
            var windows = new MimiNode[count];
            fixed (MimiNode* w = windows)
            {
                var result = Mimi.mimiEnumerateWindowsROP(Application.Instance, count, &count, w);
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                Check(result, "mimiEnumerateWindowsROP");
            }
            return [.. windows.Take((int)count).Select(w => (Window)Node.Adopt(w))];
        }
    }

    /// <summary>The open windows with a title, as assistive technology reads it,
    /// oldest first.</summary>
    public static IReadOnlyList<Window> WindowsTitled(string title) =>
        [.. Windows().Where(w => w.AccessibleNameRead() == title)];

    // ── The scripted services ───────────────────────────────────────────────

    /// <summary>Gives the app the scripted platform services, in
    /// <c>ApplicationOptions.Created</c>: no real dialog, clipboard, notification,
    /// trash, launch, app menu or tray. What the app asks of them waits for the
    /// test's answer (<see cref="TakeRequest"/>).</summary>
    public static void UseScriptedServices()
    {
        Application.VerifyAccess();
        Check(Mimi.mimiUseScriptedServicesROP(Application.Instance), "mimiUseScriptedServicesROP");
    }

    /// <summary>How many requests wait to be taken, of any kind.</summary>
    public static int WaitingRequests
    {
        get
        {
            Application.VerifyAccess();
            uint count;
            Check(
                Mimi.mimiGetScriptedRequestCountROP(Application.Instance, &count),
                "mimiGetScriptedRequestCountROP"
            );
            return (int)count;
        }
    }

    /// <summary>Takes the oldest request of a kind still waiting, or null: it waits for
    /// the test's answer, and one never answered is cancelled as the app ends.</summary>
    public static ScriptedRequest? TakeRequest(ScriptedRequestKindROP kind)
    {
        Application.VerifyAccess();
        ulong request;
        Check(
            Mimi.mimiTakeScriptedRequestROP(
                Application.Instance,
                (MimiScriptedRequestKindROP)kind,
                &request
            ),
            "mimiTakeScriptedRequestROP"
        );
        if (request == 0)
            return null;
        var info = new MimiScriptedRequestInfoROP();
        Check(
            Mimi.mimiGetScriptedRequestInfoROP(Application.Instance, request, &info),
            "mimiGetScriptedRequestInfoROP"
        );
        return new ScriptedRequest(request, &info);
    }

    /// <summary>The scripted clipboard's text: null when it holds none, as at the
    /// start. Setting it is another app copying it, which can't be null: the C API
    /// has no call that empties the clipboard, and reads null as an empty text.</summary>
    [System.Diagnostics.CodeAnalysis.DisallowNull]
    public static string? ClipboardText
    {
        get
        {
            Application.VerifyAccess();
            while (true)
            {
                MimiBool32 has;
                uint count;
                Check(
                    Mimi.mimiGetScriptedClipboardTextROP(
                        Application.Instance,
                        &has,
                        0,
                        &count,
                        null
                    ),
                    "mimiGetScriptedClipboardTextROP"
                );
                if (!has)
                    return null;
                var buffer = new byte[Math.Max(count, 1)];
                fixed (byte* b = buffer)
                {
                    var result = Mimi.mimiGetScriptedClipboardTextROP(
                        Application.Instance,
                        &has,
                        (uint)buffer.Length,
                        &count,
                        b
                    );
                    if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                        continue;
                    Check(result, "mimiGetScriptedClipboardTextROP");
                    return Utf8.Read(b);
                }
            }
        }
        set
        {
            Application.VerifyAccess();
            ArgumentNullException.ThrowIfNull(value);
            fixed (byte* t = Utf8.Bytes(value))
                Check(
                    Mimi.mimiSetScriptedClipboardTextROP(Application.Instance, t),
                    "mimiSetScriptedClipboardTextROP"
                );
        }
    }

    /// <summary>The notifications showing, oldest first.</summary>
    public static IReadOnlyList<ScriptedNotification> Notifications()
    {
        Application.VerifyAccess();
        while (true)
        {
            uint count;
            Check(
                Mimi.mimiEnumerateScriptedNotificationsROP(Application.Instance, 0, &count, null),
                "mimiEnumerateScriptedNotificationsROP"
            );
            var shown = new MimiScriptedNotificationROP[count];
            for (var i = 0; i < shown.Length; i++)
                shown[i] = new MimiScriptedNotificationROP();
            fixed (MimiScriptedNotificationROP* n = shown)
            {
                var result = Mimi.mimiEnumerateScriptedNotificationsROP(
                    Application.Instance,
                    count,
                    &count,
                    n
                );
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                Check(result, "mimiEnumerateScriptedNotificationsROP");
                var notifications = new ScriptedNotification[count];
                for (var i = 0; i < count; i++)
                    notifications[i] = new ScriptedNotification(
                        Utf8.Read(n[i].id),
                        Utf8.Read(n[i].title),
                        n[i].body is null ? null : Utf8.Read(n[i].body)
                    );
                return notifications;
            }
        }
    }

    /// <summary>Clicks a notification showing, as the user does: the app hears it
    /// (<c>Application.NotificationActivated</c>).</summary>
    public static void ClickNotification(string id)
    {
        Application.VerifyAccess();
        fixed (byte* i = Utf8.Bytes(id))
            Check(
                Mimi.mimiClickScriptedNotificationROP(Application.Instance, i),
                "mimiClickScriptedNotificationROP"
            );
    }

    /// <summary>What showing a notification answers from now on: shown, the user turned
    /// the app's off (<c>Cancelled</c>), or nothing shows them (<c>Unavailable</c>).</summary>
    public static void SetNotificationOutcome(RequestOutcome outcome)
    {
        Application.VerifyAccess();
        Check(
            Mimi.mimiSetScriptedNotificationOutcomeROP(
                Application.Instance,
                (MimiRequestOutcome)outcome
            ),
            "mimiSetScriptedNotificationOutcomeROP"
        );
    }

    /// <summary>Chooses the menu bar's item with a title, as a click does: the app's
    /// menu bar first, then the windows' own. Unlike a node's actions, the app hears
    /// it a turn later, as the platform's menus send it.</summary>
    public static void ChooseMenuBarItem(string title) =>
        ChooseGlobal(MimiMenuTarget.MIMI_MENU_TARGET_MENU_BAR, title);

    /// <summary>Chooses the tray menu's item with a title, as a click does: the app
    /// hears it a turn later.</summary>
    public static void ChooseTrayItem(string title) =>
        ChooseGlobal(MimiMenuTarget.MIMI_MENU_TARGET_TRAY, title);

    /// <summary>The menu bar's item with a title, as the app set it.</summary>
    public static ScriptedMenuItem MenuBarItem(string title) =>
        GlobalItem(MimiMenuTarget.MIMI_MENU_TARGET_MENU_BAR, title);

    /// <summary>The tray menu's item with a title, as the app set it.</summary>
    public static ScriptedMenuItem TrayItem(string title) =>
        GlobalItem(MimiMenuTarget.MIMI_MENU_TARGET_TRAY, title);

    private static uint GlobalId(MimiMenuTarget target, string title) =>
        Menus.GlobalItemId(target, title)
        ?? throw new InvalidOperationException($"No {MenuName(target)} item \"{title}\".");

    private static string MenuName(MimiMenuTarget target) =>
        target == MimiMenuTarget.MIMI_MENU_TARGET_TRAY ? "tray menu" : "menu bar";

    private static void ChooseGlobal(MimiMenuTarget target, string title)
    {
        Application.VerifyAccess();
        Check(
            Mimi.mimiChooseMenuItemROP(Application.Instance, target, GlobalId(target, title)),
            "mimiChooseMenuItemROP"
        );
    }

    private static ScriptedMenuItem GlobalItem(MimiMenuTarget target, string title)
    {
        Application.VerifyAccess();
        var state = new MimiScriptedMenuItemROP();
        Check(
            Mimi.mimiGetScriptedMenuItemROP(
                Application.Instance,
                target,
                GlobalId(target, title),
                &state
            ),
            "mimiGetScriptedMenuItemROP"
        );
        return new ScriptedMenuItem(Utf8.Read(state.title), (ScriptedMenuItemFlagsROP)state.flags);
    }

    /// <summary>The tray icon the app shows, as the scripted services hold it.</summary>
    public static ScriptedTray Tray()
    {
        Application.VerifyAccess();
        var tray = new MimiScriptedTrayROP();
        Check(Mimi.mimiGetScriptedTrayROP(Application.Instance, &tray), "mimiGetScriptedTrayROP");
        var shown = ((ScriptedTrayFlagsROP)tray.flags).HasFlag(ScriptedTrayFlagsROP.Shown);
        return new ScriptedTray(
            shown,
            shown ? Utf8.Read(tray.title) : null,
            shown && tray.tooltip is not null && *tray.tooltip != 0 ? Utf8.Read(tray.tooltip) : null
        );
    }

    /// <summary>The tray's host goes away (as a Linux panel quitting) or comes back:
    /// the app hears whether its icon shows.</summary>
    public static void SetTrayHost(bool running)
    {
        Application.VerifyAccess();
        Check(
            Mimi.mimiSetScriptedTrayHostROP(Application.Instance, running),
            "mimiSetScriptedTrayHostROP"
        );
    }
}

// Awaiting can't be in an unsafe context.
public static partial class Driver
{
    /// <summary>Takes the next request of a kind, waiting between turns for the app to
    /// make it: an alert shown after an await, say.</summary>
    public static async Task<ScriptedRequest> NextRequestAsync(
        ScriptedRequestKindROP kind,
        TimeSpan? timeout = null
    )
    {
        var until = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(2));
        while (true)
        {
            if (TakeRequest(kind) is { } request)
                return request;
            if (DateTime.UtcNow >= until)
                throw new TimeoutException($"The app asked for no {kind}.");
            await Task.Delay(10);
        }
    }
}

/// <summary>What the app asked of the scripted services, which the test took
/// (<see cref="Driver.TakeRequest"/>): read as the app asked it, then answered once,
/// as the user or the platform would.</summary>
public sealed unsafe class ScriptedRequest
{
    private readonly ulong _id;
    private bool _answered;

    internal ScriptedRequest(ulong id, MimiScriptedRequestInfoROP* info)
    {
        _id = id;
        Kind = (ScriptedRequestKindROP)info->kind;
        Flags = (ScriptedRequestFlagsROP)info->flags;
        Window = info->window.IsNull ? null : (Window)Node.Adopt(info->window);
        Title = info->title is null ? null : Utf8.Read(info->title);
        Message = info->message is null ? null : Utf8.Read(info->message);
        Style = (AlertStyle)info->style;
        Buttons = Utf8.Read(info->buttons, info->buttonCount);
        DestructiveButton = info->destructiveButton;
        Filters =
        [
            .. Enumerable
                .Range(0, (int)info->filterCount)
                .Select(i => new FileFilter(
                    Utf8.Read(info->filters[i].name),
                    Utf8.Read(info->filters[i].extensions, info->filters[i].extensionCount)
                )),
        ];
        DefaultName = info->defaultName is null ? null : Utf8.Read(info->defaultName);
        StartFolder = info->startFolder is null ? null : Utf8.ReadPath(info->startFolder);
        Paths = Utf8.ReadPaths(info->paths, info->pathCount);
        Url = info->url is null ? null : Utf8.Read(info->url);
    }

    public ScriptedRequestKindROP Kind { get; }

    public ScriptedRequestFlagsROP Flags { get; }

    /// <summary>The window it shows on; null: none named.</summary>
    public Window? Window { get; }

    /// <summary>An alert's or a dialog's title.</summary>
    public string? Title { get; }

    /// <summary>An alert's message.</summary>
    public string? Message { get; }

    public AlertStyle Style { get; }

    /// <summary>An alert's buttons, as it shows them, the default first.</summary>
    public IReadOnlyList<string> Buttons { get; }

    /// <summary>An alert's destructive button's index; -1: none.</summary>
    public int DestructiveButton { get; }

    /// <summary>A dialog's filters.</summary>
    public IReadOnlyList<FileFilter> Filters { get; }

    /// <summary>A save dialog's suggested name.</summary>
    public string? DefaultName { get; }

    /// <summary>The folder a dialog opens in; null: the platform's choice.</summary>
    public string? StartFolder { get; }

    /// <summary>A trash's items, or the one path a launch opens.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>The URL a launch opens; null: it opens a path.</summary>
    public string? Url { get; }

    /// <summary>Answers an alert with the button at an index, as the user clicks it.</summary>
    public void Choose(int button) =>
        Answer(
            () => Mimi.mimiAnswerAlertROP(Application.Instance, _id, (uint)button),
            "mimiAnswerAlertROP"
        );

    /// <summary>Answers an alert with the button with a title.</summary>
    public void Choose(string button)
    {
        var index = Buttons.ToList().IndexOf(button);
        if (index < 0)
            throw new InvalidOperationException(
                $"The alert has no button \"{button}\": {string.Join(", ", Buttons)}."
            );
        Choose(index);
    }

    /// <summary>Answers an open dialog with the items chosen; none: cancelled.</summary>
    public void Open(params IReadOnlyList<string> paths) =>
        Answer(
            () =>
            {
                using var arena = new Arena();
                var native = arena.Paths(paths, out var count);
                return Mimi.mimiAnswerOpenFileROP(Application.Instance, _id, count, native);
            },
            "mimiAnswerOpenFileROP"
        );

    /// <summary>Answers a save dialog with the path chosen; null: cancelled.</summary>
    public void Save(string? path) =>
        Answer(
            () =>
            {
                fixed (byte* p = Utf8.PathBytes(path))
                    return Mimi.mimiAnswerSaveFileROP(Application.Instance, _id, p);
            },
            "mimiAnswerSaveFileROP"
        );

    /// <summary>Answers a trash or a launch as the platform would: done, the user said
    /// no, unavailable, or failed with a message saying why. Nothing was moved or
    /// opened: the test does what it wants the platform to have done first.</summary>
    public void Answer(RequestOutcome outcome = RequestOutcome.Completed, string? message = null) =>
        Answer(
            () =>
            {
                fixed (byte* m = Utf8.Bytes(message))
                    return Mimi.mimiAnswerScriptedRequestROP(
                        Application.Instance,
                        _id,
                        (MimiRequestOutcome)outcome,
                        m
                    );
            },
            "mimiAnswerScriptedRequestROP"
        );

    private void Answer(Func<MimiResult> answer, string function)
    {
        Application.VerifyAccess();
        if (_answered)
            throw new InvalidOperationException($"The {Kind} was answered already.");
        MitsuamiException.Check(answer(), function);
        _answered = true;
    }

    public override string ToString() => $"{Kind} \"{Title ?? Url ?? string.Join(", ", Paths)}\"";
}

/// <summary>A notification showing: its id, the app's or the one it was given.</summary>
public sealed record ScriptedNotification(string Id, string Title, string? Body);

/// <summary>A menu bar's or the tray menu's item, as the app set it.</summary>
public sealed record ScriptedMenuItem(string Title, ScriptedMenuItemFlagsROP Flags)
{
    public bool IsEnabled => Flags.HasFlag(ScriptedMenuItemFlagsROP.Enabled);
    public bool IsCheckable => Flags.HasFlag(ScriptedMenuItemFlagsROP.Checkable);
    public bool IsChecked => Flags.HasFlag(ScriptedMenuItemFlagsROP.Checked);
    public bool IsRadio => Flags.HasFlag(ScriptedMenuItemFlagsROP.Radio);
}

/// <summary>The tray icon the app shows: its title and tooltip, with one.</summary>
public sealed record ScriptedTray(bool IsShown, string? Title, string? ToolTip);
