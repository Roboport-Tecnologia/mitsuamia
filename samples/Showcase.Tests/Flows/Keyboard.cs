// The sidebar's Keyboard. The keys are GTK's (Linux), where the flows run.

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
            // The list's own key: Delete moves the selection to the Trash.
            files.FocusAsUser();
            files.PressKey("Delete");
            p.Says("Moved Report.pdf to the Trash.");
            // Keys the list doesn't use go up to the column around it.
            p.Role(A11yRole.ListItem, "Notes.txt").SelectRow();
            files.FocusAsUser();
            files.PressKey("F2");
            p.Says("Rename Notes.txt.");
            files.PressKey("F5");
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
            // The Go menu's shortcuts.
            folders.PressKey("Alt+Left");
            await p.Shows("Home");
            folders.PressKey("Alt+Right");
            await p.Shows("Home › Documents");
            folders.PressKey("Alt+Up");
            await p.Shows("Music");
            // Going up cleared Forward: its item is disabled, and nothing takes
            // the key.
            try
            {
                folders.PressKey("Alt+Right");
                throw new ExpectationException("Forward took its key after going up");
            }
            catch (MitsuamiException e) when (e.Result == Result.ErrorFeatureUnsupported) { }
            // The File menu's: Rename and Move to Trash take the selection.
            p.Role(A11yRole.ListItem, "Music").SelectRow();
            folders.FocusAsUser();
            folders.PressKey("F2");
            p.Says("Rename Music.");
            folders.PressKey("Delete");
            p.Says("Moved to the Trash.");
            await Page.Until(() => !p.Has("Music"), "Music to go");
        }),
        new("Focus", "Quarterly report.pdf", p =>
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
            // Left out, Rename…'s dialog: the Driver finds nodes in a window it's
            // given, and nothing gives the test the window the page opens.
            return Task.CompletedTask;
        }),
    ];
}
