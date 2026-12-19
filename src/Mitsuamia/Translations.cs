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
        // A copy: counted and read once, however the dictionary changes.
        var copy = sources.ToArray();
        var locales = arena.Array<MimiLocale>(copy.Length);
        for (var i = 0; i < copy.Length; i++)
            locales[i] = new MimiLocale
            {
                language = arena.String(copy[i].Key),
                source = arena.String(copy[i].Value),
            };
        MitsuamiException.Check(
            Mimi.mimiSetLocales(
                Application.Instance,
                (uint)copy.Length,
                locales,
                arena.String(fallback)
            ),
            "mimiSetLocales"
        );
    }

    /// <summary>A message in the app's language, with its arguments (<c>{ $count }</c>),
    /// which are strings, numbers or moments (<see cref="DateTimeOffset"/>); null is
    /// none, for a selector's default variant.</summary>
    public static string Translate(
        string id,
        params IReadOnlyList<(string Name, object? Value)> args
    )
    {
        Application.VerifyAccess();
        using var arena = new Arena();
        var native = arena.Array<MimiTranslationArg>(args.Count);
        for (var i = 0; i < args.Count; i++)
        {
            native[i] = new MimiTranslationArg { name = arena.String(args[i].Name) };
            if (args[i].Value is null)
                native[i].argType = MimiTranslationArgType.MIMI_TRANSLATION_ARG_TYPE_NONE;
            else if (args[i].Value is DateTimeOffset or DateTime)
            {
                var moment = args[i].Value is DateTime d
                    ? new DateTimeOffset(d)
                    : (DateTimeOffset)args[i].Value!;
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

    /// <summary>A number as the user's region writes it, by the platform's formatter,
    /// as the app's messages write theirs: for one outside any message (a size in a
    /// table's column).</summary>
    public static string FormatNumber(double value, NumberFormat? format = null)
    {
        Application.VerifyAccess();
        format ??= new NumberFormat();
        using var arena = new Arena();
        var native = new MimiNumberFormat();
        var mask = NumberFormatFlags.None;
        if (
            format.Style is not null
            || format.Currency is not null
            || format.CurrencyDisplay is not null
        )
        {
            mask |= NumberFormatFlags.Style;
            native.style = (MimiNumberStyle)(format.Style ?? NumberStyle.Decimal);
            native.currency = arena.String(format.Currency);
            native.currencyDisplay = (MimiCurrencyDisplay)(
                format.CurrencyDisplay ?? CurrencyDisplay.Symbol
            );
        }
        if (format.UseGrouping is { } grouping)
        {
            mask |= NumberFormatFlags.UseGrouping;
            native.useGrouping = grouping;
        }
        if (format.MinimumIntegerDigits is { } minInteger)
        {
            mask |= NumberFormatFlags.MinimumIntegerDigits;
            native.minimumIntegerDigits = (uint)minInteger;
        }
        if (format.MinimumFractionDigits is { } minFraction)
        {
            mask |= NumberFormatFlags.MinimumFractionDigits;
            native.minimumFractionDigits = (uint)minFraction;
        }
        if (format.MaximumFractionDigits is { } maxFraction)
        {
            mask |= NumberFormatFlags.MaximumFractionDigits;
            native.maximumFractionDigits = (uint)maxFraction;
        }
        if (format.MinimumSignificantDigits is { } minSignificant)
        {
            mask |= NumberFormatFlags.MinimumSignificantDigits;
            native.minimumSignificantDigits = (uint)minSignificant;
        }
        if (format.MaximumSignificantDigits is { } maxSignificant)
        {
            mask |= NumberFormatFlags.MaximumSignificantDigits;
            native.maximumSignificantDigits = (uint)maxSignificant;
        }
        native.mask = (MimiNumberFormatFlags)mask;
        // In the arena: the call's lambda can't take a local's address.
        var pinned = arena.Array<MimiNumberFormat>(1);
        *pinned = native;
        return Format(
            (capacity, count, text) =>
                Mimi.mimiFormatNumber(Application.Instance, value, pinned, capacity, count, text)
        );
    }

    /// <summary>A moment as the user's region writes dates and times, in the user's time
    /// zone, by the platform's formatter. Neither style: the date, short.</summary>
    public static string FormatDateTime(
        DateTimeOffset moment,
        DateTimeStyle date = DateTimeStyle.Short,
        DateTimeStyle time = DateTimeStyle.None
    )
    {
        Application.VerifyAccess();
        var native = new MimiDateTimeFormat
        {
            dateStyle = (MimiDateTimeStyle)date,
            timeStyle = (MimiDateTimeStyle)time,
        };
        var seconds = moment.ToUnixTimeMilliseconds() / 1000.0;
        using var arena = new Arena();
        var pinned = arena.Array<MimiDateTimeFormat>(1);
        *pinned = native;
        return Format(
            (capacity, count, text) =>
                Mimi.mimiFormatDateTime(
                    Application.Instance,
                    seconds,
                    pinned,
                    capacity,
                    count,
                    text
                )
        );
    }

    private delegate MimiResult FormatCall(uint capacity, uint* count, byte* text);

    /// <summary>A formatted text, by the two-call idiom.</summary>
    private static string Format(FormatCall call)
    {
        while (true)
        {
            uint count;
            MitsuamiException.Check(call(0, &count, null), "format");
            var buffer = new byte[Math.Max(count, 1)];
            fixed (byte* b = buffer)
            {
                var result = call(count, &count, b);
                if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                    continue;
                MitsuamiException.Check(result, "format");
                return Utf8.Read(b);
            }
        }
    }
}

/// <summary>How <see cref="Translations.FormatNumber"/> writes a number: each part
/// left null is the platform's, as Fluent's <c>NUMBER()</c> options are.</summary>
public sealed record NumberFormat
{
    public NumberStyle? Style { get; init; }

    /// <summary>For <see cref="NumberStyle.Currency"/>: its ISO 4217 code (<c>EUR</c>).</summary>
    public string? Currency { get; init; }
    public CurrencyDisplay? CurrencyDisplay { get; init; }

    /// <summary>Separators between groups of digits, where the region has them.</summary>
    public bool? UseGrouping { get; init; }
    public int? MinimumIntegerDigits { get; init; }
    public int? MinimumFractionDigits { get; init; }
    public int? MaximumFractionDigits { get; init; }

    /// <summary>Significant digits, in place of the fraction's.</summary>
    public int? MinimumSignificantDigits { get; init; }
    public int? MaximumSignificantDigits { get; init; }
}
