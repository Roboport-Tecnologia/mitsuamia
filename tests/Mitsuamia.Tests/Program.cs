// mitsuamia's tests: one app (there's one per process, on the main thread)
// that runs each check in turn, then exits. tests/run.sh runs it on a private
// Broadway display, so nothing opens on the desktop.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using Mitsuamia;
using Mitsuamia.Interop;
using static Mitsuamia.Interop.Mimi;
// System.ComponentModel has a Container too.
using Container = Mitsuamia.Container;

var failures = 0;
var passed = 0;

// Whether every check ran: an app that ends midway (its last window closed, an
// Exit) leaves the rest unrun, which isn't a pass.
var finished = false;

Application.Run(
    new ApplicationOptions
    {
        Id = "br.com.roboport.mitsuamia.Tests",
        Name = "Tests",
        // The testing extension drives the app as its user does (Interactions.cs).
        Extensions = ["MIMI_ROP_extras", "MIMI_ROP_testing"],
        // The platform's, on Linux GTK (on Broadway) or Kirigami (offscreen), as
        // tests/run.sh asks (MITSUAMI_BACKEND). The library chooses among these.
        Toolkits = Platform.Toolkits,
        // Before the loop: what an extension takes only then (WinUI's menu bar place,
        // the testing extension's scripted services: no real dialog, menu bar or tray).
        Created = instance =>
        {
            Tests.CreatedBeforeReady = !instance.IsNull && !Tests.Ready;
            Mitsuamia.Testing.Driver.UseScriptedServices();
        },
    },
    async () =>
    {
        Tests.Ready = true;
        var window = new Window("Tests", new(400, 300));
        foreach (
            var (name, test) in Tests
                .All(window)
                .Concat(Interactions.All(window))
                .Concat(Interactions.Scripted(window))
        )
        {
            try
            {
                await test();
                passed++;
                Console.WriteLine($"ok    {name}");
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine($"FAIL  {name}: {e}");
            }
        }
        // The next run starts without it.
        Application.MenuBar = [new Submenu("First run", [new MenuItem("Its item")])];
        finished = true;
        Application.Exit();
    }
);
if (!finished)
{
    failures++;
    Console.WriteLine("FAIL  the app ended before every check ran");
}

// A run ends its app with it, so a second runs in the same process.
var again = false;
try
{
    Application.Run("br.com.roboport.mitsuamia.Tests2", "Tests again", () =>
    {
        var window = new Window("Again", new(200, 100))
        {
            Content = new DrawnView(new(20, 20), (canvas, size) => { }) { AccessibleName = "d" },
        };
        Expect.Equal(0, Application.MenuBar.Count);
        again = true;
        Application.Exit();
    });
    passed++;
    Console.WriteLine("ok    a second app runs after the first");
}
catch (Exception e)
{
    failures++;
    Console.WriteLine($"FAIL  a second app runs after the first: {e}");
}
if (!again)
{
    failures++;
    Console.WriteLine("FAIL  the second app wasn't ready");
}

// An app that allows only a toolkit this library doesn't have can't start.
try
{
    Application.Run(
        new ApplicationOptions
        {
            Id = "br.com.roboport.mitsuamia.Tests3",
            Name = "Tests",
            Toolkits = Platform.Foreign,
        },
        () => Application.Exit()
    );
    failures++;
    Console.WriteLine($"FAIL  an app allowing only {Platform.Foreign} started");
}
catch (MitsuamiException e) when (e.Result == Result.ErrorFeatureUnsupported)
{
    passed++;
    Console.WriteLine("ok    an app allowing only a toolkit the library lacks doesn't start");
}

Console.WriteLine($"{passed} passed, {failures} failed");
return failures == 0 ? 0 : 1;

static partial class Tests
{
    public static IEnumerable<(string, Func<Task>)> All(Window window)
    {
        yield return ("children follow adds, inserts and destroys", () =>
        {
            var a = new TextBlock("a");
            var b = new TextBlock("b");
            var c = new TextBlock("c");
            var column = new Column(a, c);
            window.Content = column;
            column.Insert(1, b);
            Expect.Equal([a, b, c], column.Children.ToArray());
            Expect.Equal(column, b.Parent);
            Expect.Equal(window, b.Window);
            var destroyed = false;
            b.Destroyed += () => destroyed = true;
            b.Destroy();
            return After.Turn(() =>
            {
                Expect.True(destroyed, "Destroyed came");
                Expect.True(b.IsDestroyed, "IsDestroyed");
                Expect.Equal([a, c], column.Children.ToArray());
                Expect.Equal(null, Node.FromHandle(b.Handle));
            });
        });

        yield return ("a detached node leaves its parent, and can go back", () =>
        {
            var label = new TextBlock("moved");
            var first = new Column(label);
            var second = new Column();
            window.Content = new Row(first, second);
            label.Detach();
            Expect.Equal<Node?>(null, label.Parent);
            Expect.Equal(0, first.Children.Count);
            Expect.False(label.IsDestroyed, "it lives on");
            second.Add(label);
            Expect.Equal<Node?>(second, label.Parent);
            return Task.CompletedTask;
        });

        yield return ("a container's children are set in one call", () =>
        {
            var (a, b, c) = (new TextBlock("a"), new TextBlock("b"), new TextBlock("c"));
            var column = new Column(a, b, c);
            window.Content = column;
            column.SetChildren(c, a);
            Expect.Equal<Node>(c, column.Children[0]);
            Expect.Equal<Node>(a, column.Children[1]);
            // Left out: in no tree, alive.
            Expect.Equal<Node?>(null, b.Parent);
            Expect.False(b.IsDestroyed, "b lives on");
            column.Add(b);
            Expect.Equal(3, column.Children.Count);
            return Task.CompletedTask;
        });

        yield return ("destroying a parent destroys its subtree", () =>
        {
            var inner = new TextBlock("inner");
            var row = new Row(inner);
            window.Content = new Column(row);
            var gone = 0;
            inner.Destroyed += () => gone++;
            row.Destroyed += () => gone++;
            window.Content = null;
            return After.Turn(() => Expect.Equal(2, gone));
        });

        yield return ("properties keep what was set and say so", () =>
        {
            var field = new TextInput { Text = "hello", Placeholder = "Name" };
            window.Content = field;
            var changed = new List<string?>();
            field.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            field.Text = "world";
            field.Text = "world";
            field.ToolTip = "tip";
            Expect.Equal("world", field.Text);
            Expect.Equal(["Text", "ToolTip"], changed.ToArray());
            Expect.True(field.IsEnabled, "nodes start enabled");
            return Task.CompletedTask;
        });

        yield return ("layout properties start as the library starts them", () =>
        {
            var column = new Column();
            window.Content = column;
            Expect.Equal(Length.Auto, column.Width);
            Expect.Equal(Length.Points(0), column.Gap);
            Expect.Equal(1f, column.Shrink);
            Expect.Equal(0f, column.Grow);
            return Task.CompletedTask;
        });

        yield return ("a node lays out as a grid, a block, or a flex box", () =>
        {
            var box = new Container(new TextBlock("a"), new TextBlock("b"))
            {
                Display = Display.Block,
                AlignContent = Justify.Center,
                Width = Length.Vw(50),
            };
            var grid = new Container(new TextBlock("a")) { GridColumns = [Length.MinContent] };
            window.Content = new Column(box, grid);
            Expect.Equal(Display.Block, box.Display);
            Expect.Equal("50vw", box.Width.ToString());
            return Task.CompletedTask;
        });

        yield return ("a scroll view's axes change after it's made", () =>
        {
            var scroll = new ScrollView(new TextBlock("wide"))
            {
                ScrollAxes = ScrollAxes.Horizontal,
            };
            window.Content = scroll;
            Expect.Equal(ScrollAxes.Horizontal, scroll.ScrollAxes);
            return Task.CompletedTask;
        });

        yield return ("a fragment's nodes are its parent's", () =>
        {
            var fragment = new Fragment(new TextBlock("one"), new TextBlock("two"));
            var row = new Row(new TextBlock("before"), fragment);
            window.Content = row;
            Expect.Equal(2, fragment.Children.Count);
            Expect.Equal<Node?>(row, fragment.Parent);
            return Task.CompletedTask;
        });

        yield return ("the app's clock runs", async () =>
        {
            var start = Application.Time;
            await Task.Delay(20);
            Expect.True(Application.Time > start, "time went on");
        });

        yield return ("long texts and option lists read back whole", () =>
        {
            var long_ = new string('x', 1000) + "ção";
            var text = new TextBlock(long_);
            var select = new Select { Options = ["one", new string('y', 300), "three"] };
            window.Content = new Column(text, select);
            Expect.Equal(long_, text.Text);
            Expect.Equal(3, select.Options.Count);
            Expect.Equal(300, select.Options[1].Length);
            // The same options again, with a listener: nothing changed, nothing said.
            var said = 0;
            select.PropertyChanged += (_, e) => said += e.PropertyName == "Options" ? 1 : 0;
            select.Options = ["one", new string('y', 300), "three"];
            Expect.Equal(0, said);
            select.Options = ["one"];
            Expect.Equal(1, said);
            return Task.CompletedTask;
        });

        yield return ("layout members set alone keep each other", () =>
        {
            var column = new Column { Gap = Spacing.Md };
            window.Content = column;
            column.Padding = 12;
            column.Grow = 2;
            Expect.Equal(Spacing.Md, (Spacing)(int)column.Gap.Value);
            Expect.Equal(new Edges(12), column.Padding);
            Expect.Equal(2f, column.Grow);
            return Task.CompletedTask;
        });

        yield return ("a row or a column can run the other way", () =>
        {
            var row = new Row(new TextBlock("first"), new TextBlock("last"))
            {
                Direction = LayoutDirection.RowReverse,
            };
            window.Content = new Column(row) { Direction = LayoutDirection.ColumnReverse };
            Expect.Equal(LayoutDirection.RowReverse, row.Direction);
            return Task.CompletedTask;
        });

        yield return ("layout properties set their mask's bit", () =>
        {
            var column = new Column
            {
                Gap = Spacing.Md,
                Padding = new Edges(4, 8),
                Grow = 1,
                Width = Length.Percent(50),
            };
            window.Content = column;
            Expect.Equal(Spacing.Md, (Spacing)(int)column.Gap.Value);
            Expect.Equal(new Edges(4, 8), column.Padding);
            Expect.Equal(1f, column.Grow);
            Expect.Equal(1f, column.Shrink);
            column.GridColumns = [Track.Fr(1), 120];
            Expect.Equal(2, column.GridColumns.Count);
            return Task.CompletedTask;
        });

        yield return ("a grid's child goes to the row and column it's given", async () =>
        {
            var placed = new TextBlock("placed")
            {
                GridRow = 2,
                GridColumn = GridPlacement.Spanning(2, 1),
                JustifySelf = Align.End,
            };
            var square = new Container
            {
                GridRow = 1,
                GridColumn = 1,
                Width = 40,
                AspectRatio = 1,
            };
            var grid = new Container(square, placed)
            {
                GridColumns = [100, 100],
                GridRows = [Length.Auto, Length.Auto],
                Width = 200,
            };
            window.Content = new Column(grid) { AlignItems = Align.Start };
            await Until(() => placed.Frame.Width > 0 && square.Frame.Height > 0, "laid out");
            Expect.True(placed.Frame.X >= 100, $"in the second column ({placed.Frame})");
            Expect.True(
                placed.Frame.Y >= square.Frame.Height,
                $"in the second row ({placed.Frame})"
            );
            Expect.Equal(2, placed.GridRow.Start);
            Expect.True(
                Math.Abs(square.Frame.Height - square.Frame.Width) < 1,
                $"square by its aspect ratio ({square.Frame})"
            );
        });

        yield return ("a refused call throws the library's message", () =>
        {
            var text = new TextBlock("t");
            window.Content = text;
            // A text takes no CHECKED: the library refuses it.
            var e = Expect.Throws<MitsuamiException>(() =>
                text.Handle.SetBool(MimiBoolProperty.MIMI_BOOL_PROPERTY_CHECKED, true)
            );
            Expect.Equal(Result.ErrorValidationFailure, e.Result);
            Expect.True(e.MessageId is { Length: > 0 }, $"a message id ({e.MessageId})");
            Expect.True(e.Message.Contains("mimiSetBoolProperty"), e.Message);
            return Task.CompletedTask;
        });

        yield return ("a node from another thread is refused", async () =>
        {
            var e = await Task.Run(() =>
                Expect.Throws<InvalidOperationException>(() => _ = new TextBlock("x"))
            );
            Expect.True(e.Message.Contains("thread"), e.Message);
        });

        yield return ("await comes back to the app's thread", async () =>
        {
            await Task.Run(() => Thread.Sleep(10));
            Expect.True(Application.IsUiThread, "on the UI thread after await");
            await Task.Delay(10);
            Expect.True(Application.IsUiThread, "and after Task.Delay");
        });

        yield return ("posting from another thread runs on the app's", async () =>
        {
            var done = new TaskCompletionSource<bool>();
            _ = Task.Run(() => Application.Post(() => done.SetResult(Application.IsUiThread)));
            Expect.True(await done.Task, "posted on the UI thread");
        });

        yield return ("timers fire, and stop when disposed", async () =>
        {
            var once = new TaskCompletionSource();
            Application.After(TimeSpan.FromMilliseconds(5), once.SetResult);
            await once.Task;
            var ticks = 0;
            var enough = new TaskCompletionSource();
            IDisposable? every = null;
            every = Application.Every(TimeSpan.FromMilliseconds(5), () =>
            {
                if (++ticks == 3)
                {
                    every!.Dispose();
                    enough.SetResult();
                }
            });
            await enough.Task;
            await Task.Delay(30);
            Expect.Equal(3, ticks);
        });

        yield return ("a timer disposed on another thread stops", async () =>
        {
            var ticks = 0;
            var timer = Application.Every(TimeSpan.FromMilliseconds(5), () => ticks++);
            await Until(() => ticks > 0, "the timer fired");
            await Task.Run(timer.Dispose);
            await After.Turn(() => { });
            var stopped = ticks;
            await Task.Delay(30);
            Expect.Equal(stopped, ticks);
        });

        yield return ("a request whose answer can't be read fails its task", async () =>
        {
            await Clipboard.SetTextAsync("unread");
            await Expect.ThrowsAsync<FormatException>(() => RawRequests.ClipboardTextUnreadable());
        });

        yield return ("pixels must hold the size they're given", () =>
        {
            var image = new Image();
            window.Content = image;
            Expect.Throws<ArgumentException>(() => image.SetPixels(4, 4, new byte[60]));
            Expect.Throws<ArgumentOutOfRangeException>(() =>
                image.SetPixels(4, 4, new byte[64], rowPitch: 8)
            );
            image.SetPixels(4, 4, new byte[64]);
            image.SetPixels(2, 2, new byte[24], rowPitch: 16);
            return Task.CompletedTask;
        });

        yield return ("a request completes its task: capturing a window", async () =>
        {
            window.Content = new Column(new TextBlock("captured")) { Padding = 20 };
            var path = Path.Combine(Path.GetTempPath(), $"mitsuamia-{Environment.ProcessId}.png");
            try
            {
                await window.CaptureAsync(path);
                Expect.True(
                    File.Exists(path) && new FileInfo(path).Length > 0,
                    "the PNG was written"
                );
            }
            finally
            {
                File.Delete(path);
            }
        });

        yield return ("a path that isn't ASCII reaches the platform intact", async () =>
        {
            window.Content = new Column(new TextBlock("captured")) { Padding = 20 };
            var path = Path.Combine(
                Path.GetTempPath(),
                $"mitsuamia-ção-日本-{Environment.ProcessId}.png"
            );
            try
            {
                await window.CaptureAsync(path);
                Expect.True(File.Exists(path), $"written at its own name ({path})");
            }
            finally
            {
                File.Delete(path);
            }
        });

        yield return ("cancelling a request cancels its task", async () =>
        {
            using var cancel = new CancellationTokenSource();
            var alert = window.AlertAsync("Cancelled", token: cancel.Token);
            cancel.Cancel();
            await Expect.ThrowsAsync<OperationCanceledException>(() => alert);
        });

        yield return ("the clipboard round-trips", async () =>
        {
            await Clipboard.SetTextAsync("mitsuamia");
            Expect.Equal("mitsuamia", await Clipboard.GetTextAsync());
        });

        yield return ("a view model binds both ways", () =>
        {
            var vm = new ViewModel { Name = "first" };
            var field = new TextInput();
            window.Content = field;
            field.Bind(TextInput.TextProperty, vm, () => vm.Name, v => vm.Name = v);
            Expect.Equal("first", field.Text);
            vm.Name = "second";
            Expect.Equal("second", field.Text);
            // What the user types comes as TEXT_CHANGED, which sets the property:
            // the same path as this.
            field.Text = "typed";
            Expect.Equal("typed", vm.Name);
            return Task.CompletedTask;
        });

        yield return ("a binding ends with its node", () =>
        {
            var vm = new ViewModel { Name = "a" };
            var label = new TextBlock();
            window.Content = label;
            label.Bind(TextBlock.TextProperty, vm, () => vm.Name);
            label.Destroy();
            // A binding still listening would set the destroyed label, and throw.
            return After.Turn(() => vm.Name = "b");
        });

        yield return ("commands run on click and disable", () =>
        {
            var command = new Command();
            var button = new Button("Run") { Command = command };
            window.Content = button;
            Expect.True(button.IsEnabled, "enabled while it can execute");
            command.Can = false;
            Expect.False(button.IsEnabled, "disabled when it can't");
            return Task.CompletedTask;
        });

        yield return ("a clickable container with a command can be destroyed", async () =>
        {
            var container = new Container { Command = new Command() };
            window.Content = container;
            container.Destroy();
            await After.Turn(() => Expect.True(container.IsDestroyed, "destroyed"));
        });

        yield return ("a frame is from the parent, and what shows from the window", async () =>
        {
            var text = new TextBlock("below");
            var below = new Column(text);
            window.Content = new Column(new Column { Height = 40 }, below);
            await Until(() => text.Frame.Height > 0, "laid out");
            Expect.True(below.Frame.Y >= 40, $"under the first box ({below.Frame})");
            Expect.True(text.Frame.Y < 40, $"at its own box's top ({text.Frame})");
            Expect.True(text.VisibleRect.Y >= 40, $"lower in the window ({text.VisibleRect})");
        });

        yield return ("a path can't hold a NUL", () =>
        {
            Expect.Throws<ArgumentException>(() => Utf8.PathBytes("a.txt\0.exe"));
            return Task.CompletedTask;
        });

        yield return ("a command's change on another thread reaches its button", async () =>
        {
            var command = new Command();
            var button = new Button("Run") { Command = command };
            window.Content = button;
            await Task.Run(() => command.Can = false);
            await Until(() => !button.IsEnabled, "disabled from the app's thread");
            // A destroyed button lets go of the view model's command.
            button.Destroy();
            await After.Turn(() => { });
            command.Can = true;
            Expect.False(command.HasHandlers, "the command has no handlers left");
        });

        yield return ("menus, keys and file drops are accepted", () =>
        {
            var area = new Column();
            window.Content = area;
            area.ContextMenu =
            [
                new MenuItem("Copy", () => { }) { Shortcut = "Primary+C" },
                new MenuSeparator(),
                new Submenu(
                    "More",
                    [
                        new MenuItem("Paste") { IsEnabled = false },
                        new MenuItem("Wrap") { IsChecked = true },
                    ]
                ),
            ];
            area.ContextMenuBuilder = () => [new MenuItem("Built")];
            area.Keys = ["Escape", "Primary+Shift+K", Shortcut.Function(5)];
            area.AcceptFiles(FileDropFlags.AnyFile);
            var button = new MenuButton("Menu") { Menu = [new MenuItem("One")] };
            area.Add(button);
            return Task.CompletedTask;
        });

        yield return ("shortcuts parse", () =>
        {
            Expect.Equal(
                new Shortcut('s', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift),
                Shortcut.Parse("Ctrl+Shift+S")
            );
            Expect.Equal(new Shortcut(Key.Escape), Shortcut.Parse("Escape"));
            Expect.Equal(Shortcut.Function(4, ShortcutModifierFlags.Alt), Shortcut.Parse("Alt+F4"));
            Expect.Equal("Primary+S", Shortcut.Primary('s').ToString());
            Expect.Equal(
                new Shortcut('+', ShortcutModifierFlags.Primary),
                Shortcut.Parse("Primary++")
            );
            Expect.Throws<FormatException>(() => Shortcut.Parse("Primary+42"));
            Expect.Throws<FormatException>(() => Shortcut.Parse(""));
            Expect.Throws<FormatException>(() => Shortcut.Parse("Primary++S"));
            return Task.CompletedTask;
        });

        yield return ("a scroll view adds to its content", () =>
        {
            var text = new TextBlock("in");
            var scroll = new ScrollView(text);
            window.Content = scroll;
            Expect.Equal(scroll.Content, text.Parent);
            Expect.Equal(0f, scroll.ScrollOffset.Y);
            scroll.ScrollTo(new Point(0, 0));
            Expect.Equal([text], scroll.ToArray());
            // Its content is its child: what's in it is in the window, and goes with it.
            Expect.Equal<Window?>(window, text.Window);
            scroll.Destroy();
            Expect.True(text.IsDestroyed, "the content's node is destroyed with it");
            return Task.CompletedTask;
        });

        yield return ("a scroll view made through the raw layer has its content", () =>
        {
            var scroll = (ScrollView)Node.Adopt(RawRequests.ScrollView());
            window.Content = scroll;
            scroll.Add(new TextBlock("in"));
            Expect.Equal(1, scroll.Content.Children.Count);
            return Task.CompletedTask;
        });

        yield return ("children keep the library's order: content, toolbar items, sidebar", () =>
        {
            var other = new Window("Order", new(200, 100));
            var sidebar = new Sidebar();
            other.Add(sidebar);
            var first = new ToolbarItem();
            var last = new ToolbarItem();
            other.Add(first);
            other.Add(last);
            other.Content = new TextBlock("content");
            var between = new ToolbarItem();
            // Before last, among the toolbar items, not before the sidebar.
            other.Insert(other.Children.ToList().IndexOf(last), between);
            Expect.Equal(
                "TextBlock,ToolbarItem,ToolbarItem,ToolbarItem,Sidebar",
                string.Join(",", other.Children.Select(c => c.GetType().Name))
            );
            Expect.Equal<Node>(between, other.Children[2]);
            other.Close();
            return Task.CompletedTask;
        });

        yield return ("every kind made with mimiCreateNode can be made and shown", () =>
        {
            var column = new Column(
                new Container(),
                new TextBlock("t"),
                new Button("b"),
                new ToggleButton("tb"),
                new MenuButton("mb"),
                new SplitButton("sb"),
                new TextInput("ti"),
                new PasswordInput(),
                new SearchInput(),
                new TextArea(),
                new CheckBox("c"),
                new Switch("s"),
                new Select { Options = ["a", "b"], SelectedIndex = 1 },
                new RadioGroup { Options = ["x", "y"] },
                new Slider { Value = 0.5 },
                new NumberInput(),
                new ColorWell(),
                new ProgressBar { Value = 0.3 },
                new Spinner { IsRunning = true },
                new Separator(),
                new Image { AccessibleName = "picture" },
                new SymbolIcon("star") { AccessibleName = "star" },
                new FileIcon("/") { AccessibleName = "root" },
                new Group("g")
            );
            window.Content = column;
            return Task.CompletedTask;
        });

        yield return ("the binding's members come from the getter", () =>
        {
            static string? Names(string path) =>
                Binding.MemberNames(path) is { } names ? string.Join(",", names) : null;
            Expect.Equal("Name", Names("() => vm.Name"));
            Expect.Equal("Repo,Name", Names("() => vm.Repo.Name!"));
            Expect.Equal("Repo,Name", Names("() => vm.Repo?.Name"));
            Expect.Equal(null, Names("() => vm.Count + 1"));
            Expect.Equal(null, Names("() => vm.IsA && vm.IsB"));
            Expect.Equal(null, Names("() => vm.First + \" \" + vm.Last"));
            return Task.CompletedTask;
        });

        yield return ("a list builds the rows it shows, from its items", async () =>
        {
            var built = new List<string>();
            var items = new System.Collections.ObjectModel.ObservableCollection<string>([
                "one",
                "two",
                "three",
            ]);
            var list = new ListView<string>(item =>
            {
                built.Add(item);
                return new TextBlock(item);
            })
            {
                Items = items,
                Height = 200,
            };
            window.Content = list;
            await Until(() => built.Count >= 3, "rows built");
            Expect.Equal(["one", "three", "two"], built.Order().ToArray());
            items.Add("four");
            await Until(() => built.Contains("four"), "an added item's row built");
            list.SelectedItem = "two";
            Expect.Equal("two", list.SelectedItem);
        });

        yield return ("equal items are each a row", async () =>
        {
            var built = 0;
            var items = new System.Collections.ObjectModel.ObservableCollection<string>([
                "same",
                "same",
            ]);
            var list = new ListView<string>(item =>
            {
                built++;
                return new TextBlock(item);
            })
            {
                Items = items,
                Height = 200,
            };
            window.Content = list;
            await Until(() => built >= 2, "both rows built");
            items.Add("same");
            await Until(() => built >= 3, "the third built");
            items.RemoveAt(0);
            items.Add("other");
            await Until(() => built >= 4, "the other built");
        });

        yield return ("a list's added and removed items cross alone", async () =>
        {
            var built = new List<string>();
            var gone = new List<string>();
            var items = new System.Collections.ObjectModel.ObservableCollection<string>(["a", "b"]);
            var list = new ListView<string>(item =>
            {
                built.Add(item);
                var text = new TextBlock(item);
                text.Destroyed += () => gone.Add(item);
                return text;
            })
            {
                Items = items,
                Height = 200,
            };
            window.Content = list;
            await Until(() => built.Count >= 2, "rows built");
            items.Insert(1, "between");
            items.Add("last");
            await Until(
                () => built.Contains("between") && built.Contains("last"),
                "inserted rows built"
            );
            // The rows that stayed kept their nodes: only the new ones were built.
            Expect.Equal(4, built.Count);
            items.Remove("b");
            await Until(() => gone.Contains("b"), "the removed row's nodes destroyed");
            Expect.False(gone.Contains("a"), "the others stay");
            // Anything else (a move) sets every row again.
            items.Move(0, 2);
            await After.Turn(() => { });
        });

        yield return ("an item comparer keeps a row for a new object of the same item", async () =>
        {
            var built = new List<string>();
            var list = new ListView<Commit>(c =>
            {
                built.Add(c.Sha);
                return new TextBlock(c.Subject);
            })
            {
                ItemComparer = KeyComparer.By((Commit c) => c.Sha),
                Items = [new("a", "first"), new("b", "second")],
                Height = 200,
            };
            window.Content = list;
            await Until(() => built.Count >= 2, "rows built");
            list.SelectedItem = list.Items[1];
            // A refresh: new objects, the same commits by their SHA, and one more.
            list.Items = [new("a", "first"), new("b", "second, reworded"), new("c", "third")];
            await Until(() => built.Contains("c"), "the new commit's row built");
            Expect.Equal(3, built.Count);
            Expect.True(
                ReferenceEquals(list.Items[1], list.SelectedItem),
                "the selection is the newest object"
            );
            // An item that went leaves the selection.
            list.Items = [new("a", "first")];
            Expect.Equal(0, list.SelectedItems.Count);
        });

        yield return ("a table builds each column's cells", async () =>
        {
            var cells = new List<(string, int)>();
            var table = new TableView<string>(new TableColumn<string>("Name", item =>
                {
                    cells.Add((item, 0));
                    return new TextBlock(item);
                }) { Flags = TableColumnFlags.Expand }, new TableColumn<string>("Length", item =>
                {
                    cells.Add((item, 1));
                    return new TextBlock(
                        item.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    );
                }) { Width = 60, Flags = TableColumnFlags.Sortable }) { Items = ["a", "bb"], Height = 200 };
            window.Content = table;
            await Until(() => cells.Count >= 4, "cells built");
            table.SetSort(1, SortOrder.Descending);
            table.SetColumnTitle(0, "File");
        });

        yield return ("a tree reads children as it opens", async () =>
        {
            var asked = new List<string>();
            var tree = new TreeView<string>(
                item => new TextBlock(item),
                item =>
                {
                    asked.Add(item);
                    return item.Length < 3 ? [item + "a", item + "b"] : null;
                }
            )
            {
                Roots = ["r"],
                Height = 200,
            };
            window.Content = tree;
            tree.Expand(["r"]);
            Expect.True(asked.Contains("ra"), "the opened row's children were read");
            tree.SetLoading("ra", true);
            tree.SetLoading("ra", false);
            await After.Turn(() => { });
        });

        yield return ("a drawn view draws on its canvas", async () =>
        {
            var frames = 0;
            var drawn = new DrawnView(new(100, 50), (canvas, size) =>
            {
                frames++;
                canvas.FillRect(
                    new Rect(0, 0, size.Width, size.Height),
                    SemanticColor.Accent,
                    cornerRadius: 4
                );
                canvas.StrokeEllipse(new Rect(10, 10, 30, 30), Color.FromHex("#336699"), 2);
                canvas.FillPath(
                    new VectorPath().MoveTo(0, 0).LineTo(20, 0).LineTo(10, 15).Close(),
                    Color.FromRgb(200, 0, 0)
                );
            }) { AccessibleName = "chart" };
            window.Content = drawn;
            await Until(() => frames > 0, "a frame drawn");
            var before = frames;
            drawn.Redraw();
            await Until(() => frames > before, "redrawn");
        });

        yield return ("extras' controls are classes, their setters properties", () =>
        {
            var area = new Mitsuamia.Extras.TextArea(placeholder: "Message", value: "hi");
            Expect.Equal("hi", area.Value);
            area.Value = "bye";
            area.Placeholder = "Commit message";
            // The registry says its area is a text area (kind=): typed, and adopted as one.
            Mitsuamia.TextArea inner = area.Area;
            inner.IsReadOnly = false;
            var field = new TextInput("name");
            var withError = new Mitsuamia.Extras.FieldWithError(field, field);
            withError.Error = "Required";
            window.Content = new Column(area, withError);
            return Task.CompletedTask;
        });

        yield return ("an extension's control mirrors its output and holds its children", () =>
        {
            var area = new Mitsuamia.Extras.TextArea(value: "hi");
            // mirrors=: the value is its area's text, which the user edits.
            Expect.Equal("hi", area.Area.Text);
            var changed = new List<string?>();
            area.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            area.Value = "bye";
            Expect.Equal("bye", area.Area.Text);
            Expect.True(changed.Contains("Value"), "Value said it changed");
            // parent=: the area is made inside it.
            Expect.Equal<Node?>(area, area.Area.Parent);
            // reparents=: the content moves from the row it was in.
            var field = new TextInput("name");
            var row = new Row(field);
            var withError = new Mitsuamia.Extras.FieldWithError(field, field);
            Expect.Equal<Node?>(withError, field.Parent);
            Expect.Equal(0, row.Children.Count);
            // mirrors="createInfo.field…": the error is the field's own.
            withError.Error = "Required";
            Expect.Equal("Required", field.Error);
            Expect.Equal("Required", withError.Error);
            window.Content = new Column(area, withError, row);
            return Task.CompletedTask;
        });

        yield return ("a sidebar takes its sections", () =>
        {
            var sidebar = new Sidebar
            {
                Sections =
                [
                    new SidebarSection(
                        "Places",
                        new SidebarItem("Home", "house"),
                        new SidebarItem("Trash", Menu: [new MenuItem("Empty Trash", () => { })])
                    ),
                ],
                SelectedIndex = 1,
            };
            window.Add(sidebar);
            window.Content = new TextBlock("content");
            Expect.Equal(2, window.Children.Count);
            sidebar.Destroy();
            return Task.CompletedTask;
        });

        yield return ("translations format with their arguments", () =>
        {
            Translations.SetLocales(
                new Dictionary<string, string>
                {
                    ["en"] =
                        "greeting = Hello, { $name }!\nfiles = { $count ->\n    [one] One file\n   *[other] { $count } files\n}\n",
                }
            );
            Expect.Equal(
                "Hello, \u2068Ada\u2069!",
                Translations.Translate("greeting", ("name", "Ada"))
            );
            Expect.True(
                Translations.Translate("files", ("count", 3)).Contains('3'),
                "a number argument"
            );
            return Task.CompletedTask;
        });

        yield return ("an app's own bindings for an extension load with the core's", () =>
        {
            // Generated by mitsuamia-gen from extras' fragment, as an app would for an
            // extension Mitsuamia.Interop doesn't have (tests/Generated).
            AdHocExtras.TextAreaThroughOwnBindings(window);
            return Task.CompletedTask;
        });

        yield return ("a raw request is a task, as this layer's are", async () =>
        {
            // As an extension's request is made through the app's own bindings.
            await Clipboard.SetTextAsync("raw ção");
            Expect.Equal("raw ção", await RawRequests.ClipboardText());
        });

        yield return ("the options' Created runs on the instance, before the app is ready", () =>
        {
            Expect.True(CreatedBeforeReady, "Created ran first");
            return Task.CompletedTask;
        });

        yield return (
            "a list, a table and a tree take their row options as they're made",
            async () =>
            {
                var built = 0;
                var list = new ListView<string>(
                    item =>
                    {
                        built++;
                        return new TextBlock(item);
                    },
                    flags: RowsCreateFlags.NoRowAnimations,
                    estimatedRowHeight: 24
                )
                {
                    Items = ["a", "b"],
                    Height = 100,
                };
                var table = new TableView<string>(
                    [new TableColumn<string>("Name", item => new TextBlock(item))],
                    RowsCreateFlags.NoRowAnimations,
                    26
                )
                {
                    Items = ["a"],
                    Height = 100,
                };
                var tree = new TreeView<string>(
                    item => new TextBlock(item),
                    _ => null,
                    flags: RowsCreateFlags.NoRowAnimations,
                    estimatedRowHeight: 24
                )
                {
                    Roots = ["a"],
                    Height = 100,
                };
                window.Content = new Column(list, table, tree);
                await Until(() => built >= 2, "rows built");
            }
        );

        yield return ("a range clamps the value it reads back", () =>
        {
            var input = new NumberInput();
            window.Content = input;
            input.SetRange(0, 100);
            input.Value = 50;
            input.SetRange(0, 10);
            Expect.Equal(10.0, input.Value);
            return Task.CompletedTask;
        });

        yield return ("the platform's metrics are read", () =>
        {
            var metrics = Application.Metrics;
            Expect.True(metrics.ScaleFactor > 0, "a scale");
            Expect.True(metrics.BodySize > 0, "a body size");
            // The spacings grow, and a split's divider has a width.
            Expect.True(metrics.SpacingXs < metrics.SpacingXl, "spacings grow");
            Expect.True(metrics.SplitDivider > 0, "a divider");
            return Task.CompletedTask;
        });

        yield return ("numbers and dates are written as the region writes them", () =>
        {
            var plain = Translations.FormatNumber(1234.5);
            Expect.True(plain.Contains("234", StringComparison.Ordinal), $"a number: {plain}");
            var fixedDigits = Translations.FormatNumber(
                2,
                new NumberFormat { MinimumFractionDigits = 2, UseGrouping = false }
            );
            Expect.True(
                fixedDigits.EndsWith("00", StringComparison.Ordinal),
                $"two digits: {fixedDigits}"
            );
            var date = Translations.FormatDateTime(
                new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero)
            );
            Expect.True(date.Contains("26", StringComparison.Ordinal), $"a date: {date}");
            return Task.CompletedTask;
        });

        yield return ("an app's own userData isn't taken for this layer's", async () =>
        {
            // Posted through the raw layer with a pointer of the app's: the layer
            // leaves it alone, where it once decoded it as a handle and crashed.
            RawRequests.PostForeign(42);
            await After.Turn(() => { });
            var ran = false;
            Application.Post(() => ran = true);
            await After.Turn(() => Expect.True(ran, "the layer's own post still runs"));
        });

        yield return ("a request whose call throws leaves nothing waiting", async () =>
        {
            await Expect.ThrowsAsync<ArgumentException>(() => window.CaptureAsync("bad\0name.png"));
        });

        yield return ("the toolkit is the library's", () =>
        {
            // The one MITSUAMI_BACKEND asks for, as tests/run.sh does.
            Expect.Equal(Platform.Expected, Application.Toolkit);
            // Another toolkit's tweak is set nowhere: its extension isn't this library's.
            var label = new TextBlock("tweaked");
            window.Content = label;
            foreach (var toolkit in Enum.GetValues<Toolkit>().Where(t => t != Platform.Expected))
                Expect.False(label.SetNativeTweak(toolkit, _ => { }), $"no {toolkit} here");
            return Task.CompletedTask;
        });

        yield return ("a table says how it's sorted", () =>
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
            window.Content = table;
            Expect.Equal<(int, SortOrder)?>(null, table.Sort);
            table.SetSort(0, SortOrder.Descending);
            Expect.Equal<(int, SortOrder)?>((0, SortOrder.Descending), table.Sort);
            table.ClearSort();
            Expect.Equal<(int, SortOrder)?>(null, table.Sort);
            return Task.CompletedTask;
        });

        yield return ("an item under two folders is a row in each", async () =>
        {
            var built = new List<string>();
            var tree = new TreeView<string>(
                s =>
                {
                    built.Add(s);
                    return new TextBlock(s);
                },
                s => s is "a" or "b" ? ["README"] : null
            )
            {
                Roots = ["a", "b"],
                Height = 200,
            };
            window.Content = tree;
            // Each folder's README its own row: opening b doesn't take a's.
            tree.Expand(["a", "b"]);
            await Until(() => built.Count(s => s == "README") >= 2, "both READMEs built");
            tree.Refresh("b");
            tree.Refresh("a");
            Expect.Equal("a,b", string.Join(",", tree.ExpandedItems.Order()));
        });

        yield return ("a selection loses the rows taken away", () =>
        {
            var items = new System.Collections.ObjectModel.ObservableCollection<string>(["x", "y"]);
            var list = new ListView<string>(s => new TextBlock(s)) { Items = items, Height = 100 };
            window.Content = list;
            list.SelectedItem = "y";
            var said = new List<string?>();
            list.PropertyChanged += (_, e) => said.Add(e.PropertyName);
            items.Remove("y");
            Expect.Equal(0, list.SelectedItems.Count);
            Expect.True(said.Contains(nameof(list.SelectedItem)), "it said so");
            return Task.CompletedTask;
        });

        yield return ("a tree says which rows are open", async () =>
        {
            var tree = new TreeView<string>(
                s => new TextBlock(s),
                s => s.Length < 3 ? [s + "a", s + "b"] : null
            )
            {
                Roots = ["a"],
                Height = 200,
            };
            window.Content = tree;
            tree.Expand(["a"]);
            Expect.Equal("a", string.Join(",", tree.ExpandedItems));
            // New roots keep an open row open, its children read again.
            tree.Roots = ["a"];
            await After.Turn(() => Expect.Equal("a", string.Join(",", tree.ExpandedItems)));
        });

        yield return ("extensions are listed", () =>
        {
            Expect.True(
                Application.Extensions.Any(e => e.Name == "MIMI_ROP_extras"),
                "extras is in libmitsuami"
            );
            Expect.Equal(1, Application.ApiVersion.Major);
            return Task.CompletedTask;
        });
    }
}

static partial class Tests
{
    public static bool Ready;
    public static bool CreatedBeforeReady;

    /// <summary>Lets the loop turn until <paramref name="condition"/> holds, for what the
    /// platform does as it lays out and draws.</summary>
    static async Task Until(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Expect.True(condition(), what);
    }
}

static unsafe class RawRequests
{
    public static MimiNode ScrollView()
    {
        var info = new MimiScrollViewCreateInfo();
        MimiNode view,
            content;
        MitsuamiException.ThrowIfFailed(
            Mimi.mimiCreateScrollView(Application.Instance, &info, &view, &content),
            "mimiCreateScrollView"
        );
        return view;
    }

    /// <summary>A post the app makes through the raw layer, with its own userData.</summary>
    public static void PostForeign(nint userData) =>
        MitsuamiException.ThrowIfFailed(
            Mimi.mimiPostEvent(Application.Instance, (void*)userData),
            "mimiPostEvent"
        );

    public static Task<string> ClipboardText() =>
        Requests.Start(
            (userData, request) =>
                Mimi.mimiRequestClipboardText(Application.Instance, userData, request),
            e => Utf8.Read(((MimiEventDataClipboardTextReceived*)e)->text)
        );

    public static Task<string> ClipboardTextUnreadable() =>
        Requests.Start<string>(
            (userData, request) =>
                Mimi.mimiRequestClipboardText(Application.Instance, userData, request),
            _ => throw new FormatException("unreadable")
        );
}

static unsafe class AdHocExtras
{
    public static void TextAreaThroughOwnBindings(Window window)
    {
        using var placeholder = new PinnedUtf8("Notes");
        var info = new Mitsuamia.Tests.AdHoc.MimiTextAreaCreateInfoROP
        {
            placeholder = placeholder.Pointer,
        };
        Expect.Equal(MimiStructureType.MIMI_TYPE_TEXT_AREA_CREATE_INFO_ROP, info.type);
        MimiNode column,
            area;
        // Its loader ran as the instance's functions loaded, so the call is found.
        var result = Mitsuamia.Tests.AdHoc.MimiRopExtras.mimiCreateTextAreaROP(
            Application.Instance,
            &info,
            &column,
            &area
        );
        Expect.Equal(MimiResult.MIMI_SUCCESS, result);
        var node = Node.Adopt(column);
        window.Content = node;
        Expect.True(Node.Adopt(area) is Mitsuamia.TextArea, "its area is a text area");
    }
}

sealed unsafe class PinnedUtf8 : IDisposable
{
    private System.Runtime.InteropServices.GCHandle _handle;

    public PinnedUtf8(string text)
    {
        _handle = System.Runtime.InteropServices.GCHandle.Alloc(
            System.Text.Encoding.UTF8.GetBytes(text + "\0"),
            System.Runtime.InteropServices.GCHandleType.Pinned
        );
    }

    public byte* Pointer => (byte*)_handle.AddrOfPinnedObject();

    public void Dispose() => _handle.Free();
}

sealed class ViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            PropertyChanged?.Invoke(this, new(nameof(Name)));
        }
    }
    private string _name = "";
}

sealed class Command : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool Can
    {
        get => _can;
        set
        {
            _can = value;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    private bool _can = true;

    public bool HasHandlers => CanExecuteChanged is not null;

    public bool CanExecute(object? parameter) => _can;

    public void Execute(object? parameter) { }
}

/// <summary>What the platform the tests run on has.</summary>
static class Platform
{
    private static readonly string? Backend = Environment.GetEnvironmentVariable(
        "MITSUAMI_BACKEND"
    );

    public static ToolkitFlags Toolkits { get; } =
        OperatingSystem.IsWindows() ? ToolkitFlags.WinUI | ToolkitFlags.Win32
        : OperatingSystem.IsMacOS() ? ToolkitFlags.AppKit
        : ToolkitFlags.Gtk | ToolkitFlags.Qt;

    /// <summary>The one the app runs on.</summary>
    public static Toolkit Expected { get; } =
        OperatingSystem.IsWindows() ? (Backend == "win32" ? Toolkit.Win32 : Toolkit.WinUI)
        : OperatingSystem.IsMacOS() ? Toolkit.AppKit
        : Backend == "kirigami" ? Toolkit.Qt
        : Toolkit.Gtk;

    /// <summary>One no library for this platform has.</summary>
    public static ToolkitFlags Foreign { get; } =
        OperatingSystem.IsMacOS() ? ToolkitFlags.WinUI : ToolkitFlags.AppKit;
}

static class After
{
    /// <summary>Runs a check after the loop's turn: NODE_DESTROYED comes after the
    /// call that destroyed it.</summary>
    public static async Task Turn(Action check)
    {
        await Task.Yield();
        await Task.Delay(1);
        check();
    }
}

static unsafe class Raw
{
    public static void SetBool(this MimiNode node, MimiBoolProperty property, bool value) =>
        MitsuamiException.ThrowIfFailed(
            mimiSetBoolProperty(node, property, value),
            "mimiSetBoolProperty"
        );
}

sealed class ExpectationException(string message) : Exception(message);

static class Expect
{
    public static void True(bool condition, string what)
    {
        if (!condition)
            throw new ExpectationException($"expected: {what}");
    }

    public static void False(bool condition, string what) => True(!condition, $"not {what}");

    public static void Equal<T>(
        T expected,
        T actual,
        [CallerArgumentExpression(nameof(actual))] string? what = null
    )
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new ExpectationException($"{what}: expected {expected}, got {actual}");
    }

    public static void Equal<T>(
        T[] expected,
        T[] actual,
        [CallerArgumentExpression(nameof(actual))] string? what = null
    )
    {
        if (!expected.SequenceEqual(actual))
            throw new ExpectationException(
                $"{what}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]"
            );
    }

    public static T Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
        }
        catch (T e)
        {
            return e;
        }
        throw new ExpectationException($"expected {typeof(T).Name}");
    }

    public static async Task ThrowsAsync<T>(Func<Task> action)
        where T : Exception
    {
        try
        {
            await action();
        }
        catch (T)
        {
            return;
        }
        throw new ExpectationException($"expected {typeof(T).Name}");
    }
}

sealed record Commit(string Sha, string Subject);
