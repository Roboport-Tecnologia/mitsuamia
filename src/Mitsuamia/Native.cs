using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

public abstract unsafe partial class Node
{
    private GCHandle _tweak;

    /// <summary>
    /// Runs <paramref name="tweak"/> on the platform's own object for this node, after
    /// its other properties are set and again whenever they change, so what it sets
    /// wins: keep it idempotent. The object is borrowed for the call: an
    /// <c>NSView*</c> (AppKit), a <c>GtkWidget*</c> (GTK), a <c>QObject*</c> (Qt) or an
    /// <c>IInspectable*</c> (WinUI) or an <c>HWND</c> (Win32). Null takes it away. False when the library runs on
    /// another toolkit (<see cref="Application.Toolkit"/>), or the app didn't enable its
    /// <c>MIMI_ROP_*_native</c> extension (<c>ApplicationOptions.Extensions</c>):
    /// nothing is set then.
    /// </summary>
    public bool SetNativeTweak(Toolkit toolkit, Action<nint>? tweak)
    {
        var handle = tweak is null ? default : GCHandle.Alloc(tweak);
        delegate* unmanaged[Cdecl]<MimiNode, void*, void*, void> callback = tweak is null
            ? null
            : &Tweak;
        var user = tweak is null ? null : (void*)GCHandle.ToIntPtr(handle);
        var result = toolkit switch
        {
            Toolkit.AppKit => Mimi.mimiSetAppKitTweakROP(Handle, callback, user),
            Toolkit.Gtk => Mimi.mimiSetGtkTweakROP(Handle, callback, user),
            Toolkit.Qt => Mimi.mimiSetQtTweakROP(Handle, callback, user),
            Toolkit.WinUI => Mimi.mimiSetWinUiTweakROP(Handle, callback, user),
            Toolkit.Win32 => Mimi.mimiSetWin32TweakROP(Handle, callback, user),
            _ => MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED,
        };
        // Not this library's, or (one built for two toolkits) not the one running.
        if (
            result
            is MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED
                or MimiResult.MIMI_ERROR_FEATURE_UNSUPPORTED
        )
        {
            if (handle.IsAllocated)
                handle.Free();
            return false;
        }
        if (result < 0 && handle.IsAllocated)
            handle.Free();
        Check(result, $"mimiSet{toolkit}TweakROP");
        // The library calls the new one from now on.
        ForgetTweak();
        _tweak = handle;
        return true;
    }

    private void ForgetTweak()
    {
        if (_tweak.IsAllocated)
            _tweak.Free();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Tweak(MimiNode node, void* view, void* userData)
    {
        try
        {
            if (GCHandle.FromIntPtr((nint)userData).Target is Action<nint> tweak)
                tweak((nint)view);
        }
        catch (Exception e)
        {
            // Nothing may unwind into the library.
            Application.Fail(e);
        }
    }
}
