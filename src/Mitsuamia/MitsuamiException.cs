using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// A call mitsuami refused: a programming mistake (a property its kind doesn't
/// take, the wrong thread, a node already destroyed) or something the platform
/// couldn't do. Its message is the library's own, from the debug messenger.
/// </summary>
public sealed class MitsuamiException(Result result, string? function, string? message)
    : Exception($"{function ?? "mitsuami"}: {message ?? result.ToString()} ({result})")
{
    /// <summary>The code the call returned.</summary>
    public Result Result { get; } = result;

    /// <summary>The C function that failed.</summary>
    public string? Function { get; } = function;

    /// <summary>The messenger's id for what went wrong (<c>MIMI-SetTextProperty-kind</c>),
    /// which never changes meaning: what to test for.</summary>
    public string? MessageId { get; init; }

    /// <summary>Throws for a failed result of a <c>Mitsuamia.Interop</c> call, with the
    /// message the library gave for it: for code that mixes the two layers.</summary>
    public static void ThrowIfFailed(MimiResult result, string function) => Check(result, function);

    internal static void Check(MimiResult result, string? caller)
    {
        if (result >= 0)
            return;
        var last = Application.TakeLastError();
        throw new MitsuamiException((Result)result, last?.Function ?? caller, last?.Text)
        {
            MessageId = last?.Id,
        };
    }
}
