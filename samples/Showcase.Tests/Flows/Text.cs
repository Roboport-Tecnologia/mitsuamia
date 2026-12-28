// The sidebar's Text.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] Text =
    [
        new("Text", "Styles", p =>
        {
            // Try it: the sliders' labels say their values.
            var lines = p.Label("Lines");
            lines.StepUp();
            p.Says("Lines (3)");
            lines.Enter("0");
            p.Says("Lines (all)");
            p.Label("Width").Enter("200");
            p.Says("Width (200)");
            // The selects and switches change only how the paragraph looks: what
            // the user sets is what the control reads.
            var colour = p.Label("Colour");
            colour.Enter("Accent");
            Expect.Equal("Accent", colour.AccessibleValueRead());
            var italic = p.Role(A11yRole.Switch, "Italic");
            italic.Activate();
            Expect.True(italic.AccessibleState().IsChecked, "Italic is on");
            return Task.CompletedTask;
        }),
        new("Text input", "Fields", p =>
        {
            Expect.False(p.Label("Disabled").AccessibleState().IsEnabled, "Disabled is enabled");
            // Checked: a message under the search while what's typed is wrong.
            const string notEmail = "An email address has a name, an @ and a domain";
            const string notPort = "A port is a number from 1 to 65535";
            p.Says(notPort);
            p.Label("Port").Enter("8080");
            Expect.False(p.Has(notPort), "the port is still wrong");
            var email = p.Label("Email");
            email.Enter("ada");
            p.Says(notEmail);
            email.Enter("ada@example.com");
            Expect.False(p.Has(notEmail), "the address is still wrong");
            // Try it: the caption counts, and Return submits.
            var name = p.Label("Name");
            name.Enter("Ada");
            p.Says("3 characters; press Return to submit");
            name.FocusAsUser();
            name.PressKey(new Shortcut(Key.Enter));
            p.Says("3 characters; submitted \"Ada\"");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Name").AccessibleState().IsEnabled, "Name is enabled");
            return Task.CompletedTask;
        }),
        new("Password input", "Sign in", p =>
        {
            // Sign in: the button waits for a password; Return signs in too.
            var signIn = p.Button("Sign in");
            Expect.False(signIn.AccessibleState().IsEnabled, "Sign in is enabled");
            p.Label("User").Enter("ada");
            var password = p.Label("Password");
            password.Enter("secret");
            Expect.True(signIn.AccessibleState().IsEnabled, "Sign in is enabled");
            password.FocusAsUser();
            password.PressKey(new Shortcut(Key.Enter));
            p.Says("Signed in as ada");
            // Try it: the confirmation must match.
            p.Says("Type a new password");
            p.Label("New password").Enter("abc");
            p.Says("3 characters; now confirm it");
            var confirm = p.Label("Confirm password");
            confirm.Enter("abd");
            p.Says("3 characters; they don't match");
            confirm.Enter("abc");
            p.Says("3 characters; they match");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(confirm.AccessibleState().IsEnabled, "Confirm is enabled");
            return Task.CompletedTask;
        }),
        new("Search input", "Find a fruit", async p =>
        {
            // Find a fruit: the platform asks for the search once typing pauses.
            var fruit = p.Label("Fruit");
            fruit.Enter("an");
            await p.Shows("Banana, Mango, Orange");
            fruit.Enter("zz");
            await p.Shows("No fruit matches");
            // Suggestions: what starts with "p", and the one chosen.
            var suggested = p.Label("Suggested fruit");
            suggested.Enter("p");
            suggested.ChooseSuggestion(1);
            p.Says("Picked Pear.");
            // Open Quickly: its arrows and Return move through the list while
            // the search keeps the keyboard.
            var quickly = p.Label("Open Quickly");
            quickly.FocusAsUser();
            quickly.Type("p");
            quickly.PressKey(new Shortcut(Key.Down));
            quickly.PressKey(new Shortcut(Key.Enter));
            p.Says("Opened Apricot.");
            // Try it: what's typed at once, the search once typing pauses, and
            // on Return only once the switch says so. Typed, not entered: a value
            // entered whole is searched for at once.
            var search = p.Label("Playground");
            search.FocusAsUser();
            search.Type("kiwi");
            // WinUI's box doesn't wait for a pause: it searches at each letter.
            var searches = Application.Toolkit == Toolkit.WinUI ? 4 : 1;
            if (searches == 1)
                p.Says("Typed \"kiwi\"; no search yet");
            await p.Shows($"Typed \"kiwi\"; searched for \"kiwi\" ({searches} searches)");
            p.Role(A11yRole.Switch, "Search on Return").Activate();
            // It has the focus still. On macOS focusing it again selects its text,
            // which typing would replace.
            if (Application.Toolkit != Toolkit.AppKit)
                search.FocusAsUser();
            search.Type("s");
            await p.Shows($"Typed \"kiwis\"; searched for \"kiwi\" ({searches} searches)");
            search.PressKey(new Shortcut(Key.Enter));
            p.Says($"Typed \"kiwis\"; searched for \"kiwis\" ({searches + 1} searches)");
            // A platform option: each field searches once typing pauses, GTK's
            // tweaked one only after a second.
            var plain = p.Label("Plain");
            plain.FocusAsUser();
            plain.Type("a");
            await p.Shows("Searches: 1 plain, 0 tweaked");
            var tweaked = p.Label("Tweaked");
            tweaked.FocusAsUser();
            tweaked.Type("a");
            await p.Shows("Searches: 1 plain, 1 tweaked", 4000);
        }),
        new("Text area", "Feedback", async p =>
        {
            // Feedback: Send waits for a message within the limit.
            var send = p.Button("Send");
            Expect.False(send.AccessibleState().IsEnabled, "Send is enabled");
            var message = p.Label("Message");
            message.Enter(new string('a', 281));
            p.Says("1 characters over the 280 a message can have");
            Expect.False(send.AccessibleState().IsEnabled, "Send is enabled");
            message.Enter("It broke.\nTwice.");
            p.Label("Subject").Enter("Crash");
            send.Activate();
            p.Says("Sent “Crash”");
            // Build log: Start adds a line a quarter second, Stop stops it.
            p.Button("Start").Activate();
            await p.Shows("2 lines");
            p.Button("Stop").Activate();
            // Save… asks where, as the platform's save dialog does: a cancel saves
            // nothing, a path in the flow's own folder gets the log.
            var folder = Directory.CreateTempSubdirectory("showcase log ").FullName;
            try
            {
                p.Button("Save…").Activate();
                var cancelled = await Driver.NextRequestAsync(ScriptedRequestKindROP.SaveFile);
                Expect.Equal("build.log", cancelled.DefaultName);
                Expect.Equal("Log files", cancelled.Filters[0].Name);
                cancelled.Save(null);
                var log = Path.Combine(folder, "build.log");
                p.Button("Save…").Activate();
                (await Driver.NextRequestAsync(ScriptedRequestKindROP.SaveFile)).Save(log);
                await Page.Until(() => File.Exists(log), "the log to be written");
                // Clear empties it; the caption keeps where it was saved.
                await Page.Until(
                    () => p.Button("Clear").AccessibleState().IsEnabled,
                    "Clear to be enabled"
                );
                p.Button("Clear").Activate();
                await p.Shows($"0 lines. Saved to {log}");
                Expect.True(File.ReadAllText(log).Length > 0, "the log holds its lines");
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
            // Try it: the caption counts what the area holds.
            p.Label("Playground").Enter("one two\nthree");
            p.Says("2 lines, 3 words, 13 characters");
            p.Role(A11yRole.Switch, "Read-only").Activate();
            Expect.True(
                p.Role(A11yRole.Switch, "Read-only").AccessibleState().IsChecked,
                "Read-only is on"
            );
        }),
        // The page's texts are the app's language's: the session's is English.
        new("Languages", "Language", async p =>
        {
            // The only select on the page: it switches the app's language.
            var language = p.Window.ByRole(A11yRole.ComboBox).One();
            language.Enter("Deutsch");
            await p.Shows("Sprache");
            p.Says("Angemeldet bleiben");
            // Plurals by German's rules.
            p.Says("1 Datei");
            p.Says("11 Dateien");
            // Save says so in an alert, in the app's language.
            p.Button("Speichern").Activate();
            var alert = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
            // Fluent isolates the number in its text, as it does every placeable.
            Expect.Equal("\u20683\u2069 Dateien gespeichert.", alert.Title);
            alert.Choose(0);
            // Back to the user's languages, as the page found it.
            language.Enter("System");
            await p.Shows("Language");
            p.Says("Remember me");
        }),
    ];
}
