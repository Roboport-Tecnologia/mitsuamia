using Mitsuamia;
using Container = Mitsuamia.Container;

namespace Showcase;

/// <summary>An example: its title, also its sidebar item, and its page.</summary>
internal sealed record Example(string Title, Func<Shell, Node> Page);

/// <summary>The showcase's window: the sidebar, and the page shown beside it.</summary>
internal sealed class Shell
{
    /// <summary>The sidebar's sections, an example a line.</summary>
    private static readonly (string Title, Example[] Examples)[] Sections =
    [
        (
            "Controls",
            [
                new("Button", ButtonPage.Build),
                new("Checkbox", CheckboxPage.Build),
                new("Switch", SwitchPage.Build),
                new("Slider", SliderPage.Build),
                new("Number input", NumberInputPage.Build),
                new("Colour well", ColorWellPage.Build),
                new("Select", SelectPage.Build),
                new("Radio group", RadioGroupPage.Build),
                new("Menu button", MenuButtonPage.Build),
                new("Split button", SplitButtonPage.Build),
            ]
        ),
        (
            "Text",
            [
                new("Text", TextPage.Build),
                new("Text input", TextInputPage.Build),
                new("Password input", PasswordInputPage.Build),
                new("Search input", SearchInputPage.Build),
                new("Text area", TextAreaPage.Build),
                new("Languages", LanguagesPage.Build),
            ]
        ),
        (
            "Images and status",
            [
                new("Icon", IconPage.Build),
                new("Image", ImagePage.Build),
                new("Progress", ProgressPage.Build),
                new("Spinner", SpinnerPage.Build),
                new("GPU surface", GpuSurfacePage.Build),
            ]
        ),
        (
            "Containers",
            [
                new("Group", GroupPage.Build),
                new("Grid", GridPage.Build),
                new("Separator", SeparatorPage.Build),
                new("List", ListPage.Build),
                new("Moving rows", RowMovesPage.Build),
                new("Table", TablePage.Build),
                new("Tree", TreePage.Build),
                new("Scroll view", ScrollViewPage.Build),
                new("Split", SplitPage.Build),
                new("Tabs", TabsPage.Build),
                new("Document tabs", DocumentTabsPage.Build),
                new("Measurements", MeasurementsPage.Build),
            ]
        ),
        (
            "Windows and menus",
            [
                new("Toolbar", ToolbarPage.Build),
                new("Menus", MenusPage.Build),
                new("Context menu", ContextMenuPage.Build),
                new("Popover", PopoverPage.Build),
                new("Tooltip", TooltipPage.Build),
                new("Hover", HoverPage.Build),
                new("Windows", WindowsPage.Build),
            ]
        ),
        (
            "Keyboard",
            [
                new("Keys", KeysPage.Build),
                new("Shortcuts", ShortcutsPage.Build),
                new("Focus", FocusPage.Build),
            ]
        ),
        (
            "Files",
            [
                new("File icon", FileIconPage.Build),
                new("Trash", TrashPage.Build),
                new("Open in another app", LaunchPage.Build),
                new("Dragging files out", FileDragPage.Build),
                new("File drop", FileDropPage.Build),
            ]
        ),
    ];

    private static readonly Example[] All = [.. Sections.SelectMany(s => s.Examples)];

    // The window's content beside the sidebar, which holds the page: a scroll
    // view whose content is at least as tall as it, so pages that fill their
    // window fill it, and scroll once they need more.
    private readonly Container _content;
    private ScrollView? _shown;
    private int _showing;

    public Shell()
    {
        // On Windows the page takes what the narrower sidebar left:
        // NavigationView keeps its pane open from 1008 wide.
        var width = OperatingSystem.IsWindows() ? 856 : 760;
        Window = new Window(
            "mitsuami showcase",
            new Size(width, 640),
            flags: WindowCreateFlags.DestroyOnClose
        );
        Sidebar = new Sidebar
        {
            Sections =
            [
                .. Sections.Select(s => new SidebarSection(
                    s.Title,
                    [.. s.Examples.Select(e => new SidebarItem(e.Title))]
                )),
            ],
        };
        Ui.SidebarTweaks(Sidebar);
        Window.Add(Sidebar);
        // No least height: the page's scroll view would grow past the window
        // instead of scrolling.
        _content = new Column { Grow = 1, MinHeight = 0 };
        Window.Content = _content;

        var first = Array.FindIndex(All, e =>
            e.Title == Environment.GetEnvironmentVariable("SHOWCASE_PAGE")
        );
        Sidebar.SelectedIndex = Math.Max(first, 0);
        Sidebar.SelectionChanged += Show;
        if (Environment.GetEnvironmentVariable("SHOWCASE_CAPTURE") is { Length: > 0 } folder)
            _ = CaptureAll(folder);
        else
            Show(Sidebar.SelectedIndex);
        // SHOWCASE_EXIT_AFTER=<ms>: end the app then, as Quit does, with the page
        // still shown: its Destroyed handlers run as the run ends.
        if (int.TryParse(Environment.GetEnvironmentVariable("SHOWCASE_EXIT_AFTER"), out var exit))
            Application.After(TimeSpan.FromMilliseconds(exit), Application.Exit);
    }

    public Window Window { get; }

    public Sidebar Sidebar { get; }

    /// <summary>The page shown goes first, and the next is built after this turn,
    /// once the page gone has heard its Destroyed: what it undoes outside itself
    /// (a menu bar) is undone before the next page sets its own.</summary>
    private void Show(int index)
    {
        if (index < 0 || index >= All.Length)
            return;
        _shown?.Destroy();
        _shown = null;
        // Only the last page chosen is built: two choices in one turn would build
        // both, and the first would never go.
        var showing = ++_showing;
        Application.Post(() =>
        {
            if (showing != _showing)
                return;
            var body = new Column();
            var shown = new ScrollView(body) { Grow = 1 };
            shown.SizeChanged += size => body.MinHeight = size.Height;
            _content.Add(shown);
            body.Add(All[index].Page(this));
            _shown = shown;
        });
    }

    /// <summary>Each page in turn, written to <c>NN.png</c>: a look at every page
    /// without clicking through them.</summary>
    private async Task CaptureAll(string folder)
    {
        Directory.CreateDirectory(folder);
        // A page settles over frames after it's shown: Qt lays it out and makes
        // lists' rows, and a table's cells take their widths.
        var wait = int.TryParse(
            Environment.GetEnvironmentVariable("SHOWCASE_CAPTURE_WAIT"),
            out var ms
        )
            ? ms
            : 200;
        // SHOWCASE_CAPTURE_ONLY=<title>: that page alone, still named by its place.
        var only = Environment.GetEnvironmentVariable("SHOWCASE_CAPTURE_ONLY");
        for (var i = 0; i < All.Length; i++)
        {
            if (!string.IsNullOrEmpty(only) && All[i].Title != only)
                continue;
            Show(i);
            await Task.Delay(wait);
            var path = Path.Combine(folder, $"{i:D2}.png");
            // The first fails until the window has been shown: try again.
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    await Window.CaptureAsync(path);
                    break;
                }
                catch (IOException) when (attempt < 100)
                {
                    await Task.Delay(50);
                }
            }
        }
        Window.Close();
    }
}
