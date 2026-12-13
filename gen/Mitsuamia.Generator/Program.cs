// Writes mitsuamia's generated code from mitsuami's registry.
//
// In this repository, the raw layer (Mitsuamia.Interop) and the ergonomic
// layer's classes per node kind, from the copy in registry/, which
// scripts/update-registry.sh takes from a libmitsuami build:
//
//   dotnet run --project gen/Mitsuamia.Generator            regenerate
//   dotnet run --project gen/Mitsuamia.Generator -- --check  fail if stale
//
// For an app, as the dotnet tool mitsuamia-gen, the raw layer of the
// extensions it uses that Mitsuamia.Interop doesn't have, from their
// registry fragments, in the app's own namespace:
//
//   mitsuamia-gen mimi_btv_editor.xml --namespace SourceGit.Native --out Native [--check]

using Mitsuamia.Generator;

var check = args.Contains("--check");
var fragments = args.Where(a => a.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
if (args.Contains("--help") || args.Contains("-h"))
{
    Console.WriteLine(
        "usage: mitsuamia-gen <fragment.xml>... --namespace <Namespace> [--out <folder>] [--check]"
    );
    return 0;
}

// The core's registry: this repository's when run from it, else the copy the
// tool carries, which is Mitsuamia.Interop's, so an app's bindings meet the
// compiled core they're for.
var repo = FindRoot(AppContext.BaseDirectory);
var core = repo is not null
    ? Path.Combine(repo, "registry")
    : Path.Combine(AppContext.BaseDirectory, "registry");

var outputs = new Dictionary<string, string>();
string root;
if (fragments.Count > 0)
{
    var ns = Option("--namespace") ?? throw new ArgumentException("--namespace is required");
    var output = Path.GetFullPath(Option("--out") ?? ".");
    root = Directory.GetCurrentDirectory();
    var registry = Registry.Load(core, fragments);
    var names = fragments
        .Select(f => Registry.ExtensionName(System.Xml.Linq.XDocument.Load(f)))
        .ToList();
    foreach (var (file, text) in new RawWriter(registry).WriteExtensions(names, ns))
        outputs[Path.Combine(output, file)] = text;
}
else
{
    root = repo
        ?? FindRoot(Directory.GetCurrentDirectory())
        ?? throw new InvalidOperationException(
            "Mitsuamia.slnx not found above this folder: give fragments to generate an app's extensions"
        );
    var registry = Registry.Load(Path.Combine(root, "registry"));
    foreach (var (file, text) in new RawWriter(registry).Write())
        outputs[Path.Combine(root, "src", "Mitsuamia.Interop", "Generated", file)] = text;
    foreach (var (file, text) in new ApiWriter(registry).Write())
        outputs[Path.Combine(root, "src", "Mitsuamia", "Generated", file)] = text;
}

// Formatted as CSharpier formats the hand-written code (the same version,
// pinned in dotnet-tools.json and here), so people can read them.
foreach (var path in outputs.Keys.ToList())
    outputs[path] = Format(path, outputs[path]);

var stale = new List<string>();

// An app's folder may hold other files: only this repository's are all ours.
foreach (
    var folder in fragments.Count > 0 ? [] : outputs.Keys.Select(Path.GetDirectoryName).Distinct()
)
{
    // A generated file no longer written is stale too.
    foreach (var old in Directory.Exists(folder) ? Directory.GetFiles(folder!, "*.g.cs") : [])
        if (!outputs.ContainsKey(old))
        {
            stale.Add(old);
            if (!check)
                File.Delete(old);
        }
}
foreach (var (path, text) in outputs)
{
    if (File.Exists(path) && File.ReadAllText(path) == text)
        continue;
    stale.Add(path);
    if (!check)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}

foreach (var path in stale)
    Console.WriteLine($"{(check ? "stale" : "wrote")}: {Path.GetRelativePath(root, path)}");
return check && stale.Count > 0 ? 1 : 0;

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string Format(string path, string code)
{
    var result = CSharpier.Core.CSharp.CSharpFormatter.Format(
        code,
        new CSharpier.Core.CodeFormatterOptions
        {
            EndOfLine = CSharpier.Core.EndOfLine.LF,
            IncludeGenerated = true,
        }
    );
    if (result.ErrorDiagnostics.Any())
        throw new InvalidOperationException(
            $"{path} doesn't parse: {string.Join("; ", result.ErrorDiagnostics.Select(e => e.ToString()))}"
        );
    return result.Code;
}

static string? FindRoot(string from)
{
    for (var dir = new DirectoryInfo(from); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "Mitsuamia.slnx")))
            return dir.FullName;
    return null;
}
