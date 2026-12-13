// Button, as mitsuami's examples/button.rs:
// - every role in every style, and disabled;
// - a playground: pick the role, style, label and whether it's enabled;
// - a suggested action, prominent but not taking Return;
// - toggle buttons, which stay pressed until clicked again;
// - icons in colours of their own, as a bookmark picker has them: only the
//   icon takes the colour, the caption and bezel stay the platform's;
// - a raw platform setting, past the semantic props, through the platform's
//   native tweak: GTK's circular style class, AppKit's large control size, Qt
//   Quick's padding, WinUI's corner radius.

using Mitsuamia;

namespace Showcase;

internal static class ButtonPage
{
    private static readonly (string Name, ButtonRole Role)[] Roles =
    [
        ("Normal", ButtonRole.Normal),
        ("Default", ButtonRole.Default),
        ("Cancel", ButtonRole.Cancel),
        ("Destructive", ButtonRole.Destructive),
    ];

    private static readonly (string Name, ButtonStyle Style)[] Styles =
    [
        ("Automatic", ButtonStyle.Automatic),
        ("Bordered", ButtonStyle.Bordered),
        ("Borderless", ButtonStyle.Borderless),
        ("Prominent", ButtonStyle.Prominent),
    ];

    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Playground(), Suggested(), Toggles(), IconColors(), PlatformOption());

    /// <summary>A row per role, a column per style, and the same disabled.</summary>
    private static Node Gallery()
    {
        var grid = Ui.Grid(4, Spacing.Lg);
        foreach (var heading in new[] { "", "Bordered", "Borderless", "Disabled" })
            grid.Add(new TextBlock(heading));
        foreach (var (name, role) in Roles)
        {
            grid.Add(new TextBlock(name));
            grid.Add(new Row(new Button(name) { Role = role }));
            grid.Add(new Row(new Button(name) { Role = role, Style = ButtonStyle.Borderless }));
            grid.Add(new Row(new Button(name) { Role = role, IsEnabled = false }));
        }
        return Ui.Section("Roles and styles", grid);
    }

    /// <summary>One button, and its props to change.</summary>
    private static Node Playground()
    {
        var role = new Select
        {
            Label = "Role",
            Options = [.. Roles.Select(r => r.Name)],
            SelectedIndex = 1,
        };
        var style = new Select { Label = "Style", Options = [.. Styles.Select(s => s.Name)] };
        var label = new TextInput("Save") { AccessibleName = "Label" };
        var enabled = new Switch("Enabled") { IsChecked = true };

        var button = new Button("Save") { Role = ButtonRole.Default };
        var clicks = 0;
        var said = new TextBlock("Not clicked yet");
        button.Clicked += () =>
            said.Text = ++clicks switch
            {
                1 => "Clicked once",
                var n => $"Clicked {n} times",
            };
        role.SelectionChanged += i => button.Role = Roles[i].Role;
        style.SelectionChanged += i => button.Style = Styles[i].Style;
        label.TextChanged += text => button.Label = text;
        enabled.Toggled += on => button.IsEnabled = on;

        var form = Ui.Form();
        form.Add(
            new TextBlock("Role"),
            new Row(role),
            new TextBlock("Style"),
            new Row(style),
            new TextBlock("Label"),
            label,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, Ui.Row(button, said));
    }

    /// <summary>The action a view suggests among others, in the accent fill, as a
    /// Git client's Commit: unlike a default button, it doesn't take Return.</summary>
    private static Node Suggested()
    {
        var done = new TextBlock("Nothing done yet");
        var stash = new Button("Stash");
        stash.Clicked += () => done.Text = "Stashed";
        var commit = new Button("Commit") { Style = ButtonStyle.Prominent };
        commit.Clicked += () => done.Text = "Committed";
        return Ui.Section("A suggested action", Ui.Row(stash, commit, done));
    }

    /// <summary>Buttons that stay pressed, bordered and borderless, one with only an
    /// icon, as a text editor's formatting bar has them.</summary>
    private static Node Toggles()
    {
        var (bold, italic) = (true, false);
        var icon = Ui.Icon("italic", "format-text-italic-symbolic", "format-text-italic", "");
        var bolds = new[]
        {
            new ToggleButton("Bold") { IsChecked = true },
            new ToggleButton("Bold") { IsChecked = true, Style = ButtonStyle.Borderless },
        };
        var italicButton = new ToggleButton("Italic") { Icon = icon, IsIconOnly = true };
        var said = new TextBlock("Bold");
        void Say() =>
            said.Text = (bold, italic) switch
            {
                (true, true) => "Bold and italic",
                (true, false) => "Bold",
                (false, true) => "Italic",
                (false, false) => "Plain",
            };
        // The two Bold buttons are one setting, as the Rust page binds both to it.
        foreach (var b in bolds)
            b.Toggled += on =>
            {
                bold = on;
                foreach (var other in bolds)
                    other.IsChecked = on;
                Say();
            };
        italicButton.Toggled += on =>
        {
            italic = on;
            Say();
        };
        return Ui.Section("Toggle buttons", Ui.Row(bolds[0], italicButton, bolds[1], said));
    }

    /// <summary>A bookmark per colour, as a Git client's bookmark picker: the icon
    /// takes the colour, the rest of the button stays the platform's.</summary>
    private static Node IconColors()
    {
        var icon = Ui.Icon("bookmark.fill", "user-bookmarks-symbolic", "bookmarks", "");
        var picked = new TextBlock("Bookmark: None");
        var row = new Row { Gap = Spacing.Sm, AlignItems = Align.Center };
        foreach (
            var (name, color) in new[]
            {
                ("Red", Color.FromRgb(230, 60, 60)),
                ("Orange", Color.FromRgb(240, 150, 30)),
                ("Green", Color.FromRgb(50, 170, 80)),
                ("Blue", Color.FromRgb(50, 120, 230)),
            }
        )
        {
            var button = new Button(name)
            {
                Icon = icon,
                IsIconOnly = true,
                TextColor = color,
                Style = ButtonStyle.Borderless,
            };
            button.Clicked += () => picked.Text = $"Bookmark: {name}";
            row.Add(button);
        }
        row.Add(picked);
        var starred = new ToggleButton("Bookmarked")
        {
            IsChecked = true,
            Icon = icon,
            TextColor = Color.FromRgb(240, 150, 30),
        };
        return Ui.Section("Icon colours", row, Ui.Row(starred));
    }

    /// <summary>A setting only this platform has, straight on the native button.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new Button("Tweaked") { Role = ButtonRole.Default };
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSControlSizeLarge.
                    button => ObjC.SendPointer(button, "setControlSize:", 3)
                ) =>
                "AppKit: controlSize large makes a larger button, as macOS uses in sheets and onboarding.",
            NativeToolkit.Gtk when Ui.GtkAddClass(tweaked, "circular") =>
                "GTK: the circular style class rounds the button's ends.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    Ui.QtReal(item, "padding", 16)
                ) => "Qt Quick: a padding of 16 puts more room around the caption.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, button =>
                    Ui.WinUiProperty(button, "CornerRadius", "16")
                ) => "WinUI: a CornerRadius of 16 rounds the button's ends.",
            _ => Ui.NotHere,
        };
        return Ui.Section(
            "A platform option",
            Ui.Row(new Button("Default") { Role = ButtonRole.Default }, tweaked),
            Ui.Caption(about)
        );
    }
}
