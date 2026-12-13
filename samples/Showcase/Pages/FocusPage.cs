// Focus from code, as mitsuami's examples/focus.rs:
// - a form's buttons focus a field, as a click or Tab would: the one left
//   empty, say, after a failed Save;
// - a file name's field, with buttons that select its name without the
//   extension (as file managers do to rename), the extension, or all of it.
//   What's typed then replaces the selection. The emoji in the name is one
//   character, as people see it;
// - Rename… opens a dialog whose field is focused with the name selected as it
//   opens.
// The dialog goes with the page.

using Mitsuamia;

namespace Showcase;

internal static class FocusPage
{
    /// <summary>Where a name's extension starts (its dot), or its length without one:
    /// in UTF-16 units, as <see cref="TextInput.Select"/> counts.</summary>
    private static int Stem(string name) =>
        name.LastIndexOf('.') is var dot and > 0 ? dot : name.Length;

    public static Node Build(Shell shell)
    {
        var page = Ui.Page(Form(), Selection(), Dialog(shell, out var closeDialog));
        page.Gap = Spacing.Lg;
        page.Destroyed += closeDialog;
        return page;
    }

    private static Node Form()
    {
        var name = new TextInput { AccessibleName = "Name", Placeholder = "Name" };
        var email = new TextInput { AccessibleName = "Email", Placeholder = "Email" };
        var status = new TextBlock { TextColor = SemanticColor.SecondaryLabel };
        var focusName = new Button("Focus Name");
        focusName.Clicked += name.Focus;
        var focusEmail = new Button("Focus Email");
        focusEmail.Clicked += email.Focus;
        var save = new Button("Save") { Role = ButtonRole.Default };
        save.Clicked += () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                status.Text = "A name is needed.";
                name.Focus();
            }
            else if (string.IsNullOrWhiteSpace(email.Text))
            {
                status.Text = "An email address is needed.";
                email.Focus();
            }
            else
                status.Text = "Saved.";
        };
        return new Group(
            "Focus a field",
            new Column(
                name,
                email,
                new Row(focusName, focusEmail, save, status)
                {
                    Gap = Spacing.Sm,
                    AlignItems = Align.Center,
                }
            )
            {
                Gap = Spacing.Sm,
            }
        );
    }

    private static Node Selection()
    {
        var field = new TextInput("🌅 Sunrise.2026.jpeg") { AccessibleName = "File name" };
        var stem = new Button("Select Name");
        stem.Clicked += () => field.Select(0, Stem(field.Text));
        var extension = new Button("Select Extension");
        extension.Clicked += () =>
        {
            var start = Math.Min(Stem(field.Text) + 1, field.Text.Length);
            field.Select(start, field.Text.Length - start);
        };
        var all = new Button("Select All");
        all.Clicked += field.SelectAll;
        return new Group(
            "Select part of a field",
            new Column(field, new Row(stem, extension, all) { Gap = Spacing.Sm })
            {
                Gap = Spacing.Sm,
            }
        );
    }

    private static Node Dialog(Shell shell, out Action closeDialog)
    {
        var fileText = new TextBlock("Quarterly report.pdf") { Grow = 1 };
        var open = new Button("Rename…");
        Window? dialog = null;
        void Close()
        {
            if (dialog is { IsDestroyed: false })
                dialog.Close();
            dialog = null;
        }
        closeDialog = Close;

        // Focused, with the name selected, as it opens.
        open.Clicked += () =>
        {
            if (dialog is not null)
                return;
            var draft = new TextInput(fileText.Text) { AccessibleName = "New name" };
            var cancel = new Button("Cancel") { Role = ButtonRole.Cancel };
            var rename = new Button("Rename") { Role = ButtonRole.Default };
            // As the Rust page's: Return in the field renames, even to a blank name.
            void Commit()
            {
                fileText.Text = draft.Text;
                Close();
            }
            draft.TextChanged += text => rename.IsEnabled = !string.IsNullOrWhiteSpace(text);
            draft.Submitted += Commit;
            cancel.Clicked += Close;
            rename.Clicked += Commit;
            rename.IsEnabled = !string.IsNullOrWhiteSpace(draft.Text);

            var window = new Window("Rename", new Size(360, 0), WindowSizing.FitContentHeight)
            {
                Content = new Column(
                    new TextBlock("New name:"),
                    draft,
                    new Row(cancel, rename)
                    {
                        Gap = Spacing.Sm,
                        AlignItems = Align.Center,
                        JustifyContent = Justify.End,
                    }
                )
                {
                    Gap = Spacing.Md,
                    Padding = Spacing.Xl,
                },
            };
            window.ShowModal(shell.Window, Modality.Owner);
            window.Closed += () =>
            {
                if (dialog == window)
                    dialog = null;
            };
            dialog = window;
            draft.Select(0, Stem(draft.Text));
        };
        return new Group("Focus as a dialog opens", Ui.Row(fileText, open));
    }
}
