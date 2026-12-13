// A clone form on a CommunityToolkit.Mvvm view model, as SourceGit's are: the
// view binds to it, the command clones in the background, and the status
// comes back to the UI thread.

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mitsuamia;

Application.Run("br.com.roboport.mitsuamia.Clone", "Clone", () =>
{
    var vm = new CloneViewModel();

    var url = new TextInput { Placeholder = "https://", AccessibleName = "Repository URL" };
    url.Bind(TextInput.TextProperty, vm, () => vm.Url, v => vm.Url = v);

    var folder = new TextInput
    {
        Placeholder = "Folder",
        AccessibleName = "Folder",
        Grow = 1,
    };
    folder.Bind(TextInput.TextProperty, vm, () => vm.Folder, v => vm.Folder = v);
    var browse = new Button("Choose…");

    var bare = new CheckBox("Bare repository");
    bare.Bind(CheckBox.IsCheckedProperty, vm, () => vm.Bare, v => vm.Bare = v);

    var status = new TextBlock { TextStyle = TextStyle.Caption };
    status.Bind(TextBlock.TextProperty, vm, () => vm.Status);

    var window = new Window("Clone", new(420, 0), WindowSizing.FitContentHeight)
    {
        Content = new Column(
            new TextBlock("Clone a repository") { TextStyle = TextStyle.Headline },
            url,
            new Row(folder, browse) { Gap = Spacing.Sm, AlignItems = Align.Center },
            bare,
            status,
            new Row(
                new Button("Cancel") { Role = ButtonRole.Cancel },
                new Button("Clone") { Role = ButtonRole.Default, Command = vm.CloneCommand }
            )
            {
                Gap = Spacing.Sm,
                JustifyContent = Justify.End,
            }
        )
        {
            Padding = Spacing.Lg,
            Gap = Spacing.Md,
            AlignItems = Align.Stretch,
        },
    };

    browse.Clicked += async () =>
    {
        if (await Dialogs.OpenFolderAsync("Clone into", owner: window) is { } chosen)
            vm.Folder = chosen;
    };
});

internal sealed partial class CloneViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloneCommand))]
    public partial string Url { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CloneCommand))]
    public partial string Folder { get; set; } = "";

    [ObservableProperty]
    public partial bool Bare { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = "Enter a repository's URL.";

    private bool CanClone() => Url.Length > 0 && Folder.Length > 0;

    [RelayCommand(CanExecute = nameof(CanClone))]
    private async Task Clone()
    {
        Status = $"Cloning {Url}{(Bare ? " (bare)" : "")}…";
        // Off the UI thread, as `git clone` would be; the status comes back to it.
        await Task.Run(() => Thread.Sleep(1500));
        Status = "Done.";
    }
}
