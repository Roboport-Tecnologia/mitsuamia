// Opening files and links in other apps, as mitsuami's examples/launch.rs:
// - The page makes a text file, a web page, a file of a type no app opens,
//   and a folder, in a folder of its own. Each Open button opens one in the
//   app the platform picks for it, as a double-click in its file manager
//   would: the text editor, the browser, the file manager.
// - The platform decides what happens when no app is set for a type: macOS
//   says so and offers to choose one, GNOME and Windows ask which app.
//   Dismissing that is reported as cancelled.
// - Open Link opens the address in the app set for its scheme: the browser
//   for https:, the mail app for mailto:.
// The Rust example's folder is "mitsuami launch example" in the user's cache
// folder on Linux; the showcase's is a new temporary folder of its own each
// time the page shows (made private to the user, so no one plants links in
// it), and it goes with the page.

using Mitsuamia;

namespace Showcase;

internal static class LaunchPage
{
    /// <summary>The things to open, made: title and path.</summary>
    private static (string Title, string Path)[] Things(string folder)
    {
        (string Title, string Name, string Text)[] files =
        [
            ("Text file", "Notes.txt", "Opened from mitsuami.\n"),
            (
                "Web page",
                "Page.html",
                "<!doctype html><title>mitsuami</title><h1>Opened from mitsuami</h1>\n"
            ),
            ("Unknown type", "Mystery.mitsuami-unknown", "No app opens this.\n"),
        ];
        var inside = Path.Combine(folder, "A folder");
        Directory.CreateDirectory(inside);
        foreach (var (_, name, text) in files)
            File.WriteAllText(Path.Combine(folder, name), text);
        return [.. files.Select(f => (f.Title, Path.Combine(folder, f.Name))), ("Folder", inside)];
    }

    /// <summary>Says how opening <paramref name="what"/> went.</summary>
    private static async Task<string> Outcome(string what, Func<Task> open)
    {
        try
        {
            await open();
            return $"Opened {what}.";
        }
        catch (OperationCanceledException)
        {
            return $"{what}: cancelled.";
        }
        catch (PlatformNotSupportedException)
        {
            return $"No app opens {what}.";
        }
        catch (IOException e)
        {
            return $"{what} couldn't be opened: {e.Message}";
        }
    }

    public static Node Build(Shell shell)
    {
        var folder = Directory.CreateTempSubdirectory("mitsuami launch example ").FullName;
        var status = new TextBlock { TestId = "status" };
        async Task Say(string what, Func<Task> open)
        {
            var said = await Outcome(what, open);
            if (!status.IsDestroyed)
                status.Text = said;
        }

        var rows = new Column { Gap = Spacing.Sm };
        foreach (var (title, path) in Things(folder))
        {
            var open = new Button("Open") { AccessibleName = $"Open {title}" };
            var name = Path.GetFileName(path);
            open.Clicked += () => _ = Say(name, () => Launcher.OpenAsync(path, shell.Window));
            rows.Add(Ui.Row(new TextBlock(title) { Grow = 1 }, open));
        }

        var link = new TextInput("https://www.rust-lang.org")
        {
            AccessibleName = "Address",
            Grow = 1,
        };
        var openLink = new Button("Open Link");
        link.TextChanged += text => openLink.IsEnabled = text.Trim().Length > 0;
        openLink.Clicked += () =>
        {
            var url = link.Text;
            _ = Say(url, () =>
                Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
                    ? Launcher.OpenAsync(uri, shell.Window)
                    : throw new IOException("it isn't an address")
            );
        };

        var page = Ui.Page(
            new TextBlock($"In {folder}") { TextColor = SemanticColor.SecondaryLabel },
            new Group("Files", rows),
            new Group(
                "Links",
                new Row(link, openLink) { Gap = Spacing.Sm, AlignItems = Align.Center }
            ),
            status
        );
        page.Gap = Spacing.Md;
        // The folder is the page's: it goes with it.
        page.Destroyed += () =>
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        };
        return page;
    }
}
