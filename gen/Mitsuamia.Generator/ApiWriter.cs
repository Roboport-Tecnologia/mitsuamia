using System.Text.RegularExpressions;

namespace Mitsuamia.Generator;

/// <summary>
/// The ergonomic layer's generated half: C# enums, a class per node kind with
/// that kind's properties and events, and the layout on every node. What the
/// registry can't say (how a C# name reads) is the vocabulary below; what it
/// says (which kind takes what) is never written here.
/// </summary>
internal sealed partial class ApiWriter(Registry registry)
{
    private const string Namespace = "Mitsuamia";

    // ── Vocabulary ──────────────────────────────────────────────────────────

    /// <summary>Class names that differ from the kind's: a C# name already taken
    /// in apps (<c>List</c>), or one its own property would repeat (<c>Text</c>).</summary>
    private static readonly Dictionary<string, string> KindNames = new()
    {
        ["TEXT"] = "TextBlock",
        ["CHECKBOX"] = "CheckBox",
        ["PROGRESS"] = "ProgressBar",
        ["SPLIT"] = "SplitView",
        ["LIST"] = "ListView",
        ["TABLE"] = "TableView",
        ["TREE"] = "TreeView",
        ["DRAWN"] = "DrawnView",
        ["TABS"] = "TabView",
        ["ICON"] = "SymbolIcon",
    };

    /// <summary>Property names that differ from the property's, by family and name.</summary>
    private static readonly Dictionary<string, string> PropertyNames = new()
    {
        ["TEXT.VALUE"] = "Text",
        ["TEXT.TOOLTIP"] = "ToolTip",
        ["TEXT.TEST_ID"] = "TestId",
        ["TEXT.A11Y_LABEL"] = "AccessibleName",
        ["TEXT.A11Y_DESCRIPTION"] = "AccessibleDescription",
        ["TEXT.A11Y_VALUE"] = "AccessibleValue",
        ["TEXT.IMAGE_FILE"] = "File",
        ["TEXT.FILE"] = "Path",
        ["BOOL.TABS_CLOSABLE"] = "CanCloseTabs",
        ["BOOL.TABS_REORDERABLE"] = "CanReorderTabs",
        ["BOOL.NEW_TAB_BUTTON"] = "ShowsNewTabButton",
        ["BOOL.POPOVER_SHOWN"] = "IsShown",
        ["BOOL.SEARCH_ON_RETURN"] = "SearchesOnReturn",
        ["BOOL.LINE_WRAP"] = "WrapsLines",
        ["BOOL.FOLLOWS_END"] = "FollowsEnd",
        ["BOOL.SIDEBAR_SHOWN"] = "IsSidebarShown",
        ["BOOL.WRAP_AROUND"] = "WrapsAround",
        ["BOOL.SCROLL_BARS"] = "ShowsScrollBars",
        ["BOOL.THUMBNAIL"] = "ShowsThumbnail",
        ["BOOL.A11Y_HIDDEN"] = "IsAccessibilityHidden",
        ["BOOL.TAKES_INPUT"] = "TakesInput",
        ["BOOL.POINTER_LOCK"] = "IsPointerLocked",
        ["BOOL.KEYBOARD_GRAB"] = "IsKeyboardGrabbed",
        ["BOOL.TEXT_INPUT"] = "TakesText",
        ["BOOL.INPUT_METHOD"] = "UsesInputMethod",
        ["NUMBER.PROGRESS"] = "Value",
        ["COLOR.TEXT"] = "TextColor",
        ["COLOR.COLOR_WELL"] = "Color",
        ["INDEX.SELECTED"] = "SelectedIndex",
        ["ENUM.BUTTON_ROLE"] = "Role",
        ["ENUM.BUTTON_STYLE"] = "Style",
    };

    /// <summary>Properties a binding sets for itself: those that turn an event on,
    /// set as its first handler comes and cleared as its last goes, and those a
    /// hand-written API owns.</summary>
    private static readonly HashSet<string> HiddenProperties =
    [
        "MIMI_BOOL_PROPERTY_BUILDS_CONTEXT_MENU",
        "MIMI_BOOL_PROPERTY_BUILDS_BUTTON_MENU",
    ];

    /// <summary>Events the hand-written classes handle: menus, keys, file drops and
    /// rows, which need more than a handler.</summary>
    private static readonly HashSet<string> HandWrittenEvents =
    [
        "NodeDestroyed",
        "MenuItemChosen",
        "MenuOpening",
        "KeyPressed",
        "FilesDropped",
        "FileDropHoverChanged",
        "RowSelectionChanged",
        "RowActivated",
        "RowsMoved",
        "TreeRowExpandedChanged",
        "TableSortChanged",
        "WindowCloseRequested",
    ];

    /// <summary>Enums the API keeps to itself: the property enums, which its
    /// properties replace, and the structure types.</summary>
    private static bool PublicEnum(EnumType e) =>
        !e.Name.EndsWith("Property", StringComparison.Ordinal)
        && e.Name is not "MimiStructureType" and not "MimiNodeKind";

    // ── Model ───────────────────────────────────────────────────────────────

    private sealed record Kind(
        string Name,
        string Class,
        string Create,
        string? TextProperty,
        string? Comment
    );

    private sealed record Prop(
        string Family,
        string Value,
        string Name,
        string Type,
        string? Default,
        string[] Kinds,
        string? Enum,
        string? Comment,
        string? Enables
    )
    {
        /// <summary>A path, in the platform's encoding (<c>path=</c>).</summary>
        public bool Path { get; init; }

        /// <summary>The type's own empty value: what a getter reads while the value is
        /// the platform's (a null <see cref="Default"/>).</summary>
        public string Fallback { get; init; } = "default";

        /// <summary>Kinds whose default differs (<c>defaults=</c>): null where it's the platform's.</summary>
        public Dictionary<string, string?> KindDefaults { get; init; } = [];

        /// <summary>The value before any set on a kind: null when the platform picks it.</summary>
        public string? DefaultFor(string kind) =>
            KindDefaults.TryGetValue(kind, out var d) ? d : Default;
    }

    private sealed record Event(
        StructType Struct,
        string Name,
        string[] Kinds,
        string? Enabler,
        string? Command
    );

    private readonly List<Kind> _kinds = [];
    private readonly List<Prop> _props = [];
    private readonly List<Event> _events = [];

    // The properties an extension's setter mirrors, by kind and property value:
    // their classes let the setter's class update them.
    private readonly HashSet<(string Kind, string Property)> _mirrored = [];

    public Dictionary<string, string> Write()
    {
        Read();
        return new()
        {
            ["Enums.g.cs"] = Enums(),
            ["Nodes.g.cs"] = Nodes(),
            ["Layout.g.cs"] = Layout(),
            ["Extensions.g.cs"] = Extensions(),
        };
    }

    private void Read()
    {
        foreach (var v in registry.Enums["MimiNodeKind"].Values)
        {
            var name = v.Name["MIMI_NODE_KIND_".Length..];
            var create = v.Attr("create") ?? "";
            // A kind only an extension makes has its class with that extension.
            if (create == "extension")
                continue;
            _kinds.Add(
                new Kind(
                    v.Name,
                    KindNames.GetValueOrDefault(name, Names.Pascal(name)),
                    create,
                    v.Attr("text"),
                    v.Comment
                )
            );
        }

        foreach (var c in registry.Commands)
        foreach (var p in c.Params.Where(p => p.Mirrors is not null))
        {
            var mirror = Mirror(c, p);
            foreach (var kind in mirror.Kinds)
                _mirrored.Add((kind, mirror.Property));
        }

        // A property that turns an event on is set by the event's handlers.
        var enablers = new Dictionary<string, string>();
        foreach (var s in registry.Structs.Where(s => s.ParentStruct == "MimiEventDataNodeHeader"))
        foreach (var by in s.EnabledBy.Where(b => b.StartsWith("MIMI_", StringComparison.Ordinal)))
            enablers[by] = EventName(s);

        foreach (
            var (family, enumName, type, fallback) in new[]
            {
                ("TEXT", "MimiTextProperty", "string", "\"\""),
                ("BOOL", "MimiBoolProperty", "bool", "false"),
                ("NUMBER", "MimiNumberProperty", "double", "0"),
                ("ENUM", "MimiEnumProperty", "", ""),
                ("COLOR", "MimiColorProperty", "Color", "default"),
                ("STRINGS", "MimiStringsProperty", "IReadOnlyList<string>", "[]"),
                ("INDEX", "MimiIndexProperty", "int", "0"),
            }
        )
        {
            foreach (var v in registry.Enums[enumName].Values)
            {
                var bare = v.Name[$"MIMI_{family}_PROPERTY_".Length..];
                var name = PropertyNames.GetValueOrDefault($"{family}.{bare}")
                    ?? (family == "BOOL" ? BoolName(bare) : Names.Pascal(bare));
                var propType = family == "ENUM" ? EnumName(v.Attr("enum")!) : type;
                var kindDefaults = (v.Attr("defaults") ?? "")
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(d => d.Split('=', 2))
                    .ToDictionary(d => d[0], d => DefaultValue(family, v, d[1]));
                _props.Add(
                    new Prop(
                        family,
                        v.Name,
                        name,
                        propType,
                        DefaultValue(family, v, v.Attr("default")),
                        v.List("kinds"),
                        v.Attr("enum"),
                        v.Comment,
                        enablers.GetValueOrDefault(v.Name)
                    )
                    {
                        Path = v.Attr("path") == "true",
                        Fallback = family == "ENUM" ? "default" : fallback,
                        KindDefaults = kindDefaults,
                    }
                );
            }
        }

        foreach (
            var s in registry.Structs.Where(s =>
                s.ParentStruct == "MimiEventDataNodeHeader" && s.Extension is null
            )
        )
        {
            var name = EventName(s);
            if (HandWrittenEvents.Contains(name))
                continue;
            var enabler = s.EnabledBy.FirstOrDefault(b =>
                b.StartsWith("MIMI_", StringComparison.Ordinal)
            );
            var command = s.EnabledBy.FirstOrDefault(b =>
                b.StartsWith("mimi", StringComparison.Ordinal)
            );
            _events.Add(new Event(s, name, s.Kinds, enabler, command));
        }
    }

    private static string EventName(StructType s) => s.Name["MimiEventData".Length..];

    /// <summary>A registry value in a raw type, as default= writes it: an enum value's
    /// name, a number, MIMI_TRUE/MIMI_FALSE, or a struct's members in order
    /// (<c>MIMI_LENGTH_UNIT_POINTS,0</c>); a struct of one type takes one value for all
    /// (an edges' length).</summary>
    private string RawValue(string type, string value)
    {
        if (type == "MimiBool32")
            return value == "MIMI_TRUE" ? "true" : "false";
        if (registry.Enums.TryGetValue(type, out _))
            return $"{type}.{value}";
        if (registry.Structs.FirstOrDefault(s => s.Name == type) is not { } s)
            return value;
        var members = s.Members;
        var parts = value.Split(',');
        if (
            members.Select(m => m.Type.Name).Distinct().Count() == 1
            && parts.Length < members.Count
        )
            return $"new() {{ {string.Join(", ", members.Select(m => $"{m.Name} = {RawValue(m.Type.Name, value)}"))} }}";
        return $"new() {{ {string.Join(", ", parts.Select((p, i) => $"{members[i].Name} = {RawValue(members[i].Type.Name, p)}"))} }}";
    }

    /// <summary>What a setter's value mirrors (<c>mirrors=</c>): a node of the create
    /// call its node came from (<c>made=</c>), and the property value it is. The node
    /// is one of the call's outputs, of its one kind (<c>area.…</c>), or a node the app
    /// gave in its create info (<c>createInfo.field.…</c>), of any kind that takes the
    /// property.</summary>
    private sealed record MirrorOf(string Node, bool Input, string[] Kinds, string Property)
    {
        /// <summary>Where the extension's class keeps the node: its output's property, or
        /// the field that keeps the input.</summary>
        public string Target => Input ? "_" + Node : Names.Upper(Node);
    }

    private MirrorOf Mirror(Command setter, Field value)
    {
        var made = setter.Params[0].Made!.Split('.');
        var create = registry.Commands.First(c => c.Name == made[0]);
        if (value.Mirrors!.StartsWith("createInfo.", StringComparison.Ordinal))
        {
            var parts = value.Mirrors.Split('.', 3);
            var kinds = _props.FirstOrDefault(p => p.Value == parts[2])?.Kinds
                ?? registry
                    .Enums.Values.SelectMany(e => e.Values)
                    .First(v => v.Name == parts[2])
                    .List("kinds");
            return new MirrorOf(parts[1], true, kinds, parts[2]);
        }
        var output = create.Params.First(p => p.Name == value.Mirrors.Split('.', 2)[0]);
        if (output.Kind is null)
            throw new InvalidOperationException(
                $"{setter.Name}: {output.Name} mirrors a property, so it needs a kind="
            );
        return new MirrorOf(output.Name, false, [output.Kind], value.Mirrors.Split('.', 2)[1]);
    }

    /// <summary>The mirrored property's value, read on its node.</summary>
    private string MirrorRead(MirrorOf m, string prop) =>
        m.Input
            ? $"{m.Target} switch {{ {string.Join(" ", m.Kinds.Select(k => $"{KindClass(k)} n => n.{prop},"))} _ => \"\" }}"
            : $"{m.Target}.{prop}";

    /// <summary>Tells the mirrored node the setter set its property.</summary>
    private string MirrorWrite(MirrorOf m, string prop, string value) =>
        m.Input
            ? $"switch ({m.Target}) {{ {string.Join(" ", m.Kinds.Select(k => $"case {KindClass(k)} n: n.Mirror{prop}({value}); break;"))} }}"
            : $"{m.Target}.Mirror{prop}({value});";

    private string KindClass(string kind) =>
        $"{Namespace}.{_kinds.First(k => k.Name == kind).Class}";

    /// <summary>A property's value before any set (<c>default=</c>) in C#: null when it's
    /// <c>platform</c>, which picks it.</summary>
    private string? DefaultValue(string family, EnumValue v, string? value) =>
        value switch
        {
            null => throw new InvalidOperationException($"{v.Name} has no default="),
            "platform" => null,
            _ => family switch
            {
                "TEXT" => SymbolDisplay(value),
                "BOOL" => value == "MIMI_TRUE" ? "true" : "false",
                "NUMBER" or "INDEX" => value,
                "ENUM" => $"{EnumName(v.Attr("enum")!)}.{EnumValue(v.Attr("enum")!, value)}",
                "STRINGS" when value.Length == 0 => "[]",
                _ => throw new InvalidOperationException($"{v.Name}: default=\"{value}\""),
            },
        };

    private static string SymbolDisplay(string text) =>
        "\""
        + text.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
        + "\"";

    /// <summary><c>ENABLED</c>: <c>IsEnabled</c>; a verb or a noun keeps its name.</summary>
    private static string BoolName(string bare) => "Is" + Names.Pascal(bare);

    /// <summary><c>MimiTextStyle</c>: <c>TextStyle</c>.</summary>
    private static string EnumName(string c) =>
        c.StartsWith("Mimi", StringComparison.Ordinal) ? c[4..] : c;

    // ── Enums ───────────────────────────────────────────────────────────────

    private string Enums()
    {
        var w = new Writer("mitsuami's enums, named for C#.");
        w.Line($"namespace {Namespace};");
        foreach (var e in registry.Enums.Values.Where(PublicEnum))
        {
            w.Line();
            var prefix = Names.Prefix(e);
            string type;
            if (e.Bitmask)
            {
                var flags = registry.Bitmasks.First(b => b.Bits == e.Name);
                type = EnumName(flags.Name);
                w.Doc(flags.Comment);
                w.Line("[Flags]");
                w.Open($"public enum {type} : ulong");
                w.Line("None = 0,");
            }
            else
            {
                type = EnumName(e.Name);
                w.Doc(e.Comment);
                w.Open($"public enum {type}");
            }
            foreach (var v in e.Values)
            {
                var bare = v.Name[prefix.Length..];
                if (e.Bitmask && bare.EndsWith("_BIT", StringComparison.Ordinal))
                    bare = bare[..^4];
                var name = Names.Pascal(bare);
                if (char.IsDigit(name[0]))
                    name = "D" + name;
                w.Doc(v.Comment);
                w.Line($"{name} = {v.Value},");
            }
            w.Close();
        }
        return w.ToString();
    }

    /// <summary>The C# name an enum value has in <see cref="Enums"/>.</summary>
    private string EnumValue(string enumName, string value)
    {
        var e = registry.Enums[enumName];
        var bare = value[Names.Prefix(e).Length..];
        if (e.Bitmask && bare.EndsWith("_BIT", StringComparison.Ordinal))
            bare = bare[..^4];
        var name = Names.Pascal(bare);
        return char.IsDigit(name[0]) ? "D" + name : name;
    }

    // ── Nodes ───────────────────────────────────────────────────────────────

    private string Nodes()
    {
        var w = new Writer("A class per node kind, with that kind's properties and events.");
        w.Line("using System.Windows.Input;");
        w.Line("using Mitsuamia.Interop;");
        w.Line();
        w.Line($"namespace {Namespace};");

        // What every kind takes goes on Node.
        var common = new Kind("", "Node", "", null, null);
        w.Line();
        w.Open("public abstract unsafe partial class Node");
        Members(
            w,
            common,
            _props.Where(p => p.Kinds.Contains("all")).ToList(),
            _events.Where(e => e.Kinds.Contains("all") || EnabledEverywhere(e)).ToList(),
            root: true
        );
        Features(w, "all");
        w.Close();

        // A node the library made, as its kind's class.
        w.Line();
        w.Open("public abstract unsafe partial class Node");
        w.Line("/// <summary>The node behind a handle, made for it if C# has none yet: a node the");
        w.Line(
            "/// library made (a scroll view's content, an extension's part), as its kind's class.</summary>"
        );
        w.Open("public static Node Adopt(MimiNode handle)");
        w.Line("if (FromHandle(handle) is { } node) return node;");
        w.Line("MimiNodeKind kind;");
        w.Line("Check(Mimi.mimiGetNodeKind(handle, &kind));");
        w.Open("return kind switch");
        foreach (var kind in _kinds)
            w.Line($"MimiNodeKind.{kind.Name} => new {kind.Class}(handle),");
        w.Line("_ => new ForeignNode(handle),");
        w.Close("};");
        w.Close();
        w.Close();

        foreach (var kind in _kinds)
        {
            var props = _props
                .Where(p =>
                    !p.Kinds.Contains("all") && p.Kinds.Contains(kind.Name) && !Hidden(p, kind)
                )
                .ToList();
            var events = _events
                .Where(e =>
                    !e.Kinds.Contains("all") && (e.Kinds.Contains(kind.Name) || Enables(e, kind))
                )
                .ToList();
            w.Line();
            w.Doc(kind.Comment, $"A node of kind <c>{kind.Name}</c>.");
            var holds = FeatureKinds("mimiAppendChildren").Contains(kind.Name);
            w.Open(
                $"public unsafe partial class {kind.Class} : Node{(holds ? ", IEnumerable<Node>" : "")}"
            );
            if (kind.Create == "mimiCreateNode")
            {
                var path = kind.TextProperty is { } text && _props.First(x => x.Value == text).Path;
                w.Line(
                    $"private static MimiNode Create(string? text = null) => CreateNode(MimiNodeKind.{kind.Name}, text{(path ? ", path: true" : "")});"
                );
                w.Line();
                w.Line(
                    $"/// <summary>A new {kind.Class}, in no tree until it's added to one.</summary>"
                );
                w.Line($"public {kind.Class}() : base(Create()) {{ }}");
                if (kind.TextProperty is { } tp)
                {
                    var p = _props.First(x => x.Value == tp);
                    w.Line();
                    w.Line(
                        $"/// <summary>A new {kind.Class} with its {p.Name}, in no tree until it's added to one.</summary>"
                    );
                    w.Line(
                        $"public {kind.Class}(string {Names.Lower(p.Name)}) : base(Create({Names.Lower(p.Name)})) {{ _{Names.Lower(p.Name)} = {Names.Lower(p.Name)}; }}"
                    );
                }
                w.Line();
            }
            // For nodes the library makes: a scroll view's content, a list's rows.
            w.Line($"internal {kind.Class}(MimiNode node) : base(node) {{ }}");
            w.Line();
            Members(w, kind, props, events, root: false);
            Features(w, kind.Name);
            w.Close();
        }
        return w.ToString();
    }

    private static bool Hidden(Prop p, Kind kind) => HiddenProperties.Contains(p.Value);

    /// <summary>Whether a property every kind takes turns the event on.</summary>
    private bool EnabledEverywhere(Event e) =>
        e.Enabler is { } by && _props.First(p => p.Value == by).Kinds.Contains("all");

    /// <summary>Whether a kind takes the property that turns an event on.</summary>
    private bool Enables(Event e, Kind kind) =>
        e.Enabler is { } by
        && _props.First(p => p.Value == by) is var p
        && !p.Kinds.Contains("all")
        && p.Kinds.Contains(kind.Name);

    private void Members(Writer w, Kind kind, List<Prop> props, List<Event> events, bool root)
    {
        foreach (var p in props)
        {
            if (p.Enables is not null)
                Enabler(w, p);
            else
                Property(w, kind, p);
        }
        foreach (var e in events)
            EventMember(w, kind, e);

        // Clicks run a command, as WPF's and WinUI's buttons do.
        if (events.Any(e => e.Name == "Clicked"))
            CommandMember(w, props.Any(p => p.Name == "IsEnabled") || root);

        // The dispatch: each event to its handlers, after the property it reports.
        w.Line(
            root
                ? "private protected virtual bool DispatchKind(MimiEventDataBaseHeader* e)"
                : "private protected override bool DispatchKind(MimiEventDataBaseHeader* e)"
        );
        w.Line("{");
        w.Line("    switch (e->type)");
        w.Line("    {");
        foreach (var e in events)
        {
            var name = MemberEventName(kind, e);
            var s = e.Struct;
            var fields = EventFields(s);
            w.Line($"        case MimiStructureType.{s.StructureType}:");
            w.Line("        {");
            w.Line($"            var ev = ({s.Name}*)e;");
            var args = fields.Select(f => FieldValue(f, s)).ToList();
            for (var i = 0; i < fields.Count; i++)
                w.Line($"            var a{i} = {args[i]};");
            // A member that reports a property's new value (reports=): the property
            // follows it, so its getter tells what the user did.
            var reported = fields.FindIndex(f => f.Reports is not null);
            if (
                reported >= 0
                && props.FirstOrDefault(p => p.Value == fields[reported].Reports) is { } followed
            )
            {
                var field = "_" + Names.Lower(followed.Name);
                w.Line($"            {field}Known = true;");
                w.Line($"            Set(ref {field}, a{reported}, nameof({followed.Name}));");
            }
            w.Line(
                $"            _{Names.Lower(name)}?.Invoke({string.Join(", ", Enumerable.Range(0, fields.Count).Select(i => $"a{i}"))});"
            );
            w.Line("            return true;");
            w.Line("        }");
        }
        w.Line("        default:");
        w.Line(root ? "            return false;" : "            return base.DispatchKind(e);");
        w.Line("    }");
        w.Line("}");
    }

    private void Property(Writer w, Kind kind, Prop p)
    {
        var field = "_" + Names.Lower(p.Name);
        var cls = kind.Class;
        w.Doc(p.Comment, $"<c>{p.Value}</c>.");
        w.Open($"public {p.Type} {p.Name}");
        w.Line($"get => {field};");
        w.Open("set");
        // While the platform picks the value, a set equal to the getter's still goes.
        w.Line(
            $"if ({field}Known && EqualityComparer<{p.Type}>.Default.Equals({field}, value)) return;"
        );
        w.Line(
            p.Family switch
            {
                "TEXT" when p.Path => $"SetPath(MimiTextProperty.{p.Value}, value);",
                "TEXT" => $"SetText(MimiTextProperty.{p.Value}, value);",
                "BOOL" => $"SetBool(MimiBoolProperty.{p.Value}, value);",
                "NUMBER" => $"SetNumber(MimiNumberProperty.{p.Value}, value);",
                "ENUM" => $"SetEnum(MimiEnumProperty.{p.Value}, (int)value);",
                "COLOR" => $"SetColor(MimiColorProperty.{p.Value}, value);",
                "STRINGS" => $"SetStrings(MimiStringsProperty.{p.Value}, value);",
                "INDEX" => $"SetIndex(MimiIndexProperty.{p.Value}, value);",
                _ => throw new InvalidOperationException(p.Family),
            }
        );
        w.Line($"{field}Known = true;");
        w.Line($"Set(ref {field}, value);");
        w.Close();
        w.Close();
        var initial = p.DefaultFor(kind.Name);
        w.Line($"private {p.Type} {field} = {initial ?? p.Fallback};");
        w.Line($"private bool {field}Known = {(initial is null ? "false" : "true")};");
        if (_mirrored.Contains((kind.Name, p.Value)))
        {
            w.Line();
            w.Line(
                $"/// <summary>{p.Name} as an extension's setter set it, which calls the library itself.</summary>"
            );
            w.Line(
                $"internal void Mirror{p.Name}({p.Type} value) {{ {field}Known = true; Set(ref {field}, value, nameof({p.Name})); }}"
            );
        }
        w.Line();
        w.Line($"/// <summary><see cref=\"{p.Name}\"/>, to bind.</summary>");
        w.Line(
            $"public static readonly NodeProperty<{cls}, {p.Type}> {p.Name}Property = new(nameof({p.Name}), static n => n.{p.Name}, static (n, v) => n.{p.Name} = v);"
        );
        w.Line();
    }

    /// <summary>A property that turns an event on: the event's handlers set it.</summary>
    private static void Enabler(Writer w, Prop p)
    {
        w.Line(
            $"/// <summary>Whether <c>{p.Value}</c> is set: while its event, <c>{p.Enables}</c>, has handlers.</summary>"
        );
        w.Line($"private bool _{Names.Lower(p.Name)};");
        w.Line();
        w.Open($"private void Enable{p.Name}(bool on)");
        w.Line($"if (_{Names.Lower(p.Name)} == on) return;");
        // A destroyed node's handlers may still be removed: there's nothing to set.
        w.Line($"if (!IsDestroyed) SetBool(MimiBoolProperty.{p.Value}, on);");
        w.Line($"_{Names.Lower(p.Name)} = on;");
        w.Close();
        w.Line();
    }

    /// <summary>An event's name in a class: without the kind's own word
    /// (<c>WindowResized</c> is a window's <c>Resized</c>).</summary>
    private static readonly Dictionary<string, string> EventPrefixes = new()
    {
        ["Window"] = "Window",
        ["GpuSurface"] = "Surface",
        ["Sidebar"] = "Sidebar",
        ["DrawnView"] = "Drawn",
    };

    private static readonly Dictionary<string, string> EventNames = new()
    {
        ["NodeResized"] = "SizeChanged",
        // Not Action, which would hide the delegate type in the class.
        ["DrawnAction"] = "AccessibilityAction",
        ["DrawnPointer"] = "Pointer",
    };

    private static string MemberEventName(Kind kind, Event e) =>
        EventNames.TryGetValue(e.Name, out var renamed) ? renamed
        : EventPrefixes.TryGetValue(kind.Class, out var prefix)
        && e.Name.StartsWith(prefix, StringComparison.Ordinal)
            ? e.Name[prefix.Length..]
        : e.Name;

    private void EventMember(Writer w, Kind kind, Event e)
    {
        var name = MemberEventName(kind, e);
        var field = "_" + Names.Lower(name);
        var fields = EventFields(e.Struct);
        var types = fields.Select(f => FieldType(f, e.Struct)).ToList();
        var action = types.Count == 0 ? "Action" : $"Action<{string.Join(", ", types)}>";
        var also =
            fields.Count == 0
                ? null
                : $"Its handlers take {string.Join(", ", fields.Select(f => $"<c>{f.Name}</c>"))}.";
        w.Doc(e.Struct.Comment, also);
        if (e.Enabler is { } by && !e.Kinds.Contains(kind.Name) && !e.Kinds.Contains("all"))
        {
            var enabler = _props.First(p => p.Value == by);
            w.Open($"public event {action}? {name}");
            w.Line($"add {{ {field} += value; Enable{enabler.Name}({field} is not null); }}");
            w.Line($"remove {{ {field} -= value; Enable{enabler.Name}({field} is not null); }}");
            w.Close();
        }
        else
        {
            w.Open($"public event {action}? {name}");
            w.Line($"add => {field} += value;");
            w.Line($"remove => {field} -= value;");
            w.Close();
        }
        w.Line($"private {action}? {field};");
        w.Line();
    }

    private static void CommandMember(Writer w, bool hasEnabled)
    {
        w.Line(
            "/// <summary>Run when it's clicked, with <see cref=\"CommandParameter\"/>; while it can't"
        );
        w.Line("/// execute, the node is disabled.</summary>");
        w.Open("public ICommand? Command");
        w.Line("get => _command;");
        w.Open("set");
        w.Line("if (_command == value) return;");
        w.Line(
            "if (_command is not null) { _command.CanExecuteChanged -= OnCanExecuteChanged; Clicked -= ExecuteCommand; }"
        );
        w.Line("_command = value;");
        w.Line(
            "if (value is not null) { value.CanExecuteChanged += OnCanExecuteChanged; Clicked += ExecuteCommand; }"
        );
        // The view model's command outlives the node: it lets go as the node goes.
        w.Line("Destroyed -= ReleaseCommand;");
        w.Line("if (value is not null) Destroyed += ReleaseCommand;");
        w.Line("OnCanExecuteChanged(null, EventArgs.Empty);");
        w.Close();
        w.Close();
        w.Line("private ICommand? _command;");
        w.Line();
        w.Line("/// <summary>What <see cref=\"Command\"/> is given.</summary>");
        w.Open("public object? CommandParameter");
        w.Line("get => _commandParameter;");
        w.Line("set { _commandParameter = value; OnCanExecuteChanged(null, EventArgs.Empty); }");
        w.Close();
        w.Line("private object? _commandParameter;");
        w.Line();
        w.Line(
            "private void ExecuteCommand() { if (_command?.CanExecute(_commandParameter) == true) _command.Execute(_commandParameter); }"
        );
        w.Line();
        w.Line(
            "private void ReleaseCommand() { if (_command is null) return; _command.CanExecuteChanged -= OnCanExecuteChanged; _command = null; }"
        );
        w.Line();
        // A command may say it changed from any thread (an async command's end),
        // after the app has ended too.
        w.Line(
            hasEnabled
                ? "private void OnCanExecuteChanged(object? sender, EventArgs e) { if (IsDestroyed) return; if (!Application.IsUiThread) { Application.TryPost(() => OnCanExecuteChanged(sender, e)); return; } IsEnabled = _command?.CanExecute(_commandParameter) ?? true; }"
                : "private void OnCanExecuteChanged(object? sender, EventArgs e) { }"
        );
        w.Line();
    }

    /// <summary>An event's own fields, after its header; a count and the array it
    /// counts are one.</summary>
    private static List<Field> EventFields(StructType s)
    {
        var own = s.Members.Skip(4).ToList();
        var counts = own.Where(m => m.Len is { } l && l != "null-terminated")
            .Select(m => m.Len!)
            .ToHashSet();
        return own.Where(m => !counts.Contains(m.Name)).ToList();
    }

    private string FieldType(Field f, StructType s)
    {
        var t = f.Type;
        if (t.IsCString)
            return "string";
        if (f.Len is { } l && l != "null-terminated")
            return t.IsCStringArray
                ? "IReadOnlyList<string>"
                : $"IReadOnlyList<{FieldType(f with { Len = null, Type = t with { Pointers = t.Pointers - 1 } }, s)}>";
        return t.Name switch
        {
            "MimiBool32" => "bool",
            "uint32_t" or "int32_t" => "int",
            "double" => "double",
            "float" => "float",
            "MimiRowKey" or "uint64_t" => "ulong",
            "MimiOffset2Df" => "Point",
            "MimiExtent2Df" => "Size",
            "MimiRect2Df" => "Rect",
            "MimiColor" => "Color",
            "MimiSurfaceSize" => "SurfaceSize",
            _ when registry.Bitmasks.Any(b => b.Name == t.Name) => EnumName(t.Name),
            _ when registry.Enums.ContainsKey(t.Name) => EnumName(t.Name),
            _ => throw new InvalidOperationException($"{s.Name}.{f.Name}: {t.Name}"),
        };
    }

    private string FieldValue(Field f, StructType s)
    {
        var name = $"ev->{Names.Id(f.Name)}";
        var t = f.Type;
        if (t.IsCString)
            return f.Path ? $"Utf8.ReadPath({name})" : $"Utf8.Read({name})";
        if (f.Len is { } l && l != "null-terminated")
            return t.IsCStringArray
                ? (f.Path ? $"Utf8.ReadPaths({name}, ev->{l})" : $"Utf8.Read({name}, ev->{l})")
                : $"new ReadOnlySpan<{new RawWriter(registry).Type(t with { Pointers = 0 })}>({name}, (int)ev->{l}).ToArray()";
        return t.Name switch
        {
            "MimiBool32" => $"(bool){name}",
            "uint32_t" => $"(int){name}",
            "MimiOffset2Df" => $"Point.From({name})",
            "MimiExtent2Df" => $"Size.From({name})",
            "MimiRect2Df" => $"Rect.From({name})",
            "MimiColor" => $"Color.From({name})",
            "MimiSurfaceSize" => $"SurfaceSize.From({name})",
            _ when registry.Bitmasks.Any(b => b.Name == t.Name)
                    || registry.Enums.ContainsKey(t.Name) => $"({FieldType(f, s)}){name}",
            _ => name,
        };
    }

    // ── Layout ──────────────────────────────────────────────────────────────

    /// <summary>Every node's layout, a property per member of <c>MimiLayoutInfo</c>,
    /// each setting the bit of its mask; members that share a bit go together.</summary>
    private string Layout()
    {
        var w = new Writer("Every node's layout, from MimiLayoutInfo.");
        w.Line("using Mitsuamia.Interop;");
        w.Line();
        w.Line($"namespace {Namespace};");
        w.Line();
        w.Open("public abstract unsafe partial class Node");
        var info = registry.Struct("MimiLayoutInfo");
        var counts = info.Members.Where(m => m.Len is not null).Select(m => m.Len!).ToHashSet();
        foreach (var m in info.Members.Where(m => m.Mask is not null && !counts.Contains(m.Name)))
        {
            var bit = $"MimiLayoutFlags.{m.Mask}";
            var name = m.Name == "hidden" ? "IsHidden" : Names.Upper(m.Name);
            var (type, get, set) = m.Type.Name switch
            {
                "MimiLength" => (
                    "Length",
                    $"Length.From(_layout.{m.Name})",
                    $"_layout.{m.Name} = value.ToNative()"
                ),
                "MimiEdges" => (
                    "Edges",
                    $"Edges.From(_layout.{m.Name})",
                    $"_layout.{m.Name} = value.ToNative()"
                ),
                "MimiBool32" => ("bool", $"_layout.{m.Name}", $"_layout.{m.Name} = value"),
                "float" => ("float", $"_layout.{m.Name}", $"_layout.{m.Name} = value"),
                "MimiTrack" => ("IReadOnlyList<Track>", $"_{m.Name}", $"_{m.Name} = value"),
                _ => (
                    EnumName(m.Type.Name),
                    $"({EnumName(m.Type.Name)})_layout.{m.Name}",
                    $"_layout.{m.Name} = ({m.Type.Name})value"
                ),
            };
            var comment = m.Comment
                ?? registry.Enums["MimiLayoutFlagBits"].Values.First(v => v.Name == m.Mask).Comment;
            w.Doc(comment, $"<c>MimiLayoutInfo.{m.Name}</c>.");
            w.Open($"public {type} {name}");
            w.Line($"get => {get};");
            // A value the library refuses isn't kept.
            var storage = m.Type.Name == "MimiTrack" ? $"_{m.Name}" : $"_layout.{m.Name}";
            w.Line(
                $"set {{ var old = {storage}; {set}; try {{ SetLayout({bit}); }} catch {{ {storage} = old; throw; }} Changed(nameof({name})); }}"
            );
            w.Close();
            if (m.Type.Name == "MimiTrack")
                w.Line($"private IReadOnlyList<Track> _{m.Name} = [];");
            w.Line();
        }
        // What the library starts every node at (default= on each member).
        w.Line("/// <summary>The layout every node starts at, before any set.</summary>");
        w.Line("private static MimiLayoutInfo LayoutDefaults() =>");
        w.Line("    new()");
        w.Line("    {");
        foreach (
            var m in info.Members.Where(m =>
                m.Mask is not null && !counts.Contains(m.Name) && m.Len is null
            )
        )
            w.Line(
                $"        {m.Name} = {RawValue(m.Type.Name, m.Default ?? throw new InvalidOperationException($"MimiLayoutInfo.{m.Name} has no default="))},"
            );
        w.Line("    };");
        w.Line();
        // The tracks are copied into the struct only for the call.
        w.Open("private void SetLayout(MimiLayoutFlags bit)");
        w.Line("var info = _layout;");
        w.Line("info.mask = bit;");
        w.Line("var rows = Track.ToNative(_gridRows);");
        w.Line("var columns = Track.ToNative(_gridColumns);");
        w.Line("fixed (MimiTrack* r = rows)");
        w.Line("fixed (MimiTrack* c = columns)");
        w.Open("");
        w.Line("info.gridRowCount = (uint)rows.Length;");
        w.Line("info.gridRows = r;");
        w.Line("info.gridColumnCount = (uint)columns.Length;");
        w.Line("info.gridColumns = c;");
        w.Line("Check(Mimi.mimiSetLayout(Handle, &info));");
        w.Close();
        w.Close();
        w.Close();
        return w.ToString();
    }

    // ── Features ────────────────────────────────────────────────────────────

    /// <summary>
    /// Hand-written members whose kinds are the registry's: each is put on the
    /// classes of the kinds its call takes (<c>kinds=</c> on its node parameter),
    /// so, as with properties, one on a kind that doesn't take it doesn't
    /// compile. What they do is <c>Node</c>'s, in the hand-written half.
    /// </summary>
    private static readonly Dictionary<string, string[]> FeatureMembers = new()
    {
        ["mimiAppendChildren"] =
        [
            "/// <summary>Adds a node last in this one, from wherever it was.</summary>",
            "public void Add(Node child) => AddChild(child);",
            "",
            "/// <summary>Adds nodes last in this one.</summary>",
            "public void Add(params ReadOnlySpan<Node> children) { foreach (var child in children) AddChild(child); }",
            "",
            "/// <summary>Puts a node at <paramref name=\"index\"/> among this one's children.</summary>",
            "public void Insert(int index, Node child) => InsertChild(index, child);",
            "",
            "/// <summary>Destroys every child.</summary>",
            "public void Clear() => ClearChildren();",
            "",
            "public IEnumerator<Node> GetEnumerator() => EnumerateChildren();",
            "",
            "System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => EnumerateChildren();",
        ],
        ["mimiSetKeys"] =
        [
            "/// <summary>The keys it takes while it or something in it has the focus: each",
            "/// pressed raises <see cref=\"KeyPressed\"/>.</summary>",
            "public IReadOnlyList<Shortcut> Keys { get => KeysCore; set => KeysCore = value; }",
            "",
            "/// <summary>One of <see cref=\"Keys\"/> was pressed.</summary>",
            "public event Action<Shortcut>? KeyPressed { add => _keyPressed += value; remove => _keyPressed -= value; }",
        ],
        ["mimiSetFileDrop"] =
        [
            "/// <summary>Takes files dropped on it: those with one of <paramref name=\"extensions\"/>",
            "/// (without the dot), any file with <see cref=\"FileDropFlags.AnyFile\"/>, folders with",
            "/// <see cref=\"FileDropFlags.Folders\"/>. They come as <see cref=\"FilesDropped\"/>.</summary>",
            "public void AcceptFiles(FileDropFlags flags = FileDropFlags.AnyFile, params IReadOnlyList<string> extensions) => AcceptFilesCore(flags, extensions);",
            "",
            "/// <summary>Stops taking dropped files.</summary>",
            "public void RefuseFiles() => RefuseFilesCore();",
            "",
            "/// <summary>Files were dropped on it: their paths.</summary>",
            "public event Action<IReadOnlyList<string>>? FilesDropped { add => _filesDropped += value; remove => _filesDropped -= value; }",
            "",
            "/// <summary>Files it takes are dragged over it, or left.</summary>",
            "public event Action<bool>? FileDropHoverChanged { add => _fileDropHoverChanged += value; remove => _fileDropHoverChanged -= value; }",
        ],
        ["mimiSetImagePixels"] =
        [
            "/// <summary>Shows pixels: premultiplied RGBA, row by row, <paramref name=\"scale\"/>",
            "/// pixels to the point.</summary>",
            "public void SetPixels(int width, int height, ReadOnlySpan<byte> rgba, float scale = 1, int rowPitch = 0) => SetPixelsCore(width, height, rgba, scale, rowPitch);",
        ],
        ["mimiSetVectorIcon"] =
        [
            "/// <summary>Shows an SVG path as its icon, in the platform's text colour:",
            "/// <paramref name=\"viewBox\"/> is the grid it's drawn on (24 by 24 for most icon",
            "/// sets); null fits the path's own bounds.</summary>",
            "public void SetVectorIcon(string pathData, Rect? viewBox = null) => SetVectorIconCore(pathData, viewBox);",
        ],
        ["mimiDetachNode"] =
        [
            "/// <summary>Takes it out of its parent and keeps it, in no tree, until it's added",
            "/// somewhere again or destroyed: to move it, or to show it again later.</summary>",
            "public void Detach() => DetachCore();",
        ],
        ["mimiGetScrollOffset"] =
        [
            "/// <summary>How far it's scrolled.</summary>",
            "public Point ScrollOffset => ScrollOffsetCore;",
        ],
        ["mimiGetVisibleRect"] =
        [
            "/// <summary>The part of it that shows, in its own points: all of it unless a",
            "/// scroll view it's in, or its window, cuts it.</summary>",
            "public Rect VisibleRect => VisibleRectCore;",
        ],
    };

    private string[] FeatureKinds(string command) => registry.Command(command).Params[0].Kinds;

    private void Features(Writer w, string kind)
    {
        foreach (var (command, members) in FeatureMembers)
        {
            var kinds = FeatureKinds(command);
            if (kinds.Length == 0)
                throw new InvalidOperationException($"{command}: the registry says no kinds");
            if (
                kind == "all"
                    ? !kinds.Contains("all")
                    : kinds.Contains("all") || !kinds.Contains(kind)
            )
                continue;
            w.Line($"// {command}");
            foreach (var line in members)
                w.Line(line);
            w.Line();
        }
        if (kind != "all")
            MenuTargets(w, kind);
    }

    /// <summary>The member a menu target is on the kinds that take it (its <c>kinds=</c>);
    /// null where it's written by hand (every node's context menu, with its builder).
    /// A target set by a call of its own (the menu bar's) takes no kind.</summary>
    private static readonly Dictionary<string, string?> MenuTargetMembers = new()
    {
        ["MIMI_MENU_TARGET_CONTEXT_MENU"] = null,
        ["MIMI_MENU_TARGET_BUTTON_MENU"] = "Menu",
    };

    private void MenuTargets(Writer w, string kind)
    {
        foreach (var v in registry.Enums["MimiMenuTarget"].Values)
        {
            var kinds = v.List("kinds");
            if (!kinds.Contains(kind) && !kinds.Contains("all"))
                continue;
            if (!MenuTargetMembers.TryGetValue(v.Name, out var name))
                throw new InvalidOperationException(
                    $"{v.Name} is taken by {kind}: name its member in MenuTargetMembers"
                );
            if (name is null || kinds.Contains("all"))
                continue;
            var field = "_" + Names.Lower(name);
            w.Doc(v.Comment, $"<c>{v.Name}</c>.");
            w.Open($"public IReadOnlyList<MenuEntry> {name}");
            w.Line($"get => {field};");
            w.Line($"set {{ SetMenu(MimiMenuTarget.{v.Name}, value); {field} = value; }}");
            w.Close();
            w.Line($"private IReadOnlyList<MenuEntry> {field} = [];");
            w.Line();
        }
    }

    // ── Extensions ──────────────────────────────────────────────────────────

    /// <summary>
    /// A class per call that makes an extension's control, in a namespace per
    /// extension (<c>MIMI_ROP_extras</c>: <c>Mitsuamia.Extras</c>): its create info's
    /// fields as the constructor's, its other outputs as properties, and the calls
    /// the registry says take its node (<c>made</c>) as setters. Controls made with
    /// a callback (a platform's native view) are left to hand-written classes.
    /// </summary>
    private string Extensions()
    {
        var w = new Writer("Classes for extensions' controls.");
        w.Line("using Mitsuamia.Interop;");
        foreach (var x in registry.Extensions)
        {
            var creates = registry
                .Commands.Where(c => c.Extension == x.Name && IsPlainCreate(c))
                .ToList();
            if (creates.Count == 0)
                continue;
            var ns = Names.Pascal(x.Name[(x.Name.IndexOf('_', 5) + 1)..]);
            w.Line();
            w.Line($"namespace {Namespace}.{ns}");
            w.Line("{");
            foreach (var create in creates)
                ExtensionClass(w, x, create);
            w.Line("}");
        }
        return w.ToString();
    }

    /// <summary>A call that makes nodes from a create info without callbacks.</summary>
    private bool IsPlainCreate(Command c) =>
        c.Name.StartsWith("mimiCreate", StringComparison.Ordinal)
        && c.Params.Count >= 3
        && c.Params[0].Type.Name == "MimiInstance"
        && c.Params[1].Type.Pointers == 1
        && registry.IsStruct(c.Params[1].Type.Name)
        && c.Params.Skip(2).All(p => p.Type is { Name: "MimiNode", Pointers: 1 })
        && registry
            .Struct(c.Params[1].Type.Name)
            .Members.All(m => registry.FuncPointer(m.Type.Name) is null);

    private static string Bare(string name, string extensionTag) =>
        name.EndsWith(extensionTag, StringComparison.Ordinal) ? name[..^extensionTag.Length] : name;

    private void ExtensionClass(Writer w, Extension x, Command create)
    {
        var tag = Tag(x);
        var cls = Bare(create.Name["mimiCreate".Length..], tag);
        var info = registry.Struct(create.Params[1].Type.Name);
        var inputs = info
            .Members.Where(m =>
                m.Name is not ("type" or "next" or "parent")
                && !m.Name.EndsWith("serData", StringComparison.Ordinal)
                && !Reserved(m)
            )
            .ToList();
        var outputs = create.Params.Skip(2).ToList();
        var setters = registry
            .Commands.Where(c =>
                c.Params.FirstOrDefault()?.Made == $"{create.Name}.{outputs[0].Name}"
                && c.Params.Count == 2
            )
            .ToList();

        w.Doc(
            info.Comment,
            $"From <c>{x.Name}</c>, which the app enables (<c>ApplicationOptions.Extensions</c>)."
        );
        w.Open($"public sealed unsafe class {cls} : Node");
        // The constructor: required fields first, then the optional ones.
        var ordered = inputs.OrderBy(m => m.Optional).ToList();
        var parameters = ordered.Select(m =>
            $"{InputType(m)} {Names.Id(m.Name)}{(m.Optional ? " = null" : "")}"
        );
        w.Line($"public {cls}({string.Join(", ", parameters)})");
        w.Line(
            $"    : base(Create({string.Join(", ", ordered.Select(m => Names.Id(m.Name)))}, out var made))"
        );
        w.Line("{");
        for (var i = 1; i < outputs.Count; i++)
            w.Line(
                $"    {Names.Upper(outputs[i].Name)} = {(OutputClass(outputs[i]) is { } c ? $"({c})" : "")}Adopt(made[{i - 1}]);"
            );
        // The tree as the call left it: what it made inside an output, and what
        // it moved there from wherever it was.
        string Output(string name) => name == outputs[0].Name ? "this" : Names.Upper(name);
        foreach (var o in outputs.Where(o => o.Parent is not null))
            w.Line($"    {Output(o.Parent!)}.Took({Names.Upper(o.Name)});");
        foreach (var m in inputs.Where(m => m.Reparents is not null))
            w.Line(
                m.Optional
                    ? $"    if ({Names.Id(m.Name)} is not null) {Output(m.Reparents!)}.Took({Names.Id(m.Name)});"
                    : $"    {Output(m.Reparents!)}.Took({Names.Id(m.Name)});"
            );
        foreach (var m in inputs.Where(m => m.Type.IsCString))
            if (
                setters.FirstOrDefault(c => SetterName(c, cls, tag) == Names.Upper(m.Name)) is { } s
            )
            {
                if (s.Params[1].Mirrors is { } && Mirror(s, s.Params[1]) is { Input: false } mirror)
                {
                    var prop = _props.First(p => p.Value == mirror.Property).Name;
                    w.Line("    " + MirrorWrite(mirror, prop, $"{Names.Id(m.Name)} ?? \"\""));
                }
                else
                    w.Line($"    _{m.Name} = {Names.Id(m.Name)} ?? \"\";");
            }
        // A mirrored property is its node's, which the user may change: this class's
        // property changes with it.
        foreach (var c in setters.Where(c => c.Params[1].Mirrors is not null))
        {
            var mirror = Mirror(c, c.Params[1]);
            var prop = _props.First(p => p.Value == mirror.Property).Name;
            if (mirror.Input)
                w.Line($"    {mirror.Target} = {Names.Id(mirror.Node)};");
            w.Line(
                $"    {mirror.Target}.PropertyChanged += (_, e) => {{ if (e.PropertyName == \"{prop}\") Changed(nameof({SetterName(c, cls, tag)})); }};"
            );
        }
        w.Line("}");
        w.Line();
        foreach (var c in setters.Where(c => c.Params[1].Mirrors is not null))
            if (Mirror(c, c.Params[1]) is { Input: true } mirror)
                w.Line($"private readonly Node {mirror.Target};");
        w.Line();
        w.Open(
            $"private static MimiNode Create({string.Join(", ", ordered.Select(m => $"{InputType(m)} {Names.Id(m.Name)}"))}, out MimiNode[] made)"
        );
        w.Line("Application.VerifyAccess();");
        foreach (var m in inputs.Where(m => m.Type.IsCString))
            w.Line($"var {m.Name}Bytes = Utf8.Bytes({Names.Id(m.Name)});");
        foreach (var m in inputs.Where(m => m.Type.IsCString))
            w.Line($"fixed (byte* {m.Name}Pointer = {m.Name}Bytes)");
        w.Open("");
        w.Line($"var info = new {info.Name}");
        w.Line("{");
        foreach (var m in inputs)
            w.Line($"    {Names.Id(m.Name)} = {InputValue(m)},");
        w.Line("};");
        foreach (var o in outputs)
            w.Line($"MimiNode {o.Name};");
        w.Line(
            $"var result = Mimi.{create.Name}(Application.Instance, &info, {string.Join(", ", outputs.Select(o => "&" + o.Name))});"
        );
        w.Line("if (result == MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED)");
        w.Line(
            $"    throw new InvalidOperationException(\"{cls} is {x.Name}'s: enable it in ApplicationOptions.Extensions.\");"
        );
        w.Line($"Check(result, \"{create.Name}\");");
        w.Line($"made = [{string.Join(", ", outputs.Skip(1).Select(o => o.Name))}];");
        w.Line($"return {outputs[0].Name};");
        w.Close();
        w.Close();
        w.Line();
        for (var i = 1; i < outputs.Count; i++)
        {
            w.Line(
                $"/// <summary>Its <c>{outputs[i].Name}</c>, made with it: set what only it takes there.</summary>"
            );
            w.Line(
                $"public {OutputClass(outputs[i]) ?? "Node"} {Names.Upper(outputs[i].Name)} {{ get; }}"
            );
            w.Line();
        }
        foreach (var c in setters)
        {
            var name = SetterName(c, cls, tag);
            var value = c.Params[1];
            var field = "_" + Names.Lower(name);
            w.Doc(c.Comment);
            if (value.Type.IsCString && value.Mirrors is not null)
            {
                // What the user edits is the node's: read it there.
                var mirror = Mirror(c, value);
                var prop = _props.First(p => p.Value == mirror.Property).Name;
                w.Open($"public string {name}");
                w.Line($"get => {MirrorRead(mirror, prop)};");
                w.Open("set");
                var bytes = value.Path ? "Utf8.PathBytes" : "Utf8.Bytes";
                w.Line(
                    $"fixed (byte* v = {bytes}(value)) Check(Mimi.{c.Name}(Handle, v), \"{c.Name}\");"
                );
                w.Line(MirrorWrite(mirror, prop, "value"));
                w.Close();
                w.Close();
            }
            else if (value.Type.IsCString)
            {
                w.Open($"public string {name}");
                w.Line($"get => {field};");
                w.Open("set");
                var bytes = value.Path ? "Utf8.PathBytes" : "Utf8.Bytes";
                w.Line(
                    $"fixed (byte* v = {bytes}(value)) Check(Mimi.{c.Name}(Handle, v), \"{c.Name}\");"
                );
                w.Line($"Set(ref {field}, value);");
                w.Close();
                w.Close();
                w.Line($"private string {field} = \"\";");
            }
            else
            {
                w.Line(
                    $"public void Set{name}({InputType(value)} value) => Check(Mimi.{c.Name}(Handle, {InputValue(value with { Name = "value" })}), \"{c.Name}\");"
                );
            }
            w.Line();
        }

        // The node events its nodes send (made= on the event), as any kind's are.
        var made = $"{create.Name}.{outputs[0].Name}";
        var events = registry
            .Structs.Where(s =>
                s.Extension == x.Name
                && s.ParentStruct == "MimiEventDataNodeHeader"
                && s.Made == made
            )
            .Select(s => new Event(s, Bare(EventName(s), tag), [], null, null))
            .ToList();
        if (events.Count > 0)
            Members(w, new Kind("", cls, "", null, null), [], events, root: false);
        w.Close();
    }

    /// <summary>Flags with no bits yet ("Reserved: 0"): nothing to give, so no input.</summary>
    private bool Reserved(Field m) =>
        registry.Bitmasks.FirstOrDefault(b => b.Name == m.Type.Name) is { Bits: var bits }
        && (bits is null || !registry.Enums.TryGetValue(bits, out var e) || e.Values.Count == 0);

    /// <summary>An extension's vendor tag: <c>MIMI_ROP_extras</c>'s is <c>ROP</c>.</summary>
    private static string Tag(Extension x) => x.Name.Split('_')[1];

    /// <summary>The class of an output that's always one kind (<c>kind=</c>), with its namespace.</summary>
    private string? OutputClass(Field output) =>
        output.Kind is { } k && _kinds.FirstOrDefault(x => x.Name == k) is { } kind
            ? $"{Namespace}.{kind.Class}"
            : null;

    /// <summary><c>mimiSetTextAreaValueROP</c> on a <c>TextArea</c>: <c>Value</c>; the
    /// words its class's name starts with go.</summary>
    private static string SetterName(Command c, string cls, string tag)
    {
        var name = Bare(c.Name["mimiSet".Length..], tag);
        var words = Words().Matches(name).Select(m => m.Value).ToList();
        var classWords = Words().Matches(cls).Select(m => m.Value).ToList();
        var i = 0;
        while (i < words.Count - 1 && i < classWords.Count && words[i] == classWords[i])
            i++;
        return string.Concat(words.Skip(i));
    }

    private static string InputType(Field m) =>
        m.Type switch
        {
            { IsCString: true } => m.Optional ? "string?" : "string",
            { Name: "MimiNode", Pointers: 0 } => m.Optional ? "Node?" : "Node",
            { Name: "MimiBool32" } => m.Optional ? "bool?" : "bool",
            { Name: "float" } => "float",
            { Name: "uint32_t" } => "int",
            _ => throw new InvalidOperationException($"{m.Name}: {m.Type.Name}"),
        };

    private static string InputValue(Field m) =>
        m.Type switch
        {
            { IsCString: true } => $"{m.Name}Pointer",
            { Name: "MimiNode", Pointers: 0 } => m.Optional
                ? $"{Names.Id(m.Name)}?.Handle ?? default"
                : $"{Names.Id(m.Name)}.Handle",
            { Name: "MimiBool32" } => m.Optional
                ? $"{Names.Id(m.Name)} ?? false"
                : Names.Id(m.Name),
            { Name: "uint32_t" } => $"(uint){Names.Id(m.Name)}",
            _ => Names.Id(m.Name),
        };

    [GeneratedRegex("[A-Z][a-z0-9]*")]
    private static partial Regex Words();
}
