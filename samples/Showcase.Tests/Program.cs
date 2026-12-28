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
// tests/run.sh and tests/run.ps1 run it, on Linux without a window on the
// desktop. The session is in English (LANG=C.UTF-8 on Linux): the Languages
// page's flow starts from it.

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

// Whether every flow ran: an app that ends midway (its window closed, an Exit)
// leaves the rest unrun, which isn't a pass.
var finished = false;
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
        string? failure = null;
        try
        {
            var page = await Page.Open(shell, flow.Page, flow.Heading);
            await flow.Run(page);
        }
        catch (Exception e)
        {
            failure = e.ToString();
        }
        // A request nobody answered or a window left open is something the flow
        // didn't expect. Both go either way: the next flow mustn't find them.
        var left = TakeLeft(shell);
        if (left.Count > 0)
            failure ??= $"it left behind {string.Join(", ", left)}";
        if (failure is null)
        {
            passed++;
            Console.WriteLine($"ok    {flow.Page}");
        }
        else
        {
            failed++;
            Console.WriteLine($"FAIL  {flow.Page}: {failure}");
        }
    }
    finished = true;
    Application.Exit();
});
if (!finished)
{
    failed++;
    Console.WriteLine("FAIL  the app ended before every flow ran");
}
Console.WriteLine($"{passed} pages passed, {failed} failed");
return failed == 0 && passed > 0 ? 0 : 1;

// What a flow left: the requests waiting, taken, and the windows but the
// showcase's, closed.
List<string> TakeLeft(Shell shell)
{
    var left = new List<string>();
    // The platform's own services hold no requests.
    if (!platformMenus)
        foreach (var kind in Enum.GetValues<ScriptedRequestKindROP>())
            while (Driver.TakeRequest(kind) is { } request)
                left.Add(request.ToString());
    foreach (var window in Driver.Windows().Where(w => w != shell.Window))
    {
        left.Add($"the window \"{window.AccessibleNameRead()}\"");
        window.Close();
    }
    return left;
}
