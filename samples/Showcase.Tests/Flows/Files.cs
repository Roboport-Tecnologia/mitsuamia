// The sidebar's Files.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] Files = [new("File icon", "Choose Folder…", async p =>
        {
            // The folder is SHOWCASE_FOLDER, the repository's: its README is listed.
            await p.Shows("README.md");
            p.Label("Size").Enter("Huge");
            p.Role(A11yRole.Switch, "Thumbnails").Activate();
            p.Role(A11yRole.Switch, "By Name").Activate();
            Expect.True(p.Role(A11yRole.Switch, "By Name").AccessibleState().IsChecked, "By Name");
            p.Says("README.md");
            // Choose Folder… opens the platform's dialog: left out.
        }), new("Trash", "Move to Trash", async p =>
        {
            await p.Shows("Notes.txt");
            var trash = p.Button("Move to Trash");
            Expect.False(trash.AccessibleState().IsEnabled, "Move to Trash with nothing selected");
            p.Role(A11yRole.ListItem, "Draft.md").SelectRow();
            Expect.True(trash.AccessibleState().IsEnabled, "Move to Trash with a row selected");
            p.Button("Refresh").Activate();
            p.Button("Make Files").Activate();
            p.Says("Old photos");
            // Move to Trash is left out: the page's folder is on a tmpfs here, which
            // has no trash, so it asks with an alert the Driver can't answer; on a
            // disk with one, the files would go to the user's trash.
        }), new("Open in another app", "Text file", async p =>
        {
            // Every Open launches another app: left out. The address field turns
            // Open Link off while it's empty.
            var address = p.Label("Address");
            address.Enter("  ");
            Expect.False(p.Button("Open Link").AccessibleState().IsEnabled, "Open Link, empty");
            address.Enter("https://example.com");
            Expect.True(p.Button("Open Link").AccessibleState().IsEnabled, "Open Link");
            await Task.CompletedTask;
        }), new("Dragging files out", "List", async p =>
        {
            // Dragging out goes to another app: left out. Copy Paths is the other
            // way out, to the clipboard (the private display's, in tests).
            var copy = p.Button("Copy Paths");
            Expect.False(copy.AccessibleState().IsEnabled, "Copy Paths with nothing selected");
            await p.Shows("Budget.csv");
            Page.Nth(p.Window.ByRole(A11yRole.ListItem, "Budget.csv"), 0).SelectRow();
            copy.Activate();
            await p.Shows("Copied 1 path(s).");
        }), new("File drop", "Dropped", async p =>
        {
            // Files of the flow's own, in a folder of its own.
            var folder = Directory.CreateTempSubdirectory("showcase drop ").FullName;
            try
            {
                var iso = Path.Combine(folder, "Disc.iso");
                var text = Path.Combine(folder, "Notes.txt");
                File.WriteAllText(iso, "");
                File.WriteAllText(text, "");
                var images = p.Role(A11yRole.Group, "Disc images");
                images.DropFiles(iso);
                await p.Shows($"Disc images: {iso}");
                p.Role(A11yRole.Group, "Anything").DropFiles(text);
                await p.Shows($"Anything: {text}");
                Expect.False(p.Has("Nothing yet"), "Nothing yet still shows");
                // Add… opens the platform's file dialog: left out.
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        })];
}
