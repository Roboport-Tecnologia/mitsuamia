using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>
/// One-shot requests as tasks. Each call that asks takes a <c>userData</c> and gives a
/// <c>MimiRequest</c>; exactly one answer comes, which <c>mimiGetEventRequest</c> finds
/// whatever its type, so a request is a <see cref="TaskCompletionSource{T}"/> kept in
/// a token (<see cref="Tokens"/>) until then. Cancelling its token cancels the request
/// (<c>mimiCancelRequest</c>): what it shows is taken down, and the task is cancelled.
/// </summary>
/// <remarks>
/// Public for code that mixes the two layers: a request an extension makes, called
/// through the app's own bindings for it (mitsuamia-gen), is a task as this layer's
/// are. <see cref="Start{T}"/> passes the <c>userData</c> and <c>request</c> to give
/// the call, and reads the answer's event when it comes.
/// </remarks>
public static unsafe class Requests
{
    /// <summary>Makes the request: the call, given the <c>userData</c> and the
    /// <c>request</c> to write the handle to.</summary>
    public unsafe delegate MimiResult Ask(void* userData, MimiRequest* request);

    /// <summary>Reads what an answer's event says: valid only while it runs.</summary>
    public unsafe delegate T Read<T>(MimiEventDataBaseHeader* e);

    private abstract class Pending
    {
        public nint Self;
        public MimiRequest Request;
        public CancellationTokenRegistration Registration;
        public abstract void Answer(MimiEventDataRequestHeader* header, MimiEventDataBaseHeader* e);
        public abstract void Abandon();
    }

    private sealed class Pending<T>(
        Read<T> read,
        Func<T>? cancelled,
        Read<string?>? failure,
        CancellationToken token
    ) : Pending
    {
        public readonly TaskCompletionSource<T> Completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        public override void Answer(MimiEventDataRequestHeader* header, MimiEventDataBaseHeader* e)
        {
            // Reading the answer may throw (the app's own read): the task fails
            // with it, rather than waiting for an answer that came.
            try
            {
                Settle(header, e);
            }
            catch (Exception ex)
            {
                Completion.TrySetException(ex);
            }
        }

        private void Settle(MimiEventDataRequestHeader* header, MimiEventDataBaseHeader* e)
        {
            switch (header->outcome)
            {
                case MimiRequestOutcome.MIMI_REQUEST_OUTCOME_COMPLETED:
                    Completion.TrySetResult(read(e));
                    break;
                case MimiRequestOutcome.MIMI_REQUEST_OUTCOME_CANCELLED
                    when token.IsCancellationRequested || cancelled is null:
                    Completion.TrySetCanceled(token);
                    break;
                case MimiRequestOutcome.MIMI_REQUEST_OUTCOME_CANCELLED:
                    // The user's cancel, a dialog's Cancel: an answer, not an error.
                    Completion.TrySetResult(cancelled!());
                    break;
                case MimiRequestOutcome.MIMI_REQUEST_OUTCOME_UNAVAILABLE:
                    Completion.TrySetException(
                        new PlatformNotSupportedException("The platform can't do this here.")
                    );
                    break;
                default:
                    var message = failure?.Invoke(e)
                        ?? (
                            e->type == MimiStructureType.MIMI_TYPE_EVENT_DATA_REQUEST_FINISHED
                                ? Utf8.Read(((MimiEventDataRequestFinished*)e)->message)
                                : "The request failed."
                        );
                    Completion.TrySetException(new IOException(message));
                    break;
            }
        }

        public override void Abandon() => Completion.TrySetCanceled();
    }

    private static readonly HashSet<Pending> Waiting = [];

    /// <summary>
    /// Asks, and gives the task its answer completes: <paramref name="read"/>'s value
    /// when it's <c>COMPLETED</c>. <paramref name="cancelled"/> is the result when the
    /// user cancels; without it, cancelling cancels the task. A <c>FAILED</c> answer
    /// fails it with an <see cref="IOException"/>, whose message
    /// <paramref name="failure"/> reads from the answer, if it carries one.
    /// </summary>
    public static Task<T> Start<T>(
        Ask ask,
        Read<T> read,
        Func<T>? cancelled = null,
        Read<string?>? failure = null,
        CancellationToken token = default
    )
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(read);
        Application.VerifyAccess();
        token.ThrowIfCancellationRequested();
        var pending = new Pending<T>(read, cancelled, failure, token);
        pending.Self = Tokens.Issue(pending);
        MimiRequest request;
        MimiResult result;
        try
        {
            result = ask((void*)pending.Self, &request);
        }
        catch
        {
            // Before the library had it (a path with a NUL): it isn't waiting.
            Tokens.Release(pending.Self);
            throw;
        }
        if (result < 0)
        {
            Tokens.Release(pending.Self);
            MitsuamiException.Check(result, ask.Method.Name);
        }
        pending.Request = request;
        Waiting.Add(pending);
        if (token.CanBeCanceled)
            // Once the app has ended there's nothing to cancel: it cancelled them.
            pending.Registration = token.Register(() =>
                Application.TryPost(() =>
                {
                    // Its answer, cancelled, still comes, and ends it.
                    if (Waiting.Contains(pending))
                        Mimi.mimiCancelRequest(pending.Request);
                })
            );
        return pending.Completion.Task;
    }

    /// <summary>A request's answer, from the instance's callback.</summary>
    internal static void Answer(MimiEventDataRequestHeader* header, MimiEventDataBaseHeader* e)
    {
        // Not this layer's: a request the app made through the raw layer.
        if (!Tokens.TryTake((nint)header->userData, out Pending pending))
            return;
        Waiting.Remove(pending);
        pending.Registration.Dispose();
        pending.Answer(header, e);
    }

    /// <summary>The app ended: what still waits is cancelled. The library answers
    /// each first, so this only catches what it couldn't.</summary>
    internal static void CancelAll()
    {
        foreach (var pending in Waiting.ToArray())
        {
            pending.Registration.Dispose();
            Tokens.Release(pending.Self);
            pending.Abandon();
        }
        Waiting.Clear();
    }
}

/// <summary>A button of an alert; a string is a plain one.</summary>
public sealed record AlertButton(string Title, bool IsDestructive = false)
{
    public static implicit operator AlertButton(string title) => new(title);
}

/// <summary>A kind of file an open or save dialog offers: its name and extensions
/// (without the dot).</summary>
public sealed record FileFilter(string Name, params IReadOnlyList<string> Extensions);

/// <summary>The platform's dialogs, as tasks. Given a window, a dialog is that
/// window's (a sheet on macOS); without one, the app's.</summary>
public static unsafe class Dialogs
{
    /// <summary>Shows an alert, and gives the index of the button the user chose.
    /// Without buttons it has the platform's OK.</summary>
    public static Task<int> AlertAsync(
        string title,
        string? message = null,
        AlertStyle style = AlertStyle.Info,
        IReadOnlyList<AlertButton>? buttons = null,
        Window? owner = null,
        CancellationToken token = default
    )
    {
        buttons ??= [];
        return Requests.Start(
            (userData, request) =>
            {
                using var arena = new Arena();
                var native = arena.Array<MimiAlertButton>(buttons.Count);
                for (var i = 0; i < buttons.Count; i++)
                    native[i] = new MimiAlertButton
                    {
                        title = arena.String(buttons[i].Title),
                        destructive = buttons[i].IsDestructive,
                    };
                var info = new MimiAlertInfo
                {
                    window = owner?.Handle ?? default,
                    userData = userData,
                    title = arena.String(title),
                    message = arena.String(message),
                    style = (MimiAlertStyle)style,
                    buttonCount = (uint)buttons.Count,
                    buttons = native,
                };
                return Mimi.mimiShowAlert(Application.Instance, &info, request);
            },
            e => (int)((MimiEventDataAlertAnswered*)e)->buttonIndex,
            token: token
        );
    }

    /// <summary>Asks for a file to open; null if the user cancelled.</summary>
    public static Task<string?> OpenFileAsync(
        string? title = null,
        IReadOnlyList<FileFilter>? filters = null,
        string? startFolder = null,
        Window? owner = null,
        CancellationToken token = default
    ) => First.Of(Open(OpenFileDialogFlags.None, title, filters, startFolder, owner, token));

    /// <summary>Asks for files to open; none if the user cancelled.</summary>
    public static Task<IReadOnlyList<string>> OpenFilesAsync(
        string? title = null,
        IReadOnlyList<FileFilter>? filters = null,
        string? startFolder = null,
        Window? owner = null,
        CancellationToken token = default
    ) => Open(OpenFileDialogFlags.Multiple, title, filters, startFolder, owner, token);

    /// <summary>Asks for a folder; null if the user cancelled.</summary>
    public static Task<string?> OpenFolderAsync(
        string? title = null,
        string? startFolder = null,
        Window? owner = null,
        CancellationToken token = default
    ) => First.Of(Open(OpenFileDialogFlags.Folders, title, null, startFolder, owner, token));

    private static Task<IReadOnlyList<string>> Open(
        OpenFileDialogFlags flags,
        string? title,
        IReadOnlyList<FileFilter>? filters,
        string? startFolder,
        Window? owner,
        CancellationToken token
    ) =>
        Requests.Start<IReadOnlyList<string>>(
            (userData, request) =>
            {
                using var arena = new Arena();
                var info = new MimiOpenFileDialogInfo
                {
                    window = owner?.Handle ?? default,
                    userData = userData,
                    flags = (MimiOpenFileDialogFlags)flags,
                    title = arena.String(title),
                    startFolder = arena.Path(startFolder),
                };
                info.filters = Filters(arena, filters, out info.filterCount);
                return Mimi.mimiShowOpenFileDialog(Application.Instance, &info, request);
            },
            Paths,
            cancelled: static () => [],
            token: token
        );

    /// <summary>Asks where to save; null if the user cancelled.</summary>
    public static Task<string?> SaveFileAsync(
        string? title = null,
        string? name = null,
        IReadOnlyList<FileFilter>? filters = null,
        string? startFolder = null,
        Window? owner = null,
        CancellationToken token = default
    ) =>
        Requests.Start<string?>(
            (userData, request) =>
            {
                using var arena = new Arena();
                var info = new MimiSaveFileDialogInfo
                {
                    window = owner?.Handle ?? default,
                    userData = userData,
                    title = arena.String(title),
                    name = arena.String(name),
                    startFolder = arena.Path(startFolder),
                };
                info.filters = Filters(arena, filters, out info.filterCount);
                return Mimi.mimiShowSaveFileDialog(Application.Instance, &info, request);
            },
            e => Paths(e) is [var path, ..] ? path : null,
            cancelled: static () => null,
            token: token
        );

    private static IReadOnlyList<string> Paths(MimiEventDataBaseHeader* e)
    {
        var answer = (MimiEventDataFileDialogAnswered*)e;
        return Utf8.ReadPaths(answer->paths, answer->pathCount);
    }

    private static MimiFileFilter* Filters(
        Arena arena,
        IReadOnlyList<FileFilter>? filters,
        out uint count
    )
    {
        count = (uint)(filters?.Count ?? 0);
        if (filters is null)
            return null;
        var native = arena.Array<MimiFileFilter>(filters.Count);
        for (var i = 0; i < filters.Count; i++)
            native[i] = new MimiFileFilter
            {
                name = arena.String(filters[i].Name),
                extensions = arena.Strings(filters[i].Extensions, out var extensionCount),
                extensionCount = extensionCount,
            };
        return native;
    }

    /// <summary>Shows a fatal error in the platform's way, with no app running: for
    /// what keeps it from starting.</summary>
    public static void ShowFatalError(string title, string message)
    {
        fixed (byte* t = Utf8.Bytes(title))
        fixed (byte* m = Utf8.Bytes(message))
            Mimi.mimiShowFatalError(t, m);
    }
}

/// <summary>The system's clipboard.</summary>
public static unsafe class Clipboard
{
    /// <summary>Puts text on the clipboard: done once it's there, failed (an
    /// <see cref="IOException"/>) with why not, for the app to tell the user as it
    /// tells of any copy that failed.</summary>
    public static Task SetTextAsync(string text, CancellationToken token = default)
    {
        var bytes = Utf8.Bytes(text);
        return Requests.Start(
            (userData, request) =>
            {
                fixed (byte* t = bytes)
                    return Mimi.mimiSetClipboardText(Application.Instance, t, userData, request);
            },
            static _ => true,
            token: token
        );
    }

    /// <summary>The clipboard's text; empty if it has none.</summary>
    public static Task<string> GetTextAsync(CancellationToken token = default) =>
        Requests.Start(
            (userData, request) =>
                Mimi.mimiRequestClipboardText(Application.Instance, userData, request),
            e => Utf8.Read(((MimiEventDataClipboardTextReceived*)e)->text),
            token: token
        );
}

/// <summary>Opening files and links in other apps, and the trash.</summary>
public static unsafe class Launcher
{
    /// <summary>Opens a file or folder in the app the platform opens it with.</summary>
    public static Task OpenAsync(
        string path,
        Window? owner = null,
        CancellationToken token = default
    ) => Launch(MimiLaunchTarget.MIMI_LAUNCH_TARGET_PATH, path, owner, token);

    /// <summary>Opens a link in the user's browser, or the app for its scheme.</summary>
    public static Task OpenAsync(
        Uri uri,
        Window? owner = null,
        CancellationToken token = default
    ) =>
        // As given, escapes and all: ToString() unescapes it, a different address.
        Launch(
            MimiLaunchTarget.MIMI_LAUNCH_TARGET_URL,
            uri.IsAbsoluteUri ? uri.AbsoluteUri : uri.OriginalString,
            owner,
            token
        );

    private static Task<bool> Launch(
        MimiLaunchTarget target,
        string what,
        Window? owner,
        CancellationToken token
    ) =>
        Requests.Start(
            (userData, request) =>
            {
                // A path in the platform's encoding; a link is text.
                fixed (
                    byte* t =
                        target == MimiLaunchTarget.MIMI_LAUNCH_TARGET_PATH
                            ? Utf8.PathBytes(what)
                            : Utf8.Bytes(what)
                )
                {
                    var info = new MimiLaunchInfo
                    {
                        window = owner?.Handle ?? default,
                        userData = userData,
                        targetType = target,
                        target = t,
                    };
                    return Mimi.mimiLaunch(Application.Instance, &info, request);
                }
            },
            static _ => true,
            token: token
        );

    /// <summary>Moves files and folders to the trash.</summary>
    public static Task MoveToTrashAsync(
        IReadOnlyList<string> paths,
        Window? owner = null,
        CancellationToken token = default
    ) =>
        Requests.Start(
            (userData, request) =>
            {
                using var arena = new Arena();
                var info = new MimiTrashInfo
                {
                    window = owner?.Handle ?? default,
                    userData = userData,
                    paths = arena.Paths(paths, out var pathCount),
                    pathCount = pathCount,
                };
                return Mimi.mimiMoveToTrash(Application.Instance, &info, request);
            },
            static _ => true,
            token: token
        );
}

/// <summary>The platform's notifications. Clicking one raises
/// <see cref="Application.NotificationActivated"/> with its id.</summary>
public static unsafe class Notifications
{
    /// <summary>Shows a notification; one with the same id replaces it.</summary>
    public static Task ShowAsync(
        string id,
        string title,
        string? body = null,
        CancellationToken token = default
    ) =>
        Requests.Start(
            (userData, request) =>
            {
                using var arena = new Arena();
                var info = new MimiNotificationInfo
                {
                    userData = userData,
                    id = arena.String(id),
                    title = arena.String(title),
                    body = arena.String(body),
                };
                return Mimi.mimiShowNotification(Application.Instance, &info, request);
            },
            static _ => true,
            token: token
        );

    /// <summary>Takes a notification away.</summary>
    public static void Withdraw(string id)
    {
        Application.VerifyAccess();
        fixed (byte* i = Utf8.Bytes(id))
            MitsuamiException.Check(
                Mimi.mimiWithdrawNotification(Application.Instance, i),
                "mimiWithdrawNotification"
            );
    }
}

/// <summary>A dialog's one path, out of its list (outside an unsafe class, to await).</summary>
internal static class First
{
    public static async Task<string?> Of(Task<IReadOnlyList<string>> paths) =>
        await paths is [var first, ..] ? first : null;
}
