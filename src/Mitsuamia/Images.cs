using Mitsuamia.Interop;

namespace Mitsuamia;

// Pixels and vector icons, for the kinds that take them: the generated
// SetPixels and SetVectorIcon call these.
public abstract unsafe partial class Node
{
    private protected void SetPixelsCore(
        int width,
        int height,
        ReadOnlySpan<byte> rgba,
        float scale = 1,
        int rowPitch = 0
    )
    {
        var pitch = CheckPixels(width, height, rgba, rowPitch);
        fixed (byte* data = rgba)
        {
            var pixels = new MimiImagePixels
            {
                width = (uint)width,
                height = (uint)height,
                rowPitch = (uint)pitch,
                scale = scale,
                data = data,
            };
            Check(Mimi.mimiSetImagePixels(Handle, &pixels));
        }
    }

    /// <summary>The row pitch, once the pixels are known to hold what it says: the
    /// library reads them by it, and has no length to stop at.</summary>
    private protected static int CheckPixels(
        int width,
        int height,
        ReadOnlySpan<byte> rgba,
        int rowPitch
    )
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        var row = (long)width * 4;
        var pitch = rowPitch == 0 ? row : rowPitch;
        if (pitch < row || pitch > int.MaxValue)
            throw new ArgumentOutOfRangeException(
                nameof(rowPitch),
                $"a row of {width} pixels takes {row} bytes"
            );
        var needed = height == 0 ? 0 : pitch * (height - 1) + row;
        if (rgba.Length < needed)
            throw new ArgumentException(
                $"{width}x{height} pixels need {needed} bytes; {rgba.Length} were given",
                nameof(rgba)
            );
        return (int)pitch;
    }

    private protected void SetVectorIconCore(string pathData, Rect? viewBox)
    {
        var box = viewBox?.ToNative() ?? default;
        fixed (byte* p = Utf8.Bytes(pathData))
            Check(Mimi.mimiSetVectorIcon(Handle, p, viewBox is null ? null : &box));
    }
}
