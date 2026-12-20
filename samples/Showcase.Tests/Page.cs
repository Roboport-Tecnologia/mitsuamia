using System.Runtime.CompilerServices;
using Mitsuamia;
using Mitsuamia.Testing;

namespace Showcase.Tests;

/// <summary>A page's flow: the sidebar item that opens it, the heading that says
/// it's shown, and what the user does there.</summary>
internal sealed record Flow(string Page, string Heading, Func<Page, Task> Run);

/// <summary>The page shown, as the user finds things on it: by role and name, by
/// label, by text.</summary>
internal sealed class Page(Shell shell)
{
    public Shell Shell { get; } = shell;

    public Window Window => Shell.Window;

    /// <summary>Chooses the page in the sidebar, as the user clicks it, and waits
    /// until its first heading shows: the page is built a turn after the
    /// choice.</summary>
    public static async Task<Page> Open(Shell shell, string title, string heading)
    {
        var page = new Page(shell);
        // A sidebar's items aren't nodes: the query finds the sidebar, which
        // chooses one by its text.
        shell.Window.ByRole(A11yRole.ListItem, title).One().Enter(title);
        await page.Shows(heading);
        return page;
    }

    public Node Button(string name) => Window.ByRole(A11yRole.Button, name).One();

    public Node Role(A11yRole role, string name) => Window.ByRole(role, name).One();

    public Node Label(string label) => Window.ByLabel(label).One();

    public Node Text(string text) => Window.ByText(text).One();

    /// <summary>The <paramref name="index"/>th node a query finds, in reading order:
    /// for controls a page repeats under one name.</summary>
    public static Node Nth(IReadOnlyList<Node> found, int index) =>
        index < found.Count
            ? found[index]
            : throw new InvalidOperationException($"{found.Count} nodes found, not {index + 1}.");

    /// <summary>Whether a text is on the page now.</summary>
    public bool Has(string text) => Window.ByText(text).Count > 0;

    /// <summary>Fails unless a text is on the page now: what the page said back.</summary>
    public void Says(string text, [CallerArgumentExpression(nameof(text))] string? what = null)
    {
        if (!Has(text))
            throw new ExpectationException($"the page doesn't say {what}");
    }

    /// <summary>Waits for a text the page shows later: after a turn, a timer, or a
    /// row the platform builds as it shows it.</summary>
    public Task Shows(string text, int ms = 2000) =>
        Until(() => Has(text), $"the page to show \"{text}\"", ms);

    /// <summary>Waits until a condition holds, polling between turns.</summary>
    public static async Task Until(Func<bool> condition, string what, int ms = 2000)
    {
        for (var waited = 0; !condition(); waited += 10)
        {
            if (waited >= ms)
                throw new ExpectationException($"timed out waiting for {what}");
            await Task.Delay(10);
        }
    }
}

internal sealed class ExpectationException(string message) : Exception(message);

internal static class Expect
{
    public static void True(bool condition, string what)
    {
        if (!condition)
            throw new ExpectationException($"expected: {what}");
    }

    public static void False(bool condition, string what) => True(!condition, $"not {what}");

    public static void Equal<T>(
        T expected,
        T actual,
        [CallerArgumentExpression(nameof(actual))] string? what = null
    )
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new ExpectationException($"{what}: expected {expected}, got {actual}");
    }

    public static void Equal<T>(
        IReadOnlyList<T> expected,
        IReadOnlyList<T> actual,
        [CallerArgumentExpression(nameof(actual))] string? what = null
    )
    {
        if (!expected.SequenceEqual(actual))
            throw new ExpectationException(
                $"{what}: expected [{string.Join(", ", expected)}], got [{string.Join(", ", actual)}]"
            );
    }

    public static T Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
        }
        catch (T e)
        {
            return e;
        }
        throw new ExpectationException($"expected {typeof(T).Name}");
    }
}
