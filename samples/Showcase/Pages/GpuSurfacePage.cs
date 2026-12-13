// GPU surface: not ported yet, from mitsuami's examples/gpu-surface/src/main.rs.

using Mitsuamia;

namespace Showcase;

internal static class GpuSurfacePage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Ui.Section("Not ported yet", Ui.Caption("GPU surface is still to come.")));
}
