// The showcase driven as its user drives it: each page opened from the sidebar,
// its controls used through the platform's accessibility and input
// (Mitsuamia.Testing's Driver), and what the page says back read as a screen
// reader reads it. A page's flow is what a user can do there without leaving
// the app: no file dialog, no other app, no file of the user's touched.
//
//   SHOWCASE_FLOW=<title>[,<title>…]   those pages' flows alone
//
// tests/run.sh runs it on a private Broadway display, so nothing opens on the
// desktop, in English (LANG=C.UTF-8): the Languages page's flow starts from it.

using Mitsuamia;
using Showcase;
using Showcase.Tests;

var only = (Environment.GetEnvironmentVariable("SHOWCASE_FLOW") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .ToHashSet();
var (passed, failed) = (0, 0);
var options = new ApplicationOptions
{
    Id = "br.com.roboport.mitsuami.CsShowcase.Tests",
    Name = "mitsuami C# showcase's tests",
    // The showcase's (every extension the library has), the testing one among them.
    Extensions = [.. Application.Extensions.Select(x => x.Name)],
};
Application.Run(options, async () =>
{
    var shell = new Shell();
    foreach (var flow in Flows.All)
    {
        if (only.Count > 0 && !only.Contains(flow.Page))
            continue;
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
