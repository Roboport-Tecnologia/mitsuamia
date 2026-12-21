// The menu bar's shortcuts, on the platform's own menus: the scripted ones take
// no keys, as the Rust test kit's don't, so these flows run in a pass of their
// own without the scripted services (SHOWCASE_MENUS=platform). Nothing here
// opens a dialog or another app.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    /// <summary>The flows that press the menu bar's shortcuts.</summary>
    public static readonly Flow[] OnPlatformMenus = [new("Menus", "Stopped.", async p =>
        {
            // Machine › Start and Pause share Primary+R, on the window's own bar.
            p.Window.PressKey("Primary+R");
            p.Says("Running.");
            p.Window.PressKey("Primary+R");
            p.Says("Stopped.");
            // File › Edit Notes… opens the Editor, whose own bar has Format › Bold.
            p.Window.PressKey("Primary+E");
            var editor = await OpenedWindow("Editor");
            editor.PressKey("Primary+B");
            await p.Shows("Chose Bold.");
            editor.RequestClose();
            await Closed(editor);
        }), new("Shortcuts", "Nothing chosen yet.", async p =>
        {
            var folders = p.Role(A11yRole.List, "Folders");
            await p.Shows("Documents");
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
            // Going up cleared Forward: its item is disabled, so the key runs
            // nothing. On GTK nothing takes it either. On Kirigami Qt's scroll view
            // takes every arrow key, whatever the modifiers, with nothing to
            // scroll: the press is taken, and nothing changes (Qt's way, kept by
            // the user's choice).
            if (Application.Toolkit == Toolkit.Qt)
            {
                folders.PressKey("Alt+Right");
                p.Says("Music");
                Expect.False(p.Has("Home › Documents"), "Forward went forward");
            }
            else
            {
                var refused = Expect.Throws<MitsuamiException>(() => folders.PressKey("Alt+Right"));
                Expect.Equal(Result.ErrorFeatureUnsupported, refused.Result);
            }
            // The File menu's: Rename and Move to Trash take the selection (the
            // page's trash is pretend: it only hides the folder).
            p.Role(A11yRole.ListItem, "Music").SelectRow();
            folders.FocusAsUser();
            folders.PressKey("F2");
            p.Says("Rename Music.");
            folders.PressKey("Delete");
            p.Says("Moved to the Trash.");
            await Page.Until(() => !p.Has("Music"), "Music to go");
        })];
}
