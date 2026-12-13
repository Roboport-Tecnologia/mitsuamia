// Windows: not ported yet, from mitsuami's crates/mitsuami/examples/windows.rs.

using Mitsuamia;

namespace Showcase;

internal static class WindowsPage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Ui.Section("Not ported yet", Ui.Caption("Windows is still to come.")));
}
