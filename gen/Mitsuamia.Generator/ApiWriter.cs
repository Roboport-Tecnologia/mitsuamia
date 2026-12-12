using System.Text.RegularExpressions;

namespace Mitsuamia.Generator;

/// <summary>
/// The ergonomic layer's generated half: C# enums, a class per node kind with
/// that kind's properties and events, and the layout on every node. What the
/// registry can't say (how a C# name reads) is the vocabulary below; what it
/// says (which kind takes what) is never written here.
/// </summary>
public sealed partial class ApiWriter(Registry registry)
{
    private const string Namespace = "Mitsuamia";

    // ── Vocabulary ──────────────────────────────────────────────────────────

    /// <summary>Class names that differ from the kind's: a C# name already taken
    /// in apps (<c>List</c>), or one its own property would repeat (<c>Text</c>).</summary>
    private static readonly Dictionary<string, string> KindNames = new()
    {
        ["CONTAINER"] = "Box",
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
        "NodeDestroyed", "MenuItemChosen", "MenuOpening", "KeyPressed", "FilesDropped",
        "FileDropHoverChanged", "RowSelectionChanged", "RowActivated", "RowsMoved",
        "TreeRowExpandedChanged", "TableSortChanged", "WindowCloseRequested",
    ];

    /// <summary>An event's field that reports a property's new value: the property
    /// follows it, so its getter tells what the user did.</summary>
    private static readonly Dictionary<string, (string Field, string Property)> Follows = new()
    {
        ["TextChanged"] = ("text", "Text"),
        ["Toggled"] = ("checked", "IsChecked"),
        ["NumberChanged"] = ("value", "Value"),
        ["SelectionChanged"] = ("index", "SelectedIndex"),
        ["ColorChanged"] = ("color", "Color"),
        ["PopoverShownChanged"] = ("shown", "IsShown"),
        ["WindowFullScreenChanged"] = ("fullScreen", "IsFullScreen"),
        ["WindowMaximizedChanged"] = ("maximized", "IsMaximized"),
        ["SidebarShownChanged"] = ("shown", "IsSidebarShown"),
    };

    /// <summary>Enums the API keeps to itself: the property enums, which its
    /// properties replace, and the structure types.</summary>
    private static bool PublicEnum(EnumType e) =>
        !e.Name.EndsWith("Property", StringComparison.Ordinal) && e.Name is not "MimiStructureType" and not "MimiNodeKind";

    // ── Model ───────────────────────────────────────────────────────────────

    private sealed record Kind(string Name, string Class, string Create, string? TextProperty, string? Comment);

    private sealed record Prop(
        string Family, string Value, string Name, string Type, string Default, string[] Kinds, string? Enum,
        string? Comment, string? Enables);

    private sealed record Event(StructType Struct, string Name, string[] Kinds, string? Enabler, string? Command);

    private readonly List<Kind> _kinds = [];
    private readonly List<Prop> _props = [];
    private readonly List<Event> _events = [];

    public Dictionary<string, string> Write()
    {
        Read();
        return new()
        {
            ["Enums.g.cs"] = Enums(),
            ["Nodes.g.cs"] = Nodes(),
            ["Layout.g.cs"] = Layout(),
        };
    }

    private void Read()
    {
        foreach (var v in registry.Enums["MimiNodeKind"].Values)
        {
            var name = v.Name["MIMI_NODE_KIND_".Length..];
            var create = v.Attr("create") ?? "";
            // A kind only an extension makes has its class with that extension.
            if (create == "extension") continue;
            _kinds.Add(new Kind(v.Name, KindNames.GetValueOrDefault(name, Names.Pascal(name)), create, v.Attr("text"), v.Comment));
        }

        // A property that turns an event on is set by the event's handlers.
        var enablers = new Dictionary<string, string>();
        foreach (var s in registry.Structs.Where(s => s.ParentStruct == "MimiEventDataNodeHeader"))
            foreach (var by in s.EnabledBy.Where(b => b.StartsWith("MIMI_", StringComparison.Ordinal)))
                enablers[by] = EventName(s);

        foreach (var (family, enumName, type, fallback) in new[]
        {
            ("TEXT", "MimiTextProperty", "string", "\"\""),
            ("BOOL", "MimiBoolProperty", "bool", "false"),
            ("NUMBER", "MimiNumberProperty", "double", "0"),
            ("ENUM", "MimiEnumProperty", "", ""),
            ("COLOR", "MimiColorProperty", "Color", "default"),
            ("STRINGS", "MimiStringsProperty", "IReadOnlyList<string>", "[]"),
            ("INDEX", "MimiIndexProperty", "int", "0"),
        })
        {
            foreach (var v in registry.Enums[enumName].Values)
            {
                var bare = v.Name[$"MIMI_{family}_PROPERTY_".Length..];
                var name = PropertyNames.GetValueOrDefault($"{family}.{bare}")
                    ?? (family == "BOOL" ? BoolName(bare) : Names.Pascal(bare));
                var propType = type;
                var propDefault = fallback;
                if (family == "ENUM")
                {
                    propType = EnumName(v.Attr("enum")!);
                    propDefault = "default";
                }
                // The registry says a true default only in words; see docs/ARCHITECTURE.md.
                if (family == "BOOL" && v.Comment is { } c && UnlessFalse().IsMatch(c))
                    propDefault = "true";
                _props.Add(new Prop(family, v.Name, name, propType, propDefault, v.List("kinds"), v.Attr("enum"), v.Comment, enablers.GetValueOrDefault(v.Name)));
            }
        }

        foreach (var s in registry.Structs.Where(s => s.ParentStruct == "MimiEventDataNodeHeader" && s.Extension is null))
        {
            var name = EventName(s);
            if (HandWrittenEvents.Contains(name)) continue;
            var enabler = s.EnabledBy.FirstOrDefault(b => b.StartsWith("MIMI_", StringComparison.Ordinal));
            var command = s.EnabledBy.FirstOrDefault(b => b.StartsWith("mimi", StringComparison.Ordinal));
            _events.Add(new Event(s, name, s.Kinds, enabler, command));
        }
    }

    private static string EventName(StructType s) => s.Name["MimiEventData".Length..];

    /// <summary><c>ENABLED</c>: <c>IsEnabled</c>; a verb or a noun keeps its name.</summary>
    private static string BoolName(string bare) => "Is" + Names.Pascal(bare);

    /// <summary><c>MimiTextStyle</c>: <c>TextStyle</c>.</summary>
    private static string EnumName(string c) => c.StartsWith("Mimi", StringComparison.Ordinal) ? c[4..] : c;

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
                if (e.Bitmask && bare.EndsWith("_BIT", StringComparison.Ordinal)) bare = bare[..^4];
                var name = Names.Pascal(bare);
                if (char.IsDigit(name[0])) name = "D" + name;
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
        if (e.Bitmask && bare.EndsWith("_BIT", StringComparison.Ordinal)) bare = bare[..^4];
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
        Members(w, common, _props.Where(p => p.Kinds.Contains("all")).ToList(), _events.Where(e => e.Kinds.Contains("all") || EnabledEverywhere(e)).ToList(), root: true);
        w.Close();

        foreach (var kind in _kinds)
        {
            var props = _props.Where(p => !p.Kinds.Contains("all") && p.Kinds.Contains(kind.Name) && !Hidden(p, kind)).ToList();
            var events = _events.Where(e => !e.Kinds.Contains("all") && (e.Kinds.Contains(kind.Name) || Enables(e, kind))).ToList();
            w.Line();
            w.Doc(kind.Comment, $"A node of kind <c>{kind.Name}</c>.");
            w.Open($"public unsafe partial class {kind.Class} : Node");
            if (kind.Create == "mimiCreateNode")
            {
                w.Line($"private static MimiNode Create(string? text = null) => CreateNode(MimiNodeKind.{kind.Name}, text);");
                w.Line();
                w.Line($"/// <summary>A new {kind.Class}, in no tree until it's added to one.</summary>");
                w.Line($"public {kind.Class}() : base(Create()) {{ }}");
                if (kind.TextProperty is { } tp)
                {
                    var p = _props.First(x => x.Value == tp);
                    w.Line();
                    w.Line($"/// <summary>A new {kind.Class} with its {p.Name}, in no tree until it's added to one.</summary>");
                    w.Line($"public {kind.Class}(string {Names.Lower(p.Name)}) : base(Create({Names.Lower(p.Name)})) {{ _{Names.Lower(p.Name)} = {Names.Lower(p.Name)}; }}");
                }
                w.Line();
            }
            // For nodes the library makes: a scroll view's content, a list's rows.
            w.Line($"internal {kind.Class}(MimiNode node) : base(node) {{ }}");
            w.Line();
            Members(w, kind, props, events, root: false);
            w.Close();
        }
        return w.ToString();
    }

    private bool Hidden(Prop p, Kind kind) => HiddenProperties.Contains(p.Value);

    /// <summary>Whether a property every kind takes turns the event on.</summary>
    private bool EnabledEverywhere(Event e) =>
        e.Enabler is { } by && _props.First(p => p.Value == by).Kinds.Contains("all");

    /// <summary>Whether a kind takes the property that turns an event on.</summary>
    private bool Enables(Event e, Kind kind) =>
        e.Enabler is { } by && _props.First(p => p.Value == by) is var p && !p.Kinds.Contains("all") && p.Kinds.Contains(kind.Name);

    private void Members(Writer w, Kind kind, List<Prop> props, List<Event> events, bool root)
    {
        foreach (var p in props)
        {
            if (p.Enables is not null) Enabler(w, p);
            else Property(w, kind, p);
        }
        foreach (var e in events) EventMember(w, kind, e);

        // Clicks run a command, as WPF's and WinUI's buttons do.
        if (events.Any(e => e.Name == "Clicked"))
            CommandMember(w, props.Any(p => p.Name == "IsEnabled") || root);

        // The dispatch: each event to its handlers, after the property it reports.
        w.Line(root
            ? "private protected virtual bool DispatchKind(MimiEventDataBaseHeader* e)"
            : "private protected override bool DispatchKind(MimiEventDataBaseHeader* e)");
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
            if (Follows.TryGetValue(e.Name, out var follow) && props.FirstOrDefault(p => p.Name == follow.Property) is { } followed)
            {
                var i = fields.FindIndex(f => f.Name == follow.Field);
                w.Line($"            Set(ref _{Names.Lower(followed.Name)}, a{i}, nameof({followed.Name}));");
            }
            w.Line($"            _{Names.Lower(name)}?.Invoke({string.Join(", ", Enumerable.Range(0, fields.Count).Select(i => $"a{i}"))});");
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
        w.Line($"if (EqualityComparer<{p.Type}>.Default.Equals({field}, value)) return;");
        w.Line(p.Family switch
        {
            "TEXT" => $"SetText(MimiTextProperty.{p.Value}, value);",
            "BOOL" => $"SetBool(MimiBoolProperty.{p.Value}, value);",
            "NUMBER" => $"SetNumber(MimiNumberProperty.{p.Value}, value);",
            "ENUM" => $"SetEnum(MimiEnumProperty.{p.Value}, (int)value);",
            "COLOR" => $"SetColor(MimiColorProperty.{p.Value}, value);",
            "STRINGS" => $"SetStrings(MimiStringsProperty.{p.Value}, value);",
            "INDEX" => $"SetIndex(MimiIndexProperty.{p.Value}, value);",
            _ => throw new InvalidOperationException(p.Family),
        });
        w.Line($"Set(ref {field}, value);");
        w.Close();
        w.Close();
        w.Line($"private {p.Type} {field} = {p.Default};");
        w.Line();
        w.Line($"/// <summary><see cref=\"{p.Name}\"/>, to bind.</summary>");
        w.Line($"public static readonly Property<{cls}, {p.Type}> {p.Name}Property = new(nameof({p.Name}), static n => n.{p.Name}, static (n, v) => n.{p.Name} = v);");
        w.Line();
    }

    /// <summary>A property that turns an event on: the event's handlers set it.</summary>
    private static void Enabler(Writer w, Prop p)
    {
        w.Line($"/// <summary>Whether <c>{p.Value}</c> is set: while its event, <c>{p.Enables}</c>, has handlers.</summary>");
        w.Line($"private bool _{Names.Lower(p.Name)};");
        w.Line();
        w.Open($"private void Enable{p.Name}(bool on)");
        w.Line($"if (_{Names.Lower(p.Name)} == on) return;");
        w.Line($"SetBool(MimiBoolProperty.{p.Value}, on);");
        w.Line($"_{Names.Lower(p.Name)} = on;");
        w.Close();
        w.Line();
    }

    private string MemberEventName(Kind kind, Event e) =>
        kind.Class == "Window" && e.Name.StartsWith("Window", StringComparison.Ordinal) ? e.Name["Window".Length..]
        : kind.Class == "GpuSurface" && e.Name.StartsWith("Surface", StringComparison.Ordinal) ? e.Name["Surface".Length..]
        : e.Name == "NodeResized" ? "SizeChanged"
        : e.Name;

    private void EventMember(Writer w, Kind kind, Event e)
    {
        var name = MemberEventName(kind, e);
        var field = "_" + Names.Lower(name);
        var fields = EventFields(e.Struct);
        var types = fields.Select(f => FieldType(f, e.Struct)).ToList();
        var action = types.Count == 0 ? "Action" : $"Action<{string.Join(", ", types)}>";
        var also = fields.Count == 0 ? null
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
        w.Line("/// <summary>Run when it's clicked, with <see cref=\"CommandParameter\"/>; while it can't");
        w.Line("/// execute, the node is disabled.</summary>");
        w.Open("public ICommand? Command");
        w.Line("get => _command;");
        w.Open("set");
        w.Line("if (_command == value) return;");
        w.Line("if (_command is not null) { _command.CanExecuteChanged -= OnCanExecuteChanged; Clicked -= ExecuteCommand; }");
        w.Line("_command = value;");
        w.Line("if (value is not null) { value.CanExecuteChanged += OnCanExecuteChanged; Clicked += ExecuteCommand; }");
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
        w.Line("private void ExecuteCommand() { if (_command?.CanExecute(_commandParameter) == true) _command.Execute(_commandParameter); }");
        w.Line();
        w.Line(hasEnabled
            ? "private void OnCanExecuteChanged(object? sender, EventArgs e) => IsEnabled = _command?.CanExecute(_commandParameter) ?? true;"
            : "private void OnCanExecuteChanged(object? sender, EventArgs e) { }");
        w.Line();
    }

    /// <summary>An event's own fields, after its header; a count and the array it
    /// counts are one.</summary>
    private static List<Field> EventFields(StructType s)
    {
        var own = s.Members.Skip(4).ToList();
        var counts = own.Where(m => m.Len is { } l && l != "null-terminated").Select(m => m.Len!).ToHashSet();
        return own.Where(m => !counts.Contains(m.Name)).ToList();
    }

    private string FieldType(Field f, StructType s)
    {
        var t = f.Type;
        if (t.IsCString) return "string";
        if (f.Len is { } l && l != "null-terminated")
            return t.IsCStringArray ? "IReadOnlyList<string>" : $"IReadOnlyList<{FieldType(f with { Len = null, Type = t with { Pointers = t.Pointers - 1 } }, s)}>";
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
        if (t.IsCString) return $"Utf8.Read({name})";
        if (f.Len is { } l && l != "null-terminated")
            return t.IsCStringArray ? $"Utf8.Read({name}, ev->{l})" : $"new ReadOnlySpan<{new RawWriter(registry).Type(t with { Pointers = 0 })}>({name}, (int)ev->{l}).ToArray()";
        return t.Name switch
        {
            "MimiBool32" => $"(bool){name}",
            "uint32_t" => $"(int){name}",
            "MimiOffset2Df" => $"Point.From({name})",
            "MimiExtent2Df" => $"Size.From({name})",
            "MimiRect2Df" => $"Rect.From({name})",
            "MimiColor" => $"Color.From({name})",
            "MimiSurfaceSize" => $"SurfaceSize.From({name})",
            _ when registry.Bitmasks.Any(b => b.Name == t.Name) || registry.Enums.ContainsKey(t.Name) => $"({FieldType(f, s)}){name}",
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
                "MimiLength" => ("Length", $"Length.From(_layout.{m.Name})", $"_layout.{m.Name} = value.ToNative()"),
                "MimiEdges" => ("Edges", $"Edges.From(_layout.{m.Name})", $"_layout.{m.Name} = value.ToNative()"),
                "MimiBool32" => ("bool", $"_layout.{m.Name}", $"_layout.{m.Name} = value"),
                "float" => ("float", $"_layout.{m.Name}", $"_layout.{m.Name} = value"),
                "MimiTrack" => ("IReadOnlyList<Track>", $"_{m.Name}", $"_{m.Name} = value"),
                _ => (EnumName(m.Type.Name), $"({EnumName(m.Type.Name)})_layout.{m.Name}", $"_layout.{m.Name} = ({m.Type.Name})value"),
            };
            var comment = m.Comment ?? registry.Enums["MimiLayoutFlagBits"].Values.First(v => v.Name == m.Mask).Comment;
            w.Doc(comment, $"<c>MimiLayoutInfo.{m.Name}</c>.");
            w.Open($"public {type} {name}");
            w.Line($"get => {get};");
            w.Line($"set {{ {set}; SetLayout({bit}); Changed(nameof({name})); }}");
            w.Close();
            if (m.Type.Name == "MimiTrack")
                w.Line($"private IReadOnlyList<Track> _{m.Name} = [];");
            w.Line();
        }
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

    [GeneratedRegex(@"\bunless set false\b")]
    private static partial Regex UnlessFalse();
}
