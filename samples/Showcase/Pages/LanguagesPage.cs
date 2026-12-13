// Languages, as mitsuami's examples/l10n:
// - the app is in the first of your languages it has (English, German,
//   Brazilian Portuguese, Arabic or Japanese), else in English. The Language
//   select switches it while it runs, as an in-app setting does;
// - plural forms follow each language's rules: the list counts files from 0
//   to 7, then 11, which in Arabic takes five of its six forms;
// - dates, times and numbers are the platform's, written as your region
//   settings write them, whatever the language;
// - Arabic lays the window out right to left, and each control mirrors
//   itself the platform's way;
// - mitsuami's own strings (the app menu on macOS, GNOME's and KDE's Quit,
//   the alert's OK) are in the app's language: its translations give them.
//
// The page's translations (Assets/Languages, the Rust example's locales),
// language and menu bar are the whole app's while it's shown, and go when
// it's left, as in the Rust showcase. Every text is set again when the
// language changes. The window keeps the showcase's title.

using Mitsuamia;

namespace Showcase;

internal static class LanguagesPage
{
    /// <summary>Each language by its own name, as language settings list them.</summary>
    private static readonly (string Tag, string Name)[] Languages =
    [
        ("en-US", "English"),
        ("de", "Deutsch"),
        ("pt-BR", "Português (Brasil)"),
        ("ar", "العربية"),
        ("ja", "日本語"),
    ];

    private static readonly int[] Counts = [0, 1, 2, 3, 4, 5, 6, 7, 11];

    public static Node Build(Shell shell)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Languages");
        Translations.SetLocales(
            Languages.ToDictionary(
                l => l.Tag,
                l => File.ReadAllText(Path.Combine(folder, l.Tag, "l10n.ftl"))
            ),
            "en-US"
        );
        static string T(string id, params IReadOnlyList<(string, object)> args) =>
            Translations.Translate(id, args);

        // The language select: 0 is the system's.
        var languageLabel = new TextBlock();
        var select = new Select();
        select.SelectionChanged += index =>
        {
            if (index > 0)
                Application.Language = Languages[index - 1].Tag;
            // Waits for: Application.Language taking null, mimiSetLanguage's
            // NULL, to go back to the user's languages for "System".
        };

        // Messages: a greeting by name, and the plurals.
        var name = new TextInput("Ada");
        var files = Counts.Select(_ => new TextBlock()).ToArray();
        var greeting = new Group(
            "",
            new Column(name, new Column(files) { Gap = Spacing.Xs })
            {
                Gap = Spacing.Sm,
                AlignItems = Align.Stretch,
            }
        );

        // Formats: when the page was built, as the Rust page reads the clock once.
        var now = DateTimeOffset.Now;
        var (today, time, size, done, price) = (
            new TextBlock(),
            new TextBlock(),
            new TextBlock(),
            new TextBlock(),
            new TextBlock()
        );
        var formats = new Group(
            "",
            new Column(today, time, size, done, price) { Gap = Spacing.Xs }
        );

        // A form, whose alert's OK is mitsuami's, in the app's language.
        var remember = new CheckBox();
        var plan = new RadioGroup();
        var planChosen = 0;
        plan.SelectionChanged += index => planChosen = index;
        var save = new Button { Role = ButtonRole.Default };
        save.Clicked += async () => await shell.Window.AlertAsync(T("saved", ("count", 3)));
        var form = new Column(remember, plan, new Row(save) { JustifyContent = Justify.End })
        {
            Gap = Spacing.Sm,
        };

        // Every text in the app's language, the Help menu too.
        void Translate()
        {
            var chosen = select.SelectedIndex;
            select.Options = [T("system-language"), .. Languages.Select(l => l.Name)];
            select.SelectedIndex = chosen;
            languageLabel.Text = T("language");
            select.Label = T("language");
            greeting.Title = T("greeting", ("name", name.Text));
            name.AccessibleName = T("name");
            name.Placeholder = T("name");
            for (var i = 0; i < Counts.Length; i++)
                files[i].Text = T("files", ("count", Counts[i]));
            today.Text = T("today", ("date", now));
            time.Text = T("now", ("date", now));
            size.Text = T("size", ("bytes", 1_234_567));
            done.Text = T("done", ("fraction", 0.425));
            price.Text = T("price", ("amount", 1234.5));
            remember.Label = T("remember");
            plan.Label = T("plan");
            plan.Options = [T("plan-free"), T("plan-pro")];
            // After the options, which it indexes.
            plan.SelectedIndex = planChosen;
            save.Label = T("save");
            // The About item is titled by the platform's rules, in the app's language.
            Application.MenuBar =
            [
                new Submenu(T("menu-help"), [new MenuItem(T("about")) { Role = MenuRole.About }]),
            ];
        }
        name.TextChanged += _ => greeting.Title = T("greeting", ("name", name.Text));

        // Its sections closer than other pages', and as wide as the page.
        var page = Ui.Page(
            new Row(languageLabel, select) { Gap = Spacing.Sm, AlignItems = Align.Center },
            greeting,
            formats,
            form
        );
        page.Gap = Spacing.Md;
        page.AlignItems = Align.Stretch;

        // Now, and whenever the language changes.
        Translate();
        void Changed(string _) => Translate();
        Application.LanguageChanged += Changed;
        // The page's translations, language and menu bar go with it.
        page.Destroyed += () =>
        {
            Application.LanguageChanged -= Changed;
            Application.MenuBar = [];
            // Waits for: Application.Language taking null, to give the app back
            // its user's languages.
            Translations.SetLocales(new Dictionary<string, string>());
        };
        return page;
    }
}
