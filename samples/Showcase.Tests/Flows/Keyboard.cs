// The sidebar's Keyboard. The keys are the platform's file manager's, as the pages
// have them: Finder's on macOS, and elsewhere those the others agree on.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] Keyboard =
    [
        new("Keys", "Focus the list and press a key.", async p =>
        {
            var files = p.Role(A11yRole.List, "Files");
            await p.Shows("Report.pdf");
            // The buttons wait for a selection.
            Expect.False(p.Button("Rename").AccessibleState().IsEnabled, "Rename is enabled");
            p.Role(A11yRole.ListItem, "Report.pdf").SelectRow();
            p.Button("Rename").Activate();
            p.Says("Rename Report.pdf.");
            // The list's own key: Delete, or ⌘⌫, moves the selection to the Trash.
            var macos = Application.Toolkit == Toolkit.AppKit;
            files.FocusAsUser();
            files.PressKey(
                macos ? new(Key.Backspace, ShortcutModifierFlags.Primary) : new(Key.Delete)
            );
            p.Says("Moved Report.pdf to the Trash.");
            p.Role(A11yRole.ListItem, "Notes.txt").SelectRow();
            files.FocusAsUser();
            if (macos)
            {
                // Finder has no keys for these two that a list leaves: it has Space.
                files.PressKey(new Shortcut(' '));
                p.Says("Quick Look: Notes.txt.");
                p.Button("Refresh").Activate();
            }
            else
            {
                // Keys the list doesn't use go up to the column around it.
                files.PressKey("F2");
                p.Says("Rename Notes.txt.");
                files.PressKey("F5");
            }
            p.Says("Refreshed.");
            await p.Shows("Report.pdf");
            // The filter keeps the rows that match.
            p.Label("Filter").Enter("to");
            await Page.Until(() => !p.Has("Notes.txt"), "Notes.txt to be filtered out");
            p.Says("Photo.png");
            p.Says("Todo.md");
            p.Label("Filter").Enter("");
            await p.Shows("Notes.txt");
        }),
        new("Shortcuts", "Nothing chosen yet.", async p =>
        {
            var folders = p.Role(A11yRole.List, "Folders");
            await p.Shows("Documents");
            // Return on a row opens it, as the platform's list does.
            p.Role(A11yRole.ListItem, "Documents").SelectRow();
            folders.FocusAsUser();
            folders.PressKey("Enter");
            await p.Shows("Home › Documents");
            // The Go and File menus, chosen as a click does: the scripted menus
            // take no keys, so their shortcuts' flow runs on the platform's menus
            // (ShortcutFlows).
            Driver.ChooseMenuBarItem("Back");
            await p.Shows("Home");
            Driver.ChooseMenuBarItem("Forward");
            await p.Shows("Home › Documents");
            Driver.ChooseMenuBarItem("Enclosing Folder");
            await p.Shows("Music");
            // Going up cleared Forward: its item is disabled, and can't be chosen.
            Expect.False(Driver.MenuBarItem("Forward").IsEnabled, "Forward is enabled");
            try
            {
                Driver.ChooseMenuBarItem("Forward");
                throw new ExpectationException("Forward was chosen while disabled");
            }
            catch (MitsuamiException e) when (e.Result == Result.ErrorCallOrderInvalid) { }
            // Rename and Move to Trash take the selection.
            Expect.False(Driver.MenuBarItem("Rename…").IsEnabled, "Rename… with nothing selected");
            p.Role(A11yRole.ListItem, "Music").SelectRow();
            Driver.ChooseMenuBarItem("Rename…");
            await p.Shows("Rename Music.");
            Driver.ChooseMenuBarItem("Move to Trash");
            await p.Shows("Moved to the Trash.");
            await Page.Until(() => !p.Has("Music"), "Music to go");
        }),
        new("Focus", "Quarterly report.pdf", async p =>
        {
            // Save with a field empty focuses it, as a failed Save does.
            var name = p.Label("Name");
            var email = p.Label("Email");
            p.Button("Save").Activate();
            p.Says("A name is needed.");
            Expect.True(name.AccessibleState().IsFocused, "Name is focused");
            p.Button("Focus Email").Activate();
            Expect.True(email.AccessibleState().IsFocused, "Email is focused");
            p.Button("Focus Name").Activate();
            Expect.True(name.AccessibleState().IsFocused, "Name is focused again");
            name.Enter("Ada");
            p.Button("Save").Activate();
            p.Says("An email address is needed.");
            Expect.True(email.AccessibleState().IsFocused, "Email is focused after Save");
            email.Enter("ada@example.com");
            p.Button("Save").Activate();
            p.Says("Saved.");
            // What's typed replaces the part selected.
            var file = p.Label("File name");
            file.FocusAsUser();
            p.Button("Select Name").Activate();
            file.Type("Dawn");
            Expect.Equal("Dawn.jpeg", file.AccessibleValueRead());
            p.Button("Select Extension").Activate();
            file.Type("png");
            Expect.Equal("Dawn.png", file.AccessibleValueRead());
            p.Button("Select All").Activate();
            file.Type("x");
            Expect.Equal("x", file.AccessibleValueRead());
            // Rename… opens a dialog, its field focused with the name selected.
            p.Button("Rename…").Activate();
            var dialog = await OpenedWindow("Rename");
            var draft = dialog.ByLabel("New name").One();
            // The dialog takes the focus as the platform activates it, which can be
            // a turn after it opens (Kirigami).
            await Page.Until(() => draft.AccessibleState().IsFocused, "the name to be focused");
            draft.Type("Annual report");
            Expect.Equal("Annual report.pdf", draft.AccessibleValueRead());
            dialog.ByRole(A11yRole.Button, "Rename").One().Activate();
            await Closed(dialog);
            p.Says("Annual report.pdf");
        }),
    ];
}
