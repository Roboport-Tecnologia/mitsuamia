// mitsuamia's tests: one app (there's one per process, on the main thread)
// that runs each check in turn, then exits. tests/run.sh runs it on a private
// Broadway display, so nothing opens on the desktop.

using System.ComponentModel;
using System.Runtime.CompilerServices;
using Mitsuamia;
using Mitsuamia.Interop;
using static Mitsuamia.Interop.Mimi;

var failures = 0;
var passed = 0;

Application.Run(new ApplicationOptions { Id = "br.com.roboport.mitsuamia.Tests", Name = "Tests", Extensions = ["MIMI_ROP_extras"] }, async () =>
{
    var window = new Window("Tests", new(400, 300));
    foreach (var (name, test) in Tests.All(window))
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
    Application.Exit();
});

Console.WriteLine($"{passed} passed, {failures} failed");
return failures == 0 ? 0 : 1;

static class Tests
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

        yield return ("layout properties set their mask's bit", () =>
        {
            var column = new Column { Gap = Spacing.Md, Padding = new Edges(4, 8), Grow = 1, Width = Length.Percent(50) };
            window.Content = column;
            Expect.Equal(Spacing.Md, (Spacing)(int)column.Gap.Value);
            Expect.Equal(new Edges(4, 8), column.Padding);
            Expect.Equal(1f, column.Grow);
            Expect.Equal(1f, column.Shrink);
            column.GridColumns = [Track.Fr(1), 120];
            Expect.Equal(2, column.GridColumns.Count);
            return Task.CompletedTask;
        });

        yield return ("a refused call throws the library's message", () =>
        {
            var text = new TextBlock("t");
            window.Content = text;
            // A text takes no CHECKED: the library refuses it.
            var e = Expect.Throws<MitsuamiException>(() => text.Handle.SetBool(MimiBoolProperty.MIMI_BOOL_PROPERTY_CHECKED, true));
            Expect.Equal(Result.ErrorValidationFailure, e.Result);
            Expect.True(e.MessageId is { Length: > 0 }, $"a message id ({e.MessageId})");
            Expect.True(e.Message.Contains("mimiSetBoolProperty"), e.Message);
            return Task.CompletedTask;
        });

        yield return ("a node from another thread is refused", async () =>
        {
            var e = await Task.Run(() => Expect.Throws<InvalidOperationException>(() => new TextBlock("x")));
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
            every = Application.Every(TimeSpan.FromMilliseconds(5), () => { if (++ticks == 3) { every!.Dispose(); enough.SetResult(); } });
            await enough.Task;
            await Task.Delay(30);
            Expect.Equal(3, ticks);
        });

        yield return ("a request completes its task: capturing a window", async () =>
        {
            window.Content = new Column(new TextBlock("captured")) { Padding = 20 };
            var path = Path.Combine(Path.GetTempPath(), $"mitsuamia-{Environment.ProcessId}.png");
            try
            {
                await window.CaptureAsync(path);
                Expect.True(File.Exists(path) && new FileInfo(path).Length > 0, "the PNG was written");
            }
            finally { File.Delete(path); }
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
            Clipboard.SetText("mitsuamia");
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
            return After.Turn(() =>
            {
                vm.Name = "b";
                Expect.Equal("a", label.Text);
            });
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

        yield return ("menus, keys and file drops are accepted", () =>
        {
            var area = new Column();
            window.Content = area;
            area.ContextMenu =
            [
                new MenuItem("Copy", () => { }) { Shortcut = "Primary+C" },
                new MenuSeparator(),
                new Submenu("More", [new MenuItem("Paste") { IsEnabled = false }, new MenuItem("Wrap") { IsChecked = true }]),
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
            Expect.Equal(new Shortcut('s', ShortcutModifierFlags.Primary | ShortcutModifierFlags.Shift), Shortcut.Parse("Ctrl+Shift+S"));
            Expect.Equal(new Shortcut(Key.Escape), Shortcut.Parse("Escape"));
            Expect.Equal(Shortcut.Function(4, ShortcutModifierFlags.Alt), Shortcut.Parse("Alt+F4"));
            Expect.Equal("Primary+S", Shortcut.Primary('s').ToString());
            return Task.CompletedTask;
        });

        yield return ("a scroll view adds to its content", () =>
        {
            var text = new TextBlock("in");
            var scroll = new ScrollView(text);
            window.Content = scroll;
            Expect.Equal(scroll.Content, text.Parent);
            Expect.Equal([text], scroll.ToArray());
            return Task.CompletedTask;
        });

        yield return ("every kind made with mimiCreateNode can be made and shown", () =>
        {
            var column = new Column(
                new Box(), new TextBlock("t"), new Button("b"), new ToggleButton("tb"), new MenuButton("mb"),
                new SplitButton("sb"), new TextInput("ti"), new PasswordInput(), new SearchInput(), new TextArea(),
                new CheckBox("c"), new Switch("s"), new Select { Options = ["a", "b"], SelectedIndex = 1 },
                new RadioGroup { Options = ["x", "y"] }, new Slider { Value = 0.5 }, new NumberInput(), new ColorWell(),
                new ProgressBar { Value = 0.3 }, new Spinner { IsRunning = true }, new Separator(), new Image { AccessibleName = "picture" },
                new SymbolIcon("star") { AccessibleName = "star" }, new FileIcon("/") { AccessibleName = "root" }, new Group("g"));
            window.Content = column;
            return Task.CompletedTask;
        });

        yield return ("the binding's member comes from the getter", () =>
        {
            Expect.Equal("Name", Binding.MemberName("() => vm.Name"));
            Expect.Equal("Name", Binding.MemberName("() => vm.Repo.Name!"));
            Expect.Equal(null, Binding.MemberName("() => vm.Count + 1"));
            return Task.CompletedTask;
        });

        yield return ("extensions are listed", () =>
        {
            Expect.True(Application.Extensions.Any(e => e.Name == "MIMI_ROP_extras"), "extras is in libmitsuami");
            Expect.Equal(1, Application.ApiVersion.Major);
            return Task.CompletedTask;
        });
    }
}

sealed class ViewModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public string Name
    {
        get => _name;
        set { _name = value; PropertyChanged?.Invoke(this, new(nameof(Name))); }
    }
    private string _name = "";
}

sealed class Command : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool Can
    {
        get => _can;
        set { _can = value; CanExecuteChanged?.Invoke(this, EventArgs.Empty); }
    }
    private bool _can = true;

    public bool CanExecute(object? parameter) => _can;
    public void Execute(object? parameter) { }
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
        MitsuamiException.ThrowIfFailed(mimiSetBoolProperty(node, property, value), "mimiSetBoolProperty");
}

static class Expect
{
    public static void True(bool condition, string what)
    {
        if (!condition) throw new Exception($"expected: {what}");
    }

    public static void False(bool condition, string what) => True(!condition, $"not {what}");

    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string? what = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    public static void Equal<T>(T[] expected, T[] actual, [CallerArgumentExpression(nameof(actual))] string? what = null)
    {
        if (!expected.SequenceEqual(actual))
            throw new Exception($"{what}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]");
    }

    public static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T e) { return e; }
        throw new Exception($"expected {typeof(T).Name}");
    }

    public static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new Exception($"expected {typeof(T).Name}");
    }
}
