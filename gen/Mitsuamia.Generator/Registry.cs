using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Mitsuamia.Generator;

/// <summary>A C type as the registry writes it: a base name, its pointers, and an
/// array size for struct members and parameters such as <c>char name[64]</c>.</summary>
internal sealed record CType(string Name, int Pointers, bool Const, string? ArraySize)
{
    public bool IsCString => Name == "char" && Pointers == 1 && ArraySize is null;
    public bool IsCStringArray => Name == "char" && Pointers == 2;
}

/// <summary>A struct member, a parameter, or a function pointer's parameter.</summary>
internal sealed record Field(
    string Name,
    CType Type,
    bool Optional,
    string? Len,
    string? Values,
    string? Mask,
    string? Made,
    string? Comment
)
{
    /// <summary>For a node parameter: the kinds it takes (<c>all</c>: any node).</summary>
    public string[] Kinds { get; init; } = [];

    /// <summary>For a node output: the one kind it always is.</summary>
    public string? Kind { get; init; }

    /// <summary>In the platform's own encoding rather than UTF-8: a path
    /// (<c>path="true"</c>) or a text that isn't one (<c>encoding="platform"</c>), as
    /// a reopen's arguments. Both are strings here, converted the same way, and
    /// neither is normalised.</summary>
    public bool Path { get; init; }

    /// <summary>For a create call's node output: the output it's made a child of.</summary>
    public string? Parent { get; init; }

    /// <summary>For a create info's node: the output the call moves it into.</summary>
    public string? Reparents { get; init; }

    /// <summary>For an event's member: the property whose new value it carries.</summary>
    public string? Reports { get; init; }

    /// <summary>For a member of a struct with a mask: its value before any set,
    /// written as a property's is (a length as <c>UNIT,value</c>).</summary>
    public string? Default { get; init; }

    /// <summary>For a setter's value: the output and the property it is
    /// (<c>area.MIMI_TEXT_PROPERTY_VALUE</c>), which the user may change after.</summary>
    public string? Mirrors { get; init; }
}

/// <summary>One of the header's inline functions, which fill in a struct: each
/// member is set to a value (an enum's) or to a parameter.</summary>
internal sealed record Helper(
    string Name,
    string Returns,
    string? Comment,
    IReadOnlyList<Field> Params,
    IReadOnlyList<(string Member, string? Value, string? Param)> Sets
);

internal sealed record EnumValue(
    string Name,
    string Value,
    string? Comment,
    IReadOnlyDictionary<string, string> Attributes
)
{
    public long Number =>
        Value.StartsWith("0x", StringComparison.Ordinal)
            ? long.Parse(Value[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
            : long.Parse(Value, CultureInfo.InvariantCulture);

    public string? Attr(string name) => Attributes.GetValueOrDefault(name);

    /// <summary>The extension that adds it to an enum of another's (<c>extends=</c>).</summary>
    public string? Extension { get; init; }

    /// <summary>The kinds an attribute names, "all" kept as it is.</summary>
    public string[] List(string name) => Attr(name) is { Length: > 0 } v ? v.Split(',') : [];
}

internal sealed class EnumType
{
    public required string Name { get; init; }
    public required bool Bitmask { get; init; }
    public string? Comment { get; init; }
    public List<EnumValue> Values { get; } = [];
}

internal sealed class StructType
{
    public required string Name { get; init; }
    public string? Comment { get; init; }
    public bool ReturnedOnly { get; init; }
    public string? ParentStruct { get; init; }
    public string? StructExtends { get; init; }
    public string[] Kinds { get; init; } = [];
    public string[] EnabledBy { get; init; } = [];

    /// <summary>For an extension's node event: the create call's output whose nodes
    /// send it (<c>mimiCreateEditorBTV.editor</c>).</summary>
    public string? Made { get; init; }
    public List<Field> Members { get; } = [];
    public string? Extension { get; set; }

    /// <summary>The <c>MIMI_TYPE_*</c> value its <c>type</c> member takes, if one.</summary>
    public string? StructureType => Members.FirstOrDefault(m => m.Name == "type")?.Values;
}

internal sealed record FuncPointer(
    string Name,
    CType Return,
    IReadOnlyList<Field> Params,
    string? Comment
)
{
    public string? Extension { get; set; }
}

internal sealed record Handle(string Name, string? Parent, string? Comment);

internal sealed record BaseType(string Name, string Underlying, string? Comment);

internal sealed record Bitmask(string Name, string? Bits, string? Comment);

internal sealed class Command
{
    public required string Name { get; init; }
    public required CType Return { get; init; }
    public List<Field> Params { get; } = [];
    public string? Comment { get; init; }
    public string[] SuccessCodes { get; init; } = [];
    public string[] ErrorCodes { get; init; } = [];
    public bool AnyThread { get; init; }
    public string? Answer { get; init; }
    public string? Extension { get; set; }
}

internal sealed record Constant(string Name, string Value, string? Type, string? Comment);

internal sealed class Extension
{
    public required string Name { get; init; }
    public required int Number { get; init; }
    public List<string> Types { get; } = [];
    public List<string> Commands { get; } = [];
    public List<Constant> Constants { get; } = [];
}

/// <summary>
/// mimi.xml with the extension fragments merged in, read as any binding must: a fact
/// the registry lacks is added in mitsuami-ffi-gen, never guessed here.
/// </summary>
internal sealed partial class Registry
{
    public List<BaseType> BaseTypes { get; } = [];
    public List<Bitmask> Bitmasks { get; } = [];
    public List<Handle> Handles { get; } = [];
    public List<FuncPointer> FuncPointers { get; } = [];
    public List<StructType> Structs { get; } = [];
    public Dictionary<string, EnumType> Enums { get; } = [];
    public List<Constant> Constants { get; } = [];
    public List<Command> Commands { get; } = [];
    public List<Extension> Extensions { get; } = [];
    public List<Helper> Helpers { get; } = [];

    /// <summary><c>MIMI_CURRENT_API_VERSION</c>'s major, minor and patch.</summary>
    public (int Major, int Minor, int Patch) ApiVersion { get; private set; }

    /// <summary>Reads mimi.xml and every <c>mimi_*.xml</c> fragment beside it, then
    /// <paramref name="more"/>: fragments of extensions it may not have.</summary>
    public static Registry Load(string folder, IEnumerable<string>? more = null)
    {
        var registry = new Registry();
        registry.Read(XDocument.Load(Path.Combine(folder, "mimi.xml")), null);
        foreach (var file in Directory.GetFiles(folder, "mimi_*.xml").Order(StringComparer.Ordinal))
            registry.ReadFragment(XDocument.Load(file));
        foreach (var file in more ?? [])
        {
            var doc = XDocument.Load(file);
            // One it has already, as Mitsuamia.Interop does, is read once.
            if (registry.Extensions.All(x => x.Name != ExtensionName(doc)))
                registry.ReadFragment(doc);
        }
        registry.Validate();
        return registry;
    }

    /// <summary>
    /// Refuses a registry whose names or values would be anything but names and
    /// values in the C# written from it: an app's fragment is its author's, and
    /// what it says is compiled into the app (mitsuamia-gen). Names are
    /// identifiers; values are integers or a quoted name.
    /// </summary>
    private void Validate()
    {
        static void Name(string name, string what)
        {
            if (!IdentifierRegex().IsMatch(name))
                throw new InvalidDataException($"{what} \"{name}\" isn't an identifier");
        }
        static void Value(string value, string what)
        {
            if (!ValueRegex().IsMatch(value))
                throw new InvalidDataException(
                    $"{what}'s value \"{value}\" isn't a number or a quoted name"
                );
        }
        foreach (var c in Constants.Concat(Extensions.SelectMany(x => x.Constants)))
        {
            Name(c.Name, "a constant");
            Value(c.Value, c.Name);
        }
        foreach (var e in Enums.Values)
        {
            Name(e.Name, "an enum");
            foreach (var v in e.Values)
            {
                Name(v.Name, "an enum value");
                Value(v.Value, v.Name);
            }
        }
        foreach (var s in Structs)
        {
            Name(s.Name, "a struct");
            foreach (var m in s.Members)
            {
                Name(m.Name, $"{s.Name}'s member");
                Name(m.Type.Name, $"{s.Name}.{m.Name}'s type");
                if (m.Type.ArraySize is { } size && !char.IsAsciiDigit(size[0]))
                    Name(size, $"{s.Name}.{m.Name}'s size");
            }
        }
        foreach (var c in Commands)
        {
            Name(c.Name, "a command");
            Name(c.Return.Name, $"{c.Name}'s return type");
            foreach (var p in c.Params)
            {
                Name(p.Name, $"{c.Name}'s parameter");
                Name(p.Type.Name, $"{c.Name}.{p.Name}'s type");
            }
        }
        foreach (var f in FuncPointers)
        {
            Name(f.Name, "a function pointer");
            foreach (var p in f.Params)
                Name(p.Type.Name, $"{f.Name}'s parameter type");
        }
        foreach (var h in Handles)
            Name(h.Name, "a handle");
        foreach (var b in Bitmasks)
            Name(b.Name, "a bitmask");
        foreach (var b in BaseTypes)
            Name(b.Name, "a base type");
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex IdentifierRegex();

    // An integer, decimal or hex, maybe negative; or an extension's name, quoted.
    [GeneratedRegex("^(-?[0-9]+|0x[0-9A-Fa-f]+|\"[A-Za-z_][A-Za-z0-9_]*\")$")]
    private static partial Regex ValueRegex();

    /// <summary>The name of the extension a fragment is.</summary>
    public static string ExtensionName(XDocument fragment) =>
        fragment.Root!.Element("extensions")!.Element("extension")!.Attribute("name")!.Value;

    /// <summary>The extension a type is of, or null for the core's.</summary>
    public string? OwnerOf(string type) =>
        Extensions.FirstOrDefault(x => x.Types.Contains(type))?.Name;

    public StructType Struct(string name) => Structs.First(s => s.Name == name);

    public bool IsStruct(string name) => Structs.Any(s => s.Name == name);

    public bool IsHandle(string name) => Handles.Any(h => h.Name == name);

    public FuncPointer? FuncPointer(string name) =>
        FuncPointers.FirstOrDefault(f => f.Name == name);

    public Command Command(string name) => Commands.First(c => c.Name == name);

    private void ReadFragment(XDocument doc)
    {
        var root = doc.Root!;
        var ext = root.Element("extensions")!.Element("extension")!;
        var extension = new Extension
        {
            Name = ext.Attribute("name")!.Value,
            Number = int.Parse(ext.Attribute("number")!.Value, CultureInfo.InvariantCulture),
        };
        Extensions.Add(extension);
        Read(doc, extension.Name);
        foreach (var req in ext.Elements("require"))
        {
            foreach (var e in req.Elements("enum"))
            {
                var name = e.Attribute("name")!.Value;
                // A value named without one is a reference to one of the
                // extension's own enums', read with them.
                if (e.Attribute("value")?.Value is not { } value)
                    continue;
                if (e.Attribute("extends")?.Value is { } extends)
                    Enums[extends]
                        .Values.Add(
                            new EnumValue(name, value, Comment(e), Attributes(e))
                            {
                                Extension = extension.Name,
                            }
                        );
                else
                    extension.Constants.Add(new Constant(name, value, null, null));
            }
            extension.Types.AddRange(req.Elements("type").Select(t => t.Attribute("name")!.Value));
            extension.Commands.AddRange(
                req.Elements("command").Select(c => c.Attribute("name")!.Value)
            );
        }
        foreach (var s in Structs.Where(s => extension.Types.Contains(s.Name)))
            s.Extension = extension.Name;
        foreach (var f in FuncPointers.Where(f => extension.Types.Contains(f.Name)))
            f.Extension = extension.Name;
        foreach (var c in Commands.Where(c => extension.Commands.Contains(c.Name)))
            c.Extension = extension.Name;
    }

    private void Read(XDocument doc, string? extension)
    {
        var root = doc.Root!;
        foreach (var t in root.Element("types")!.Elements("type"))
        {
            switch (t.Attribute("category")?.Value)
            {
                case "define" when t.Element("name")?.Value == "MIMI_CURRENT_API_VERSION":
                    var v = VersionRegex().Match(t.Value);
                    ApiVersion = (
                        int.Parse(v.Groups[1].Value, CultureInfo.InvariantCulture),
                        int.Parse(v.Groups[2].Value, CultureInfo.InvariantCulture),
                        int.Parse(v.Groups[3].Value, CultureInfo.InvariantCulture)
                    );
                    break;
                case "basetype":
                    BaseTypes.Add(
                        new BaseType(t.Element("name")!.Value, t.Element("type")!.Value, Comment(t))
                    );
                    break;
                case "bitmask":
                    Bitmasks.Add(
                        new Bitmask(
                            t.Element("name")!.Value,
                            t.Attribute("bitvalues")?.Value,
                            Comment(t)
                        )
                    );
                    break;
                case "handle":
                    Handles.Add(
                        new Handle(
                            t.Element("name")!.Value,
                            t.Attribute("parent")?.Value,
                            Comment(t)
                        )
                    );
                    break;
                case "funcpointer":
                    FuncPointers.Add(ReadFuncPointer(t));
                    break;
                case "struct":
                    var s = new StructType
                    {
                        Name = t.Attribute("name")!.Value,
                        Comment = Comment(t),
                        ReturnedOnly = t.Attribute("returnedonly")?.Value == "true",
                        ParentStruct = t.Attribute("parentstruct")?.Value,
                        StructExtends = t.Attribute("structextends")?.Value,
                        Kinds = Split(t.Attribute("kinds")?.Value),
                        EnabledBy = Split(t.Attribute("enabledby")?.Value),
                        Made = t.Attribute("made")?.Value,
                        Extension = extension,
                    };
                    s.Members.AddRange(t.Elements("member").Select(ReadField));
                    Structs.Add(s);
                    break;
            }
        }
        foreach (var e in root.Elements("enums"))
        {
            var name = e.Attribute("name")!.Value;
            if (name == "API Constants")
            {
                foreach (var v in e.Elements("enum"))
                    Constants.Add(
                        new Constant(
                            v.Attribute("name")!.Value,
                            v.Attribute("value")!.Value,
                            v.Attribute("type")?.Value,
                            v.Attribute("comment")?.Value
                        )
                    );
                continue;
            }
            var type = new EnumType
            {
                Name = name,
                Bitmask = e.Attribute("type")?.Value == "bitmask",
                Comment = NonEmpty(e.Attribute("comment")?.Value),
            };
            type.Values.AddRange(
                e.Elements("enum")
                    .Select(v => new EnumValue(
                        v.Attribute("name")!.Value,
                        v.Attribute("value")!.Value,
                        NonEmpty(v.Attribute("comment")?.Value),
                        Attributes(v)
                    ))
            );
            Enums[name] = type;
        }
        foreach (var h in root.Element("helpers")?.Elements("helper") ?? [])
            Helpers.Add(
                new Helper(
                    h.Attribute("name")!.Value,
                    h.Attribute("returns")!.Value,
                    NonEmpty(h.Attribute("comment")?.Value),
                    [.. h.Elements("param").Select(ReadField)],
                    [
                        .. h.Elements("set")
                            .Select(s =>
                                (
                                    s.Attribute("member")!.Value,
                                    s.Attribute("value")?.Value,
                                    s.Attribute("param")?.Value
                                )
                            ),
                    ]
                )
            );
        foreach (var c in root.Element("commands")!.Elements("command"))
        {
            var proto = c.Element("proto")!;
            var command = new Command
            {
                Name = proto.Element("name")!.Value,
                Return = new CType(proto.Element("type")!.Value, 0, false, null),
                Comment = Comment(c),
                SuccessCodes = Split(c.Attribute("successcodes")?.Value),
                ErrorCodes = Split(c.Attribute("errorcodes")?.Value),
                AnyThread = c.Attribute("thread")?.Value == "any",
                Answer = c.Attribute("answer")?.Value,
                Extension = extension,
            };
            command.Params.AddRange(c.Elements("param").Select(ReadField));
            Commands.Add(command);
        }
    }

    private static Dictionary<string, string> Attributes(XElement e) =>
        e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value);

    private static string[] Split(string? list) => list is { Length: > 0 } ? list.Split(',') : [];

    private static string? NonEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string? Comment(XElement e) =>
        NonEmpty(e.Element("comment")?.Value ?? e.Attribute("comment")?.Value);

    /// <summary>A member or a parameter: <c>const &lt;type&gt;T&lt;/type&gt;* const* &lt;name&gt;n&lt;/name&gt;[3]</c>.</summary>
    private static Field ReadField(XElement e)
    {
        var nodes = e.Nodes().Where(n => n is not XElement { Name.LocalName: "comment" }).ToList();
        return ReadField(nodes, e);
    }

    private static Field ReadField(IReadOnlyList<XNode> nodes, XElement? e)
    {
        string? type = null,
            name = null;
        var before = "";
        var between = "";
        var after = "";
        foreach (var n in nodes)
        {
            var text = n switch
            {
                XText x => x.Value,
                XElement x => x.Value,
                _ => "",
            };
            if (n is XElement { Name.LocalName: "type" } && type is null)
                type = text;
            else if (n is XElement { Name.LocalName: "name" } && name is null)
                name = text;
            else if (type is null)
                before += text;
            else if (name is null)
                between += text;
            else
                after += text;
        }
        var array = ArrayRegex().Match(after);
        return new Field(
            name!,
            new CType(
                type!,
                between.Count(ch => ch == '*'),
                before.Contains("const"),
                array.Success ? array.Groups[1].Value : null
            ),
            e?.Attribute("optional")?.Value == "true",
            e?.Attribute("len")?.Value,
            e?.Attribute("values")?.Value,
            e?.Attribute("mask")?.Value,
            e?.Attribute("made")?.Value,
            e is null ? null : Comment(e)
        )
        {
            Kinds = Split(e?.Attribute("kinds")?.Value),
            Kind = e?.Attribute("kind")?.Value,
            Path =
                e?.Attribute("path")?.Value == "true"
                || e?.Attribute("encoding")?.Value == "platform",
            Parent = e?.Attribute("parent")?.Value,
            Reparents = e?.Attribute("reparents")?.Value,
            Mirrors = e?.Attribute("mirrors")?.Value,
            Reports = e?.Attribute("reports")?.Value,
            Default = e?.Attribute("default")?.Value,
        };
    }

    /// <summary><c>typedef &lt;type&gt;R&lt;/type&gt;* (*&lt;name&gt;PFN&lt;/name&gt;)(params);</c></summary>
    private static FuncPointer ReadFuncPointer(XElement t)
    {
        var nodes = t.Nodes().Where(n => n is not XElement { Name.LocalName: "comment" }).ToList();
        var nameAt = nodes.FindIndex(n => n is XElement { Name.LocalName: "name" });
        var returnType = (
            (XElement)nodes.First(n => n is XElement { Name.LocalName: "type" })
        ).Value;
        var returnText = string.Concat(nodes.Take(nameAt).Select(n => n is XText x ? x.Value : ""));
        // The return's pointers are those before "(*", which itself has one.
        var returnPointers = returnText.Count(ch => ch == '*') - 1;
        var parameters = new List<Field>();
        var current = new List<XNode>();
        foreach (var n in nodes.Skip(nameAt + 1))
        {
            if (n is XText x)
            {
                var parts = x.Value.Split(',');
                for (var i = 0; i < parts.Length; i++)
                {
                    if (i > 0)
                        Flush();
                    var part = parts[i].Replace(")(", "").Replace(");", "").Replace(")", "");
                    if (part.Length > 0)
                        current.Add(new XText(part));
                }
            }
            else
                current.Add(n);
        }
        Flush();
        return new FuncPointer(
            nodes[nameAt] is XElement ne ? ne.Value : "",
            new CType(returnType, returnPointers, false, null),
            parameters,
            Comment(t)
        );

        void Flush()
        {
            if (current.Any(n => n is XElement { Name.LocalName: "name" }))
                parameters.Add(ReadField(current, null));
            current = [];
        }
    }

    [GeneratedRegex(@"\((\d+), *(\d+), *(\d+)\)")]
    private static partial Regex VersionRegex();

    [GeneratedRegex(@"\[([A-Za-z0-9_]+)\]")]
    private static partial Regex ArrayRegex();
}
