using Mitsuamia.Interop;

namespace Mitsuamia;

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
