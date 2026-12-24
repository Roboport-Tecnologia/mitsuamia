using System.Windows.Input;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>An entry of a menu: <see cref="MenuItem"/>, <see cref="MenuSeparator"/> or <see cref="Submenu"/>.</summary>
public abstract record MenuEntry;

/// <summary>A menu item: its title, what it does, and how it shows.</summary>
public sealed record MenuItem(string Title, Action? Action = null) : MenuEntry
{
    /// <summary>A menu item that runs a command, disabled while it can't execute.</summary>
    public MenuItem(string title, ICommand command, object? parameter = null)
        : this(title, () =>
        {
            if (command.CanExecute(parameter))
                command.Execute(parameter);
        })
    {
        IsEnabled = command.CanExecute(parameter);
    }

    public Shortcut? Shortcut { get; init; }
    public bool IsEnabled { get; init; } = true;

    /// <summary>Its check mark: null for none.</summary>
    public bool? IsChecked { get; init; }

    /// <summary>Its mark is a radio button's, not a checkbox's.</summary>
    public bool IsRadio { get; init; }

    /// <summary>An item every app has, which a platform may move (macOS's app menu). Menu bars only.</summary>
    public MenuRole Role { get; init; }
}

/// <summary>A line between a menu's groups.</summary>
public sealed record MenuSeparator : MenuEntry;

/// <summary>A menu in a menu.</summary>
public sealed record Submenu(string Title, IReadOnlyList<MenuEntry> Items) : MenuEntry;

/// <summary>Menus in the C API's flat form, and what each item does, by the id it got.</summary>
internal static unsafe class Menus
{
    /// <summary>The actions of the app's menu bar and its tray's menu, which no node has.</summary>
    private static readonly Dictionary<
        (ulong Window, MimiMenuTarget Target),
        Dictionary<uint, Action>
    > Global = [];

    /// <summary>Their items' ids by title, what a test chooses them by.</summary>
    private static readonly Dictionary<
        (ulong Window, MimiMenuTarget Target),
        Dictionary<string, uint>
    > GlobalTitles = [];

    /// <summary>Sets a menu with <paramref name="set"/>, given its items, and gives the
    /// actions by id.</summary>
    public static Dictionary<uint, Action> Set(
        IReadOnlyList<MenuEntry> menu,
        Func<uint, nint, MimiResult> set,
        string function,
        Dictionary<string, uint>? titles = null,
        uint firstId = 1
    )
    {
        var actions = new Dictionary<uint, Action>();
        using var arena = new Arena();
        var items = Items(menu, arena, actions, out var count, titles, firstId: firstId);
        MitsuamiException.Check(set(count, (nint)items), function);
        return actions;
    }

    /// <summary>The next menu bar's first id.</summary>
    private static uint _nextBarId = 1;

    /// <summary>A menu bar, the app's or a window's: its items' ids follow every menu
    /// bar's set before, so no two bars share one. The testing extension chooses a
    /// menu bar's item by its id alone.</summary>
    public static Dictionary<uint, Action> SetBar(
        IReadOnlyList<MenuEntry> menu,
        Func<uint, nint, MimiResult> set,
        Dictionary<string, uint> titles
    )
    {
        var actions = Set(menu, set, "mimiSetMenuBar", titles, _nextBarId);
        _nextBarId += (uint)actions.Count;
        return actions;
    }

    /// <summary>A menu in the C API's flat form, in <paramref name="arena"/>: its items'
    /// ids follow those <paramref name="actions"/> has, so menus that share an event
    /// (a sidebar's items') tell their items apart. <paramref name="titles"/>, if
    /// given, gets each item's id by its title, the first of a title, after
    /// <paramref name="prefix"/>: what a test chooses it by.</summary>
    public static MimiMenuItem* Items(
        IReadOnlyList<MenuEntry> menu,
        Arena arena,
        Dictionary<uint, Action> actions,
        out uint count,
        Dictionary<string, uint>? titles = null,
        string prefix = "",
        uint firstId = 1
    )
    {
        var flat = new List<MenuEntry?>();
        Flatten(menu, flat);
        var items = arena.Array<MimiMenuItem>(flat.Count);
        for (var i = 0; i < flat.Count; i++)
        {
            items[i] = flat[i] switch
            {
                MenuItem item => Item(item, firstId + (uint)actions.Count, arena),
                MenuSeparator => new MimiMenuItem
                {
                    kind = MimiMenuItemKind.MIMI_MENU_ITEM_KIND_SEPARATOR,
                },
                Submenu sub => new MimiMenuItem
                {
                    kind = MimiMenuItemKind.MIMI_MENU_ITEM_KIND_SUBMENU_BEGIN,
                    title = arena.String(sub.Title),
                },
                _ => new MimiMenuItem { kind = MimiMenuItemKind.MIMI_MENU_ITEM_KIND_SUBMENU_END },
            };
            if (flat[i] is MenuItem { Action: { } action })
                actions[items[i].id] = action;
            else if (flat[i] is MenuItem)
                actions[items[i].id] = static () => { };
            if (flat[i] is MenuItem titled)
                titles?.TryAdd(prefix + titled.Title, items[i].id);
        }
        count = (uint)flat.Count;
        return items;
    }

    private static MimiMenuItem Item(MenuItem item, uint id, Arena arena) =>
        new()
        {
            kind = MimiMenuItemKind.MIMI_MENU_ITEM_KIND_ITEM,
            title = arena.String(item.Title),
            id = id,
            check = item.IsChecked switch
            {
                null => MimiMenuCheck.MIMI_MENU_CHECK_NONE,
                true => item.IsRadio
                    ? MimiMenuCheck.MIMI_MENU_CHECK_RADIO_ON
                    : MimiMenuCheck.MIMI_MENU_CHECK_CHECKBOX_ON,
                false => item.IsRadio
                    ? MimiMenuCheck.MIMI_MENU_CHECK_RADIO_OFF
                    : MimiMenuCheck.MIMI_MENU_CHECK_CHECKBOX_OFF,
            },
            role = (MimiMenuRole)item.Role,
            shortcut = item.Shortcut?.ToNative() ?? default,
            disabled = !item.IsEnabled,
        };

    /// <summary>Submenus between their begin and their end (null).</summary>
    private static void Flatten(IReadOnlyList<MenuEntry> menu, List<MenuEntry?> flat)
    {
        foreach (var entry in menu)
        {
            flat.Add(entry);
            if (entry is Submenu sub)
            {
                Flatten(sub.Items, flat);
                flat.Add(null);
            }
        }
    }

    public static void SetGlobal(
        Window? window,
        MimiMenuTarget target,
        Dictionary<uint, Action> actions,
        Dictionary<string, uint> titles
    )
    {
        Global[(window?.Handle.Value ?? 0, target)] = actions;
        GlobalTitles[(window?.Handle.Value ?? 0, target)] = titles;
    }

    /// <summary>The id of the menu bar's or the tray's item with a title. The menu
    /// bars are looked in as the testing extension looks: the app's first, then the
    /// windows' own, by handle.</summary>
    public static uint? GlobalItemId(MimiMenuTarget target, string title) =>
        GlobalTitles
            .Where(k => k.Key.Target == target)
            .OrderBy(k => k.Key.Window)
            .Select(k => k.Value.TryGetValue(title, out var id) ? id : (uint?)null)
            .FirstOrDefault(id => id is not null);

    /// <summary>A window went: its menu bar's actions go with it.</summary>
    public static void Forget(Window window)
    {
        foreach (var target in Global.Keys.Where(k => k.Window == window.Handle.Value).ToArray())
        {
            Global.Remove(target);
            GlobalTitles.Remove(target);
        }
    }

    /// <summary>The app ended: its menu bar and tray went with it, and the next run
    /// starts with none.</summary>
    public static void ForgetAll()
    {
        Global.Clear();
        GlobalTitles.Clear();
    }

    /// <summary>An item chosen from a menu no node has: the menu bar or the tray's.</summary>
    public static void Chosen(MimiEventDataMenuItemChosen* e)
    {
        if (
            Global.TryGetValue((e->node.Value, e->menu), out var actions)
            && actions.TryGetValue(e->itemId, out var action)
        )
            action();
    }
}

public abstract unsafe partial class Node
{
    private Dictionary<MimiMenuTarget, Dictionary<uint, Action>>? _menuActions;
    private Dictionary<MimiMenuTarget, Dictionary<string, uint>>? _menuTitles;

    /// <summary>A menu item's id by its title (a sidebar item's: the item's title, a
    /// NUL, its own): what the testing extension chooses it by. A menu built as it
    /// opens is asked of its builder: it's built again as the choice opens it, its
    /// items numbered the same way.</summary>
    internal uint? MenuItemId(MimiMenuTarget target, string key)
    {
        if (_menuBuilders?.GetValueOrDefault(target) is { } build)
        {
            var titles = new Dictionary<string, uint>();
            using var arena = new Arena();
            Menus.Items(build(), arena, [], out _, titles);
            return titles.TryGetValue(key, out var built) ? built : null;
        }
        return _menuTitles?.GetValueOrDefault(target)?.TryGetValue(key, out var id) == true
            ? id
            : null;
    }

    private Dictionary<MimiMenuTarget, Func<IReadOnlyList<MenuEntry>>>? _menuBuilders;

    /// <summary>Its context menu, shown on the platform's own gestures (right-click,
    /// Control-click, long press, the Menu key); empty: none. A child without one
    /// shows its container's.</summary>
    public IReadOnlyList<MenuEntry> ContextMenu
    {
        get => _contextMenu;
        set
        {
            SetMenu(MimiMenuTarget.MIMI_MENU_TARGET_CONTEXT_MENU, value);
            _contextMenu = value;
        }
    }
    private IReadOnlyList<MenuEntry> _contextMenu = [];

    /// <summary>Builds its context menu each time it opens, for one that depends on
    /// what's selected then. Null: <see cref="ContextMenu"/> is shown.</summary>
    public Func<IReadOnlyList<MenuEntry>>? ContextMenuBuilder
    {
        get => _menuBuilders?.GetValueOrDefault(MimiMenuTarget.MIMI_MENU_TARGET_CONTEXT_MENU);
        set =>
            SetMenuBuilder(
                MimiMenuTarget.MIMI_MENU_TARGET_CONTEXT_MENU,
                MimiBoolProperty.MIMI_BOOL_PROPERTY_BUILDS_CONTEXT_MENU,
                value
            );
    }

    /// <summary>What a menu the node's own call set (a sidebar's items') does.</summary>
    private protected void SetMenuActions(
        MimiMenuTarget target,
        Dictionary<uint, Action> actions,
        Dictionary<string, uint> titles
    )
    {
        _menuActions ??= [];
        _menuActions[target] = actions;
        _menuTitles ??= [];
        _menuTitles[target] = titles;
    }

    private protected void SetMenu(MimiMenuTarget target, IReadOnlyList<MenuEntry> menu)
    {
        var titles = new Dictionary<string, uint>();
        _menuActions ??= [];
        _menuActions[target] = Menus.Set(
            menu,
            (count, items) => Mimi.mimiSetMenu(Handle, target, count, (MimiMenuItem*)items),
            "mimiSetMenu",
            titles
        );
        _menuTitles ??= [];
        _menuTitles[target] = titles;
    }

    private protected void SetMenuBuilder(
        MimiMenuTarget target,
        MimiBoolProperty builds,
        Func<IReadOnlyList<MenuEntry>>? builder
    )
    {
        _menuBuilders ??= [];
        if (builder is null)
            _menuBuilders.Remove(target);
        else
            _menuBuilders[target] = builder;
        SetBool(builds, builder is not null);
    }
}

// Menu buttons' and split buttons' Menu is generated, from
// MIMI_MENU_TARGET_BUTTON_MENU's kinds.

public partial class MenuButton
{
    /// <summary>Builds its menu each time it opens. Null: <see cref="Menu"/> is shown.</summary>
    public Func<IReadOnlyList<MenuEntry>>? MenuBuilder
    {
        get => _menuBuilder;
        set
        {
            SetMenuBuilder(
                MimiMenuTarget.MIMI_MENU_TARGET_BUTTON_MENU,
                MimiBoolProperty.MIMI_BOOL_PROPERTY_BUILDS_BUTTON_MENU,
                value
            );
            _menuBuilder = value;
        }
    }
    private Func<IReadOnlyList<MenuEntry>>? _menuBuilder;
}

/// <summary>The app's icon in the system's tray or status area, with its menu.</summary>
public sealed record TrayIcon(string Title, IReadOnlyList<MenuEntry> Menu)
{
    public string? IconName { get; init; }
    public string? IconFile { get; init; }

    /// <summary>The icon's file in memory (a PNG), for one the app carries.</summary>
    public ReadOnlyMemory<byte> IconData { get; init; }

    /// <summary>The icon to show while the system is dark, as a file or in memory;
    /// none: <see cref="IconFile"/> or <see cref="IconData"/> there too.</summary>
    public string? DarkIconFile { get; init; }
    public ReadOnlyMemory<byte> DarkIconData { get; init; }

    public string? ToolTip { get; init; }
}

public static unsafe partial class Tray
{
    /// <summary>Shows the tray icon, or changes it; null takes it away.</summary>
    public static void Set(TrayIcon? icon)
    {
        Application.VerifyAccess();
        if (icon is null)
        {
            MitsuamiException.Check(Mimi.mimiRemoveTray(Application.Instance), "mimiRemoveTray");
            return;
        }
        var titles = new Dictionary<string, uint>();
        var actions = Menus.Set(
            icon.Menu,
            (count, items) =>
            {
                using var arena = new Arena();
                var info = new MimiTrayInfo
                {
                    title = arena.String(icon.Title),
                    iconName = arena.String(icon.IconName),
                    iconFile = arena.Path(icon.IconFile),
                    iconDataSize = (uint)icon.IconData.Length,
                    iconData = Bytes(arena, icon.IconData.Span),
                    darkIconFile = arena.Path(icon.DarkIconFile),
                    darkIconDataSize = (uint)icon.DarkIconData.Length,
                    darkIconData = Bytes(arena, icon.DarkIconData.Span),
                    tooltip = arena.String(icon.ToolTip),
                    itemCount = count,
                    items = (MimiMenuItem*)items,
                };
                return Mimi.mimiSetTray(Application.Instance, &info);
            },
            "mimiSetTray",
            titles
        );
        Menus.SetGlobal(null, MimiMenuTarget.MIMI_MENU_TARGET_TRAY, actions, titles);
    }

    /// <summary>A copy of the bytes for the call; none: null.</summary>
    private static byte* Bytes(Arena arena, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return null;
        var copy = arena.Array<byte>(bytes.Length);
        bytes.CopyTo(new Span<byte>(copy, bytes.Length));
        return copy;
    }

    /// <summary>Whether the platform shows the tray icon: some desktops have no tray.</summary>
    public static bool IsShown
    {
        get
        {
            Application.VerifyAccess();
            MimiBool32 shown;
            MitsuamiException.Check(
                Mimi.mimiGetTrayShown(Application.Instance, &shown),
                "mimiGetTrayShown"
            );
            return shown;
        }
    }
}
