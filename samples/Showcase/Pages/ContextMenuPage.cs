// Context menus, as mitsuami's examples/context_menu.rs. Right-click
// (Control-click on a Mac, press and hold on a touch screen, the menu key or
// Shift+F10 on a focused control) to show each menu as the platform shows
// them.
// - A machine list whose rows each have a menu: a title that changes, an item
//   disabled while the machine runs, a submenu of radio items, a check item,
//   separators.
// - A list whose menus are built as they open, from the selection then: a
//   selected row's menu deletes every selected machine ("Delete 2
//   Machines"), another row's only its own. Select several with Shift or
//   Command (Control).
// - A box with a menu, over its text but not over the button in it, which has
//   its own.
// - A text field with none of ours: the platform's Cut, Copy and Paste.
// A row stays while its machine does, so its menu and captions are set again
// in place as the machines change.

using Mitsuamia;

namespace Showcase;

internal static class ContextMenuPage
{
    private sealed record Machine(int Id, string Name);

    public static Node Build(Shell shell) => Ui.Page(Machines(), Selection(), Boxes());

    /// <summary>A list's row: its own box, with room around its text.</summary>
    private static Row ListRow(params ReadOnlySpan<Node> children) =>
        new(children)
        {
            Gap = 8,
            Padding = new Edges(0, 8),
            Height = 28,
            AlignItems = Align.Center,
        };

    /// <summary>A section as the Rust page has them: a heading close over its content.</summary>
    private static Column Section(string title, params ReadOnlySpan<Node> content)
    {
        var section = new Column(Ui.Heading(title)) { Gap = Spacing.Sm };
        section.Add(content);
        return section;
    }

    private static Node Machines()
    {
        List<Machine> machines =
        [
            new(1, "Windows 98"),
            new(2, "Windows 2000"),
            new(3, "Windows XP"),
        ];
        int? running = null;
        var (newest, details) = (false, false);
        // The rows shown, by machine: the one its menu is on, and its captions.
        var rows = new Dictionary<int, (Row Row, TextBlock Number, TextBlock Running)>();

        // Its rows' menus sort it again: they need it made first.
        ListView<Machine>? list = null;
        list = new ListView<Machine>(MachineRow)
        {
            ItemComparer = KeyComparer.By((Machine m) => m.Id),
            // Nothing is bound to its selection, so it has none, as in Rust.
            SelectionMode = SelectionMode.None,
            Height = 160,
        };

        Node MachineRow(Machine machine)
        {
            var number = new TextBlock($"#{machine.Id}")
            {
                TextStyle = TextStyle.Caption,
                IsHidden = !details,
            };
            var runs = new TextBlock("Running")
            {
                TextStyle = TextStyle.Caption,
                IsHidden = running != machine.Id,
            };
            var row = ListRow(new TextBlock(machine.Name) { Grow = 1 }, number, runs);
            row.ContextMenu = Menu(machine);
            rows[machine.Id] = (row, number, runs);
            row.Destroyed += () =>
            {
                if (rows.GetValueOrDefault(machine.Id).Row == row)
                    rows.Remove(machine.Id);
            };
            return row;
        }

        // A row's menu, as its machine is now.
        IReadOnlyList<MenuEntry> Menu(Machine machine)
        {
            var runs = running == machine.Id;
            return
            [
                new MenuItem(
                    runs ? "Stop" : "Start",
                    Then(() => running = runs ? null : machine.Id)
                ),
                new MenuItem(
                    "Duplicate",
                    Then(() =>
                        machines.Add(new(machines.Max(m => m.Id) + 1, $"{machine.Name} copy"))
                    )
                ),
                new MenuSeparator(),
                new Submenu(
                    "Sort By",
                    [
                        new MenuItem("Name", Then(() => newest = false))
                        {
                            IsChecked = !newest,
                            IsRadio = true,
                        },
                        new MenuItem("Newest", Then(() => newest = true))
                        {
                            IsChecked = newest,
                            IsRadio = true,
                        },
                    ]
                ),
                new MenuItem("Show Details", Then(() => details = !details))
                {
                    IsChecked = details,
                },
                new MenuSeparator(),
                new MenuItem("Delete", Then(() => machines.RemoveAll(m => m.Id == machine.Id)))
                {
                    IsEnabled = !runs,
                },
            ];
        }

        Action Then(Action action) =>
            () =>
            {
                action();
                Show();
            };

        // Sorted as the menus say; each row there now set as its machine is.
        void Show()
        {
            list!.Items = newest
                ? [.. machines.OrderByDescending(m => m.Id)]
                : [.. machines.OrderBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Id)];
            foreach (var machine in machines)
            {
                if (!rows.TryGetValue(machine.Id, out var row))
                    continue;
                row.Row.ContextMenu = Menu(machine);
                row.Number.IsHidden = !details;
                row.Running.IsHidden = running != machine.Id;
            }
        }

        Show();
        return Section("Machines", list);
    }

    /// <summary>Menus that act on the selection, read as each opens.</summary>
    private static Node Selection()
    {
        List<Machine> machines = [new(1, "Windows 98"), new(2, "Windows XP"), new(3, "Windows 7")];
        ListView<Machine>? list = null;
        list = new ListView<Machine>(machine =>
        {
            var row = ListRow(new TextBlock(machine.Name));
            row.ContextMenuBuilder = () =>
            {
                var chosen = list!.SelectedItems;
                IReadOnlyList<Machine> doomed = chosen.Contains(machine) ? chosen : [machine];
                var title =
                    doomed.Count == 1
                        ? $"Delete {machine.Name}"
                        : $"Delete {doomed.Count} Machines";
                return [new MenuItem(title, () =>
                    {
                        machines.RemoveAll(doomed.Contains);
                        list.Items = [.. machines];
                    })];
            };
            return row;
        })
        {
            ItemComparer = KeyComparer.By((Machine m) => m.Id),
            SelectionMode = SelectionMode.Multiple,
            Height = 120,
        };
        list.Items = [.. machines];
        return Section("The selection", list);
    }

    private static Node Boxes()
    {
        var said = new TextBlock("Nothing chosen yet") { Grow = 1 };
        var button = new Button("Button")
        {
            ContextMenu =
            [
                new MenuItem("The Button's Item", () => said.Text = "The button's item"),
            ],
        };
        var box = new Row(said, button)
        {
            Gap = Spacing.Md,
            Padding = Spacing.Md,
            AlignItems = Align.Center,
            ContextMenu = [new MenuItem("The Box's Item", () => said.Text = "The box's item")],
        };
        return Section(
            "A box and a button",
            box,
            new TextInput { Placeholder = "The platform's own menu" }
        );
    }
}
