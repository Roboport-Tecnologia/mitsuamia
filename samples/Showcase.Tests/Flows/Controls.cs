// The sidebar's Controls.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] Controls = [new("Button", "Roles and styles", async p =>
        {
            // Try it: the button counts clicks, and takes its label and state from
            // the form.
            var save = Page.Nth(p.Window.ByRole(A11yRole.Button, "Save"), 0);
            save.Activate();
            p.Says("Clicked once");
            save.Activate();
            p.Says("Clicked 2 times");
            p.Label("Label").Enter("Keep");
            p.Button("Keep").Activate();
            p.Says("Clicked 3 times");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Button("Keep").AccessibleState().IsEnabled, "Keep is enabled");
            // A suggested action.
            p.Button("Stash").Activate();
            p.Says("Stashed");
            p.Button("Commit").Activate();
            p.Says("Committed");
            // Toggle buttons: the two Bolds are one setting.
            var bolds = p.Window.ByRole(A11yRole.ToggleButton, "Bold");
            bolds[0].Activate();
            p.Says("Plain");
            Expect.False(bolds[1].AccessibleState().IsChecked, "the other Bold is pressed");
            p.Role(A11yRole.ToggleButton, "Italic").Activate();
            p.Says("Italic");
            bolds[1].Activate();
            p.Says("Bold and italic");
            // Icon colours.
            p.Button("Green").Activate();
            p.Says("Bookmark: Green");
            await Task.CompletedTask;
        }), new("Checkbox", "States", async p =>
        {
            // Try it: the form sets the box, and a click from mixed lands where the
            // platform puts it.
            var box = p.Role(A11yRole.Checkbox, "Show hidden files");
            box.Activate();
            var on = box.AccessibleState().IsChecked;
            p.Says(on ? "Last click checked it" : "Last click unchecked it");
            Expect.Equal(on, p.Role(A11yRole.Switch, "Checked").AccessibleState().IsChecked);
            Expect.False(
                p.Role(A11yRole.Switch, "Mixed").AccessibleState().IsChecked,
                "Mixed is on"
            );
            p.Role(A11yRole.Switch, "Checked").Activate();
            Expect.Equal(
                !on,
                p.Role(A11yRole.Checkbox, "Show hidden files").AccessibleState().IsChecked
            );
            p.Label("Label").Enter("Show dotfiles");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(
                p.Role(A11yRole.Checkbox, "Show dotfiles").AccessibleState().IsEnabled,
                "the box is enabled"
            );
            // Select all: every fruit, then not all once one is off. Its box is
            // mixed, and where a click leaves that is the platform's: WinUI
            // unchecks it, and the next click checks it.
            p.Role(A11yRole.Checkbox, "All fruit").Activate();
            if (!p.Role(A11yRole.Checkbox, "All fruit").AccessibleState().IsChecked)
                p.Role(A11yRole.Checkbox, "All fruit").Activate();
            foreach (var fruit in (string[])["Apples", "Pears", "Plums"])
                Expect.True(p.Role(A11yRole.Checkbox, fruit).AccessibleState().IsChecked, fruit);
            Expect.True(p.Role(A11yRole.Checkbox, "All fruit").AccessibleState().IsChecked, "all");
            p.Role(A11yRole.Checkbox, "Pears").Activate();
            Expect.False(p.Role(A11yRole.Checkbox, "All fruit").AccessibleState().IsChecked, "all");
            await Task.CompletedTask;
        }), new("Switch", "States", async p =>
        {
            // Try it: the switch and the On checkbox share one value.
            var wifi = p.Role(A11yRole.Switch, "Wi-Fi");
            wifi.Activate();
            p.Says("Flipped once");
            Expect.False(p.Role(A11yRole.Checkbox, "On").AccessibleState().IsChecked, "On is on");
            p.Role(A11yRole.Checkbox, "On").Activate();
            Expect.True(p.Role(A11yRole.Switch, "Wi-Fi").AccessibleState().IsChecked, "Wi-Fi on");
            p.Label("Label").Enter("Bluetooth");
            p.Role(A11yRole.Switch, "Bluetooth").Activate();
            // The On checkbox set it, which isn't a flip.
            p.Says("Flipped 2 times");
            p.Role(A11yRole.Checkbox, "Enabled").Activate();
            Expect.False(
                p.Role(A11yRole.Switch, "Bluetooth").AccessibleState().IsEnabled,
                "Bluetooth is enabled"
            );
            // GTK's tweak: the state follows a second after the flip.
            if (Application.Toolkit == Toolkit.Gtk)
            {
                p.Role(A11yRole.Switch, "Tweaked").Activate();
                await Page.Until(
                    () => !p.Role(A11yRole.Switch, "Tweaked").AccessibleState().IsChecked,
                    "the tweaked switch to settle off",
                    3000
                );
            }
        }), new("Slider", "Horizontal", async p =>
        {
            // Try it: the value shown follows the slider.
            p.Label("Value").Enter("75");
            p.Says("75");
            p.Role(A11yRole.ComboBox, "Orientation").Enter("Vertical");
            var frame = p.Label("Value").AccessibleState().Frame;
            Expect.True(frame.Height > frame.Width, "the slider stands up");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Value").AccessibleState().IsEnabled, "the slider is enabled");
            // The platform option: a step of 1.
            p.Label("Tweaked").StepUp();
            p.Says("5");
            await Task.CompletedTask;
        }), new("Number input", "Spin boxes", async p =>
        {
            // Try it: the app follows the value, and the range clamps it.
            var value = p.Label("Value");
            value.StepUp();
            p.Says("The app has 11");
            value.Enter("42");
            p.Says("The app has 42");
            p.Label("Maximum").Enter("20");
            p.Says("The app has 20");
            // At its maximum it stops, until it wraps round.
            p.Label("Value").StepUp();
            p.Says("The app has 20");
            p.Role(A11yRole.Switch, "Wraps round").Activate();
            // Assistive technology's step stops at the end on WinUI all the same:
            // only the box's own buttons and arrows wrap.
            if (Application.Toolkit == Toolkit.WinUI)
                p.Label("Value").Enter("0");
            else
                p.Label("Value").StepUp();
            p.Says("The app has 0");
            p.Label("Step").Enter("5");
            p.Label("Value").StepUp();
            p.Says("The app has 5");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Value").AccessibleState().IsEnabled, "Value is enabled");
            p.Label("Tweaked").StepUp();
            p.Says("6");
            await Task.CompletedTask;
        }), new("Colour well", "Colour wells", async p =>
        {
            // Try it: a colour the user picks, and one the app sets.
            p.Label("Colour").Enter("#336699");
            p.Says("#336699");
            p.Says("Picked 1 time(s)");
            p.Button("Purple").Activate();
            p.Says("#6b69d6");
            p.Says("Picked 1 time(s)");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Colour").AccessibleState().IsEnabled, "the well is enabled");
            p.Label("Highlight").Enter("#00ff00");
            p.Says("#00ff00");
            await Task.CompletedTask;
        }), new("Select", "Selects", async p =>
        {
            // Try it: the options come from the text, and the caption says the choice.
            p.Label("Color").Enter("Blue");
            p.Says("Chosen: Blue (option 3)");
            p.Label("Options").Enter("Cat, Dog");
            p.Says("No options");
            p.Label("Color").Enter("Dog");
            p.Says("Chosen: Dog (option 2)");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Color").AccessibleState().IsEnabled, "the select is enabled");
            await Task.CompletedTask;
        }), new("Radio group", "Radio groups", async p =>
        {
            // Try it. A group's options aren't nodes: the query by an option's text
            // finds its group, which chooses it.
            p.Role(A11yRole.RadioButton, "Green").Enter("Green");
            p.Says("Chosen: Green");
            p.Button("Clear").Activate();
            // Another group's option says "None chosen" too: this caption's old text
            // going is what tells.
            Expect.False(p.Has("Chosen: Green"), "Green is still chosen");
            p.Says("None chosen");
            p.Label("Options").Enter("Cat, Dog");
            p.Role(A11yRole.RadioButton, "Dog").Enter("Dog");
            p.Says("Chosen: Dog");
            p.Role(A11yRole.Switch, "Enabled").Activate();
            Expect.False(p.Label("Color").AccessibleState().IsEnabled, "the group is enabled");
            await Task.CompletedTask;
        }), new("Menu button", "Menu buttons", async p =>
        {
            // A machine: its menu changes with its state.
            var actions = p.Role(A11yRole.MenuButton, "Actions");
            actions.ChooseMenuItem("Start");
            p.Says("Windows 98 is running");
            p.Says("Started · speed Normal · sound on");
            actions.ChooseMenuItem("Fast");
            actions.ChooseMenuItem("Sound");
            p.Says("Started · speed Fast · sound off");
            actions.ChooseMenuItem("Reset");
            p.Says("Reset · speed Fast · sound off");
            actions.ChooseMenuItem("Stop");
            p.Says("Windows 98 is off");
            // Built as it opens: the branch chosen decides the menu.
            p.Label("Branch").Enter("release/2.0");
            var flow = p.Role(A11yRole.MenuButton, "Git-Flow");
            flow.ChooseMenuItem("Finish release/2.0");
            p.Says("Finished release/2.0");
            flow.ChooseMenuItem("Start Feature…");
            p.Says("Started a feature");
            await Task.CompletedTask;
        }), new("Split button", "Split buttons", async p =>
        {
            // A rebase: the button applies, its menu commits, skips or aborts.
            p.Button("Continue").Activate();
            p.Says("Applied “Fix a typo”");
            p.Says("Rebasing: commit 3 of 4, “Speed up the lexer”");
            p.Button("Continue").ChooseMenuItem("Abort");
            p.Says("Aborted, and started again at “Fix a typo”");
            p.Window.ByRole(A11yRole.TextField).One().Enter("Fix two typos");
            p.Button("Continue").ChooseMenuItem("Commit to Edit");
            p.Says("Committed “Fix two typos”");
            p.Button("Continue").Activate();
            p.Says("Applied “Speed up the lexer”");
            p.Button("Continue").ChooseMenuItem("Skip");
            p.Says("Skipped “Update the docs”");
            p.Says("The rebase is done");
            Expect.False(p.Button("Continue").AccessibleState().IsEnabled, "Continue is enabled");
            await Task.CompletedTask;
        })];
}
