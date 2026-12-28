# mitsuamia

C# bindings for [mitsuami](https://github.com/Roboport-Tecnologia/mitsuami):
apps written in .NET, shown with each platform's own controls. AppKit on
macOS, WinUI 3 on Windows, and GTK 4 or Kirigami on Linux.

Two layers, both generated from mitsuami's registry:

- **Mitsuamia.Interop**: libmitsuami's C API (`mimi*`) one to one, under the
  header's own names.
- **Mitsuamia**: what apps write. A class per kind of control, C# events,
  requests as tasks, and bindings to view models.

```csharp
using Mitsuamia;

Application.Run("com.example.Counter", "Counter", () =>
{
    var clicks = 0;
    var label = new TextBlock("Not clicked yet");
    var button = new Button("Click me");
    button.Clicked += () => label.Text = $"Clicked {++clicks} times";

    _ = new Window("Counter", new(320, 0), WindowSizing.FitContentHeight)
    {
        Content = new Column(label, button) { Gap = Spacing.Md, Padding = Spacing.Lg },
    };
});
```

Avalonia and WPF apps keep their view models; only their views change.
The first app ported is [SourceGit](https://github.com/Roboport-Tecnologia/sourcegit)
(its `mitsuami` branch). `docs/ARCHITECTURE.md` has the design.

## Trying it

Build [libmitsuami](https://github.com/Roboport-Tecnologia/libmitsuami) with
`make` (or install it), point `MITSUAMI_LIBRARY` at the library it stages,
and run a sample:

```sh
make -C ../libmitsuami
MITSUAMI_LIBRARY=../libmitsuami/build/lib/libmitsuami.so dotnet run --project samples/Counter
```

On Linux its default library runs on GTK or, in a KDE session with
Kirigami installed, on Kirigami, and building it needs Qt 6's and
Kirigami's development files; `make TOOLKIT=gtk` builds the GTK-only one.
`MITSUAMI_BACKEND=gtk` makes the default start on GTK, as `tests/run.sh`
does.

On Windows its default library runs on WinUI, which needs the Windows App
Runtime and, for an app not packaged as MSIX (as `dotnet run` and `dotnet
publish` leave it), Windows 11 24H2; a packaged one opens from Windows 10
1809. Elsewhere the app doesn't start, and says why. The library has a
`win32-fallback` variant, which runs on Win32 there, but it's the app's own
choice: nothing can tell whether an app uses something only WinUI has, so
choose it only for an app you know works on Win32 too.

`make` stages extras' widgets beside the library too, as a plug-in
(`build/lib/mitsuami/extensions`), which is where libmitsuami looks for
them: Cargo's own `target` folder doesn't have that folder. An app that
ships libmitsuami ships its `mitsuami/extensions` folder with it.

`samples/Counter.Raw` is the same counter on Mitsuamia.Interop alone, and
`samples/Clone` a form on a CommunityToolkit.Mvvm view model, and
`samples/Showcase` mitsuami's showcase: every control and feature, a page
each, as the Rust and C showcases have them (its `README.md` says how to
run and capture it).

## Extensions Mitsuamia.Interop doesn't have

An app that uses an extension of mitsuami's C API that isn't libmitsuami's
(bemtvi's editor, say) generates its raw layer itself, from the
extension's registry fragment, with `mitsuamia-gen`:

```sh
dotnet run --project ../mitsuamia/gen/Mitsuamia.Generator -- \
    mimi_btv_editor.xml --namespace SourceGit.Native --out Native
```

Run from the checkout the app references Mitsuamia from, it reads the
registry that checkout's Mitsuamia.Interop was generated from. Once the
packages are published, the same is the dotnet tool `mitsuamia-gen`
(package `Mitsuamia.Generator`, of the Mitsuamia.Interop's version). It's
run by hand, not by the build: the output is committed and reviewed like
the rest of the app's code.

It writes `Native/MimiBtvEditor.g.cs`: the extension's types, and a class
with its functions and constants (`using static SourceGit.Native.MimiBtvEditor;`
and they read as in C). The values it adds to the core's enums are typed
constants there (`MIMI_TYPE_EDITOR_CREATE_INFO_BTV`), as the compiled enums
can't take new members. Its functions load with the core's as the instance
starts, through `Mimi.RegisterInstanceFunctionLoader`, which the class calls
as its assembly loads: enable the extension (`ApplicationOptions.Extensions`)
and they're there. `--check` fails if the file is stale. Commit the output,
as this repository does its own.

The tool carries the core's registry, Mitsuamia.Interop's, so only the
extension's fragment is given.

The tool writes only the raw layer. The app's class for the extension's
control is its own, on what Mitsuamia opens for this: `Node.Adopt(handle)`
gives the node, whose `RawEventReceived` hears the extension's events;
`Requests.Start` turns its requests into tasks; `Utf8` converts strings
and paths; `MitsuamiException.ThrowIfFailed` checks results.

## Generating and testing

```sh
scripts/update-registry.sh ../libmitsuami/build/share/mitsuami/registry
MITSUAMI_LIBRARY=... tests/run.sh
```

The first copies the registry and regenerates the `*.g.cs` files. The
second checks they're fresh and that the code is formatted
(`dotnet csharpier format .` formats it), builds everything without
warnings, the .NET analyzers' included, runs the tests, and shows every
page of the showcase and drives it as its user does. On Linux that's on GTK
and on Kirigami, on private displays (GTK's needs `gtk4-broadwayd`), so
nothing opens on the desktop. On macOS, and on Windows with `tests/run.ps1`
instead, the windows do open on the desktop: leave the mouse and keyboard
alone for the minute it takes.

## License

MIT or Apache-2.0, at your option.
