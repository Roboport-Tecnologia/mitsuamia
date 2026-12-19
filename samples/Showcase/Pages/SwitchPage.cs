// Switch, as mitsuami's examples/switch.rs:
// - off and on, enabled and disabled; switches draw no caption on most
//   platforms, so each sits beside a text, and the label is its accessible
//   name;
// - a playground: the switch, and its props to change;
// - a raw platform setting, through the platform's native tweak, since
//   switches have no semantic options past on and off: GTK's state-set,
//   delaying the switch's state; AppKit's small control size; the Qt Quick
//   Switch's own text; WinUI's OnContent and OffContent.

using System.Runtime.InteropServices;
using Mitsuamia;

namespace Showcase;

internal static unsafe class SwitchPage
{
    public static Node Build(Shell shell) => Ui.Page(Gallery(), Playground(), PlatformOption());

    /// <summary>A caption and a switch, as settings screens pair them.</summary>
    private static Row Setting(TextBlock caption, Switch control)
    {
        caption.Grow = 1;
        return Ui.Row(caption, control);
    }

    private static Row Setting(string label, bool on, bool enabled = true) =>
        Setting(new TextBlock(label), new Switch(label) { IsChecked = on, IsEnabled = enabled });

    private static Node Gallery() =>
        new Column(
            Ui.Heading("States"),
            Setting("Off", false),
            Setting("On", true),
            Setting("Off, disabled", false, enabled: false),
            Setting("On, disabled", true, enabled: false)
        )
        {
            Gap = Spacing.Sm,
        };

    /// <summary>One switch, and its props to change.</summary>
    private static Node Playground()
    {
        var label = new TextInput("Wi-Fi") { AccessibleName = "Label" };
        var on = new CheckBox("On") { IsChecked = true };
        var enabled = new CheckBox("Enabled") { IsChecked = true };

        var caption = new TextBlock("Wi-Fi");
        var control = new Switch("Wi-Fi") { IsChecked = true };
        var flips = 0;
        var said = Ui.Caption("Not flipped yet");
        label.TextChanged += text =>
        {
            control.Label = text;
            caption.Text = text;
        };
        on.Toggled += value => control.IsChecked = value;
        enabled.Toggled += value => control.IsEnabled = value;
        // The On checkbox and the switch share one value.
        control.Toggled += value =>
        {
            on.IsChecked = value;
            said.Text = ++flips switch
            {
                1 => "Flipped once",
                var n => $"Flipped {n} times",
            };
        };

        var form = Ui.Form();
        form.Add(
            new TextBlock("Label"),
            label,
            new TextBlock("On"),
            on,
            new TextBlock("Enabled"),
            enabled
        );
        return Ui.Section("Try it", form, Setting(caption, control), said);
    }

    /// <summary>A setting only this platform has, straight on the native switch.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new Switch("Tweaked") { IsChecked = true };
        var about = Ui.Toolkit switch
        {
            Toolkit.AppKit
                when tweaked.SetNativeTweak(
                    Toolkit.AppKit,
                    // NSControlSizeSmall.
                    view => ObjC.SendPointer(view, "setControlSize:", 1)
                ) => "AppKit: controlSize small, as macOS uses in dense settings lists.",
            Toolkit.Gtk when DelayState(tweaked) =>
                "GTK: state-set delays the switch's state by a second after it's flipped, as GNOME shows a setting that takes time to apply.",
            Toolkit.Qt
                when tweaked.SetNativeTweak(Toolkit.Qt, item =>
                    Ui.QtString(item, "text", "Tweaked")
                ) => "Qt Quick: a Switch draws its own text beside the track.",
            Toolkit.WinUI when tweaked.SetNativeTweak(Toolkit.WinUI, element =>
                {
                    Ui.WinUiProperty(element, "OnContent", "On");
                    Ui.WinUiProperty(element, "OffContent", "Off");
                }) => "WinUI: OnContent and OffContent say On or Off beside the track.",
            _ => Ui.NotHere,
        };
        return new Column(
            Ui.Heading("A platform option"),
            Setting("Plain", true),
            Setting(new TextBlock("Tweaked"), tweaked),
            Ui.Caption(about)
        )
        {
            Gap = Spacing.Sm,
        };
    }

    // ── GTK's state-set, through GTK's and GLib's functions in the process ──

    /// <summary>The state follows a second after the switch is flipped.</summary>
    private static bool DelayState(Switch control)
    {
        var getName = Ui.GtkFunction("gtk_widget_get_name");
        var setName = Ui.GtkFunction("gtk_widget_set_name");
        var connect = Ui.GtkFunction("g_signal_connect_data");
        if (
            getName == 0
            || setName == 0
            || connect == 0
            || Ui.GtkFunction("g_timeout_add_once") == 0
            || Ui.GtkFunction("gtk_switch_set_state") == 0
        )
            return false;
        return control.SetNativeTweak(Toolkit.Gtk, widget =>
        {
            // Once: a tweak runs again whenever the props change.
            var name = Marshal.PtrToStringUTF8(
                ((delegate* unmanaged[Cdecl]<nint, nint>)getName)(widget)
            );
            if (name == "delayed")
                return;
            fixed (byte* delayed = "delayed"u8)
                ((delegate* unmanaged[Cdecl]<nint, byte*, void>)setName)(widget, delayed);
            delegate* unmanaged[Cdecl]<nint, int, nint, int> handler = &StateSet;
            fixed (byte* signal = "state-set"u8)
                ((delegate* unmanaged[Cdecl]<nint, byte*, nint, nint, nint, int, nuint>)connect)(
                    widget,
                    signal,
                    (nint)handler,
                    0,
                    0,
                    0
                );
        });
    }

    /// <summary>What a delayed state waits with: the switch, held, and its state.</summary>
    private struct Delayed
    {
        public nint Widget;
        public int On;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static int StateSet(nint widget, int on, nint user)
    {
        // Nothing may unwind into GTK: a failure leaves the switch to GTK.
        try
        {
            var reference = Ui.GtkFunction("g_object_ref");
            var timeoutOnce = Ui.GtkFunction("g_timeout_add_once");
            if (reference == 0 || timeoutOnce == 0)
                return 0;
            var delayed = (Delayed*)NativeMemory.Alloc((nuint)sizeof(Delayed));
            delayed->Widget = ((delegate* unmanaged[Cdecl]<nint, nint>)reference)(widget);
            delayed->On = on;
            delegate* unmanaged[Cdecl]<nint, void> settle = &Settle;
            ((delegate* unmanaged[Cdecl]<uint, nint, nint, uint>)timeoutOnce)(
                1000,
                (nint)settle,
                (nint)delayed
            );
            // Handled: GTK leaves the state alone.
            return 1;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"showcase: the switch's tweak failed: {e}");
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvCdecl)])]
    private static void Settle(nint user)
    {
        var delayed = (Delayed*)user;
        try
        {
            var setState = Ui.GtkFunction("gtk_switch_set_state");
            var unref = Ui.GtkFunction("g_object_unref");
            if (setState != 0)
                ((delegate* unmanaged[Cdecl]<nint, int, void>)setState)(
                    delayed->Widget,
                    delayed->On
                );
            if (unref != 0)
                ((delegate* unmanaged[Cdecl]<nint, void>)unref)(delayed->Widget);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine($"showcase: the switch's tweak failed: {e}");
        }
        finally
        {
            NativeMemory.Free(delayed);
        }
    }
}
