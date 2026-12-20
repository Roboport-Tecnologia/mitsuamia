// The sidebar's Files. The platform's dialogs, trash and other apps are the
// scripted services': each is a request the flow answers.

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
            // Choose Folder… asks for a folder: a cancel keeps the listing, a folder
            // of the flow's own is listed instead.
            var folder = Directory.CreateTempSubdirectory("showcase icons ").FullName;
            try
            {
                File.WriteAllText(Path.Combine(folder, "Chosen.txt"), "");
                p.Button("Choose Folder…").Activate();
                var cancelled = await Driver.NextRequestAsync(ScriptedRequestKindROP.OpenFile);
                Expect.True(
                    cancelled.Flags.HasFlag(ScriptedRequestFlagsROP.Directories),
                    "it chooses folders"
                );
                cancelled.Open();
                p.Button("Choose Folder…").Activate();
                (await Driver.NextRequestAsync(ScriptedRequestKindROP.OpenFile)).Open(folder);
                await p.Shows("Chosen.txt");
                p.Says(folder);
                Expect.False(p.Has("README.md"), "README.md is still listed");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
            Expect.Equal(0, Driver.WaitingRequests);
        }), new("Trash", "Move to Trash", async p =>
        {
            await p.Shows("Notes.txt");
            var trash = p.Button("Move to Trash");
            Expect.False(trash.AccessibleState().IsEnabled, "Move to Trash with nothing selected");
            p.Role(A11yRole.ListItem, "Draft.md").SelectRow();
            Expect.True(trash.AccessibleState().IsEnabled, "Move to Trash with a row selected");
            // The platform moves it: the request names it, and the answer moves
            // nothing (the scripted trash), so Draft.md stays in the page's folder.
            trash.Activate();
            var moved = await Driver.NextRequestAsync(ScriptedRequestKindROP.Trash);
            Expect.Equal("Draft.md", Path.GetFileName(moved.Paths.Single()));
            moved.Answer();
            await p.Shows("Moved 1 item to the trash.");
            // A disk with no trash: the page asks to delete instead. Cancel, then
            // Delete, which deletes the page's own file.
            p.Role(A11yRole.ListItem, "Draft.md").SelectRow();
            trash.Activate();
            (await Driver.NextRequestAsync(ScriptedRequestKindROP.Trash)).Answer(
                RequestOutcome.Unavailable
            );
            var ask = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
            Expect.Equal("Delete 1 item immediately?", ask.Title);
            Expect.Equal(0, ask.DestructiveButton);
            ask.Choose("Cancel");
            await p.Shows("Nothing was deleted.");
            p.Role(A11yRole.ListItem, "Draft.md").SelectRow();
            trash.Activate();
            (await Driver.NextRequestAsync(ScriptedRequestKindROP.Trash)).Answer(
                RequestOutcome.Unavailable
            );
            (await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert)).Choose("Delete");
            await p.Shows("Deleted them.");
            await Page.Until(() => !p.Has("Draft.md"), "Draft.md to go");
            // Make Files puts it back.
            p.Button("Make Files").Activate();
            await p.Shows("Draft.md");
            p.Button("Refresh").Activate();
            p.Says("Old photos");
            Expect.Equal(0, Driver.WaitingRequests);
        }), new("Open in another app", "Text file", async p =>
        {
            // Each Open asks the platform to open its thing; the answers are the
            // platform's: opened, no app for it, or the user dismissed its chooser.
            p.Button("Open Text file").Activate();
            var text = await Driver.NextRequestAsync(ScriptedRequestKindROP.Launch);
            Expect.Equal("Notes.txt", Path.GetFileName(text.Paths.Single()));
            Expect.Equal(null, text.Url);
            text.Answer();
            await p.Shows("Opened Notes.txt.");
            p.Button("Open Unknown type").Activate();
            (await Driver.NextRequestAsync(ScriptedRequestKindROP.Launch)).Answer(
                RequestOutcome.Unavailable
            );
            await p.Shows("No app opens Mystery.mitsuami-unknown.");
            p.Button("Open Folder").Activate();
            (await Driver.NextRequestAsync(ScriptedRequestKindROP.Launch)).Answer(
                RequestOutcome.Cancelled
            );
            await p.Shows("A folder: cancelled.");
            // Open Link: off while the address is blank; a link that fails says why;
            // text that isn't an address asks nothing.
            var address = p.Label("Address");
            address.Enter("  ");
            Expect.False(p.Button("Open Link").AccessibleState().IsEnabled, "Open Link, empty");
            address.Enter("https://example.com");
            p.Button("Open Link").Activate();
            var link = await Driver.NextRequestAsync(ScriptedRequestKindROP.Launch);
            Expect.Equal("https://example.com/", link.Url);
            link.Answer(RequestOutcome.Failed, "no browser");
            await p.Shows("https://example.com couldn't be opened: no browser");
            address.Enter("not an address");
            p.Button("Open Link").Activate();
            await p.Shows("not an address couldn't be opened: it isn't an address");
            Expect.Equal(0, Driver.WaitingRequests);
        }), new("Dragging files out", "List", async p =>
        {
            // Dragging out goes to another app: left out. Copy Paths is the other
            // way out, to the clipboard (the scripted one).
            var copy = p.Button("Copy Paths");
            Expect.False(copy.AccessibleState().IsEnabled, "Copy Paths with nothing selected");
            await p.Shows("Budget.csv");
            Page.Nth(p.Window.ByRole(A11yRole.ListItem, "Budget.csv"), 0).SelectRow();
            copy.Activate();
            await p.Shows("Copied 1 path(s).");
            Expect.Equal("Budget.csv", Path.GetFileName(Driver.ClipboardText));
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
                // Add… asks for disc images, several at once.
                p.Button("Add…").Activate();
                var add = await Driver.NextRequestAsync(ScriptedRequestKindROP.OpenFile);
                Expect.Equal("Add disc images", add.Title);
                Expect.True(
                    add.Flags.HasFlag(ScriptedRequestFlagsROP.Multiple),
                    "it takes several"
                );
                Expect.True(
                    add.Filters[0].Extensions.SequenceEqual(["iso", "cue"]),
                    "it filters .iso and .cue"
                );
                add.Open(iso);
                await p.Shows($"Added: {iso}");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
            Expect.Equal(0, Driver.WaitingRequests);
        })];
}
