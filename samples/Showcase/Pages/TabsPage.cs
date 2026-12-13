// Tabs, as mitsuami's examples/tabs.rs (its preferences()): a preferences
// window with its panes in the platform's tab view.
// - Pick a tab with the pointer, or with the keyboard where the platform lets
//   tabs take focus: the page follows.
// - Type a name, pick another tab and come back: it's still there, as hidden
//   pages stay built.
// - "Next tab" picks from the app's side: the tabs follow.
// - On GNOME and KDE, "Tabs" switches between the two ways they show tabs:
//   navigation tabs (libadwaita's view switcher, Kirigami's navigation bar)
//   and a tab bar (GTK's notebook, Qt's tab bar). The page shown stays.
// - "Icons" puts an icon on each tab, where the platform's tabs show one:
//   libadwaita's view switcher, WinUI's selector bar, Qt's tabs. AppKit's tab
//   view and GTK's notebook show only titles.

using Mitsuamia;

namespace Showcase;

internal static class TabsPage
{
    private static readonly string[] Panes = ["General", "Appearance", "Advanced"];

    public static Node Build(Shell shell)
    {
        // Only GNOME and KDE have two ways; the others show theirs.
        var twoWays = OperatingSystem.IsLinux();
        string[] icons =
        [
            Ui.Icon("gearshape", "emblem-system-symbolic", "configure", ""),
            Ui.Icon(
                "paintbrush",
                "applications-graphics-symbolic",
                "preferences-desktop-theme",
                ""
            ),
            Ui.Icon(
                "wrench.and.screwdriver",
                "applications-engineering-symbolic",
                "preferences-other",
                ""
            ),
        ];
        var tabs = new TabView
        {
            TabTitles = Panes,
            TabIcons = icons,
            Grow = 1,
        };
        if (twoWays)
            tabs.TabsStyle = TabsStyle.Navigation;
        tabs.Add(
            Pane(
                new TextBlock("Name"),
                new TextInput { Placeholder = "Untitled" },
                new CheckBox("Open at login")
            ),
            Pane(new Switch("Dark mode"), new CheckBox("Show the status bar")),
            Pane(
                new CheckBox("Verbose logging"),
                new TextBlock("Changes here take effect after a restart.")
            )
        );
        tabs.SelectedIndex = 0;

        var showing = new TextBlock($"Showing {Panes[0]}");
        tabs.SelectionChanged += i => showing.Text = $"Showing {Panes[i]}";
        var next = new Button("Next tab");
        next.Clicked += () =>
        {
            tabs.SelectedIndex = (tabs.SelectedIndex + 1) % Panes.Length;
            showing.Text = $"Showing {Panes[tabs.SelectedIndex]}";
        };
        var iconsOn = new Switch("Icons") { IsChecked = true };
        iconsOn.Toggled += on => tabs.TabIcons = on ? icons : ["", "", ""];

        var row = Ui.Row(next, showing, new TextBlock("Icons"), iconsOn);
        if (twoWays)
        {
            var way = new Select
            {
                Label = "Tabs",
                Options = ["Navigation tabs", "Tab bar"],
                SelectedIndex = 0,
            };
            way.SelectionChanged += i =>
                tabs.TabsStyle = i == 0 ? TabsStyle.Navigation : TabsStyle.TabBar;
            row.Add(
                new Row(new TextBlock("Tabs"), way) { Gap = Spacing.Sm, AlignItems = Align.Center }
            );
        }
        return new Column(tabs, row)
        {
            Padding = Spacing.Xl,
            Gap = Spacing.Md,
            Grow = 1,
        };
    }

    private static Column Pane(params ReadOnlySpan<Node> content) =>
        new(content) { Padding = Spacing.Lg, Gap = Spacing.Md };
}
