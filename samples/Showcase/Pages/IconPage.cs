// Icon, as mitsuami's examples/icon.rs: a disc library, as an emulator's disc
// picker lists its images. Each row has an icon from the platform's own set,
// and a button that shows only its icon.
// - The drive is in a group, the platform's box, under its heading.
// - The floppy drive's icon is the app's own, from SVG path data, drawn as the
//   platform draws its symbolic icons. Its Insert button shows the same icon.
// - Move the slider: the drives' icons grow.
// - The drive's icon is the accent colour and the rows' the secondary one.
// - Turn off "Icons only": the row buttons show their caption too.
// - Drop .iso or .cue files, or folders, on the box at the bottom.
// - The trash buttons remove their row; Add's menu adds a disc of the kind
//   chosen. Rows stay as discs come and go, as the Rust page's keyed For keeps
//   them.

using Mitsuamia;

namespace Showcase;

internal static class IconPage
{
    private enum Kind
    {
        Iso,
        Cue,
        Folder,
        Tools,
    }

    /// <summary>Each kind's icon, in each platform's set.</summary>
    private static string KindIcon(Kind kind) =>
        kind switch
        {
            Kind.Iso => Ui.Icon("opticaldisc", "media-optical-symbolic", "media-optical", ""),
            Kind.Cue => Ui.Icon(
                "list.bullet.rectangle",
                "view-list-symbolic",
                "view-list-details",
                ""
            ),
            Kind.Folder => Ui.Icon("folder", "folder-symbolic", "folder", ""),
            _ => Ui.Icon(
                "wrench.and.screwdriver",
                "applications-engineering-symbolic",
                "tools",
                ""
            ),
        };

    private static readonly string Trash = Ui.Icon(
        "trash",
        "user-trash-symbolic",
        "edit-delete",
        ""
    );

    /// <summary>Segoe Fluent Icons has no eject glyph: the button shows its caption.</summary>
    private static readonly string Eject = Ui.Icon(
        "eject",
        "media-eject-symbolic",
        "media-eject",
        ""
    );

    private static readonly string Download = Ui.Icon(
        "square.and.arrow.down",
        "folder-download-symbolic",
        "download",
        ""
    );

    private static readonly string AddIcon = Ui.Icon("plus", "list-add-symbolic", "list-add", "");

    /// <summary>A floppy disk on a 24 grid, its shutter and label cut out (drawn the
    /// other way round, so they're holes).</summary>
    private const string Floppy = "M2 2H18L22 6V22H2Z M6 4V9H16V4Z M6 13V20H18V13Z";

    /// <summary>The floppy's own bounds, which the Rust page's view box is.</summary>
    // Waits for: SetVectorIcon taking no view box (mimiSetVectorIcon's NULL,
    // which fits the path's own bounds): these are the floppy's, written out.
    private static readonly Rect FloppyBox = new(2, 2, 20, 20);

    private static readonly (string Title, string Path, Kind Kind)[] Library =
    [
        ("Total Annihilation (1997)", "~/Downloads/Total_Annihilation_1997.iso", Kind.Iso),
        ("Mortal Kombat 1 & 2", "~/Downloads/MK2/cd/mk1&2.cue", Kind.Cue),
        ("Photos", "~/Downloads/Photos", Kind.Folder),
        ("Guest tools (3dfx)", "guest-tools-3dfx.iso", Kind.Tools),
    ];

    public static Node Build(Shell shell)
    {
        var iconsOnly = true;
        var removes = new List<Button>();
        var list = new Column { Gap = Spacing.Md };

        // The disc's row, at the end of the list, kept while the disc stays.
        void Add(string title, string path, Kind kind)
        {
            // What the title says: hidden from assistive technology.
            var icon = new SymbolIcon(KindIcon(kind))
            {
                TextColor = SemanticColor.SecondaryLabel,
                IsAccessibilityHidden = true,
            };
            var pathText = new TextBlock(path)
            {
                TextStyle = TextStyle.Caption,
                TextColor = SemanticColor.SecondaryLabel,
                MaxLines = 1,
            };
            var remove = new Button($"Remove {title}")
            {
                Icon = Trash,
                IsIconOnly = iconsOnly,
                Style = ButtonStyle.Borderless,
            };
            var row = Ui.Row(icon, new Column(new TextBlock(title), pathText) { Grow = 1 }, remove);
            remove.Clicked += () =>
            {
                removes.Remove(remove);
                row.Destroy();
            };
            removes.Add(remove);
            list.Add(row);
        }
        void AddKind(Kind kind)
        {
            var (title, path, _) = Library.First(d => d.Kind == kind);
            Add(title, path, kind);
        }

        // The drives.
        var disc = new SymbolIcon(KindIcon(Kind.Iso))
        {
            Label = "Disc",
            TextColor = SemanticColor.Accent,
            IconSize = 32,
        };
        var cd = new Group(
            "CD drive",
            new Row(
                disc,
                new Column(
                    Ui.Heading("Total Annihilation (1997)"),
                    new TextBlock("In the drive") { TextColor = SemanticColor.Accent }
                )
                {
                    Grow = 1,
                },
                new Button("Eject") { Icon = Eject }
            )
            {
                Gap = Spacing.Lg,
                AlignItems = Align.Center,
            }
        );
        var floppy = new SymbolIcon
        {
            Label = "Floppy",
            TextColor = SemanticColor.Accent,
            IconSize = 32,
        };
        floppy.SetVectorIcon(Floppy, FloppyBox);
        var insert = new Button("Insert");
        insert.SetVectorIcon(Floppy, FloppyBox);
        var fd = new Group(
            "Floppy drive",
            new Row(
                floppy,
                new Column(
                    Ui.Heading("Empty"),
                    new TextBlock("No disk in the drive")
                    {
                        TextColor = SemanticColor.SecondaryLabel,
                    }
                )
                {
                    Grow = 1,
                },
                insert
            )
            {
                Gap = Spacing.Lg,
                AlignItems = Align.Center,
            }
        );

        // The drives' icon size, and whether the rows' buttons show only their icon.
        var size = new Slider { Label = "Drive icon size", Grow = 1 };
        size.SetRange(16, 64, 4);
        size.Value = 32;
        size.NumberChanged += value => disc.IconSize = floppy.IconSize = value;
        var onlyIcons = new CheckBox("Icons only") { IsChecked = true };
        onlyIcons.Toggled += on =>
        {
            iconsOnly = on;
            foreach (var remove in removes)
                remove.IsIconOnly = on;
        };

        // The library, and its Add menu.
        var heading = Ui.Heading("Library");
        heading.Grow = 1;
        var add = new MenuButton("Add")
        {
            Icon = AddIcon,
            Menu =
            [
                new MenuItem("Disc image…", () => AddKind(Kind.Iso)),
                new MenuItem("CUE sheet…", () => AddKind(Kind.Cue)),
                new MenuItem("Folder…", () => AddKind(Kind.Folder)),
                new MenuSeparator(),
                new Submenu("Guest tools", [new MenuItem("3dfx", () => AddKind(Kind.Tools))]),
            ],
        };
        foreach (var (_, _, kind) in Library)
            AddKind(kind);

        // Discs dropped from the file manager, named after their files: a .cue
        // file is a CUE sheet, a folder a folder, and anything else an image.
        var dropText = new TextBlock("Drop .iso, .cue files or folders here")
        {
            TextColor = SemanticColor.SecondaryLabel,
        };
        var drop = new Group { AccessibleName = "Drop discs" };
        drop.Add(
            new Row(
                new SymbolIcon(Download)
                {
                    TextColor = SemanticColor.SecondaryLabel,
                    IsAccessibilityHidden = true,
                },
                dropText
            )
            {
                Gap = Spacing.Sm,
                AlignItems = Align.Center,
                JustifyContent = Justify.Center,
            }
        );
        drop.AcceptFiles(FileDropFlags.Folders, "iso", "cue");
        drop.FileDropHoverChanged += over =>
            dropText.Text = over ? "Release to add" : "Drop .iso, .cue files or folders here";
        drop.FilesDropped += paths =>
        {
            foreach (var path in paths)
            {
                var kind =
                    Path.GetExtension(path).Equals(".cue", StringComparison.OrdinalIgnoreCase)
                        ? Kind.Cue
                    : Directory.Exists(path) ? Kind.Folder
                    : Kind.Iso;
                Add(
                    Path.GetFileNameWithoutExtension(Path.TrimEndingDirectorySeparator(path)),
                    path,
                    kind
                );
            }
        };

        var page = Ui.Page(
            cd,
            fd,
            Ui.Row(new TextBlock("Drive icon size"), size, onlyIcons),
            Ui.Row(heading, add),
            list,
            drop
        );
        page.Gap = Spacing.Lg;
        return page;
    }
}
