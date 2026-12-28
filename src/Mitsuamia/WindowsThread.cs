using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;

namespace Mitsuamia;

/// <summary>
/// The thread apps run on where Windows' <c>Main</c> is multithreaded: a
/// single-threaded apartment that lives as long as the process. XAML starts once a
/// process and stays on the thread it started on, so an app run after another ended
/// needs the same one.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsThread
{
    private static readonly BlockingCollection<Action> Work = [];

    static WindowsThread()
    {
        // In the background: waiting for another app doesn't keep the process.
        var thread = new Thread(() =>
        {
            foreach (var work in Work.GetConsumingEnumerable())
                work();
        })
        {
            IsBackground = true,
            Name = "Mitsuamia",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Runs <paramref name="action"/> there and waits for it to end: what it
    /// throws is thrown here.</summary>
    public static void Run(Action action)
    {
        ExceptionDispatchInfo? error = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                error = ExceptionDispatchInfo.Capture(e);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        error?.Throw();
    }
}
