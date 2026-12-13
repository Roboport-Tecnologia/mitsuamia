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

    /// <summary>Sets a menu with <paramref name="set"/>, given its items, and gives the
    /// actions by id.</summary>
    public static Dictionary<uint, Action> Set(
        IReadOnlyList<MenuEntry> menu,
        Func<uint, nint, MimiResult> set,
        string function
    )
    {
        var flat = new List<MenuEntry?>();
        Flatten(menu, flat);
        var actions = new Dictionary<uint, Action>();
        using var arena = new Arena();
        var items = arena.Array<MimiMenuItem>(flat.Count);
        for (var i = 0; i < flat.Count; i++)
        {
            items[i] = flat[i] switch
            {
                MenuItem item => Item(item, (uint)actions.Count + 1, arena),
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
        }
        MitsuamiException.Check(set((uint)flat.Count, (nint)items), function);
        return actions;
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
        Dictionary<uint, Action> actions
    ) => Global[(window?.Handle.Value ?? 0, target)] = actions;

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

    private protected void SetMenu(MimiMenuTarget target, IReadOnlyList<MenuEntry> menu)
    {
        _menuActions ??= [];
        _menuActions[target] = Menus.Set(
            menu,
            (count, items) => Mimi.mimiSetMenu(Handle, target, count, (MimiMenuItem*)items),
            "mimiSetMenu"
        );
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

    private protected IReadOnlyList<Shortcut> KeysCore
    {
        get => _keys;
        set
        {
            var keys = value.Select(k => k.ToNative()).ToArray();
            fixed (MimiShortcut* k = keys)
                Check(Mimi.mimiSetKeys(Handle, (uint)keys.Length, k));
            _keys = value;
        }
    }
    private IReadOnlyList<Shortcut> _keys = [];

    // Handlers of the events the generated members of the kinds that take them add to.
    private protected Action<Shortcut>? _keyPressed;
    private protected Action<IReadOnlyList<string>>? _filesDropped;
    private protected Action<bool>? _fileDropHoverChanged;

    private protected void AcceptFilesCore(FileDropFlags flags, IReadOnlyList<string> extensions)
    {
        using var arena = new Arena();
        var info = new MimiFileDropInfo
        {
            flags = (MimiFileDropFlags)flags,
            extensionCount = (uint)extensions.Count,
            extensions = arena.Strings(extensions.ToArray()),
        };
        Check(Mimi.mimiSetFileDrop(Handle, &info));
    }

    private protected void RefuseFilesCore() => Check(Mimi.mimiSetFileDrop(Handle, null));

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
                _filesDropped?.Invoke(Utf8.Read(dropped->paths, dropped->pathCount));
                return true;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_FILE_DROP_HOVER_CHANGED:
                _fileDropHoverChanged?.Invoke(((MimiEventDataFileDropHoverChanged*)e)->hovering);
                return true;
            default:
                return false;
        }
    }

    private protected void SetPixelsCore(
        int width,
        int height,
        ReadOnlySpan<byte> rgba,
        float scale = 1,
        int rowPitch = 0
    )
    {
        fixed (byte* data = rgba)
        {
            var pixels = new MimiImagePixels
            {
                width = (uint)width,
                height = (uint)height,
                rowPitch = (uint)(rowPitch == 0 ? width * 4 : rowPitch),
                scale = scale,
                data = data,
            };
            Check(Mimi.mimiSetImagePixels(Handle, &pixels));
        }
    }

    private protected void SetVectorIconCore(string pathData, Rect viewBox)
    {
        var box = viewBox.ToNative();
        fixed (byte* p = Utf8.Bytes(pathData))
            Check(Mimi.mimiSetVectorIcon(Handle, p, &box));
    }
}

public partial class MenuButton
{
    /// <summary>The menu it opens.</summary>
    public IReadOnlyList<MenuEntry> Menu
    {
        get => _menu;
        set
        {
            SetMenu(MimiMenuTarget.MIMI_MENU_TARGET_BUTTON_MENU, value);
            _menu = value;
        }
    }
    private IReadOnlyList<MenuEntry> _menu = [];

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

public partial class SplitButton
{
    /// <summary>The menu its arrow opens; its button raises <see cref="Clicked"/>.</summary>
    public IReadOnlyList<MenuEntry> Menu
    {
        get => _menu;
        set
        {
            SetMenu(MimiMenuTarget.MIMI_MENU_TARGET_BUTTON_MENU, value);
            _menu = value;
        }
    }
    private IReadOnlyList<MenuEntry> _menu = [];
}

/// <summary>The app's icon in the system's tray or status area, with its menu.</summary>
public sealed record TrayIcon(string Title, IReadOnlyList<MenuEntry> Menu)
{
    public string? IconName { get; init; }
    public string? IconFile { get; init; }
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
        var actions = Menus.Set(
            icon.Menu,
            (count, items) =>
            {
                using var arena = new Arena();
                var info = new MimiTrayInfo
                {
                    title = arena.String(icon.Title),
                    iconName = arena.String(icon.IconName),
                    iconFile = arena.String(icon.IconFile),
                    tooltip = arena.String(icon.ToolTip),
                    itemCount = count,
                    items = (MimiMenuItem*)items,
                };
                return Mimi.mimiSetTray(Application.Instance, &info);
            },
            "mimiSetTray"
        );
        Menus.SetGlobal(null, MimiMenuTarget.MIMI_MENU_TARGET_TRAY, actions);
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
