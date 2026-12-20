// The sidebar's Images and status. GPU surface isn't in the showcase.

using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

internal static partial class Flows
{
    private static readonly Flow[] ImagesAndStatus = [new("Icon", "Library", async p =>
        {
            // A row's trash button removes it; Add's menu brings one back.
            p.Button("Remove Photos").Activate();
            await Page.Until(() => !p.Has("Photos"), "Photos' row to go");
            p.Role(A11yRole.MenuButton, "Add").ChooseMenuItem("Folder…");
            p.Says("Photos");
            p.Role(A11yRole.MenuButton, "Add").ChooseMenuItem("3dfx");
            Expect.Equal(2, p.Window.ByText("Guest tools (3dfx)").Count);
            // The drives' icons grow with the slider.
            var size = p.Label("Drive icon size");
            size.StepUp();
            Expect.Equal("36", size.AccessibleValueRead());
            // Icons only, off: the row buttons keep their names.
            p.Role(A11yRole.Checkbox, "Icons only").Activate();
            Expect.False(
                p.Role(A11yRole.Checkbox, "Icons only").AccessibleState().IsChecked,
                "Icons only is checked"
            );
            p.Button("Remove Photos").Activate();
            await Page.Until(() => !p.Has("Photos"), "Photos' row to go again");
            // Files dropped from the file manager: the drop reads only their names
            // and whether they're folders, so nothing is made on disk.
            var drop = p.Label("Drop discs");
            drop.DropFiles("/nonexistent/Quake.iso", "/nonexistent/Doom.cue");
            p.Says("Quake");
            p.Says("Doom");
        }), new("Image", "At their own size", p =>
        {
            // Live pixels: the image is drawn again as the slider moves.
            var phase = p.Label("Phase");
            phase.Enter("50");
            Expect.Equal("50", phase.AccessibleValueRead());
            // Try it: the fit is chosen.
            var fit = p.Label("Fit");
            fit.Enter("Stretch");
            Expect.Equal("Stretch", fit.AccessibleValueRead());
            return Task.CompletedTask;
        }), new("Progress", "Values", async p =>
        {
            // Try it: the slider sets the value, and the label says it.
            p.Says("Value (40%)");
            p.Label("Value").Enter("70");
            p.Says("Value (70%)");
            // Indeterminate, and back.
            var indeterminate = p.Role(A11yRole.Switch, "Indeterminate");
            indeterminate.Activate();
            Expect.True(indeterminate.AccessibleState().IsChecked, "Indeterminate is on");
            indeterminate.Activate();
            // The pretend download connects for a second, then runs in two; its
            // controls wait for it.
            p.Button("Download").Activate();
            Expect.False(p.Button("Download").AccessibleState().IsEnabled, "Download is enabled");
            await p.Shows("Value (100%)", 5000);
            await Page.Until(
                () => p.Button("Download").AccessibleState().IsEnabled,
                "Download to be enabled again"
            );
        }), new("Spinner", "States", async p =>
        {
            // Try it: the switch stops and starts it.
            p.Says("Loading photos…");
            var running = p.Role(A11yRole.Switch, "Running");
            running.Activate();
            p.Says("Photos loaded");
            running.Activate();
            p.Says("Loading photos…");
            running.Activate();
            // The pretend load runs for two seconds.
            p.Button("Load for two seconds").Activate();
            p.Says("Loading photos…");
            Expect.False(running.AccessibleState().IsEnabled, "Running is enabled while loading");
            await p.Shows("Photos loaded", 5000);
        })];
}
