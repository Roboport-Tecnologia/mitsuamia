# mitsuamia

C# bindings for mitsuami. The repositories it works with:

- `../mitsuami`: native always wins. Its C API (`mimi*`) is mitsuami-ffi,
  designed in `crates/mitsuami-ffi/DESIGN.md`, with its registry.
- `../mitsuami-extras`: widgets some platforms have no native control for,
  an extension of the C API (`MIMI_ROP_extras`).
- `../libmitsuami`: the C API as one shared library, with its C and C++
  wrappers, generated from the registry as this project's layers are.
- This one: `Mitsuamia.Interop` (the C API one to one), `Mitsuamia` (the
  ergonomic layer, with the MVVM bridge), and later the XAML converter.

`samples/Showcase` finds what the ergonomic layer lacks, and
`samples/Showcase.Tests` drives every page of it. The port of SourceGit
(`../sourcegit`, branch `mitsuami`, `upstream` is sourcegit-scm's) is the
stress test on a real app. `docs/ARCHITECTURE.md` has the design, the survey
of SourceGit and where the plan stands.

## Rules

- `*.g.cs` files are generated (`gen/Mitsuamia.Generator`): change the
  generator, never them. A fact the registry lacks goes in mitsuami-ffi-gen,
  not in a guess here; list it in `docs/ARCHITECTURE.md` §2.3 meanwhile.
- The generator is also `mitsuamia-gen`, the dotnet tool apps generate their
  extensions' raw layer with. Its app mode (fragments given) must keep
  writing code that compiles against the Mitsuamia.Interop of the same
  version: the tests' `Generated/MimiRopExtras.g.cs` checks it.
- After changing either layer, run `tests/run.sh` with `MITSUAMI_LIBRARY`
  set. On Linux it needs `gtk4-broadwayd`; on macOS its windows open on the
  desktop. On Windows it's `tests/run.ps1`, whose windows do too.
- Format with `dotnet csharpier format .` (CSharpier, pinned in
  `dotnet-tools.json`; `dotnet tool restore` installs it). The generator
  formats what it writes with CSharpier.Core: keep its version the tool's. The .NET
  analyzers run at `latest-recommended` (`Directory.Build.props`), and
  builds treat their warnings as errors in `tests/run.sh`. Silence a rule
  only with a comment that says why, as `Mitsuamia.Interop`'s CA1707.
- Follow mitsuami's `CLAUDE.md` for conventions: short, plain sentences that
  say why; imperative commit subjects; generally useful findings go in the
  docs.
