using Mitsuamia.Interop;

namespace Mitsuamia;

public unsafe partial class Slider
{
    /// <summary>Its range, and its step (0: the platform's). Set it before its value,
    /// which it clamps.</summary>
    public void SetRange(double min, double max, double step = 0) =>
        Check(Mimi.mimiSetNumberRange(Handle, min, max, step));
}

public unsafe partial class NumberInput
{
    /// <summary>Its range, and its step (0: the platform's). Set it before its value,
    /// which it clamps.</summary>
    public void SetRange(double min, double max, double step = 0) =>
        Check(Mimi.mimiSetNumberRange(Handle, min, max, step));
}

public unsafe partial class SearchInput
{
    /// <summary>What it suggests for its text: titles, and details under them. Picking
    /// one raises <see cref="SuggestionChosen"/> with its index.</summary>
    public IReadOnlyList<(string Title, string? Detail)> Suggestions
    {
        get => _suggestions;
        set
        {
            using var titles = new Utf8Array(value.Select(s => s.Title).ToArray());
            using var details = new Utf8Array(value.Select(s => s.Detail).ToArray());
            Check(
                Mimi.mimiSetSuggestions(Handle, (uint)value.Count, titles.Pointer, details.Pointer)
            );
            _suggestions = value;
        }
    }
    private IReadOnlyList<(string, string?)> _suggestions = [];

    /// <summary>Selects text, by UTF-16 index as C# strings count it.</summary>
    public void Select(int start, int length) => TextSelection.Select(this, Text, start, length);
}

public unsafe partial class TextInput
{
    /// <summary>Selects text, by UTF-16 index as C# strings count it.</summary>
    public void Select(int start, int length) => TextSelection.Select(this, Text, start, length);

    /// <summary>Selects all its text.</summary>
    public void SelectAll() => Select(0, Text.Length);
}

public unsafe partial class TextArea
{
    /// <summary>Selects text, by UTF-16 index as C# strings count it.</summary>
    public void Select(int start, int length) => TextSelection.Select(this, Text, start, length);

    /// <summary>How far the platform's text areas inset their text: to line other
    /// text up with it.</summary>
    public static Edges TextInsets
    {
        get
        {
            Application.VerifyAccess();
            MimiInsets insets;
            MitsuamiException.Check(
                Mimi.mimiGetTextAreaInsets(Application.Instance, &insets),
                "mimiGetTextAreaInsets"
            );
            return new Edges(insets.top, insets.end, insets.bottom, insets.start);
        }
    }
}

internal static class TextSelection
{
    /// <summary>The C API counts characters as people see them (grapheme clusters),
    /// as <see cref="System.Globalization.StringInfo"/> does; C# strings count UTF-16 units.</summary>
    public static void Select(Node node, string text, int start, int length)
    {
        static uint Graphemes(string s, int units)
        {
            var span = s.AsSpan(0, Math.Clamp(units, 0, s.Length));
            uint count = 0;
            while (!span.IsEmpty)
            {
                span = span[System.Globalization.StringInfo.GetNextTextElementLength(span)..];
                count++;
            }
            return count;
        }
        MitsuamiException.Check(
            Mimi.mimiSelectText(
                node.Handle,
                Graphemes(text, start),
                Graphemes(text, start + length)
            ),
            "mimiSelectText"
        );
    }
}

/// <summary>An item of a sidebar.</summary>
public sealed record SidebarItem(string Title, string? Icon = null, string? Subtitle = null);

/// <summary>A sidebar's section: a title over its items.</summary>
public sealed record SidebarSection(string Title, params IReadOnlyList<SidebarItem> Items);

public unsafe partial class Sidebar
{
    /// <summary>Its items, in sections. <see cref="SelectedIndex"/> counts items across
    /// sections.</summary>
    public IReadOnlyList<SidebarSection> Sections
    {
        get => _sections;
        set
        {
            using var arena = new Arena();
            var sections = arena.Array<MimiSidebarSection>(value.Count);
            for (var i = 0; i < value.Count; i++)
            {
                var items = arena.Array<MimiSidebarItem>(value[i].Items.Count);
                for (var j = 0; j < value[i].Items.Count; j++)
                {
                    var item = value[i].Items[j];
                    items[j] = new MimiSidebarItem
                    {
                        title = arena.String(item.Title),
                        icon = arena.String(item.Icon),
                        subtitle = arena.String(item.Subtitle),
                    };
                }
                sections[i] = new MimiSidebarSection
                {
                    title = arena.String(value[i].Title),
                    itemCount = (uint)value[i].Items.Count,
                    items = items,
                };
            }
            Check(Mimi.mimiSetSidebarSections(Handle, (uint)value.Count, sections));
            _sections = value;
        }
    }
    private IReadOnlyList<SidebarSection> _sections = [];
}

public unsafe partial class GpuSurface
{
    /// <summary>Takes the native surface for a render thread, once it's ready
    /// (<see cref="Ready"/>): it stays alive, after the node too, until disposed.</summary>
    public AcquiredSurface Acquire()
    {
        MimiSurface surface;
        Check(Mimi.mimiAcquireSurface(Handle, &surface));
        return new AcquiredSurface(surface);
    }

    /// <summary>Shows a cursor of the app's over it: premultiplied RGBA, with its hotspot.</summary>
    public void SetCursorImage(
        int width,
        int height,
        ReadOnlySpan<byte> rgba,
        Point hotspot,
        float scale = 1
    )
    {
        fixed (byte* data = rgba)
        {
            var pixels = new MimiImagePixels
            {
                width = (uint)width,
                height = (uint)height,
                rowPitch = (uint)width * 4,
                scale = scale,
                data = data,
            };
            Check(Mimi.mimiSetCursorImage(Handle, &pixels, hotspot.ToNative()));
        }
    }

    /// <summary>Where the text cursor is, so input methods show by it.</summary>
    public void SetTextCursor(Rect? rect)
    {
        var r = rect?.ToNative() ?? default;
        Check(Mimi.mimiSetTextCursor(Handle, rect is null ? null : &r));
    }
}

/// <summary>A GPU surface's native surface, for a render thread: any thread may use
/// it. The platform's handles come from its surface extension
/// (<c>mimiGetWaylandSurfaceROP</c>…), given <see cref="Handle"/>.</summary>
public sealed unsafe class AcquiredSurface : IDisposable
{
    internal AcquiredSurface(MimiSurface handle) => Handle = handle;

    public MimiSurface Handle { get; private set; }

    /// <summary>Its size in pixels, and its pixels to the point.</summary>
    public SurfaceSize Size
    {
        get
        {
            MimiSurfaceSize size;
            MitsuamiException.Check(Mimi.mimiGetSurfaceSize(Handle, &size), "mimiGetSurfaceSize");
            return SurfaceSize.From(size);
        }
    }

    public void Dispose()
    {
        if (Handle.IsNull)
            return;
        Mimi.mimiReleaseSurface(Handle);
        Handle = default;
    }
}

/// <summary>The app's translations, in Fluent (<c>.ftl</c>), and the language shown.</summary>
public static unsafe class Translations
{
    /// <summary>Sets the app's translations, by language (<c>"pt-BR"</c>), and the one
    /// shown when none of the user's is there (null: the first).</summary>
    public static void SetLocales(
        IReadOnlyDictionary<string, string> sources,
        string? fallback = null
    )
    {
        Application.VerifyAccess();
        using var arena = new Arena();
        var locales = arena.Array<MimiLocale>(sources.Count);
        var i = 0;
        foreach (var (language, source) in sources)
            locales[i++] = new MimiLocale
            {
                language = arena.String(language),
                source = arena.String(source),
            };
        MitsuamiException.Check(
            Mimi.mimiSetLocales(
                Application.Instance,
                (uint)sources.Count,
                locales,
                arena.String(fallback)
            ),
            "mimiSetLocales"
        );
    }

    /// <summary>A message in the app's language, with its arguments (<c>{ $count }</c>),
    /// which are strings, numbers or moments (<see cref="DateTimeOffset"/>).</summary>
    public static string Translate(
        string id,
        params IReadOnlyList<(string Name, object Value)> args
    )
    {
        Application.VerifyAccess();
        using var arena = new Arena();
        var native = arena.Array<MimiTranslationArg>(args.Count);
        for (var i = 0; i < args.Count; i++)
        {
            native[i] = new MimiTranslationArg { name = arena.String(args[i].Name) };
            if (args[i].Value is DateTimeOffset or DateTime)
            {
                var moment = args[i].Value is DateTime d
                    ? new DateTimeOffset(d)
                    : (DateTimeOffset)args[i].Value;
                native[i].argType = MimiTranslationArgType.MIMI_TRANSLATION_ARG_TYPE_DATE;
                native[i].number = moment.ToUnixTimeMilliseconds() / 1000.0;
            }
            else if (args[i].Value is string s)
            {
                native[i].argType = MimiTranslationArgType.MIMI_TRANSLATION_ARG_TYPE_STRING;
                native[i].@string = arena.String(s);
            }
            else
            {
                native[i].argType = MimiTranslationArgType.MIMI_TRANSLATION_ARG_TYPE_NUMBER;
                native[i].number = Convert.ToDouble(
                    args[i].Value,
                    System.Globalization.CultureInfo.InvariantCulture
                );
            }
        }
        var key = arena.String(id);
        uint count;
        MitsuamiException.Check(
            Mimi.mimiTranslate(
                Application.Instance,
                key,
                (uint)args.Count,
                native,
                0,
                &count,
                null
            ),
            "mimiTranslate"
        );
        var buffer = arena.Array<byte>((int)count);
        MitsuamiException.Check(
            Mimi.mimiTranslate(
                Application.Instance,
                key,
                (uint)args.Count,
                native,
                count,
                &count,
                buffer
            ),
            "mimiTranslate"
        );
        return Utf8.Read(buffer);
    }
}
