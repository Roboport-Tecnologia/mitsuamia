namespace Mitsuamia;

/// <summary>
/// The <c>userData</c> this layer gives the C API for posts, timers and requests:
/// numbers from a table, not pointers. The app's one callback is this layer's, so
/// an event the app made through the raw layer with a <c>userData</c> of its own
/// comes here too: a number not in the table isn't this layer's, and is left
/// alone, where decoding it as a handle would read whatever it points at.
/// </summary>
internal static class Tokens
{
    private static readonly Dictionary<nint, object> Issued = [];
    private static long _next;

    /// <summary>A token for <paramref name="target"/>, from any thread.</summary>
    public static nint Issue(object target)
    {
        lock (Issued)
        {
            // Never 0, which is no userData.
            var token = (nint)(++_next);
            Issued[token] = target;
            return token;
        }
    }

    /// <summary>What a token stands for, if it's one of this layer's.</summary>
    public static bool TryFind<T>(nint token, out T target)
        where T : class
    {
        lock (Issued)
        {
            if (Issued.TryGetValue(token, out var found) && found is T t)
            {
                target = t;
                return true;
            }
        }
        target = null!;
        return false;
    }

    /// <summary>What a token stands for, which it no longer does.</summary>
    public static bool TryTake<T>(nint token, out T target)
        where T : class
    {
        lock (Issued)
        {
            if (Issued.TryGetValue(token, out var found) && found is T t)
            {
                Issued.Remove(token);
                target = t;
                return true;
            }
        }
        target = null!;
        return false;
    }

    public static void Release(nint token)
    {
        lock (Issued)
            Issued.Remove(token);
    }
}
