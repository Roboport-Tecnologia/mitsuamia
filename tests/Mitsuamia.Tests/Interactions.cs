// The app driven as its user drives it, through the platform's accessibility and
// input (MIMI_ROP_testing, through Mitsuamia.Testing's Driver): what a click, a
// key or a choice sends, and what the layer makes of it. Each action's events
// come during its call.

using System.ComponentModel;
using Mitsuamia;
using Mitsuamia.Testing;

static class Interactions
{
    public static IEnumerable<(string, Func<Task>)> All(Window window)
    {
        yield return ("a click runs a button's handler and its command", () =>
        {
            var clicks = 0;
            var ran = 0;
            var button = new Button("Save") { Command = new RelayCommand(() => ran++) };
            button.Clicked += () => clicks++;
            window.Content = button;
            window.ByRole(A11yRole.Button, "Save").One().Activate();
            Expect.Equal(1, clicks);
            Expect.Equal(1, ran);
            return Task.CompletedTask;
        });

        yield return ("a click on a box that hears clicks runs its handler and its command", () =>
        {
            var clicks = 0;
            var ran = 0;
            var box = new Column(new TextBlock("a card"))
            {
                Command = new RelayCommand(() => ran++),
            };
            box.Clicked += () => clicks++;
            var group = new Group("Machine");
            var grouped = 0;
            group.Clicked += () => grouped++;
            var plain = new Column(new TextBlock("no handler"));
            window.Content = new Column(box, group, plain);
            box.Click();
            Expect.Equal(1, clicks);
            Expect.Equal(1, ran);
            group.Click();
            Expect.Equal(1, grouped);
            Expect.Equal(1, clicks);
            // Without a handler it doesn't hear clicks, and a button is Activate's.
            foreach (var node in new Node[] { plain, new Button("Save") })
            {
                if (node.Parent is null)
                    plain.Add(node);
                var refused = Expect.Throws<MitsuamiException>(node.Click);
                Expect.Equal(Result.ErrorFeatureUnsupported, refused.Result);
            }
            return Task.CompletedTask;
        });

        yield return ("a command that can't execute disables its button for the user", () =>
        {
            var command = new Command { Can = false };
            window.Content = new Button("Save") { Command = command };
            var state = window.ByRole(A11yRole.Button, "Save").One().AccessibleState();
            Expect.False(state.IsEnabled, "it reads as disabled");
            command.Can = true;
            Expect.True(
                window.ByRole(A11yRole.Button, "Save").One().AccessibleState().IsEnabled,
                "and enabled again"
            );
            return Task.CompletedTask;
        });

        yield return ("text the user enters reaches the field and its binding", () =>
        {
            var vm = new ViewModel { Name = "" };
            var field = new TextInput { AccessibleName = "Name" };
            field.Bind(TextInput.TextProperty, vm, () => vm.Name, v => vm.Name = v);
            var typed = new List<string>();
            field.TextChanged += typed.Add;
            window.Content = field;
            var node = window.ByLabel("Name").One();
            node.Enter("Ada");
            Expect.Equal("Ada", field.Text);
            Expect.Equal("Ada", vm.Name);
            Expect.Equal("Ada", typed[^1]);
            node.Type(" L");
            Expect.Equal("Ada L", vm.Name);
            return Task.CompletedTask;
        });

        yield return ("a checkbox the user ticks says so, and its binding follows", () =>
        {
            var box = new CheckBox("Remember me");
            var toggled = new List<bool>();
            box.Toggled += toggled.Add;
            var said = new List<string?>();
            box.PropertyChanged += (_, e) => said.Add(e.PropertyName);
            window.Content = box;
            var node = window.ByRole(A11yRole.Checkbox, "Remember me").One();
            node.Activate();
            Expect.True(box.IsChecked, "checked");
            Expect.True(node.AccessibleState().IsChecked, "and read so");
            Expect.Equal([true], toggled.ToArray());
            Expect.True(said.Contains(nameof(box.IsChecked)), "IsChecked said it changed");
            node.Activate();
            Expect.False(box.IsChecked, "unchecked again");
            return Task.CompletedTask;
        });

        yield return ("an option the user chooses is the select's", () =>
        {
            var select = new Select
            {
                AccessibleName = "Colour",
                Options = ["Red", "Green", "Blue"],
            };
            var chosen = new List<int>();
            select.SelectionChanged += chosen.Add;
            window.Content = select;
            window.ByLabel("Colour").One().Enter("Blue");
            Expect.Equal(2, select.SelectedIndex);
            Expect.Equal([2], chosen.ToArray());
            return Task.CompletedTask;
        });

        yield return ("a slider and a number input step as the user steps them", () =>
        {
            var slider = new Slider { AccessibleName = "Volume" };
            slider.SetRange(0, 10, 1);
            slider.Value = 5;
            var number = new NumberInput { AccessibleName = "Copies" };
            number.SetRange(1, 3, 1);
            number.Value = 3;
            var values = new List<double>();
            slider.NumberChanged += values.Add;
            window.Content = new Column(slider, number);
            window.ByLabel("Volume").One().StepUp();
            Expect.Equal(6.0, slider.Value);
            Expect.Equal([6.0], values.ToArray());
            // Past its range it stops: it doesn't wrap unless told.
            number.WrapsAround = false;
            window.ByLabel("Copies").One().StepUp();
            Expect.Equal(3.0, number.Value);
            return Task.CompletedTask;
        });

        yield return ("a row the user selects is the list's selection", async () =>
        {
            var list = new ListView<string>(s => new TextBlock(s))
            {
                Items = ["first", "second", "third"],
                Height = 150,
            };
            var selections = new List<string>();
            list.SelectionChanged += s => selections.Add(string.Join(",", s));
            window.Content = list;
            // Rows are built as the platform shows them.
            await Shown(window, A11yRole.ListItem, "second");
            window.ByRole(A11yRole.ListItem, "second").One().SelectRow();
            Expect.Equal("second", list.SelectedItem);
            Expect.Equal(["second"], selections.ToArray());
        });

        yield return ("a list and a table scroll to a row the app names", async () =>
        {
            var items = Enumerable.Range(0, 200).Select(n => $"row {n}").ToArray();
            var list = new ListView<string>(s => new TextBlock(s)) { Items = items, Height = 120 };
            var table = new TableView<string>(
                new TableColumn<string>("Name", s => new TextBlock(s))
            )
            {
                Items = [.. items.Select(s => s.Replace("row", "cell", StringComparison.Ordinal))],
                Height = 120,
            };
            window.Content = new Column(list, table);
            await Shown(window, A11yRole.ListItem, "row 0");
            await Shown(window, A11yRole.Row, "cell 0");
            list.ScrollTo("row 199");
            table.ScrollTo("cell 199");
            await Shown(window, A11yRole.ListItem, "row 199");
            await Shown(window, A11yRole.Row, "cell 199");
            Expect.Equal(1, window.ByRole(A11yRole.ListItem, "row 199").Count);
            Expect.Equal(1, window.ByRole(A11yRole.Row, "cell 199").Count);
            // Items set again (sorted the other way), then scrolled to in the same
            // turn: the scroll is to the new rows.
            list.Items = [.. items.Reverse()];
            list.ScrollTo("row 0");
            table.Items = [.. table.Items.Reverse()];
            table.ScrollTo("cell 0");
            await Shown(window, A11yRole.ListItem, "row 0");
            await Shown(window, A11yRole.Row, "cell 0");
            Expect.Equal(1, window.ByRole(A11yRole.ListItem, "row 0").Count);
            Expect.Equal(1, window.ByRole(A11yRole.Row, "cell 0").Count);
        });

        yield return ("a table scrolls to a row right after the user sorts it", async () =>
        {
            var cells = Enumerable.Range(0, 200).Select(n => $"file {n:D3}").ToList();
            var table = new TableView<string>(
                new TableColumn<string>("Name", s => new TextBlock(s))
                {
                    Flags = TableColumnFlags.Sortable,
                }
            )
            {
                Items = cells,
                Height = 120,
            };
            table.SetSort(0, SortOrder.Ascending);
            table.SortChanged += (_, order) =>
                table.Items =
                    order == SortOrder.Ascending ? cells : [.. cells.AsEnumerable().Reverse()];
            window.Content = table;
            await Shown(window, A11yRole.Row, "file 000");
            // The row the user selected removed first, as an app's Delete does.
            table.SelectionMode = SelectionMode.Multiple;
            window.ByRole(A11yRole.Row, "file 001").One().SelectRow();
            cells.Remove("file 001");
            table.SelectedItems = [];
            table.Items = [.. cells];
            table.PressHeader(0);
            table.ScrollTo("file 000");
            await Shown(window, A11yRole.Row, "file 000");
            Expect.Equal(1, window.ByRole(A11yRole.Row, "file 000").Count);
        });

        yield return ("a node on a tab not chosen is out of the user's reach", async () =>
        {
            var pressed = 0;
            var away = new Button("On another tab");
            away.Clicked += () => pressed++;
            var tabs = new TabView { TabTitles = ["First", "Second"], Height = 120 };
            tabs.Add(new Column(new TextBlock("first page")), new Column(away));
            tabs.SelectedIndex = 0;
            window.Content = tabs;
            await After.Turn(() => { });
            Expect.False(away.AccessibleState().IsShown, "the button reads as shown");
            var none = away.VisibleRect;
            Expect.True(none.Width == 0 && none.Height == 0, $"none of it shows ({none})");
            // Refused as a disabled node is: by its state, and the app hears nothing.
            foreach (
                var act in new Action[]
                {
                    away.Activate,
                    away.FocusAsUser,
                    () => away.PressKey("Enter"),
                }
            )
            {
                var refused = Expect.Throws<MitsuamiException>(act);
                Expect.Equal(Result.ErrorCallOrderInvalid, refused.Result);
            }
            Expect.Equal(0, pressed);
            // Its tab chosen, the user reaches it.
            tabs.SelectedIndex = 1;
            await After.Turn(() => { });
            away.Activate();
            Expect.Equal(1, pressed);
            Expect.True(away.VisibleRect.Height > 0, $"it shows now ({away.VisibleRect})");
        });

        yield return ("a sidebar's item is activated as the platform does", () =>
        {
            var sidebar = new Sidebar
            {
                Sections =
                [
                    new SidebarSection(
                        "Places",
                        [new SidebarItem("Home"), new SidebarItem("Music")]
                    ),
                ],
            };
            var activated = new List<int>();
            sidebar.ItemActivated += activated.Add;
            // Wide enough for WinUI, which folds the sidebar away under 1008.
            var wide = new Window("Wide", new(1100, 300), flags: WindowCreateFlags.DestroyOnClose);
            wide.Add(sidebar);
            try
            {
                wide.Content = new TextBlock("page");
                // Its items aren't nodes: the query finds the sidebar.
                var node = wide.ByRole(A11yRole.ListItem, "Music").One();
                node.Enter("Music");
                // Finder's sidebar and WinUI's navigation view don't take Return: a
                // double click activates an item there.
                if (Application.Toolkit is Toolkit.AppKit or Toolkit.WinUI or Toolkit.Win32)
                {
                    // What a double click there does.
                    node.Activate();
                }
                else
                {
                    node.FocusAsUser();
                    node.PressKey("Enter");
                }
                Expect.Equal([1], activated.ToArray());
            }
            finally
            {
                wide.Destroy();
            }
            return Task.CompletedTask;
        });

        yield return ("rows the user adds to the selection join it", async () =>
        {
            var list = new ListView<string>(s => new TextBlock(s))
            {
                Items = ["a", "b", "c"],
                SelectionMode = SelectionMode.Multiple,
                Height = 150,
            };
            window.Content = list;
            await Shown(window, A11yRole.ListItem, "c");
            window.ByRole(A11yRole.ListItem, "a").One().SelectRow();
            window.ByRole(A11yRole.ListItem, "c").One().AddRowToSelection();
            Expect.Equal(["a", "c"], list.SelectedItems.Order().ToArray());
            // One at a time where that's all the list takes.
            list.SelectionMode = SelectionMode.Single;
            var refused = Expect.Throws<MitsuamiException>(() =>
                window.ByRole(A11yRole.ListItem, "b").One().AddRowToSelection()
            );
            Expect.Equal(Result.ErrorFeatureUnsupported, refused.Result);
        });

        yield return ("rows the user drags are the list's to move", async () =>
        {
            var list = new ListView<int>(
                n => new TextBlock($"row {n}"),
                RowMoveFlags.BetweenRows | RowMoveFlags.OntoRows
            )
            {
                Items = [1, 2, 3],
                Height = 150,
            };
            var moves = new List<string>();
            list.ItemsMoved += (items, drop, target) =>
                moves.Add($"{string.Join("+", items)} {drop} {target}");
            window.Content = list;
            await Shown(window, A11yRole.ListItem, "row 3");
            list.MoveRows([3], RowDrop.BeforeRow, 1);
            // At the end there's no target: an int's default, 0, isn't read as one.
            list.MoveRows([1, 2], RowDrop.AtEnd);
            Expect.Equal(["3 BeforeRow 1", "1+2 AtEnd 0"], moves.ToArray());
            // Nothing moved on its own: the app moves them in Items.
            Expect.Equal([1, 2, 3], list.Items.ToArray());
        });

        yield return ("a tree's row the user opens shows its children", async () =>
        {
            var tree = new TreeView<string>(
                s => new TextBlock(s),
                s => s == "src" ? ["main.cs", "util.cs"] : null
            )
            {
                Roots = ["src", "README"],
                Height = 150,
            };
            var opened = new List<(string, bool)>();
            tree.ExpandedChanged += (item, open) => opened.Add((item, open));
            window.Content = tree;
            await Shown(window, A11yRole.TreeItem, "src");
            window.ByRole(A11yRole.TreeItem, "src").One().ExpandRow();
            Expect.Equal([("src", true)], opened.ToArray());
            Expect.Equal(["src"], tree.ExpandedItems.ToArray());
            await Shown(window, A11yRole.TreeItem, "main.cs");
            window.ByRole(A11yRole.TreeItem, "src").One().CollapseRow();
            Expect.Equal(0, tree.ExpandedItems.Count);
        });

        yield return ("a column header the user presses asks the app to sort", () =>
        {
            var table = new TableView<string>(
                new TableColumn<string>("Name", s => new TextBlock(s))
                {
                    Flags = TableColumnFlags.Sortable,
                }
            )
            {
                Items = ["b", "a"],
                Height = 120,
            };
            var sorts = new List<(int, SortOrder)>();
            table.SortChanged += (column, order) => sorts.Add((column, order));
            window.Content = table;
            table.PressHeader(0);
            Expect.Equal(1, sorts.Count);
            Expect.Equal(0, sorts[0].Item1);
            return Task.CompletedTask;
        });

        yield return ("menu items the user chooses run their actions", () =>
        {
            var chosen = new List<string>();
            var button = new MenuButton
            {
                Label = "More",
                Menu =
                [
                    new MenuItem("Rename", () => chosen.Add("rename")),
                    new Submenu("Share", [new MenuItem("By link", () => chosen.Add("link"))]),
                ],
            };
            var label = new TextBlock("A file")
            {
                ContextMenu = [new MenuItem("Delete", () => chosen.Add("delete"))],
            };
            window.Content = new Column(button, label);
            button.ChooseMenuItem("Rename");
            button.ChooseMenuItem("By link");
            label.ChooseContextMenuItem("Delete");
            Expect.Equal("rename,link,delete", string.Join(",", chosen));
            return Task.CompletedTask;
        });

        yield return ("a menu built as it opens is chosen from as built", () =>
        {
            var recent = new List<string> { "a.txt" };
            var opened = "";
            var button = new MenuButton
            {
                Label = "Recent",
                MenuBuilder = () =>
                    [.. recent.Select(file => (MenuEntry)new MenuItem(file, () => opened = file))],
            };
            window.Content = button;
            // What it holds when the user opens it, not when it was set.
            recent.Insert(0, "b.txt");
            button.ChooseMenuItem("a.txt");
            Expect.Equal("a.txt", opened);
            return Task.CompletedTask;
        });

        yield return ("a key the user presses reaches the node's keys", () =>
        {
            var pressed = new List<string>();
            var field = new TextInput { AccessibleName = "Search", Keys = ["Escape", "Primary+K"] };
            field.KeyPressed += key => pressed.Add(key.ToString());
            window.Content = new Column(new Button("Other"), field);
            var node = window.ByLabel("Search").One();
            node.FocusAsUser();
            node.PressKey("Escape");
            Expect.Equal(["Escape"], pressed.ToArray());
            return Task.CompletedTask;
        });

        yield return ("a window the user closes can be kept open", async () =>
        {
            var other = new Window("Unsaved", new(200, 100));
            var asked = 0;
            other.Closing += e =>
            {
                asked++;
                e.Cancel = true;
            };
            other.RequestClose();
            for (var i = 0; i < 100 && asked == 0; i++)
                await Task.Delay(10);
            Expect.Equal(1, asked);
            Expect.False(other.IsDestroyed, "kept open");
            other.Close();
        });
    }

    /// <summary>What the app asks of the platform (Driver.UseScriptedServices, in
    /// Program.cs): answered as the user or the platform would.</summary>
    public static IEnumerable<(string, Func<Task>)> Scripted(Window window)
    {
        yield return ("the app's windows are found, its own dialogs too", () =>
        {
            var about = new Window("About Tests", new(200, 100));
            try
            {
                Expect.True(Driver.Windows().Contains(window), "the tests' window is listed");
                Expect.Equal(about, Driver.WindowsTitled("About Tests").One());
                about.Content = new Button("Close");
                Expect.Equal(1, about.ByRole(A11yRole.Button, "Close").Count);
            }
            finally
            {
                about.Close();
            }
            return Task.CompletedTask;
        });

        yield return ("an alert is answered with the button the user chooses", async () =>
        {
            var answer = window.AlertAsync(
                "Delete it?",
                "It can't be undone.",
                AlertStyle.Warning,
                ["Cancel", new AlertButton("Delete", IsDestructive: true)]
            );
            var alert = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
            Expect.Equal("Delete it?", alert.Title);
            Expect.Equal("It can't be undone.", alert.Message);
            Expect.Equal(["Cancel", "Delete"], alert.Buttons.ToArray());
            Expect.Equal(1, alert.DestructiveButton);
            Expect.Equal(window, alert.Window);
            alert.Choose("Delete");
            Expect.Equal(1, await answer);
        });

        yield return ("file dialogs are answered with paths, or cancelled", async () =>
        {
            var opened = Dialogs.OpenFilesAsync(
                "Add",
                [new FileFilter("Images", "png", "jpg")],
                startFolder: "/tmp"
            );
            var open = await Driver.NextRequestAsync(ScriptedRequestKindROP.OpenFile);
            Expect.True(open.Flags.HasFlag(ScriptedRequestFlagsROP.Multiple), "it takes several");
            Expect.Equal("Images", open.Filters.Single().Name);
            Expect.Equal(["png", "jpg"], open.Filters.Single().Extensions.ToArray());
            Expect.Equal("/tmp", open.StartFolder);
            open.Open("/tmp/a.png", "/tmp/b.png");
            Expect.Equal(["/tmp/a.png", "/tmp/b.png"], (await opened).ToArray());

            var saved = Dialogs.SaveFileAsync(name: "notes.txt");
            var save = await Driver.NextRequestAsync(ScriptedRequestKindROP.SaveFile);
            Expect.Equal("notes.txt", save.DefaultName);
            save.Save(null);
            Expect.Equal(null, await saved);
        });

        yield return ("trash and launch wait for the platform's answer, and do nothing", async () =>
        {
            var trashed = Launcher.MoveToTrashAsync(["/nowhere/a", "/nowhere/b"]);
            var trash = await Driver.NextRequestAsync(ScriptedRequestKindROP.Trash);
            Expect.Equal(["/nowhere/a", "/nowhere/b"], trash.Paths.ToArray());
            trash.Answer();
            await trashed;

            var launched = Launcher.OpenAsync(new Uri("https://example.com/a b"));
            var launch = await Driver.NextRequestAsync(ScriptedRequestKindROP.Launch);
            Expect.True(
                launch.Url?.StartsWith("https://example.com/", StringComparison.Ordinal) == true,
                "the URL"
            );
            launch.Answer(RequestOutcome.Failed, "no browser");
            // A launch that failed is an IOException, with the platform's message.
            await Expect.ThrowsAsync<IOException>(() => launched);
            Expect.Equal(0, Driver.WaitingRequests);
        });

        yield return ("the scripted clipboard is what the app copies and pastes", async () =>
        {
            // Null isn't a text another app copies: it would read back as an empty one.
            Expect.Throws<ArgumentNullException>(() => Driver.ClipboardText = null!);
            Driver.ClipboardText = "from another app";
            Expect.Equal("from another app", await Clipboard.GetTextAsync());
            await Clipboard.SetTextAsync("copied");
            Expect.Equal("copied", Driver.ClipboardText);
        });

        yield return ("a notification shows, and the user clicks it", async () =>
        {
            var clicked = new List<string>();
            void Clicked(string id) => clicked.Add(id);
            Application.NotificationActivated += Clicked;
            try
            {
                await Notifications.ShowAsync("build", "Build done", "No errors.");
                Expect.Equal(
                    new ScriptedNotification("build", "Build done", "No errors."),
                    Driver.Notifications().Single()
                );
                Driver.ClickNotification("build");
                for (var i = 0; i < 100 && clicked.Count == 0; i++)
                    await Task.Delay(10);
                Expect.Equal(["build"], clicked.ToArray());
                Expect.Equal(0, Driver.Notifications().Count);
            }
            finally
            {
                Application.NotificationActivated -= Clicked;
            }
        });

        yield return ("the menu bar's items are chosen by title, and read as set", async () =>
        {
            var ran = 0;
            Application.MenuBar =
            [
                new Submenu(
                    "File",
                    [
                        new MenuItem("Open", () => ran++),
                        new MenuItem("Close") { IsEnabled = false },
                        new MenuItem("Autosave") { IsChecked = true },
                    ]
                ),
            ];
            try
            {
                Driver.ChooseMenuBarItem("Open");
                // The app hears it a turn later, as the platform's menus send it.
                for (var i = 0; i < 100 && ran == 0; i++)
                    await Task.Delay(10);
                Expect.Equal(1, ran);
                var autosave = Driver.MenuBarItem("Autosave");
                Expect.True(autosave.IsCheckable && autosave.IsChecked, "Autosave is checked");
                Expect.False(Driver.MenuBarItem("Close").IsEnabled, "Close is enabled");
                var refused = Expect.Throws<MitsuamiException>(() =>
                    Driver.ChooseMenuBarItem("Close")
                );
                Expect.Equal(Result.ErrorCallOrderInvalid, refused.Result);
                // A window's own menu bar beside the app's: their items' ids differ,
                // so the extension, which takes only an id, finds the window's.
                var started = 0;
                window.MenuBar = [new Submenu("Machine", [new MenuItem("Start", () => started++)])];
                Driver.ChooseMenuBarItem("Start");
                for (var i = 0; i < 100 && started == 0; i++)
                    await Task.Delay(10);
                Expect.Equal(1, started);
                Expect.Equal(1, ran);
            }
            finally
            {
                Application.MenuBar = [];
                window.MenuBar = [];
            }
        });

        yield return (
            "the tray's icon shows, its menu is chosen from, and its host goes",
            async () =>
            {
                var shown = 0;
                Tray.Set(
                    new TrayIcon("Tests", [new MenuItem("Show", () => shown++)]) { ToolTip = "tip" }
                );
                try
                {
                    Expect.Equal(new ScriptedTray(true, "Tests", "tip"), Driver.Tray());
                    Driver.ChooseTrayItem("Show");
                    for (var i = 0; i < 100 && shown == 0; i++)
                        await Task.Delay(10);
                    Expect.Equal(1, shown);
                    Driver.SetTrayHost(false);
                    Expect.False(Tray.IsShown, "the icon shows without a host");
                    Driver.SetTrayHost(true);
                }
                finally
                {
                    Tray.Set(null);
                }
                Expect.False(Driver.Tray().IsShown, "the icon is gone");
            }
        );
    }

    /// <summary>Waits for a node the platform builds as it shows it (a row), and
    /// fails if it never does.</summary>
    static async Task Shown(Window window, A11yRole role, string name)
    {
        for (var i = 0; window.ByRole(role, name).Count == 0; i++)
        {
            if (i >= 200)
                throw new ExpectationException($"\"{name}\" never showed");
            await Task.Delay(10);
        }
    }

    /// <summary>A command whose Execute runs an action: as an MVVM toolkit's.</summary>
    sealed class RelayCommand(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}
