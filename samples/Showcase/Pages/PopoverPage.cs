// Popovers, as mitsuami's examples/popover.rs:
// - Contains in: a button whose popover lists branches, under it, as the
//   platform shows popovers (an NSPopover with its arrow on macOS, a popover
//   on GNOME, a flyout on Windows, a popup on KDE). A click outside or Escape
//   dismisses it, and the status says so.
// - A form in one: Rename… opens a field with the branch's name, and its
//   button renames it. Dismissing the popover (a click outside, Escape) drops
//   what was typed, as a cancelled edit; the next opening starts from the
//   name again.
// - Close and Reopen, in the Rename popover: closes it, then opens it again a
//   tenth of a second later, while it's still animating out (on macOS). It
//   should close and come back.

using Mitsuamia;

namespace Showcase;

internal static class PopoverPage
{
    public static Node Build(Shell shell)
    {
        var name = "feature/popover";
        var status = new TextBlock { TestId = "status" };

        var branches = new Popover { Gap = Spacing.Sm };
        branches.Add(
            Ui.Heading("Branches"),
            new TextBlock("main"),
            new TextBlock("develop"),
            new TextBlock("release/2026.22")
        );
        var containsIn = new Button("Contains in");

        // What's typed, applied only by the Rename button.
        var draft = new TextInput { AccessibleName = "Name", Width = 240 };
        var renameButton = new Button("Rename");
        var reopen = new Button("Close and Reopen");
        var rename = new Popover { Gap = Spacing.Sm };
        rename.Add(draft, renameButton, reopen);
        var renameOpener = new Button("Rename…");

        void Say() =>
            status.Text =
                branches.IsShown ? "Branches open: click outside or press Escape."
                : rename.IsShown ? "Rename open: Escape cancels."
                : $"The branch is {name}.";
        void Show(Popover popover, bool shown)
        {
            popover.IsShown = shown;
            Say();
        }

        containsIn.Clicked += () => Show(branches, true);
        renameOpener.Clicked += () =>
        {
            draft.Text = name;
            Show(rename, true);
        };
        renameButton.Clicked += () =>
        {
            name = draft.Text;
            Show(rename, false);
        };
        reopen.Clicked += async () =>
        {
            Show(rename, false);
            await Task.Delay(100);
            if (!rename.IsDestroyed)
                Show(rename, true);
        };
        // The user dismissed one: the status says so.
        branches.PopoverShownChanged += _ => Say();
        rename.PopoverShownChanged += _ => Say();
        Say();

        var page = Ui.Page(new Row(containsIn, branches), new Row(renameOpener, rename), status);
        page.Gap = Spacing.Lg;
        page.AlignItems = Align.Start;
        return page;
    }
}
