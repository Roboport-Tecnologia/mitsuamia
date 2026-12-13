// Search input, as mitsuami's examples/search_input.rs:
// - a list of fruit, filtered as the platform asks for searches: once typing
//   pauses on AppKit, GTK and Qt, at once on WinUI, on Return, and when the
//   field is cleared;
// - suggestions: fruit starting with what's typed, in a list under the field,
//   each with its colour on a second line. The field keeps the keyboard: the
//   arrows move through the list, Return or a click picks, Escape hides it;
// - Open Quickly, as Xcode's: the field takes the arrows and Return before its
//   own editing, to move through the fruit listed beside it while typing goes
//   on in the field;
// - a playground: what's typed next to what was searched for, and how many
//   searches came, with switches to search only on Return and to turn the
//   field off;
// - a raw platform setting, on the native field: when each platform searches
//   is its own.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class SearchInputPage
{
    private static readonly string[] Fruit =
    [
        "Apple",
        "Apricot",
        "Banana",
        "Blackberry",
        "Cherry",
        "Grape",
        "Lemon",
        "Mango",
        "Orange",
        "Peach",
        "Pear",
        "Plum",
    ];

    public static Node Build(Shell shell) =>
        Ui.Page(FindFruit(), SuggestFruit(), OpenQuickly(), Playground(), PlatformOption());

    /// <summary>The fruit holding <paramref name="query"/>, case aside.</summary>
    private static string[] Matching(string query) =>
        [.. Fruit.Where(f => f.Contains(query, StringComparison.OrdinalIgnoreCase))];

    private static Node FindFruit()
    {
        var field = new SearchInput { AccessibleName = "Fruit", Placeholder = "Search fruit" };
        var found = new TextBlock(string.Join(", ", Fruit));
        field.Searched += query =>
            found.Text = Matching(query) switch
            {
                [] => "No fruit matches",
                var f => string.Join(", ", f),
            };
        return Ui.Section("Find a fruit", field, found);
    }

    private static string Colour(string fruit) =>
        fruit switch
        {
            "Banana" or "Lemon" or "Mango" => "Yellow",
            "Orange" or "Apricot" or "Peach" => "Orange",
            "Blackberry" or "Grape" or "Plum" => "Purple",
            "Pear" => "Green",
            _ => "Red",
        };

    /// <summary>Fruit starting with what's typed, suggested under the field.</summary>
    private static Node SuggestFruit()
    {
        var field = new SearchInput
        {
            AccessibleName = "Suggested fruit",
            Placeholder = "Type a, b, p…",
            Width = 280,
            AlignSelf = Align.Start,
        };
        var picked = new TextBlock("Nothing picked yet.");
        string[] shown = [];
        void Suggest(string typed)
        {
            shown =
            [
                .. Fruit.Where(f =>
                    typed.Length > 0 && f.StartsWith(typed, StringComparison.OrdinalIgnoreCase)
                ),
            ];
            field.Suggestions = [.. shown.Select(f => (f, (string?)Colour(f)))];
        }
        field.TextChanged += Suggest;
        field.SuggestionChosen += index =>
        {
            if (index >= shown.Length)
                return;
            var fruit = shown[index];
            picked.Text = $"Picked {fruit}.";
            // Setting the text raises no TextChanged: the list follows it here.
            field.Text = fruit;
            Suggest(fruit);
        };
        return Ui.Section("Suggestions", field, picked);
    }

    /// <summary>A field that moves through the list beside it while it keeps the
    /// keyboard: its own keys come before its editing.</summary>
    private static Node OpenQuickly()
    {
        var field = new SearchInput
        {
            AccessibleName = "Open Quickly",
            Placeholder = "Open Quickly",
            Width = 280,
            Keys = [new(Key.Down), new(Key.Up), new(Key.Enter)],
        };
        var opened = new TextBlock("Nothing opened yet.");
        var names = Fruit.Select(f => new TextBlock(f)).ToArray();
        var typed = "";
        var marked = 0;
        // Every fruit, shown while it matches, the marked one in bold.
        string[] Show()
        {
            var matches = Matching(typed);
            for (var i = 0; i < Fruit.Length; i++)
            {
                var at = Array.IndexOf(matches, Fruit[i]);
                names[i].IsHidden = at < 0;
                names[i].FontWeight = at == marked ? FontWeight.Bold : FontWeight.Regular;
            }
            return matches;
        }
        // Typing starts the marking over at the first match.
        field.TextChanged += text =>
        {
            typed = text;
            marked = 0;
            Show();
        };
        field.KeyPressed += key =>
        {
            var matches = Matching(typed);
            switch (key.Key)
            {
                case Key.Down:
                    marked = Math.Min(marked + 1, Math.Max(matches.Length - 1, 0));
                    break;
                case Key.Up:
                    marked = Math.Max(marked - 1, 0);
                    break;
                case Key.Enter:
                    if (marked < matches.Length)
                        opened.Text = $"Opened {matches[marked]}.";
                    return;
            }
            Show();
        };
        Show();
        var list = new Column(names) { Gap = Spacing.Xs };
        return Ui.Section(
            "Open Quickly",
            new Row(field, list) { Gap = Spacing.Xl, AlignItems = Align.Start },
            opened
        );
    }

    /// <summary>What the field holds, and what the platform asked to search for.</summary>
    private static Node Playground()
    {
        var field = new SearchInput { AccessibleName = "Playground" };
        var onReturn = new Switch("Search on Return");
        var enabled = new Switch("Enabled") { IsChecked = true };
        var caption = Ui.Caption("Typed \"\"; no search yet");
        string? searched = null;
        var searches = 0;
        void Say() =>
            caption.Text = searched is null
                ? $"Typed \"{field.Text}\"; no search yet"
                : $"Typed \"{field.Text}\"; searched for \"{searched}\" ({searches} searches)";
        field.TextChanged += _ => Say();
        field.Searched += query =>
        {
            searched = query;
            searches++;
            Say();
        };
        onReturn.Toggled += on => field.SearchesOnReturn = on;
        enabled.Toggled += on => field.IsEnabled = on;

        var form = Ui.Form();
        form.Add(
            new TextBlock("Search"),
            field,
            new TextBlock("Search on Return"),
            onReturn,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, caption);
    }

    /// <summary>A setting only this platform has, straight on the native field.</summary>
    private static Node PlatformOption()
    {
        var plain = new SearchInput { AccessibleName = "Plain", Placeholder = "Plain" };
        var tweaked = new SearchInput { AccessibleName = "Tweaked", Placeholder = "Tweaked" };
        var (plainCount, tweakedCount) = (0, 0);
        var searches = Ui.Caption("Searches: 0 plain, 0 tweaked");
        void Say() => searches.Text = $"Searches: {plainCount} plain, {tweakedCount} tweaked";
        plain.Searched += _ =>
        {
            plainCount++;
            Say();
        };
        tweaked.Searched += _ =>
        {
            tweakedCount++;
            Say();
        };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(NativeToolkit.AppKit, field =>
                    ObjC.SendPointer(field, "setSendsSearchStringImmediately:", 1)
                ) =>
                "AppKit: sendsSearchStringImmediately searches on every keystroke, without waiting for a pause.",
            NativeToolkit.Gtk
                when Ui.GtkSetInt(tweaked, "gtk_search_entry_set_search_delay", 1000) =>
                "GTK: search-delay waits a second after typing stops before it searches, not 150 ms.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    QtBool(item, "delaySearch", true)
                ) =>
                "Kirigami: delaySearch waits 2 seconds after typing stops before it searches, for slow searches.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, box =>
                    Ui.WinUiProperty(box, "Header", "Find in mail")
                ) =>
                "WinUI: Header draws a caption above the search box, WinUI's own way to label it.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", plain, tweaked, searches, Ui.Caption(about));
    }

    /// <summary>Sets a QML bool property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> does a real.</summary>
    private static unsafe void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }
}
