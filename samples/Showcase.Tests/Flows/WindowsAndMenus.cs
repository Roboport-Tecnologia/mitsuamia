// The sidebar's Windows and menus.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] WindowsAndMenus = [new("Toolbar", "No machines yet.", async p =>
        {
            // The toolbar's button is the window's, beside the page.
            p.Button("New machine").Activate();
            p.Says("1 machine.");
            p.Button("New machine").Activate();
            p.Says("2 machines.");
            // The download's item comes and goes with it.
            p.Button("Start a download").Activate();
            await p.Shows("Downloading presets… 12 MB");
            p.Button("Stop the download").Activate();
            await Page.Until(() => !p.Has("Downloading presets… 12 MB"), "the download to go");
            p.Button("Long status").Activate();
            p.Says(
                "Couldn't start the player: /Applications/2ksbox.app/Contents/MacOS/player "
                    + "exited with status 1 before its window opened."
            );
            p.Button("Short status").Activate();
            p.Says("Ready");
        }), new("Menus", "Stopped.", async p =>
        {
            // The menu bar is the scripted services': its items are chosen as a
            // click does, and the app hears it a turn later. The scripted menus
            // take no keys: the shortcuts' flow runs on the platform's menus
            // (ShortcutFlows).
            Driver.ChooseMenuBarItem("About the Launcher");
            await p.Shows("Chose About.");
            // The window's own menus, beside the app's.
            Driver.ChooseMenuBarItem("Start");
            await p.Shows("Running.");
            Driver.ChooseMenuBarItem("Pause");
            await p.Shows("Stopped.");
            Expect.True(Driver.MenuBarItem("Small").IsChecked, "Small is checked");
            Driver.ChooseMenuBarItem("Large");
            await p.Shows("Sidebar shown, zoom large.");
            Expect.True(Driver.MenuBarItem("Large").IsChecked, "Large is checked");
            Expect.False(Driver.MenuBarItem("Small").IsChecked, "Small is still checked");
            Driver.ChooseMenuBarItem("Show Sidebar");
            await p.Shows("Sidebar hidden, zoom large.");
            // Edit Notes… opens the Editor.
            Driver.ChooseMenuBarItem("Edit Notes…");
            var editor = await OpenedWindow("Editor");
            editor.ByLabel("Notes").One().Enter("Buy milk");
            // The Editor's own menu bar.
            Driver.ChooseMenuBarItem("Bold");
            await p.Shows("Chose Bold.");
            editor.RequestClose();
            await Closed(editor);
            // Settings… opens a dialog its button closes.
            Driver.ChooseMenuBarItem("Settings…");
            var settings = await OpenedWindow("Settings");
            settings.ByRole(A11yRole.Button, "Close").One().Activate();
            await Closed(settings);
            // Quit asks first: Cancel keeps the app.
            Driver.ChooseMenuBarItem("Exit");
            var quit = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
            Expect.Equal("Quit the launcher?", quit.Title);
            quit.Choose("Cancel");
            p.Says("Stopped.");
        }), new("Context menu", "Machines", async p =>
        {
            // A machine's row, the one its menu is on: in the first list.
            Node Machine(string name) => p.Window.ByText(name)[0].Parent!;

            // Rows are built as the platform shows them.
            await p.Shows("Windows 7");

            Machine("Windows 98").ChooseContextMenuItem("Start");
            Expect.True(p.Has("Running"), "Windows 98 says it runs");
            // While it runs its menu says Stop, and Delete is off.
            Machine("Windows 98").ChooseContextMenuItem("Stop");
            Expect.False(p.Has("Running"), "Windows 98 says it runs");
            Machine("Windows XP").ChooseContextMenuItem("Duplicate");
            await p.Shows("Windows XP copy");
            Machine("Windows XP").ChooseContextMenuItem("Show Details");
            await p.Shows("#4");
            // Newest first: the copy goes to the top.
            Machine("Windows XP").ChooseContextMenuItem("Newest");
            await Page.Until(
                () => Top("Windows XP copy") < Top("Windows 2000"),
                "the copy to come first"
            );
            Machine("Windows XP copy").ChooseContextMenuItem("Delete");
            await Page.Until(() => !p.Has("Windows XP copy"), "the copy to go");

            // The selection's list: a row's menu, built as it opens, deletes the
            // row alone while it isn't selected.
            p.Role(A11yRole.ListItem, "Windows 7");
            p.Text("Windows 7").Parent!.ChooseContextMenuItem("Delete Windows 7");
            await Page.Until(() => !p.Has("Windows 7"), "Windows 7 to go");
            // Two selected: a selected row's menu deletes both. Its text is the
            // last of its name: the first list shows the name too.
            p.Role(A11yRole.ListItem, "Windows 98").SelectRow();
            p.Role(A11yRole.ListItem, "Windows XP").AddRowToSelection();
            p.Window.ByText("Windows XP")[^1].Parent!.ChooseContextMenuItem("Delete 2 Machines");
            await Page.Until(
                () => p.Window.ByRole(A11yRole.ListItem, "Windows 98").Count == 0,
                "both to go"
            );
            Expect.Equal(0, p.Window.ByRole(A11yRole.ListItem, "Windows XP").Count);

            // A box with a menu, and a button in it with its own.
            p.Button("Button").ChooseContextMenuItem("The Button's Item");
            p.Says("The button's item");
            p.Text("The button's item").Parent!.ChooseContextMenuItem("The Box's Item");
            p.Says("The box's item");

            float Top(string name) => p.Window.ByText(name)[0].AccessibleState().Frame.Y;
        }), new("Popover", "Contains in", async p =>
        {
            var status = p.Window.ByTestId("status").One();
            // A click focuses the button, as an accessibility press doesn't: a
            // popover shown into a window with no focus (the last page's field
            // went with it) trips GTK 4.24's own check.
            p.Button("Contains in").FocusAsUser();
            p.Button("Contains in").Activate();
            Expect.Equal(
                "Branches open: click outside or press Escape.",
                status.AccessibleNameRead()
            );
            p.Text("develop").PressKey("Escape");
            await Page.Until(
                () => status.AccessibleNameRead() == "The branch is feature/popover.",
                "Escape to dismiss the branches"
            );
            // Rename… starts from the name; its button applies what's typed.
            p.Button("Rename…").Activate();
            var name = p.Label("Name");
            Expect.Equal("feature/popover", name.AccessibleValueRead());
            name.Enter("feature/renamed");
            p.Button("Rename").Activate();
            p.Says("The branch is feature/renamed.");
            // Close and Reopen: it comes back a tenth of a second later.
            p.Button("Rename…").Activate();
            p.Button("Close and Reopen").Activate();
            await Page.Until(
                () => status.AccessibleNameRead() == "The branch is feature/renamed.",
                "Rename to close first"
            );
            await p.Shows("Rename open: Escape cancels.");
            // Escape drops what was typed.
            name = p.Label("Name");
            name.Enter("feature/dropped");
            name.PressKey("Escape");
            await p.Shows("The branch is feature/renamed.");
        }), new("Tooltip", "A long status", async p =>
        {
            // Tooltips show as the pointer rests, which the Driver doesn't do: what
            // changes them is driven.
            // The second Play, in Changing: the first only has a tooltip.
            Page.Nth(p.Window.ByRole(A11yRole.Button, "Play"), 1).Activate();
            Expect.True(p.Window.ByRole(A11yRole.Button, "Stop").Count == 1, "Play became Stop");
            p.Button("Stop").Activate();
            p.Role(A11yRole.Switch, "Tooltip").Activate();
            Expect.False(p.Role(A11yRole.Switch, "Tooltip").AccessibleState().IsChecked, "on");
            await Task.CompletedTask;
        }), new("Hover", "A box and a button inside", async p =>
        {
            var box = p.Text("Not hovered").Parent!;
            box.Hover();
            p.Says("Hovered");
            box.Hover(over: false);
            p.Says("Not hovered");

            // A row shows its Start button while hovered.
            await p.Shows("Windows XP");
            var row = p.Text("Windows XP").Parent!;
            row.Hover();
            p.Button("Start").Activate();
            p.Says("Started Windows XP");
            row.Hover(over: false);
            // And its menu has Start too, for the keyboard.
            p.Text("Windows 2000").Parent!.ChooseContextMenuItem("Start");
            p.Says("Started Windows 2000");

            // Double-click to rename: the label turns into a field, Return turns it
            // back.
            var label = Page.Nth(p.Window.ByText("Windows 98"), 1);
            label.Parent!.DoubleClick();
            var rename = p.Label("Name");
            rename.Enter("Windows ME");
            rename.PressKey("Enter");
            await p.Shows("Windows ME");

            // The hint goes once the text area has text.
            p.Label("Message").Enter("Hello");
            await Page.Until(() => !p.Has("Write a message"), "the hint to go");
            p.Role(A11yRole.Switch, "Clicks pass through").Activate();
        }), new("Windows", "Machines", async p =>
        {
            // Edit… opens the machine's window, and is off while it's open.
            p.Label("Open machines as").Enter("Plain windows");
            var edit = Page.Nth(p.Window.ByRole(A11yRole.Button, "Edit…"), 0);
            edit.Activate();
            await Page.Until(() => !edit.AccessibleState().IsEnabled, "Edit… to turn off");
            var machine = await OpenedWindow("Windows 98");
            // A change marks the window edited.
            machine.ByLabel("Memory (MB)").One().StepUp();
            await Page.Until(
                () => Driver.WindowsTitled("Windows 98 (edited)").Count == 1,
                "the title to say edited"
            );
            // Advanced… opens a dialog on it: OK applies its processors.
            machine.ByRole(A11yRole.Button, "Advanced…").One().Activate();
            var advanced = await OpenedWindow("Advanced");
            advanced.ByLabel("Processors").One().Enter("2");
            advanced.ByRole(A11yRole.Button, "OK").One().Activate();
            await Closed(advanced);
            Expect.Equal(1, machine.ByText("Processors: 2").Count);
            // Closing it with changes asks: Don't Save drops them.
            machine.RequestClose();
            var ask = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
            Expect.Equal("Save the changes to Windows 98?", ask.Title);
            ask.Choose("Don't Save");
            await Closed(machine);
            p.Says("64 MB, 1 CPU");
            // Save keeps them.
            await Page.Until(() => edit.AccessibleState().IsEnabled, "Edit… to turn on");
            edit.Activate();
            machine = await OpenedWindow("Windows 98");
            machine.ByLabel("Memory (MB)").One().StepUp();
            machine.ByRole(A11yRole.Button, "Save").One().Activate();
            await Closed(machine);
            p.Says("80 MB, 1 CPU");
            // About opens a window its close button closes.
            p.Button("About").Activate();
            var about = await OpenedWindow("About");
            Expect.Equal(1, about.ByText("Windows opened while the app runs.").Count);
            about.RequestClose();
            await Closed(about);
        })];

    /// <summary>The one window with a title, once the app has opened it.</summary>
    private static async Task<Window> OpenedWindow(string title)
    {
        await Page.Until(() => Driver.WindowsTitled(title).Count == 1, $"the {title} window");
        return Driver.WindowsTitled(title).One();
    }

    /// <summary>Waits until a window has closed.</summary>
    private static Task Closed(Window window) =>
        Page.Until(() => window.IsDestroyed, $"{window} to close");
}
