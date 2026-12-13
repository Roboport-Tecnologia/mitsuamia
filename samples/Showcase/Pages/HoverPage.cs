// Hover, as mitsuami's examples/hover.rs. Move the pointer over things here:
// each says when the platform reports it over them.
// - A box that stays hovered while the pointer is on the button inside.
// - A list whose rows show their Start button while hovered, as 2ksbox's
//   machines do; their context menu has Start too, for the keyboard.
// - A label that turns into a field when double-clicked, as a name is renamed
//   in place (the button beside it keeps its own clicks).
// - A hint laid over a text area's first line, in the placeholder colour: it
//   lets the pointer through, so a click on it reaches the text area. Turn
//   "Clicks pass through" off and the hint takes the click instead, as
//   anything laid over a control does.

using Mitsuamia;

namespace Showcase;

internal static class HoverPage
{
    public static Node Build(Shell shell) => Ui.Page(ABox(), Rows(), Rename(), Hint());

    private static Node ABox()
    {
        var said = new TextBlock("Not hovered");
        var box = new Row(said, new Button("Inside"))
        {
            Gap = Spacing.Md,
            Padding = Spacing.Md,
            AlignItems = Align.Center,
        };
        box.HoverChanged += hovered => said.Text = hovered ? "Hovered" : "Not hovered";
        return Ui.Section("A box and a button inside", box);
    }

    private static Node Rows()
    {
        var started = new TextBlock("Nothing started");
        void Start(string name) => started.Text = $"Started {name}";
        var list = new ListView<string>(name =>
        {
            var start = new Button("Start") { IsHidden = true };
            start.Clicked += () => Start(name);
            var row = new Row(new TextBlock(name) { Grow = 1 }, start)
            {
                Gap = Spacing.Md,
                Padding = new Edges(0, Spacing.Sm),
                Height = 32,
                AlignItems = Align.Center,
                ContextMenu = [new MenuItem("Start", () => Start(name))],
            };
            row.HoverChanged += hovered => start.IsHidden = !hovered;
            return row;
        })
        {
            Items = ["Windows 98", "Windows XP", "Windows 2000"],
            Width = 320,
            Height = 120,
        };
        return Ui.Section("Rows", list, started);
    }

    private static Node Rename()
    {
        var name = "Windows 98";
        var row = new Row(new Button("Inside")) { Gap = Spacing.Md, AlignItems = Align.Center };
        Node? shown = null;
        // The name as a label, or as a field while it's renamed: in the row's
        // first place either way.
        void Show(bool editing)
        {
            shown?.Destroy();
            if (editing)
            {
                var field = new TextInput(name) { AccessibleName = "Name" };
                field.TextChanged += text => name = text;
                field.Submitted += () => Show(false);
                shown = field;
            }
            else
                shown = new TextBlock(name);
            row.Insert(0, shown);
        }
        row.DoubleClicked += () =>
        {
            if (shown is not TextInput)
                Show(true);
        };
        Show(false);
        return Ui.Section("Double-click to rename", row);
    }

    /// <summary>A hint over a text area, as an app lays one where the platform's
    /// text area shows no placeholder: where its first line starts.</summary>
    private static Node Hint()
    {
        var insets = TextArea.TextInsets;
        var hint = new Column(
            new TextBlock("Write a message") { TextColor = SemanticColor.Placeholder }
        )
        {
            Position = Position.Absolute,
            Inset = new Edges(insets.Top, Length.Auto, Length.Auto, insets.Start),
            IsClickThrough = true,
        };
        var area = new TextArea { AccessibleName = "Message", Grow = 1 };
        area.TextChanged += text => hint.IsHidden = text.Length > 0;
        var through = new Switch("Clicks pass through") { IsChecked = true };
        through.Toggled += on => hint.IsClickThrough = on;
        return Ui.Section(
            "A hint over a text area",
            new Column(area, hint) { Width = 320, Height = 100 },
            Ui.Row(new TextBlock("Clicks pass through"), through)
        );
    }
}
