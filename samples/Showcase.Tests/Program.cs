// The showcase driven as its user drives it: each page opened from the sidebar,
// its controls used through the platform's accessibility and input
// (Mitsuamia.Testing's Driver), and what the page says back read as a screen
// reader reads it. The platform's services are the testing extension's scripted
// ones: a dialog, an alert, the trash or another app is a request the flow
// answers, as the user or the platform would, so nothing leaves the app.
//
//   SHOWCASE_FLOW=<title>[,<title>…]   those pages' flows alone
//   SHOWCASE_SKIP=<title>[,<title>…]   all flows but those
//   SHOWCASE_MENUS=platform            the shortcuts' flows, on the platform's
//                                      menus, which take keys the scripted
//                                      ones don't
//
// tests/run.sh runs it on a private Broadway display, so nothing opens on the
// desktop, in English (LANG=C.UTF-8): the Languages page's flow starts from it.

using Mitsuamia;
using Mitsuamia.Testing;
using Showcase;
using Showcase.Tests;

var only = (Environment.GetEnvironmentVariable("SHOWCASE_FLOW") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .ToHashSet();
var skip = (Environment.GetEnvironmentVariable("SHOWCASE_SKIP") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .ToHashSet();
var platformMenus = Environment.GetEnvironmentVariable("SHOWCASE_MENUS") == "platform";
var (passed, failed) = (0, 0);
var options = new ApplicationOptions
{
    Id = "br.com.roboport.mitsuami.CsShowcase.Tests",
    Name = "mitsuami C# showcase's tests",
    // The showcase's (every extension the library has), the testing one among them.
    Extensions = [.. Application.Extensions.Select(x => x.Name)],
    // No real dialog, clipboard, trash, launch, notification, menu bar or tray: what
    // a page asks of them waits for its flow's answer.
    Created = platformMenus ? null : _ => Driver.UseScriptedServices(),
};
Application.Run(options, async () =>
{
    var shell = new Shell();
    foreach (var flow in platformMenus ? Flows.OnPlatformMenus : Flows.All)
    {
        if (only.Count > 0 && !only.Contains(flow.Page) || skip.Contains(flow.Page))
        {
            if (skip.Contains(flow.Page))
                Console.WriteLine($"skip  {flow.Page}");
            continue;
        }
        try
        {
            var page = await Page.Open(shell, flow.Page, flow.Heading);
            await flow.Run(page);
            passed++;
            Console.WriteLine($"ok    {flow.Page}");
        }
        catch (Exception e)
        {
            failed++;
            Console.WriteLine($"FAIL  {flow.Page}: {e}");
        }
    }
    Application.Exit();
});
Console.WriteLine($"{passed} pages passed, {failed} failed");
return failed == 0 && passed > 0 ? 0 : 1;
