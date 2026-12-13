// Text, as mitsuami's examples/text.rs:
// - every text style, from the platform's type ramp;
// - a playground: a paragraph at a width and a line limit, in a colour, a
//   weight, italics and an alignment, left to right or right to left;
// - selectable text, which can be selected and copied;
// - a raw platform setting, through the platform's native tweak, past the
//   options every platform's label shares: Pango's underline on GTK,
//   AppKit's expansion tooltip, Markdown in Qt Quick's text, WinUI's
//   CharacterSpacing.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static unsafe class TextPage
{
    private const string Paragraph =
        "Being native on each platform is this toolkit's reason to exist. Widgets behave, size, animate and respond as the platform's own controls do, and text is set in the platform's own type ramp, wrapping and cut off as it wraps and cuts off.";

    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Playground(), Selectable(), PlatformOption());

    private static Node Gallery()
    {
        var list = new Column { Gap = Spacing.Xs };
        foreach (
            var (name, style) in new[]
            {
                ("Large title", TextStyle.LargeTitle),
                ("Title", TextStyle.Title),
                ("Headline", TextStyle.Headline),
                ("Body", TextStyle.Body),
                ("Callout", TextStyle.Callout),
                ("Caption", TextStyle.Caption),
                ("Monospace", TextStyle.Monospace),
            }
        )
            list.Add(new TextBlock(name) { TextStyle = style });
        return Ui.Section("Styles", list);
    }

    private static readonly (string Name, Color Color)[] Colors =
    [
        ("Label", SemanticColor.Label),
        ("Secondary label", SemanticColor.SecondaryLabel),
        ("Accent", SemanticColor.Accent),
        ("Error", SemanticColor.Error),
        ("Warning", SemanticColor.Warning),
        ("Success", SemanticColor.Success),
        ("Fixed purple", Color.FromRgb(0x80, 0x40, 0xc0)),
    ];

    private static readonly (string Name, FontWeight Weight)[] Weights =
    [
        ("Regular", FontWeight.Regular),
        ("Medium", FontWeight.Medium),
        ("Semibold", FontWeight.Semibold),
        ("Bold", FontWeight.Bold),
    ];

    private static readonly (string Name, TextAlign Align)[] Alignments =
    [
        ("Start", TextAlign.Start),
        ("Center", TextAlign.Center),
        ("End", TextAlign.End),
    ];

    private static readonly (string Name, Truncation Truncation)[] Truncations =
    [
        ("Start", Truncation.Start),
        ("Middle", Truncation.Middle),
        ("End", Truncation.End),
    ];

    /// <summary>A paragraph and every option it takes.</summary>
    private static Node Playground()
    {
        var text = new TextBlock(Paragraph)
        {
            MaxLines = 2,
            Truncation = Truncation.End,
            Width = 320,
            // Left to right while the switch is off, whatever the app's
            // language.
            TextDirection = TextDirection.Ltr,
        };

        var linesLabel = new TextBlock("Lines (2)");
        var lines = new Slider { Label = "Lines" };
        lines.SetRange(0, 6, 1);
        lines.Value = 2;
        lines.NumberChanged += v =>
        {
            text.MaxLines = v;
            linesLabel.Text = (uint)v == 0 ? "Lines (all)" : $"Lines ({(uint)v})";
        };

        var widthLabel = new TextBlock("Width (320)");
        var width = new Slider { Label = "Width" };
        width.SetRange(120, 480);
        width.Value = 320;
        width.NumberChanged += v =>
        {
            text.Width = v;
            widthLabel.Text = $"Width ({v:F0})";
        };

        Row Choice(string label, IEnumerable<string> options, int chosen, Action<int> chose)
        {
            var select = new Select
            {
                Label = label,
                Options = [.. options],
                SelectedIndex = chosen,
            };
            select.SelectionChanged += chose;
            return new Row(select);
        }
        Row Toggle(string label, Action<bool> toggled)
        {
            var control = new Switch(label);
            control.Toggled += toggled;
            return new Row(control);
        }

        var form = Ui.Form();
        form.Add(
            linesLabel,
            lines,
            new TextBlock("Cut off at"),
            Choice("Cut off at", Truncations.Select(t => t.Name), 2, i =>
                text.Truncation = Truncations[i].Truncation
            ),
            widthLabel,
            width,
            new TextBlock("Colour"),
            Choice("Colour", Colors.Select(c => c.Name), 0, i => text.TextColor = Colors[i].Color),
            new TextBlock("Weight"),
            Choice("Weight", Weights.Select(w => w.Name), 0, i =>
                text.FontWeight = Weights[i].Weight
            ),
            new TextBlock("Alignment"),
            Choice("Alignment", Alignments.Select(a => a.Name), 0, i =>
                text.TextAlign = Alignments[i].Align
            ),
            new TextBlock("Italic"),
            Toggle("Italic", on => text.IsItalic = on),
            new TextBlock("Right to left"),
            Toggle("Right to left", on =>
                text.TextDirection = on ? TextDirection.Rtl : TextDirection.Ltr
            )
        );
        return Ui.Section("Try it", form, text);
    }

    /// <summary>Text that can be selected and copied, beside a label that can't:
    /// drawn the same, as each platform draws a selectable label.</summary>
    private static Node Selectable()
    {
        var grid = Ui.Grid(2);
        // Selectable is set before the text is in a window, as a platform may
        // not change it after.
        grid.Add(
            new TextBlock("Licence key"),
            new TextBlock("ABCD-1234-EFGH-5678") { IsSelectable = true },
            new TextBlock("Machine"),
            new TextBlock("Windows 98 SE, 64 MB") { IsSelectable = true }
        );
        return Ui.Section(
            "Selectable",
            grid,
            Ui.Caption("Drag across the values to select them, and copy them.")
        );
    }

    /// <summary>A setting only this platform has, straight on the native label.</summary>
    private static Node PlatformOption()
    {
        // Markup only where the tweak renders it; elsewhere it would show as
        // is. On AppKit, a line too long to fit, for the tooltip.
        var sample = Ui.Toolkit switch
        {
            NativeToolkit.AppKit =>
                "text, cut off where the line ends: hover over it to read the rest, as Finder shows a file name too long for its column",
            NativeToolkit.Qt => "text, with **some** of it _marked up_",
            _ => "text, as the tweak shows it",
        };
        var tweaked = new TextBlock($"Tweaked {sample}") { MaxLines = 1 };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // YES.
                    field => ObjC.SendPointer(field, "setAllowsExpansionToolTips:", 1)
                ) =>
                "AppKit: allowsExpansionToolTips shows the whole text in a tooltip, under the pointer, when it's cut off.",
            NativeToolkit.Gtk when Underline(tweaked) =>
                "GTK: Pango attributes style runs of the text, here all of it underlined.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(
                    NativeToolkit.Qt,
                    // Text.MarkdownText.
                    item => QtInt(item, "textFormat", 3)
                ) => "Qt Quick: textFormat MarkdownText renders the text as Markdown.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, element =>
                    Ui.WinUiProperty(element, "CharacterSpacing", "200")
                ) => "WinUI: CharacterSpacing spreads the letters, in thousandths of an em.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            new TextBlock($"Plain {sample}") { MaxLines = 1 },
            tweaked,
            Ui.Caption(about)
        );
    }

    /// <summary>The label's text underlined, through Pango's attributes. Setting
    /// the same again changes nothing, as a tweak that runs again needs.</summary>
    private static bool Underline(TextBlock text)
    {
        var listNew = Ui.GtkFunction("pango_attr_list_new");
        var underlineNew = Ui.GtkFunction("pango_attr_underline_new");
        var insert = Ui.GtkFunction("pango_attr_list_insert");
        var setAttributes = Ui.GtkFunction("gtk_label_set_attributes");
        var unref = Ui.GtkFunction("pango_attr_list_unref");
        return listNew != 0
            && underlineNew != 0
            && insert != 0
            && setAttributes != 0
            && unref != 0
            && text.SetNativeTweak(NativeToolkit.Gtk, label =>
            {
                var attributes = ((delegate* unmanaged[Cdecl]<nint>)listNew)();
                // PANGO_UNDERLINE_SINGLE; the list takes the attribute.
                ((delegate* unmanaged[Cdecl]<nint, nint, void>)insert)(
                    attributes,
                    ((delegate* unmanaged[Cdecl]<int, nint>)underlineNew)(1)
                );
                ((delegate* unmanaged[Cdecl]<nint, nint, void>)setAttributes)(label, attributes);
                ((delegate* unmanaged[Cdecl]<nint, void>)unref)(attributes);
            });
    }

    /// <summary>Sets a QML int or enum property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> sets a number.</summary>
    private static void QtInt(nint qobject, string name, int value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtIntPropertyROP((void*)qobject, n, value),
                "mimiSetQtIntPropertyROP"
            );
    }
}
