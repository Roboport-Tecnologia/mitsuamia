using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>A timer on the app's loop, from <see cref="Application.After"/> and
/// <see cref="Application.Every"/>: disposing it stops it.</summary>
internal sealed unsafe class Timer : IDisposable
{
    private readonly Action _action;
    private readonly bool _repeating;
    private GCHandle _self;
    private MimiTimer _timer;

    public Timer(TimeSpan interval, bool repeating, Action action)
    {
        Application.VerifyAccess();
        _action = action;
        _repeating = repeating;
        _self = GCHandle.Alloc(this);
        var info = new MimiTimerCreateInfo
        {
            flags = repeating ? MimiTimerCreateFlags.MIMI_TIMER_CREATE_REPEAT_BIT : 0,
            intervalMilliseconds = (uint)
                Math.Clamp(interval.TotalMilliseconds, repeating ? 1 : 0, uint.MaxValue),
            userData = (void*)GCHandle.ToIntPtr(_self),
        };
        MimiTimer timer;
        var result = Mimi.mimiCreateTimer(Application.Instance, &info, &timer);
        if (result < 0)
            _self.Free();
        MitsuamiException.Check(result, "mimiCreateTimer");
        _timer = timer;
    }

    internal static void Fired(MimiEventDataTimerFired* e)
    {
        if (e->userData is null || GCHandle.FromIntPtr((nint)e->userData).Target is not Timer timer)
            return;
        // A one-shot timer stops once it has fired, but stays the app's until
        // it's destroyed.
        if (!timer._repeating)
            timer.Dispose();
        timer._action();
    }

    /// <summary>Stops it: from any thread, as an <see cref="IDisposable"/> may be.</summary>
    public void Dispose()
    {
        if (_timer.IsNull)
            return;
        // Stopped on the app's thread; if the app has ended, its timers went
        // with it and fire no more.
        if (!Application.IsUiThread)
        {
            if (!Application.TryPost(Dispose))
                Forget();
            return;
        }
        // On the app's thread, a refusal means it's gone already: the run's
        // end stops every timer before the last events, which may dispose it.
        // Either way nothing fires for it any more, so its handle goes.
        Mimi.mimiDestroyTimer(_timer);
        Forget();
    }

    private void Forget()
    {
        _timer = default;
        if (_self.IsAllocated)
            _self.Free();
    }
}
