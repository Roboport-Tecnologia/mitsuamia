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
        fixed (byte* data = rgba)
        {
            var pixels = new MimiImagePixels
            {
                width = (uint)width,
                height = (uint)height,
                rowPitch = (uint)(rowPitch == 0 ? width * 4 : rowPitch),
                scale = scale,
                data = data,
            };
            Check(Mimi.mimiSetImagePixels(Handle, &pixels));
        }
    }

    private protected void SetVectorIconCore(string pathData, Rect viewBox)
    {
        var box = viewBox.ToNative();
        fixed (byte* p = Utf8.Bytes(pathData))
            Check(Mimi.mimiSetVectorIcon(Handle, p, &box));
    }
}
