using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>How the app starts: <see cref="Application.Run(ApplicationOptions, Action)"/>.</summary>
public sealed record ApplicationOptions
{
    /// <summary>The app's id, reverse-DNS: <c>com.example.Counter</c>.</summary>
    public required string Id { get; init; }

    /// <summary>The name the platform shows.</summary>
    public required string Name { get; init; }

    /// <summary>An icon from the platform's own set, or the app's installed icon's name.</summary>
    public string? IconName { get; init; }

    /// <summary>An icon file, where the platform takes one.</summary>
    public string? IconFile { get; init; }

    public InstanceCreateFlags Flags { get; init; }

    /// <summary>The toolkits the app may run on, where the library has more than one
    /// (GTK or Kirigami, WinUI or Win32): it chooses among these, and starting fails if
    /// none can run here. None: any. <c>WinUI</c> alone on a library with Win32 too is
    /// "WinUI or fail". A platform's only toolkit must be among them.</summary>
    public ToolkitFlags Toolkits { get; init; }

    /// <summary>Extensions to enable (<c>MIMI_ROP_extras</c>…): starting fails if the
    /// library lacks one. <see cref="Application.Extensions"/> lists what it has.</summary>
    public IReadOnlyList<string> Extensions { get; init; } = [];

    /// <summary>Runs once the instance is made, its extensions' functions loaded, and
    /// before its loop starts: for what an extension takes only then (WinUI's menu bar
    /// place, <c>mimiSetMenuBarPlaceROP</c>). No node can be made yet.</summary>
    public Action<MimiInstance>? Created { get; init; }

    /// <summary>What the library's messages go to <see cref="Application.Message"/> at;
    /// errors always do, and become each failed call's exception's message.</summary>
    public DebugMessageSeverityFlags MessageSeverities { get; init; } =
        DebugMessageSeverityFlags.Warning | DebugMessageSeverityFlags.Error;
}

/// <summary>A message from the library: why a call failed, or a warning.</summary>
public sealed record DebugMessage(
    DebugMessageSeverityFlags Severity,
    string Id,
    string Function,
    string Text,
    Result Result,
    Node? Node
)
{
    public override string ToString() => $"mitsuami: {Function}: {Text}";
}

/// <summary>The platform's metrics (<see cref="Application.Metrics"/>): pixels to the
/// point, each text style's size in points, the user's appearance settings, each
/// <see cref="Spacing"/> in points, and how far its tabs, groups and text areas inset
/// their content, all as the platform draws them.</summary>
public sealed record PlatformMetrics(
    float ScaleFactor,
    float BodySize,
    float LargeTitleSize,
    float TitleSize,
    float HeadlineSize,
    float CalloutSize,
    float CaptionSize,
    float MonospaceSize,
    bool DarkMode,
    bool HighContrast,
    bool ReducedMotion,
    float SpacingXs,
    float SpacingSm,
    float SpacingMd,
    float SpacingLg,
    float SpacingXl,
    float SpacingIndent,
    Edges TabInsets,
    Edges GroupInsets,
    Edges TitledGroupInsets,
    Edges TextAreaInsets,
    float SplitDivider
);

/// <summary>
/// The app: one per process. <see cref="Run(string, string, Action)"/> gives it the
/// main thread (macOS needs it) until its last window closes, and calls
/// <c>ready</c> there to make the windows. Everything on mitsuami happens on that
/// thread; <c>await</c> comes back to it, and <see cref="Post(Action)"/> gets there from any
/// other.
/// </summary>
public static unsafe class Application
{
    private static Action? _ready;
    private static Thread? _thread;
    private static ExceptionDispatchInfo? _fatal;

    /// <summary>Whether an app runs on <see cref="WindowsThread"/>, or is about to.</summary>
    private static bool _onWindowsThread;

    [ThreadStatic]
    private static DebugMessage? _lastError;

    /// <summary>The C API's instance, for <c>Mitsuamia.Interop</c> calls.</summary>
    public static MimiInstance Instance { get; private set; }

    /// <summary>Whether this is the app's thread, where every node is used.</summary>
    public static bool IsUiThread => _thread is not null && Thread.CurrentThread == _thread;

    /// <summary>The library's warnings (and errors, which also throw). Called on the
    /// thread the call was made on; it must not call mitsuami. Without a handler
    /// they're written to standard error.</summary>
    public static event Action<DebugMessage>? Message;

    /// <summary>Exceptions thrown by handlers, which can't unwind into the
    /// platform's loop. Without a handler, the first ends the app and
    /// <see cref="Run(ApplicationOptions, Action)"/> throws it.</summary>
    public static event Action<Exception>? UnhandledException;

    /// <summary>The app was opened again while running (a second launch, the Dock's
    /// icon): with the arguments and files it was opened with, and the folder the
    /// launch started in, which relative ones are from (null where the platform
    /// doesn't say).</summary>
    public static event Action<IReadOnlyList<string>, IReadOnlyList<string>, string?>? Reopened;

    /// <summary>The user clicked a notification the app showed: its id.</summary>
    public static event Action<string>? NotificationActivated;

    /// <summary>The app's language changed: retranslate what's shown.</summary>
    public static event Action<string>? LanguageChanged;

    /// <summary>Runs the app until its last window closes or <see cref="Exit"/>.</summary>
    public static void Run(string id, string name, Action ready) =>
        Run(new ApplicationOptions { Id = id, Name = name }, ready);

    /// <summary>Runs the app until its last window closes or <see cref="Exit"/>.</summary>
    public static void Run(ApplicationOptions options, Action ready)
    {
        // WinUI needs a single-threaded apartment, and .NET starts Main in a
        // multithreaded one unless it's marked [STAThread], which top-level
        // statements can't be. Windows doesn't need the main thread, so the
        // loop gets a thread of its own there, the same for every app the
        // process runs: XAML starts once a process, on one thread.
        if (
            OperatingSystem.IsWindows()
            && Thread.CurrentThread.GetApartmentState() != ApartmentState.STA
        )
        {
            // Queued behind an app that runs, it would wait for that one's end.
            if (Interlocked.Exchange(ref _onWindowsThread, true))
                throw AlreadyRunning();
            try
            {
                WindowsThread.Run(() => Run(options, ready));
            }
            finally
            {
                Volatile.Write(ref _onWindowsThread, false);
            }
            return;
        }

        if (!Instance.IsNull)
            throw AlreadyRunning();
        _ready = ready;
        _thread = Thread.CurrentThread;
        _fatal = null;
        using var arena = new Arena();
        var messenger = new MimiDebugMessengerCreateInfo
        {
            messageSeverities = (MimiDebugMessageSeverityFlags)(
                options.MessageSeverities | DebugMessageSeverityFlags.Error
            ),
            pfnUserCallback = &OnMessage,
        };
        var toolkits = new MimiToolkitSelectionInfo
        {
            next = &messenger,
            allowedToolkits = (MimiToolkitFlags)options.Toolkits,
        };
        var info = new MimiInstanceCreateInfo
        {
            next = &toolkits,
            flags = (MimiInstanceCreateFlags)options.Flags,
            applicationInfo = new MimiApplicationInfo
            {
                id = arena.String(options.Id),
                name = arena.String(options.Name),
                apiVersion = Mimi.MIMI_CURRENT_API_VERSION,
            },
            iconName = arena.String(options.IconName),
            iconFile = arena.Path(options.IconFile),
            enabledExtensionNames = arena.Strings(options.Extensions, out var extensionCount),
            enabledExtensionCount = extensionCount,
            pfnEventCallback = &OnEvent,
        };
        MimiInstance instance;
        MitsuamiException.Check(Mimi.mimiCreateInstance(&info, &instance), "mimiCreateInstance");
        Instance = instance;
        Mimi.LoadInstanceFunctions(instance);
        try
        {
            options.Created?.Invoke(instance);
        }
        catch
        {
            Mimi.mimiDestroyInstance(instance);
            Mimi.LoadInstanceFunctions(default);
            Instance = default;
            _thread = null;
            throw;
        }
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new UiSynchronizationContext());
        try
        {
            MitsuamiException.Check(Mimi.mimiRunInstance(instance), "mimiRunInstance");
        }
        finally
        {
            Node.ForgetAll();
            // After the nodes: their Destroyed handlers can still set the menu bar.
            Menus.ForgetAll();
            _menuBar = [];
            Mimi.mimiDestroyInstance(instance);
            // Its extensions' functions go with it.
            Mimi.LoadInstanceFunctions(default);
            Instance = default;
            _thread = null;
            SynchronizationContext.SetSynchronizationContext(previous);
            Requests.CancelAll();
        }
        _fatal?.Throw();
    }

    private static InvalidOperationException AlreadyRunning() =>
        new("The app is already running: there's one per process.");

    /// <summary>Ends the app: its windows close and <see cref="Run(ApplicationOptions, Action)"/> returns.</summary>
    public static void Exit()
    {
        VerifyAccess();
        Check(Mimi.mimiRequestExit(Instance));
    }

    /// <summary>Runs <paramref name="action"/> on the app's thread, soon: from any thread.</summary>
    public static void Post(Action action) => Post(static state => ((Action)state!)(), action);

    /// <summary>Posts, unless the app isn't running (or has just ended): then false.</summary>
    internal static bool TryPost(Action action) =>
        TryPost(static state => ((Action)state!)(), action);

    internal static bool TryPost(SendOrPostCallback callback, object? state)
    {
        if (Instance.IsNull)
            return false;
        var token = Tokens.Issue(new Posted(callback, state));
        if (Mimi.mimiPostEvent(Instance, (void*)token) >= 0)
            return true;
        Tokens.Release(token);
        return false;
    }

    internal static void Post(SendOrPostCallback callback, object? state)
    {
        if (Instance.IsNull)
            throw new InvalidOperationException("The app isn't running.");
        var token = Tokens.Issue(new Posted(callback, state));
        var result = Mimi.mimiPostEvent(Instance, (void*)token);
        if (result < 0)
        {
            Tokens.Release(token);
            MitsuamiException.Check(result, "mimiPostEvent");
        }
    }

    /// <summary>Runs <paramref name="action"/> on the app's thread and waits for it there.</summary>
    public static Task InvokeAsync(Action action)
    {
        if (IsUiThread)
        {
            action();
            return Task.CompletedTask;
        }
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            try
            {
                action();
                done.SetResult();
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        });
        return done.Task;
    }

    /// <summary>Throws unless this is the app's thread, with the app running.</summary>
    public static void VerifyAccess()
    {
        if (Instance.IsNull)
            throw new InvalidOperationException(
                "The app isn't running: make nodes once Application.Run calls ready."
            );
        if (!IsUiThread)
            throw new InvalidOperationException(
                "mitsuami is used on the app's thread only: use Application.Post, or await, to get there."
            );
    }

    /// <summary>The extensions the library has, whether enabled or not.</summary>
    public static IReadOnlyList<(string Name, uint Version)> Extensions
    {
        get
        {
            uint count;
            Check(Mimi.mimiEnumerateInstanceExtensionProperties(0, &count, null));
            var properties = new MimiExtensionProperties[count];
            for (var i = 0; i < count; i++)
                properties[i] = new MimiExtensionProperties();
            fixed (MimiExtensionProperties* p = properties)
                Check(Mimi.mimiEnumerateInstanceExtensionProperties(count, &count, p));
            var result = new (string, uint)[count];
            for (var i = 0; i < count; i++)
                fixed (byte* name = properties[i].extensionName)
                    result[i] = (Utf8.Read(name), properties[i].extensionVersion);
            return result;
        }
    }

    /// <summary>How long the app's clock has run: the one its timers fire by, which a
    /// test drives.</summary>
    public static TimeSpan Time
    {
        get
        {
            VerifyAccess();
            ulong microseconds;
            Check(Mimi.mimiGetInstanceTime(Instance, &microseconds));
            return TimeSpan.FromMicroseconds(microseconds);
        }
    }

    /// <summary>The toolkit the library shows the app with, fixed when it was built:
    /// for what differs by toolkit, an icon's name among them. Any thread may ask.</summary>
    public static Toolkit Toolkit => (Toolkit)Mimi.mimiGetToolkit();

    /// <summary>The platform's metrics now: its scale, its text styles' sizes, and
    /// whether it's dark, in high contrast or reducing motion. Read it again when
    /// they may have changed: the platform says nothing when they do.</summary>
    public static PlatformMetrics Metrics
    {
        get
        {
            VerifyAccess();
            var metrics = new MimiPlatformMetrics();
            Check(Mimi.mimiGetPlatformMetrics(Instance, &metrics));
            return new PlatformMetrics(
                metrics.scaleFactor,
                metrics.bodySize,
                metrics.largeTitleSize,
                metrics.titleSize,
                metrics.headlineSize,
                metrics.calloutSize,
                metrics.captionSize,
                metrics.monospaceSize,
                metrics.darkMode,
                metrics.highContrast,
                metrics.reducedMotion,
                metrics.spacingXs,
                metrics.spacingSm,
                metrics.spacingMd,
                metrics.spacingLg,
                metrics.spacingXl,
                metrics.spacingIndent,
                Insets(metrics.tabInsets),
                Insets(metrics.groupInsets),
                Insets(metrics.titledGroupInsets),
                Insets(metrics.textAreaInsets),
                metrics.splitDivider
            );
            static Edges Insets(MimiInsets i) => new(i.top, i.end, i.bottom, i.start);
        }
    }

    /// <summary>The library's API version: what <c>MIMI_CURRENT_API_VERSION</c> was where it was built.</summary>
    public static Version ApiVersion
    {
        get
        {
            var v = Mimi.mimiGetApiVersion();
            return new Version(
                Mimi.MIMI_VERSION_MAJOR(v),
                Mimi.MIMI_VERSION_MINOR(v),
                (int)Mimi.MIMI_VERSION_PATCH(v)
            );
        }
    }

    /// <summary>Calls <paramref name="action"/> once, after <paramref name="delay"/>; dispose to cancel.</summary>
    public static IDisposable After(TimeSpan delay, Action action) =>
        new Timer(delay, repeating: false, action);

    /// <summary>Calls <paramref name="action"/> every <paramref name="interval"/>; dispose to stop.</summary>
    public static IDisposable Every(TimeSpan interval, Action action) =>
        new Timer(interval, repeating: true, action);

    /// <summary>The language the app shows (<c>pt-BR</c>), from its translations. Set
    /// it to show another over the user's languages; null goes back to them.</summary>
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public static string Language
    {
        get
        {
            VerifyAccess();
            // Asked again if the language changed between the two calls.
            while (true)
            {
                uint count;
                Check(Mimi.mimiGetLanguage(Instance, 0, &count, null));
                var buffer = new byte[Math.Max(count, 1)];
                fixed (byte* b = buffer)
                {
                    var result = Mimi.mimiGetLanguage(Instance, count, &count, b);
                    if (result == MimiResult.MIMI_ERROR_SIZE_INSUFFICIENT)
                        continue;
                    Check(result);
                    return Utf8.Read(b);
                }
            }
        }
        set
        {
            VerifyAccess();
            fixed (byte* l = Utf8.Bytes(value))
                Check(Mimi.mimiSetLanguage(Instance, l));
        }
    }

    /// <summary>The app's menu bar: macOS's, at the top of the screen, and every
    /// window's elsewhere unless it has its own (<see cref="Window.MenuBar"/>).</summary>
    public static IReadOnlyList<MenuEntry> MenuBar
    {
        get => _menuBar;
        set
        {
            VerifyAccess();
            var titles = new Dictionary<string, uint>();
            var actions = Menus.SetBar(
                value,
                (count, items) =>
                    Mimi.mimiSetMenuBar(Instance, default, count, (MimiMenuItem*)items),
                titles
            );
            Menus.SetGlobal(null, MimiMenuTarget.MIMI_MENU_TARGET_MENU_BAR, actions, titles);
            _menuBar = value;
        }
    }
    private static IReadOnlyList<MenuEntry> _menuBar = [];

    // ── The callback ────────────────────────────────────────────────────────

    private sealed record Posted(SendOrPostCallback Callback, object? State);

    private static void Check(MimiResult result, [CallerMemberName] string? caller = null) =>
        MitsuamiException.Check(result, caller);

    /// <summary>The last error the messenger heard on this thread, for the exception
    /// its call throws.</summary>
    internal static DebugMessage? TakeLastError()
    {
        var last = _lastError;
        _lastError = null;
        return last;
    }

    /// <summary>Runs a handler, keeping its exception from the platform's loop.</summary>
    internal static void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    internal static void Fail(Exception e)
    {
        if (UnhandledException is { } handler)
        {
            try
            {
                handler(e);
                return;
            }
            catch (Exception again)
            {
                e = again;
            }
        }
        if (_fatal is not null)
            return;
        _fatal = ExceptionDispatchInfo.Capture(e);
        if (!Instance.IsNull)
            Mimi.mimiRequestExit(Instance);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnEvent(MimiEventDataBaseHeader* e, void* userData)
    {
        try
        {
            Dispatch(e);
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    private static void Dispatch(MimiEventDataBaseHeader* e)
    {
        MimiEventDataNodeHeader node;
        if (Mimi.mimiGetEventNode(e, &node) == MimiResult.MIMI_SUCCESS && !node.node.IsNull)
        {
            Node.Dispatch(node.node, e);
            return;
        }
        MimiEventDataRequestHeader request;
        if (
            Mimi.mimiGetEventRequest(e, &request) == MimiResult.MIMI_SUCCESS
            && !request.request.IsNull
        )
        {
            Requests.Answer(&request, e);
            return;
        }
        switch (e->type)
        {
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_INSTANCE_READY:
                var ready = _ready;
                _ready = null;
                ready?.Invoke();
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_POSTED:
            {
                // Not this layer's: the app's own post, through the raw layer.
                if (Tokens.TryTake((nint)((MimiEventDataPosted*)e)->userData, out Posted posted))
                    posted.Callback(posted.State);
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_TIMER_FIRED:
                Timer.Fired((MimiEventDataTimerFired*)e);
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_LANGUAGE_CHANGED:
                LanguageChanged?.Invoke(Utf8.Read(((MimiEventDataLanguageChanged*)e)->language));
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_NOTIFICATION_ACTIVATED:
                NotificationActivated?.Invoke(
                    Utf8.Read(((MimiEventDataNotificationActivated*)e)->id)
                );
                break;
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_REOPENED:
            {
                var r = (MimiEventDataReopened*)e;
                Reopened?.Invoke(
                    // In the platform's encoding (encoding="platform"), as paths are,
                    // and as they came: an argument UTF-8 can't hold survives.
                    Utf8.ReadPaths(r->arguments, r->argumentCount),
                    Utf8.ReadPaths(r->files, r->fileCount),
                    r->workingDirectory is null ? null : Utf8.ReadPath(r->workingDirectory)
                );
                break;
            }
            case MimiStructureType.MIMI_TYPE_EVENT_DATA_MENU_ITEM_CHOSEN:
                Menus.Chosen((MimiEventDataMenuItemChosen*)e);
                break;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnMessage(
        MimiDebugMessageSeverityFlags severity,
        MimiDebugMessengerCallbackData* data,
        void* userData
    )
    {
        try
        {
            var message = new DebugMessage(
                (DebugMessageSeverityFlags)severity,
                Utf8.Read(data->messageId),
                Utf8.Read(data->functionName),
                Utf8.Read(data->message),
                (Result)data->result,
                IsUiThread ? Node.FromHandle(data->node) : null
            );
            if (
                (severity & MimiDebugMessageSeverityFlags.MIMI_DEBUG_MESSAGE_SEVERITY_ERROR_BIT)
                != 0
            )
            {
                // The call that failed throws it.
                _lastError = message;
                return;
            }
            if (Message is { } handler)
                handler(message);
            else
                Console.Error.WriteLine(message);
        }
        catch
        {
            // Nothing may unwind into the library.
        }
    }
}

/// <summary>Brings <c>await</c> back to the app's thread.</summary>
internal sealed class UiSynchronizationContext : SynchronizationContext
{
    // After the app has ended, a continuation has no thread to come back to,
    // and the thread that finished the work mustn't throw for it.
    public override void Post(SendOrPostCallback d, object? state) => Application.TryPost(d, state);

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Application.IsUiThread)
        {
            d(state);
            return;
        }
        Application.InvokeAsync(() => d(state)).GetAwaiter().GetResult();
    }

    public override SynchronizationContext CreateCopy() => this;
}
