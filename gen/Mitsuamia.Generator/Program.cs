// Writes mitsuamia's generated code from mitsuami's registry: the raw layer
// (Mitsuamia.Interop) and the ergonomic layer's classes per node kind.
//
//   dotnet run --project gen/Mitsuamia.Generator            regenerate
//   dotnet run --project gen/Mitsuamia.Generator -- --check  fail if stale
//
// The registry is the copy in registry/, which scripts/update-registry.sh
// takes from a libmitsuami build.

using Mitsuamia.Generator;

var check = args.Contains("--check");
var root = FindRoot(AppContext.BaseDirectory)
    ?? FindRoot(Directory.GetCurrentDirectory())
    ?? throw new InvalidOperationException("Mitsuamia.slnx not found above this folder");
var registry = Registry.Load(Path.Combine(root, "registry"));

var outputs = new Dictionary<string, string>();
foreach (var (file, text) in new RawWriter(registry).Write())
    outputs[Path.Combine(root, "src/Mitsuamia.Interop/Generated", file)] = text;
foreach (var (file, text) in new ApiWriter(registry).Write())
    outputs[Path.Combine(root, "src/Mitsuamia/Generated", file)] = text;

// Formatted as CSharpier formats the hand-written code (the same version,
// pinned in dotnet-tools.json and here), so people can read them.
foreach (var path in outputs.Keys.ToList())
    outputs[path] = Format(path, outputs[path]);

var stale = new List<string>();
foreach (var folder in outputs.Keys.Select(Path.GetDirectoryName).Distinct())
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
