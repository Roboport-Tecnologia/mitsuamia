// Image, as mitsuami's examples/image.rs:
// - images from pixels (at 1× and at 2×) and from a file, at their own size;
// - live pixels: an image the app draws again as a slider moves, as a preview
//   does;
// - a playground: fit a picture into a frame of another shape;
// - a raw platform setting, on the native image view: GTK's content-fit cover,
//   AppKit's photo frame, Qt Quick's smooth off, WinUI's Stretch
//   UniformToFill.
//
// The PNG is the Rust example's, in Assets/Image beside the app: the Rust
// page writes its built-in copy out instead.

using Mitsuamia;
using Mitsuamia.Interop;

namespace Showcase;

internal static class ImagePage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Gallery(), Live(), Playground(), PlatformOption());

    /// <summary>A checkerboard of <paramref name="square"/>-pixel squares.</summary>
    private static byte[] Checkerboard(int width, int height, int square, byte[] a, byte[] b)
    {
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
            ((x / square + y / square) % 2 == 0 ? a : b).CopyTo(rgba, (y * width + x) * 4);
        return rgba;
    }

    /// <summary>Rings around the middle, <paramref name="phase"/> turning them.</summary>
    private static byte[] Rings(int size, double phase)
    {
        var rgba = new byte[size * size * 4];
        var middle = size / 2.0;
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var distance = Math.Sqrt(Math.Pow(x - middle, 2) + Math.Pow(y - middle, 2));
            var wave = (Math.Sin(distance / 6.0 - phase) + 1.0) / 2.0;
            var p = (y * size + x) * 4;
            rgba[p] = (byte)(40.0 + 200.0 * wave);
            rgba[p + 1] = 80;
            rgba[p + 2] = (byte)(240.0 - 200.0 * wave);
            rgba[p + 3] = 255;
        }
        return rgba;
    }

    /// <summary>A picture and the caption under it.</summary>
    private static Column Captioned(Image image, string caption) =>
        new(image, Ui.Caption(caption)) { Gap = Spacing.Xs, AlignItems = Align.Start };

    private static Node Gallery()
    {
        byte[] blue = [40, 90, 200, 255];
        byte[] light = [240, 240, 240, 255];
        var board = Checkerboard(64, 64, 8, blue, light);
        var one = new Image { Label = "Pixels at 1×" };
        one.SetPixels(64, 64, board);
        // Half the points, each pixel its own on a 2× display.
        var two = new Image { Label = "Pixels at 2×" };
        two.SetPixels(64, 64, board, scale: 2);
        var file = new Image
        {
            Label = "A PNG file",
            File = Path.Combine(AppContext.BaseDirectory, "Assets", "Image", "blue-red-20x10.png"),
        };
        return Ui.Section(
            "At their own size",
            new Row(
                Captioned(one, "64 px at 1×"),
                Captioned(two, "64 px at 2×"),
                Captioned(file, "A PNG file")
            )
            {
                Gap = Spacing.Lg,
                AlignItems = Align.End,
            }
        );
    }

    /// <summary>Pixels the app makes again whenever what they show changes.</summary>
    private static Node Live()
    {
        const int size = 96;
        var rings = new Image { Label = "Rings" };
        rings.SetPixels(size, size, Rings(size, 0));
        var phase = new Slider { Label = "Phase", Grow = 1 };
        phase.SetRange(0, 100);
        phase.NumberChanged += value => rings.SetPixels(size, size, Rings(size, value / 10.0));
        return Ui.Section("Live pixels", Ui.Row(rings, phase));
    }

    /// <summary>A picture in a wide frame, fitted as chosen.</summary>
    private static Node Playground()
    {
        ImageFit[] fits = [ImageFit.Contain, ImageFit.Stretch];
        var fit = new Select { Label = "Fit", Options = ["Contain", "Stretch"] };
        var fitted = new Image
        {
            Label = "Fitted",
            Width = 240,
            Height = 80,
        };
        fitted.SetPixels(64, 64, Checkerboard(64, 64, 8, [200, 60, 60, 255], [240, 240, 240, 255]));
        fit.SelectionChanged += i => fitted.ImageFit = fits[i];
        return Ui.Section("Try it", Ui.Row(new TextBlock("Fit"), fit), fitted);
    }

    /// <summary>A setting only this platform has, straight on the native image view.</summary>
    private static Node PlatformOption()
    {
        var tweaked = new Image
        {
            Label = "Tweaked",
            Width = 192,
            Height = 64,
        };
        tweaked.SetPixels(24, 12, Checkerboard(24, 12, 4, [30, 30, 30, 255], [250, 200, 40, 255]));
        var about = Ui.Toolkit switch
        {
            NativeToolkit.AppKit
                when tweaked.SetNativeTweak(
                    NativeToolkit.AppKit,
                    // NSImageFramePhoto.
                    view => ObjC.SendPointer(view, "setImageFrameStyle:", 1)
                ) => "AppKit: imageFrameStyle photo draws a photo's frame and shadow around it.",
            // GTK_CONTENT_FIT_COVER.
            NativeToolkit.Gtk when Ui.GtkSetInt(tweaked, "gtk_picture_set_content_fit", 2) =>
                "GTK: content-fit cover fills the frame, cropping what doesn't fit.",
            NativeToolkit.Qt
                when tweaked.SetNativeTweak(NativeToolkit.Qt, item =>
                    QtBool(item, "smooth", false)
                ) => "Qt Quick: smooth off scales it pixel by pixel, sharp edges and all.",
            NativeToolkit.WinUI
                when tweaked.SetNativeTweak(NativeToolkit.WinUI, image =>
                    Ui.WinUiProperty(image, "Stretch", "UniformToFill")
                ) => "WinUI: Stretch UniformToFill fills the frame, cropping what doesn't fit.",
            _ => Ui.NotHere,
        };
        return Ui.Section("A platform option", tweaked, Ui.Caption(about));
    }

    /// <summary>Sets a QML bool property on a node's Qt object, as
    /// <see cref="Ui.QtReal"/> does a real.</summary>
    private static unsafe void QtBool(nint qobject, string name, bool value)
    {
        fixed (byte* n = Utf8.Bytes(name))
            MitsuamiException.ThrowIfFailed(
                Mimi.mimiSetQtBoolPropertyROP((void*)qobject, n, value),
                "mimiSetQtBoolPropertyROP"
            );
    }
}
