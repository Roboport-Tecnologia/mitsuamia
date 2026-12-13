using System.Runtime.InteropServices;
using Mitsuamia;
using Mitsuamia.Interop;
using Container = Mitsuamia.Container;

namespace Showcase;

/// <summary>The showcase's own helpers: a page's and its sections' layout, and the
/// platform options' tweaks.</summary>
internal static unsafe class Ui
{
    // ── Layout ──────────────────────────────────────────────────────────────

    /// <summary>A page: its sections down, as the Rust pages' outer column.</summary>
    public static Column Page(params ReadOnlySpan<Node> sections) =>
        new(sections) { Gap = Spacing.Xl, Padding = Spacing.Xl };

    /// <summary>A section of a page: a heading over its content.</summary>
    public static Column Section(string title, params ReadOnlySpan<Node> content)
    {
        var section = new Column(Heading(title)) { Gap = Spacing.Md };
        section.Add(content);
        return section;
    }

    /// <summary>A row, its items centred across it.</summary>
    public static Row Row(params ReadOnlySpan<Node> items) =>
        new(items) { Gap = Spacing.Md, AlignItems = Align.Center };

    /// <summary>A grid of <paramref name="columns"/> columns, each as wide as its
    /// widest cell.</summary>
    public static Container Grid(
        int columns,
        Spacing columnGap = Spacing.Md,
        Spacing rowGap = Spacing.Sm
    ) =>
        new()
        {
            GridColumns = [.. Enumerable.Repeat<Track>(Length.MaxContent, columns)],
            ColumnGap = columnGap,
            RowGap = rowGap,
            AlignItems = Align.Center,
        };

    /// <summary>A form: labels as wide as the widest, then what they label, sharing
    /// the rest (<c>[max-content, 1fr]</c>, the Rust pages' playgrounds).</summary>
    public static Container Form() =>
        new()
        {
            GridColumns = [Length.MaxContent, Track.Fr(1)],
            ColumnGap = Spacing.Md,
            RowGap = Spacing.Sm,
            AlignItems = Align.Center,
        };

    /// <summary>A section's heading.</summary>
    public static TextBlock Heading(string text) => new(text) { TextStyle = TextStyle.Headline };

    /// <summary>The small print under an example.</summary>
    public static TextBlock Caption(string text) => new(text) { TextStyle = TextStyle.Caption };

    // ── The platform ────────────────────────────────────────────────────────

    /// <summary>The toolkit the library runs on: the one whose native extension
    /// it has, which the showcase enables.</summary>
    public static NativeToolkit? Toolkit { get; } = FindToolkit();

    private static NativeToolkit? FindToolkit()
    {
        var names = Application.Extensions.Select(x => x.Name).ToHashSet();
        return names.Contains("MIMI_ROP_appkit_native") ? NativeToolkit.AppKit
            : names.Contains("MIMI_ROP_winui_native") ? NativeToolkit.WinUI
            : names.Contains("MIMI_ROP_qt_native") ? NativeToolkit.Qt
            : names.Contains("MIMI_ROP_gtk_native") ? NativeToolkit.Gtk
            : null;
    }

    /// <summary>An icon's name on each platform, as the Rust pages' <c>platform!</c>
    /// has them: an SF Symbol, a GTK symbolic name, a Breeze name, a Segoe Fluent
    /// glyph.</summary>
    public static string Icon(string macos, string gtk, string kde, string windows) =>
        Toolkit switch
        {
            NativeToolkit.AppKit => macos,
            NativeToolkit.Qt => kde,
            NativeToolkit.WinUI => windows,
            _ => gtk,
        };

    /// <summary>What a platform option's caption says where this toolkit isn't the
    /// one running.</summary>
    public const string NotHere = "This port doesn't set it here.";

    /// <summary>The sidebar's width, as the Rust showcase sets it.</summary>
    public static void SidebarTweaks(Sidebar sidebar)
    {
        // 70% of NavigationView's default pane (320): the examples' titles are
        // short.
        if (Toolkit == NativeToolkit.WinUI)
            sidebar.SetNativeTweak(NativeToolkit.WinUI, view =>
                WinUiProperty(view, "OpenPaneLength", "224")
            );
        // Wider than AppKit's narrowest sidebar (140), which a window this size
        // gets. The split view is the window's, which the table is in once the
        // window takes it.
        if (Toolkit == NativeToolkit.AppKit)
            sidebar.SetNativeTweak(NativeToolkit.AppKit, table =>
            {
                var window = ObjC.Send(table, "window");
                var split = window == 0 ? 0 : ObjC.Send(window, "contentViewController");
                if (split == 0 || !ObjC.IsKindOf(split, "NSSplitViewController"))
                    return;
                var items = ObjC.Send(split, "splitViewItems");
                var item = items == 0 ? 0 : ObjC.Send(items, "firstObject");
                if (item != 0)
                    ObjC.SendDouble(item, "setMinimumThickness:", 184);
            });
    }

    // ── GTK, found in the process: the showcase doesn't build against it ───

    /// <summary>One of GTK's functions, or libadwaita's, or 0 where they aren't in the
    /// process.</summary>
    public static nint GtkFunction(string name)
    {
        if (!OperatingSystem.IsLinux())
            return 0;
        foreach (var library in new[] { "libgtk-4.so.1", "libadwaita-1.so.0" })
            if (
                NativeLibrary.TryLoad(library, out var handle)
                && NativeLibrary.TryGetExport(handle, name, out var function)
            )
                return function;
        return 0;
    }

    /// <summary>Adds a CSS class to a node's widget: GTK's style classes.</summary>
    public static bool GtkAddClass(Node node, string cssClass) =>
        GtkFunction("gtk_widget_add_css_class") is var add and not 0
        && node.SetNativeTweak(NativeToolkit.Gtk, widget =>
        {
            fixed (byte* c = Utf8.Bytes(cssClass))
                ((delegate* unmanaged[Cdecl]<nint, byte*, void>)add)(widget, c);
        });

    /// <summary>GTK's <c>function(widget, value)</c>, a setter taking an int, an enum
    /// or a gboolean.</summary>
    public static bool GtkSetInt(Node node, string function, int value) =>
        GtkFunction(function) is var set and not 0
        && node.SetNativeTweak(NativeToolkit.Gtk, widget =>
            ((delegate* unmanaged[Cdecl]<nint, int, void>)set)(widget, value)
        );

    // ── Qt and WinUI, by property name through their extensions ─────────────

    /// <summary>Sets a QML property on a node's Qt object.</summary>
    public static void QtReal(nint qobject, string name, double value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtRealPropertyROP((void*)qobject, n, value),
                "mimiSetQtRealPropertyROP"
            );
    }

    /// <summary>Sets a QML bool property on a node's Qt object.</summary>
    public static void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }

    /// <summary>Sets a QML int property on a node's Qt object.</summary>
    public static void QtInt(nint qobject, string name, int value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtIntPropertyROP((void*)qobject, n, value),
                "mimiSetQtIntPropertyROP"
            );
    }

    /// <summary>Sets a QML string property on a node's Qt object.</summary>
    public static void QtString(nint qobject, string name, string value)
    {
        fixed (byte* n = Utf8.Bytes(name))
        fixed (byte* v = Utf8.Bytes(value))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtStringPropertyROP((void*)qobject, n, v),
                "mimiSetQtStringPropertyROP"
            );
    }

    /// <summary>Merges XAML resources into a node's element's own.</summary>
    public static void WinUiMergeResources(nint element, string xaml)
    {
        fixed (byte* x = Utf8.Bytes(xaml))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiMergeWinUiResourcesROP((void*)element, x),
                "mimiMergeWinUiResourcesROP"
            );
    }

    /// <summary>Sets a XAML property of a node's element, its value in XAML's syntax.</summary>
    public static void WinUiProperty(nint element, string name, string value)
    {
        fixed (byte* n = Utf8.Bytes(name))
        fixed (byte* v = Utf8.Bytes(value))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetWinUiPropertyROP((void*)element, n, v),
                "mimiSetWinUiPropertyROP"
            );
    }
}

/// <summary>AppKit's Objective-C runtime, for its platform options.</summary>
internal static partial class ObjC
{
    private const string Lib = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, double value);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint receiver, nint selector, nint value);

    [LibraryImport(Lib, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static partial bool SendBool(nint receiver, nint selector, nint value);

    public static nint Send(nint receiver, string selector) =>
        Send(receiver, sel_registerName(selector));

    public static void SendDouble(nint receiver, string selector, double value) =>
        Send(receiver, sel_registerName(selector), value);

    public static void SendPointer(nint receiver, string selector, nint value) =>
        Send(receiver, sel_registerName(selector), value);

    public static bool IsKindOf(nint receiver, string className) =>
        SendBool(receiver, sel_registerName("isKindOfClass:"), objc_getClass(className));
}
