// Windows opened while the app runs, as mitsuami's examples/windows.rs:
// - A launcher whose "Edit…" buttons open one machine window each, as
//   2ksbox's launcher opens its windows.
// - Closing a machine window with unsaved changes asks first; without
//   changes, it closes.
// - "Advanced…" in a machine window opens a dialog on that window: OK applies
//   its changes to the machine window's form, Cancel (or Escape, or its close
//   button) drops them. It closes with the machine window.
// - A machine window's "Maximized" and "Resizable" switches maximize it (on
//   macOS, zoom it) and keep the user from resizing it. Maximizing it from
//   its title bar sets the switch. Both are kept with the machine, as its row
//   keeps them in Rust: a machine window reopens as it was left.
// - "About" opens a window that its close button closes.
// - "Open machines as" picks how the machine windows open: plain windows,
//   dialogs on the launcher, or dialogs that block the whole app. It applies
//   from the next opening. A dialog follows its content's height; a plain
//   window has a fixed size, since macOS can open it as a tab of the
//   launcher.
// The Rust example's app id, name and icon are the app's, not a page's: the
// showcase keeps its own. The windows close when the page is left.

using Mitsuamia;

namespace Showcase;

internal static class WindowsPage
{
    /// <summary>A machine: its settings saved, the form's while its window is
    /// open, and its window and what's in it.</summary>
    private sealed class Machine(string name, int memory, int cpus)
    {
        public string Name { get; } = name;
        public (int Memory, int Cpus) Saved { get; set; } = (memory, cpus);
        public (int Memory, int Cpus) Form { get; set; }

        // The "Maximized" and "Resizable" switches, kept across openings.
        public bool Maximize { get; set; }
        public bool Resize { get; set; } = true;

        public TextBlock Summary { get; } = new();
        public Button Edit { get; } = new("Edit…");
        public Window? Window { get; set; }
        public Window? Advanced { get; set; }

        // What's in the window, while it's open: made again with it.
        public TextBlock? Cpus { get; set; }
        public TextBlock? Note { get; set; }
        public Button? Save { get; set; }
        public Switch? Maximized { get; set; }

        public bool Unsaved => Form != Saved;
    }

    public static Node Build(Shell shell)
    {
        var openAs = 1;
        var way = new Select
        {
            Label = "Open machines as",
            Options = ["Plain windows", "Blocking this window", "Blocking the app"],
            SelectedIndex = openAs,
        };
        way.SelectionChanged += i => openAs = i;
        Machine[] machines = [new("Windows 98", 64, 1), new("Windows XP", 256, 2)];
        Window? about = null;

        var page = Ui.Page(
            new TextBlock("Machines") { TextStyle = TextStyle.Title },
            Ui.Row(new TextBlock("Open machines as"), way)
        );
        page.Gap = Spacing.Md;
        foreach (var m in machines)
        {
            m.Edit.Clicked += () => OpenMachine(m, shell.Window, openAs);
            page.Add(Ui.Row(new TextBlock(m.Name) { Grow = 1 }, m.Summary, m.Edit));
            Show(m);
        }
        var aboutButton = new Button("About");
        aboutButton.Clicked += () =>
        {
            if (about is not null)
                return;
            about = new Window("About", new Size(480, 0), WindowSizing.FitContentHeight)
            {
                Content = Content(
                    Spacing.Sm,
                    Ui.Heading("mitsuami"),
                    new TextBlock("Windows opened while the app runs.")
                ),
            };
            about.Closed += () => about = null;
        };
        page.Add(new Row(aboutButton) { JustifyContent = Justify.End });

        // The windows the page opened go with it.
        page.Destroyed += () =>
        {
            foreach (var m in machines)
                CloseWindow(m);
            about?.Close();
        };
        return page;
    }

    private static void Show(Machine m)
    {
        if (m.Summary.IsDestroyed)
            return;
        m.Summary.Text = $"{m.Saved.Memory} MB, {m.Saved.Cpus} CPU";
        m.Edit.IsEnabled = m.Window is null;
        if (m.Window is null)
            return;
        var changed = m.Unsaved;
        m.Window.Title = changed ? $"{m.Name} (edited)" : m.Name;
        m.Cpus!.Text = $"Processors: {m.Form.Cpus}";
        m.Note!.IsHidden = !changed;
        m.Save!.IsEnabled = changed;
    }

    private static void CloseWindow(Machine m)
    {
        m.Advanced?.Close();
        m.Window?.Close();
        m.Advanced = m.Window = null;
    }

    private static void CloseMachine(Machine m)
    {
        CloseWindow(m);
        Show(m);
    }

    private static async Task AskToClose(Machine m)
    {
        if (!m.Unsaved || m.Window is not { } window)
        {
            CloseMachine(m);
            return;
        }
        var answer = await window.AlertAsync(
            $"Save the changes to {m.Name}?",
            "Your changes are lost if you don't save them.",
            AlertStyle.Warning,
            ["Save", "Cancel", "Don't Save"]
        );
        // The window may have gone meanwhile, with the page.
        if (m.Window != window)
            return;
        if (answer == 0)
            m.Saved = m.Form;
        if (answer is 0 or 2)
            CloseMachine(m);
    }

    private static void OpenMachine(Machine m, Window launcher, int openAs)
    {
        if (m.Window is not null)
            return;
        // Each opening starts from what's saved. A dialog is as tall as what it
        // shows; a plain window has a size of its own.
        m.Form = m.Saved;
        var plain = openAs == 0;
        var window = plain
            ? new Window(m.Name, new Size(360, 260))
            : new Window(m.Name, new Size(360, 0), WindowSizing.FollowContentHeight);
        if (!plain)
            window.ShowModal(launcher, openAs == 1 ? Modality.Owner : Modality.Application);
        window.IsMaximized = m.Maximize;
        window.IsResizable = m.Resize;
        window.Closing += args =>
        {
            args.Cancel = true;
            _ = AskToClose(m);
        };
        window.MaximizedChanged += maximized =>
        {
            m.Maximize = maximized;
            m.Maximized?.IsChecked = maximized;
        };
        m.Window = window;

        var memory = new NumberInput { Label = "Memory (MB)" };
        memory.SetRange(16, 512, 16);
        memory.Value = m.Form.Memory;
        memory.NumberChanged += value =>
        {
            m.Form = m.Form with { Memory = (int)value };
            Show(m);
        };
        var advanced = new Button("Advanced…");
        advanced.Clicked += () => OpenAdvanced(m);

        m.Maximized = new Switch("Maximized") { IsChecked = m.Maximize };
        m.Maximized.Toggled += on => window.IsMaximized = m.Maximize = on;
        var resizable = new Switch("Resizable") { IsChecked = m.Resize };
        resizable.Toggled += on => window.IsResizable = m.Resize = on;
        m.Cpus = new TextBlock { Grow = 1 };
        m.Note = new TextBlock("Changes take effect the next time the machine starts.");
        var cancel = new Button("Cancel") { Role = ButtonRole.Cancel };
        cancel.Clicked += () => _ = AskToClose(m);
        m.Save = new Button("Save") { Role = ButtonRole.Default };
        m.Save.Clicked += () =>
        {
            m.Saved = m.Form;
            CloseMachine(m);
        };
        window.Content = Content(
            Spacing.Lg,
            Ui.Row(new TextBlock("Memory (MB)"), memory),
            Ui.Row(m.Cpus, advanced),
            Ui.Row(new TextBlock("Maximized"), m.Maximized, new TextBlock("Resizable"), resizable),
            m.Note,
            ButtonRow(cancel, m.Save)
        );
        Show(m);
    }

    /// <summary>The advanced settings of a machine window's form, in a dialog on
    /// that window. Its own draft starts from the form at each opening.</summary>
    private static void OpenAdvanced(Machine m)
    {
        if (m.Advanced is not null || m.Window is null)
            return;
        var draft = m.Form.Cpus;
        var dialog = new Window("Advanced", new Size(480, 0), WindowSizing.FitContentHeight);
        dialog.ShowModal(m.Window, Modality.Owner);
        dialog.Closed += () =>
        {
            if (m.Advanced == dialog)
                m.Advanced = null;
        };
        m.Advanced = dialog;
        var cpus = new NumberInput { Label = "Processors" };
        cpus.SetRange(1, 16);
        cpus.Value = draft;
        cpus.NumberChanged += value => draft = (int)value;
        var cancel = new Button("Cancel") { Role = ButtonRole.Cancel };
        cancel.Clicked += dialog.Close;
        var ok = new Button("OK") { Role = ButtonRole.Default };
        ok.Clicked += () =>
        {
            m.Form = m.Form with { Cpus = draft };
            dialog.Close();
            Show(m);
        };
        dialog.Content = Content(
            Spacing.Lg,
            Ui.Row(new TextBlock("Processors"), cpus),
            ButtonRow(cancel, ok)
        );
    }

    /// <summary>A window's content.</summary>
    private static Column Content(Spacing gap, params ReadOnlySpan<Node> children) =>
        new(children) { Gap = gap, Padding = Spacing.Xl };

    /// <summary>A dialog's buttons, at its end.</summary>
    private static Row ButtonRow(params ReadOnlySpan<Node> buttons) =>
        new(buttons)
        {
            Gap = Spacing.Sm,
            AlignItems = Align.Center,
            JustifyContent = Justify.End,
        };
}
