// GPU surface, from mitsuami's examples/gpu-surface: left out of this port.
// Its page draws a scene from a render thread of its own (wgpu in Rust,
// OpenGL through EGL, WGL or CGL in C), which is a graphics port of its own
// rather than a test of Mitsuamia.

using Mitsuamia;

namespace Showcase;

internal static class GpuSurfacePage
{
    public static Node Build(Shell shell) =>
        Ui.Page(
            Ui.Section(
                "Not in this port",
                Ui.Caption(
                    "The GPU surface page draws from a render thread of its own: see the Rust or C showcase."
                )
            )
        );
}
