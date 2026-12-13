using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mitsuamia.Interop;

namespace Mitsuamia;

/// <summary>A platform's toolkit, for the escape hatches past mitsuami's props.</summary>
public enum NativeToolkit
{
    AppKit,
    Gtk,
    Qt,
    WinUI,
}

public abstract unsafe partial class Node
{
    private GCHandle _tweak;

    /// <summary>
    /// Runs <paramref name="tweak"/> on the platform's own object for this node, after
    /// its other properties are set and again whenever they change, so what it sets
    /// wins: keep it idempotent. The object is borrowed for the call: an
    /// <c>NSView*</c> (AppKit), a <c>GtkWidget*</c> (GTK), a <c>QObject*</c> (Qt) or an
    /// <c>IInspectable*</c> (WinUI). Null takes it away. False when the app runs on
    /// another toolkit, or didn't enable its <c>MIMI_ROP_*_native</c> extension
    /// (<c>ApplicationOptions.Extensions</c>): nothing is set then.
    /// </summary>
    public bool SetNativeTweak(NativeToolkit toolkit, Action<nint>? tweak)
    {
        var handle = tweak is null ? default : GCHandle.Alloc(tweak);
        delegate* unmanaged[Cdecl]<MimiNode, void*, void*, void> callback = tweak is null
            ? null
            : &Tweak;
        var user = tweak is null ? null : (void*)GCHandle.ToIntPtr(handle);
        var result = toolkit switch
        {
            NativeToolkit.AppKit => Mimi.mimiSetAppKitTweakROP(Handle, callback, user),
            NativeToolkit.Gtk => Mimi.mimiSetGtkTweakROP(Handle, callback, user),
            NativeToolkit.Qt => Mimi.mimiSetQtTweakROP(Handle, callback, user),
            NativeToolkit.WinUI => Mimi.mimiSetWinUiTweakROP(Handle, callback, user),
            _ => throw new ArgumentOutOfRangeException(nameof(toolkit)),
        };
        if (result == MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED)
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
