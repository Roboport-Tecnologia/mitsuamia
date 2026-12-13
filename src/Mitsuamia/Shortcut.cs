using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>A key with its modifiers: a menu item's shortcut, or a key a node
/// takes. <c>"Primary+S"</c> converts: Primary is ⌘ on macOS and Ctrl elsewhere.</summary>
public readonly record struct Shortcut(Key Key, char Character, ShortcutModifierFlags Modifiers)
{
    /// <summary>A character's key (<c>'s'</c>), with modifiers.</summary>
    public Shortcut(char character, ShortcutModifierFlags modifiers = ShortcutModifierFlags.None)
        : this(Key.Character, char.ToLowerInvariant(character), modifiers) { }

    /// <summary>A named key (<see cref="Key.Escape"/>), with modifiers.</summary>
    public Shortcut(Key key, ShortcutModifierFlags modifiers = ShortcutModifierFlags.None)
        : this(key, '\0', modifiers) { }

    /// <summary>⌘ on macOS, Ctrl elsewhere, with a character: <c>Shortcut.Primary('s')</c>.</summary>
    public static Shortcut Primary(char character) => new(character, ShortcutModifierFlags.Primary);

    /// <summary>A function key: F1 is 1.</summary>
    public static Shortcut Function(
        int number,
        ShortcutModifierFlags modifiers = ShortcutModifierFlags.None
    ) => new(Key.Function, (char)number, modifiers);

    /// <summary>Reads <c>"Primary+Shift+S"</c>, <c>"Escape"</c>, <c>"Alt+F4"</c>.</summary>
    public static Shortcut Parse(string text)
    {
        var parts = text.Split(
            '+',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
        );
        var modifiers = ShortcutModifierFlags.None;
        foreach (var part in parts[..^1])
            modifiers |= Enum.Parse<ShortcutModifierFlags>(
                part is "Ctrl" or "Cmd" ? "Primary" : part,
                ignoreCase: true
            );
        var key = parts[^1];
        if (key.Length == 1)
            return new Shortcut(key[0], modifiers);
        if (key.Length > 1 && key[0] is 'F' or 'f' && int.TryParse(key[1..], out var f))
            return Function(f, modifiers);
        return new Shortcut(Enum.Parse<Key>(key, ignoreCase: true), modifiers);
    }

    public static implicit operator Shortcut(string text) => Parse(text);

    internal MimiShortcut ToNative() =>
        new()
        {
            key = (MimiKey)Key,
            character = Character,
            modifiers = (MimiShortcutModifierFlags)Modifiers,
        };

    public override string ToString()
    {
        var mods =
            Modifiers == ShortcutModifierFlags.None
                ? ""
                : string.Join("+", Modifiers.ToString().Split(", ")) + "+";
        return Key switch
        {
            Key.Character => mods + char.ToUpperInvariant(Character),
            Key.Function => $"{mods}F{(int)Character}",
            _ => mods + Key,
        };
    }
}
