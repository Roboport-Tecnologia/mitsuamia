// Context menu: not ported yet, from mitsuami's crates/mitsuami/examples/context_menu.rs.

using Mitsuamia;

namespace Showcase;

internal static class ContextMenuPage
{
    public static Node Build(Shell shell) =>
        Ui.Page(Ui.Section("Not ported yet", Ui.Caption("Context menu is still to come.")));
}
