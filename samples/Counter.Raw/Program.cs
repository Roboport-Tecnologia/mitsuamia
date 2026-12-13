// mitsuami's counter.c on Mitsuamia.Interop, line for line: a window with a
// button that counts its clicks, on the C API alone.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Mitsuamia.Interop;
using static Mitsuamia.Interop.Mimi;

unsafe
{
    MimiInstance instance;
    var messenger = new MimiDebugMessengerCreateInfo { pfnUserCallback = &Counter.OnMessage };
    fixed (byte* id = "com.example.Counter"u8)
    fixed (byte* name = "Counter"u8)
    {
        var info = new MimiInstanceCreateInfo
        {
            next = &messenger,
            applicationInfo = new()
            {
                id = id,
                name = name,
                apiVersion = MIMI_CURRENT_API_VERSION,
            },
            pfnEventCallback = &Counter.OnEvent,
        };
        var result = mimiCreateInstance(&info, &instance);
        Counter.Instance = instance;
        if (MIMI_SUCCEEDED(result))
            result = mimiRunInstance(instance);
        mimiDestroyInstance(instance);
        if (MIMI_FAILED(result))
        {
            var text = stackalloc byte[MIMI_MAX_RESULT_STRING_SIZE];
            mimiResultToString(result, text);
            Console.Error.WriteLine($"mitsuami: {Marshal.PtrToStringUTF8((nint)text)}");
            return 1;
        }
        return 0;
    }
}

static unsafe class Counter
{
    public static MimiInstance Instance;
    private static MimiNode _label;
    private static uint _clicks;

    private static void Build()
    {
        MimiNode window,
            column,
            button;
        fixed (byte* title = "Counter"u8)
        {
            var windowInfo = new MimiWindowCreateInfo
            {
                title = title,
                size = new() { width = 320, height = 0 },
                sizing = MIMI_WINDOW_SIZING_FIT_CONTENT_HEIGHT,
            };
            mimiCreateWindow(Instance, &windowInfo, &window);
        }

        // A column, laid out from the start: the layout is chained on.
        var layout = new MimiLayoutInfo
        {
            mask = MIMI_LAYOUT_GAP_BIT | MIMI_LAYOUT_PADDING_BIT,
            gap = mimiLengthSpacing(MIMI_SPACING_MD),
            padding = mimiEdgesAll(mimiLengthSpacing(MIMI_SPACING_LG)),
        };
        // Each node is made in its parent, top-down.
        var columnInfo = new MimiNodeCreateInfo
        {
            next = &layout,
            kind = MIMI_NODE_KIND_CONTAINER,
            parent = window,
        };
        mimiCreateNode(Instance, &columnInfo, &column);

        fixed (byte* text = "Not clicked yet"u8)
        {
            var labelInfo = new MimiNodeCreateInfo
            {
                kind = MIMI_NODE_KIND_TEXT,
                parent = column,
                text = text,
            };
            fixed (MimiNode* label = &_label)
                mimiCreateNode(Instance, &labelInfo, label);
        }

        fixed (byte* text = "Click me"u8)
        {
            var buttonInfo = new MimiNodeCreateInfo
            {
                kind = MIMI_NODE_KIND_BUTTON,
                parent = column,
                text = text,
            };
            mimiCreateNode(Instance, &buttonInfo, &button);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static void OnEvent(MimiEventDataBaseHeader* @event, void* userData)
    {
        switch (@event->type)
        {
            case MIMI_TYPE_EVENT_DATA_INSTANCE_READY:
                Build();
                break;
            case MIMI_TYPE_EVENT_DATA_CLICKED:
                var text = Encoding.UTF8.GetBytes($"Clicked {++_clicks} times\0");
                fixed (byte* t = text)
                    mimiSetTextProperty(_label, MIMI_TEXT_PROPERTY_TEXT, t);
                break;
        }
    }

    // Why a call failed: the library says so here, while the call returns its code.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static void OnMessage(
        MimiDebugMessageSeverityFlags severity,
        MimiDebugMessengerCallbackData* data,
        void* userData
    ) =>
        Console.Error.WriteLine(
            $"mitsuami: {Marshal.PtrToStringUTF8((nint)data->functionName)}: {Marshal.PtrToStringUTF8((nint)data->message)}"
        );
}
