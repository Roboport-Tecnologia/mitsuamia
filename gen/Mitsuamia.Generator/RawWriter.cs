using System.Globalization;

namespace Mitsuamia.Generator;

/// <summary>
/// Mitsuamia.Interop: the C API one to one, under the header's own names, so its
/// docs and C examples carry over line for line. Core functions are imported from
/// the library; an extension's come from <c>mimiGetInstanceProcAddr</c>, as a
/// library may not have them.
/// </summary>
internal sealed class RawWriter(Registry registry)
{
    private const string Namespace = "Mitsuamia.Interop";

    public Dictionary<string, string> Write() =>
        new()
        {
            ["Handles.g.cs"] = Handles(),
            ["Enums.g.cs"] = Enums(),
            ["Constants.g.cs"] = Constants(),
            ["Structs.g.cs"] = Structs(),
            ["Commands.g.cs"] = Commands(),
            ["Extensions.g.cs"] = Extensions(),
            ["Helpers.g.cs"] = Helpers(),
        };

    /// <summary>The header's inline helpers: a struct filled in, member by member.</summary>
    private string Helpers()
    {
        var w = new Writer("The header's inline helpers.");
        w.Line($"namespace {Namespace};");
        w.Line();
        w.Open("public static partial class Mimi");
        foreach (var h in registry.Helpers)
        {
            var returns = registry.Struct(h.Returns);
            w.Doc(h.Comment);
            var parameters = string.Join(
                ", ",
                h.Params.Select(p => $"{Type(p.Type)} {Names.Id(p.Name)}")
            );
            w.Line($"public static {h.Returns} {h.Name}({parameters}) =>");
            w.Line("    new()");
            w.Line("    {");
            foreach (var (member, value, param) in h.Sets)
            {
                var type = Type(returns.Members.First(m => m.Name == member).Type);
                string expression;
                if (param is not null)
                {
                    var given = h.Params.First(p => p.Name == param);
                    // C converts an enum to a float as it's assigned: C# says so.
                    expression =
                        Type(given.Type) == type ? Names.Id(param) : $"({type}){Names.Id(param)}";
                }
                // A number, or an enum's value.
                else if (
                    registry.Enums.Values.FirstOrDefault(e => e.Values.Any(v => v.Name == value)) is
                    { } owner
                )
                    expression = $"{EnumTypeName(owner)}.{value}";
                else
                    expression = value!;
                w.Line($"        {Names.Id(member)} = {expression},");
            }
            w.Line("    };");
            w.Line();
        }
        w.Close();
        return w.ToString();
    }

    /// <summary>A C type in C#: pointers stay pointers, <c>char</c> is a UTF-8 byte, and a
    /// function pointer type is spelled out, as C# can't name one.</summary>
    public string Type(CType t)
    {
        var name = t.Name switch
        {
            "int32_t" => "int",
            "uint8_t" => "byte",
            "uint32_t" => "uint",
            "int64_t" => "long",
            "uint64_t" => "ulong",
            "size_t" => "nuint",
            "char" => "byte",
            "float" => "float",
            "double" => "double",
            "void" => "void",
            "MimiBool32" => "MimiBool32",
            _ when registry.BaseTypes.FirstOrDefault(b => b.Name == t.Name) is { } b => Type(
                new CType(b.Underlying, 0, false, null)
            ),
            _ when registry.FuncPointer(t.Name) is { } f => FunctionPointer(f),
            _ => t.Name,
        };
        return name + new string('*', t.Pointers);
    }

    public string FunctionPointer(FuncPointer f) =>
        $"delegate* unmanaged[Cdecl]<{string.Join(", ", f.Params.Select(p => Type(p.Type)).Append(Type(f.Return)))}>";

    private string Handles()
    {
        var w = new Writer("mitsuami's handles.");
        w.Line($"namespace {Namespace};");
        foreach (var h in registry.Handles.Where(h => registry.OwnerOf(h.Name) is null))
            Handle(w, h);
        return w.ToString();
    }

    private static void Handle(Writer w, Handle h)
    {
        w.Line();
        w.Doc(h.Comment, h.Parent is null ? null : $"A child of <see cref=\"{h.Parent}\"/>.");
        w.Open($"public readonly record struct {h.Name}(ulong Value)");
        w.Line("/// <summary>Whether it's <c>MIMI_NULL_HANDLE</c>.</summary>");
        w.Line("public bool IsNull => Value == 0;");
        w.Line($"public override string ToString() => $\"{h.Name}({{Value}})\";");
        w.Close();
    }

    private string Enums()
    {
        var w = new Writer("mitsuami's enums and bitmasks.");
        w.Line($"namespace {Namespace};");
        foreach (var e in registry.Enums.Values)
            Enum(w, e);
        return w.ToString();
    }

    private void Enum(Writer w, EnumType e)
    {
        {
            w.Line();
            if (e.Bitmask)
            {
                // C has the bits' enum and a 64-bit flags typedef; here they're one.
                var flags = registry.Bitmasks.First(b => b.Bits == e.Name);
                w.Doc(flags.Comment);
                w.Line("[Flags]");
                w.Open($"public enum {flags.Name} : ulong");
                w.Line($"None = 0,");
            }
            else
            {
                w.Doc(e.Comment);
                w.Open($"public enum {e.Name}");
            }
            foreach (var v in e.Values)
            {
                w.Doc(v.Comment);
                w.Line($"{v.Name} = {v.Value},");
            }
            w.Close();
        }
    }

    /// <summary>Every enum value and constant on <c>Mimi</c>, for <c>using static</c>.</summary>
    private string Constants()
    {
        var w = new Writer("mitsuami's constants, for using static Mitsuamia.Interop.Mimi.");
        w.Line("using System.Runtime.InteropServices;");
        w.Line();
        w.Line($"namespace {Namespace};");
        w.Line();
        w.Open("public static partial class Mimi");
        var (major, minor, patch) = registry.ApiVersion;
        w.Line(
            $"private const uint CurrentMajor = {major}, CurrentMinor = {minor}, CurrentPatch = {patch};"
        );
        w.Line();
        foreach (var c in registry.Constants)
        {
            w.Doc(c.Comment);
            w.Line(
                c.Type switch
                {
                    "MimiBool32" => $"public static readonly MimiBool32 {c.Name} = new({c.Value});",
                    "size_t" => $"public const int {c.Name} = {c.Value};",
                    _ => $"public const uint {c.Name} = {c.Value};",
                }
            );
        }
        foreach (var e in registry.Enums.Values)
        {
            var type = e.Bitmask ? registry.Bitmasks.First(b => b.Bits == e.Name).Name : e.Name;
            foreach (var v in e.Values)
                w.Line($"public const {type} {v.Name} = {type}.{v.Name};");
        }
        foreach (var x in registry.Extensions)
        {
            foreach (var c in x.Constants)
            {
                if (c.Value.StartsWith('"'))
                {
                    w.Line($"/// <summary>{x.Name}'s name, NUL-terminated UTF-8.</summary>");
                    w.Line($"public static ReadOnlySpan<byte> {c.Name} => {c.Value}u8;");
                }
                else
                    w.Line($"public const uint {c.Name} = {c.Value};");
            }
        }
        w.Close();
        return w.ToString();
    }

    private string Structs()
    {
        var w = new Writer("mitsuami's structs.");
        w.Line("using System.Runtime.CompilerServices;");
        w.Line("using System.Runtime.InteropServices;");
        w.Line();
        w.Line($"namespace {Namespace};");
        foreach (var st in registry.Structs)
            Struct(w, st, null);
        return w.ToString();
    }

    /// <summary>A struct; <paramref name="cls"/> holds the structure types an app's
    /// extension adds, which the compiled enum doesn't have.</summary>
    private void Struct(Writer w, StructType s, string? cls)
    {
        {
            w.Line();
            w.Doc(
                s.Comment,
                s.StructExtends is null
                    ? null
                    : $"Chained on a <see cref=\"{s.StructExtends}\"/>'s <c>next</c>."
            );
            w.Line("[StructLayout(LayoutKind.Sequential)]");
            w.Open($"public unsafe partial struct {s.Name}");
            if (s.StructureType is { } stype)
            {
                w.Line($"/// <summary>A {s.Name}, its <c>type</c> filled in.</summary>");
                var owner =
                    cls is not null
                    && registry
                        .Enums["MimiStructureType"]
                        .Values.Any(v => v.Name == stype && v.Extension == s.Extension)
                        ? cls
                        : "MimiStructureType";
                w.Line($"public {s.Name}() {{ type = {owner}.{stype}; }}");
                w.Line();
            }
            foreach (var m in s.Members)
            {
                w.Doc(m.Comment);
                if (m.Type.ArraySize is { } size)
                {
                    var count = Count(size);
                    if (m.Type.Name is "char")
                        w.Line($"public fixed byte {Names.Id(m.Name)}[{count}];");
                    else
                    {
                        var buffer = $"{Names.Upper(m.Name)}Array";
                        w.Line($"public {buffer} {Names.Id(m.Name)};");
                        w.Line();
                        w.Line($"[InlineArray({count})]");
                        w.Open($"public struct {buffer}");
                        w.Line($"private {Type(m.Type with { ArraySize = null })} _element;");
                        w.Close();
                    }
                }
                else
                    w.Line($"public {Type(m.Type)} {Names.Id(m.Name)};");
            }
            w.Close();
        }
    }

    private string Count(string size) =>
        int.TryParse(size, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)
            ? n.ToString(CultureInfo.InvariantCulture)
            : registry.Constants.First(c => c.Name == size).Value;

    private string Parameters(Command c) =>
        string.Join(", ", c.Params.Select(p => $"{ParamType(p)} {Names.Id(p.Name)}"));

    /// <summary>An array parameter (<c>char buffer[64]</c>) is a pointer.</summary>
    private string ParamType(Field p) =>
        p.Type.ArraySize is null
            ? Type(p.Type)
            : Type(p.Type with { ArraySize = null, Pointers = p.Type.Pointers + 1 });

    private static void CommandDoc(Writer w, Command c)
    {
        var also = new List<string>();
        if (c.AnyThread)
            also.Add("Any thread may call it.");
        if (c.Answer is not null)
            also.Add($"Answered by <c>{c.Answer}</c>.");
        if (c.ErrorCodes.Length > 0)
            also.Add($"Fails with {string.Join(", ", c.ErrorCodes.Select(e => $"<c>{e}</c>"))}.");
        w.Doc(c.Comment, also.Count > 0 ? string.Join(" ", also) : null);
    }

    private string Commands()
    {
        var w = new Writer("mitsuami's core functions.");
        w.Line("using System.Runtime.CompilerServices;");
        w.Line("using System.Runtime.InteropServices;");
        w.Line();
        w.Line($"namespace {Namespace};");
        w.Line();
        w.Open("public static unsafe partial class Mimi");
        foreach (var c in registry.Commands.Where(c => c.Extension is null))
        {
            CommandDoc(w, c);
            w.Line($"[LibraryImport(LibraryName, EntryPoint = \"{c.Name}\")]");
            w.Line("[UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]");
            w.Line($"public static partial {Type(c.Return)} {c.Name}({Parameters(c)});");
            w.Line();
        }
        w.Close();
        return w.ToString();
    }

    private string Extensions()
    {
        var w = new Writer("mitsuami's extensions' functions, through mimiGetInstanceProcAddr.");
        w.Line($"namespace {Namespace};");
        w.Line();
        w.Open("public static unsafe partial class Mimi");
        var commands = registry.Commands.Where(c => c.Extension is not null).ToList();
        foreach (var c in commands)
        {
            w.Line($"private static {CommandPointer(c)} _{c.Name};");
            w.Line();
            CommandDoc(w, c);
            w.Line(
                $"/// <remarks>From <c>{c.Extension}</c>: <c>MIMI_ERROR_FUNCTION_UNSUPPORTED</c> until <see cref=\"LoadInstanceFunctions\"/> finds it.</remarks>"
            );
            ExtensionCall(w, c);
        }
        w.Line(
            "/// <summary>Takes the extensions' functions from the instance: those of the extensions it"
        );
        w.Line(
            "/// enabled are found, and the others stay <c>MIMI_ERROR_FUNCTION_UNSUPPORTED</c>."
        );
        w.Line("/// There's one instance per process, so they're kept here. Loaders registered");
        w.Line("/// with <see cref=\"RegisterInstanceFunctionLoader\"/> run too.</summary>");
        w.Open("public static void LoadInstanceFunctions(MimiInstance instance)");
        w.Line("delegate* unmanaged[Cdecl]<void> function;");
        foreach (var c in commands)
        {
            w.Line($"fixed (byte* name = \"{c.Name}\"u8)");
            w.Line(
                $"    _{c.Name} = !instance.IsNull && mimiGetInstanceProcAddr(instance, name, &function) == MimiResult.MIMI_SUCCESS ? ({CommandPointer(c)})function : null;"
            );
        }
        w.Line("RunInstanceFunctionLoaders(instance);");
        w.Close();
        w.Close();
        return w.ToString();
    }

    // ── An app's extensions ─────────────────────────────────────────────────

    /// <summary>
    /// The raw layer of extensions <c>Mitsuamia.Interop</c> doesn't have, for an app to
    /// generate in its own namespace: a file per extension, its types beside a static
    /// class with its functions, its constants and the values it adds to the core's
    /// enums. Those enums are compiled already, so the values are typed constants
    /// (<c>(MimiStructureType)1000010001</c>), which compare and switch as members do.
    /// The class registers its loader as its assembly loads, so the instance's
    /// <c>LoadInstanceFunctions</c> finds its functions too.
    /// </summary>
    public Dictionary<string, string> WriteExtensions(IEnumerable<string> extensions, string ns) =>
        extensions.ToDictionary(x => $"{ClassName(x)}.g.cs", x => ExtensionFile(x, ns));

    /// <summary><c>MIMI_BTV_editor</c>: <c>MimiBtvEditor</c>.</summary>
    public static string ClassName(string extension) =>
        System.Text.RegularExpressions.Regex.IsMatch(extension, "^MIMI_[A-Z0-9]+_[A-Za-z0-9_]+$")
            ? "Mimi" + Names.Pascal(extension[5..])
            // It names the file the bindings go in.
            : throw new ArgumentException(
                $"{extension} isn't an extension's name: MIMI_<VENDOR>_<name>"
            );

    private string ExtensionFile(string name, string ns)
    {
        var x = registry.Extensions.First(e => e.Name == name);
        var cls = ClassName(name);
        var (major, minor, _) = registry.ApiVersion;
        var w = new Writer(
            $"{name}, for Mitsuamia.Interop on mitsuami's C API {major}.{minor} (mitsuamia-gen)."
        );
        // System's own: an app may not have .NET's implicit usings.
        w.Line("using System;");
        w.Line("using System.Runtime.CompilerServices;");
        w.Line("using System.Runtime.InteropServices;");
        w.Line("using Mitsuamia.Interop;");
        w.Line();
        w.Line($"namespace {ns};");

        var owned = registry
            .Enums.Values.Where(e =>
                registry.OwnerOf(EnumTypeName(e)) == name || registry.OwnerOf(e.Name) == name
            )
            .ToList();
        foreach (var e in owned)
            Enum(w, e);
        foreach (var h in registry.Handles.Where(h => registry.OwnerOf(h.Name) == name))
            Handle(w, h);
        foreach (var st in registry.Structs.Where(st => st.Extension == name))
            Struct(w, st, cls);

        w.Line();
        w.Doc(
            $"<c>{name}</c>: its functions, from <c>mimiGetInstanceProcAddr</c>, and its constants. <c>using static {ns}.{cls};</c> and they read as in C."
        );
        w.Open($"public static unsafe partial class {cls}");
        foreach (var c in x.Constants)
        {
            if (c.Value.StartsWith('"'))
            {
                w.Line($"/// <summary>{name}'s name, NUL-terminated UTF-8.</summary>");
                w.Line($"public static ReadOnlySpan<byte> {c.Name} => {c.Value}u8;");
            }
            else
                w.Line($"public const uint {c.Name} = {c.Value};");
        }
        // What it adds to others' enums, the core's above all.
        foreach (var e in registry.Enums.Values.Where(e => !owned.Contains(e)))
        foreach (var v in e.Values.Where(v => v.Extension == name))
        {
            w.Doc(v.Comment);
            // A negative value is parenthesised: (MimiResult)-1 is a subtraction to C#.
            w.Line($"public const {EnumTypeName(e)} {v.Name} = ({EnumTypeName(e)})({v.Value});");
        }
        // Its own enums' values too, for using static.
        foreach (var e in owned)
        foreach (var v in e.Values)
            w.Line($"public const {EnumTypeName(e)} {v.Name} = {EnumTypeName(e)}.{v.Name};");
        w.Line();

        var commands = registry.Commands.Where(c => c.Extension == name).ToList();
        foreach (var c in commands)
            ExtensionCommand(w, c, cls);
        w.Line(
            "/// <summary>Takes its functions from the instance: found if the instance enabled it,"
        );
        w.Line("/// and <c>MIMI_ERROR_FUNCTION_UNSUPPORTED</c> otherwise.</summary>");
        w.Open("public static void LoadInstanceFunctions(MimiInstance instance)");
        w.Line("delegate* unmanaged[Cdecl]<void> function;");
        foreach (var c in commands)
        {
            w.Line($"fixed (byte* name = \"{c.Name}\"u8)");
            w.Line(
                $"    _{c.Name} = !instance.IsNull && Mimi.mimiGetInstanceProcAddr(instance, name, &function) == MimiResult.MIMI_SUCCESS ? ({CommandPointer(c)})function : null;"
            );
        }
        w.Close();
        w.Line();
        w.Line(
            "/// <summary>Loads its functions with the core's, as its assembly loads.</summary>"
        );
        w.Line("[ModuleInitializer]");
        w.Line(
            "internal static void Register() => Mimi.RegisterInstanceFunctionLoader(LoadInstanceFunctions);"
        );
        w.Close();
        return w.ToString();
    }

    private string EnumTypeName(EnumType e) =>
        e.Bitmask ? registry.Bitmasks.First(b => b.Bits == e.Name).Name : e.Name;

    private string CommandPointer(Command c) =>
        $"delegate* unmanaged[Cdecl]<{string.Join(", ", c.Params.Select(ParamType).Append(Type(c.Return)))}>";

    /// <summary>Calls an extension's function through its pointer, read once: the
    /// instance's end clears it, maybe on another thread than a surface's call.</summary>
    private void ExtensionCall(Writer w, Command c)
    {
        var args = string.Join(", ", c.Params.Select(p => Names.Id(p.Name)));
        w.Open($"public static {Type(c.Return)} {c.Name}({Parameters(c)})");
        w.Line($"var function = _{c.Name};");
        w.Line(
            $"return function is null ? MimiResult.MIMI_ERROR_FUNCTION_UNSUPPORTED : function({args});"
        );
        w.Close();
        w.Line();
    }

    private void ExtensionCommand(Writer w, Command c, string cls)
    {
        w.Line($"private static {CommandPointer(c)} _{c.Name};");
        w.Line();
        CommandDoc(w, c);
        w.Line(
            $"/// <remarks><c>MIMI_ERROR_FUNCTION_UNSUPPORTED</c> until <see cref=\"LoadInstanceFunctions\"/> finds it.</remarks>"
        );
        ExtensionCall(w, c);
    }
}
