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
The first app on it is a proof-of-concept port of
[SourceGit](https://github.com/Roboport-Tecnologia/sourcegit) (its
`mitsuami` branch). `docs/ARCHITECTURE.md` has the design.

It's a pre-release: no package is published yet, and the API can change. Its
tests pass on GTK, Kirigami, AppKit and WinUI.

## Getting started

Everything is built from source for now. You need the .NET 10 SDK, and what
[libmitsuami](https://github.com/Roboport-Tecnologia/libmitsuami) needs to
build and to run: Rust, a C compiler, and each platform's own parts, which
its README lists. Clone both side by side, build the library, and run a
sample with `MITSUAMI_LIBRARY` naming it. On Linux and macOS:

```sh
git clone https://github.com/Roboport-Tecnologia/libmitsuami
git clone https://github.com/Roboport-Tecnologia/mitsuamia
make -C libmitsuami
cd mitsuamia
MITSUAMI_LIBRARY=../libmitsuami/build/lib/libmitsuami.so dotnet run --project samples/Counter
```

On macOS the library is `libmitsuami.dylib`. On Windows build and install it
with CMake, as its README says, and name `bin\mitsuami.dll` in the folder it's
installed to.

An app of yours references the project, and imports the build step that gives
it the current controls on macOS (a package will bring that in on its own):

```xml
<ItemGroup>
  <ProjectReference Include="../mitsuamia/src/Mitsuamia/Mitsuamia.csproj" />
</ItemGroup>
<Import Project="../mitsuamia/src/Mitsuamia/buildTransitive/Mitsuamia.targets" />
```

Without `MITSUAMI_LIBRARY`, it uses the library beside it, or the one
installed.

### The library on each platform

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
choose it only for an app you know works on Win32 too. Win32 also lacks some
controls so far (trees, tabs, popovers…): mitsuami's `docs/ARCHITECTURE.md`
lists them.

On macOS start an app with `dotnet run`, or by its own program, not with
`dotnet App.dll`: the `dotnet` command is built with an older SDK, and macOS
gives what it starts the controls of an older version.

[mitsuami-extras](https://github.com/Roboport-Tecnologia/mitsuami-extras)'
widgets are a plug-in, which the build leaves in `mitsuami/extensions` beside
the library, where the library looks for it. An app that ships libmitsuami
ships that folder with it.

### Samples

- `samples/Counter`: the counter above.
- `samples/Counter.Raw`: the same on Mitsuamia.Interop alone.
- `samples/Clone`: a form on a CommunityToolkit.Mvvm view model.
- `samples/Showcase`: mitsuami's showcase, a page for each control and
  feature, as the Rust and C showcases have them. Its `README.md` says how to
  run, capture and drive it.

## Testing an app

`Mitsuamia.Testing` drives an app as its user does, through the platform's
own accessibility and input. A test finds controls as a screen reader does,
acts on them, and reads what the app says back:

```csharp
using Mitsuamia.Testing;

window.ByLabel("Name").One().Enter("Ada");
window.ByRole(A11yRole.Button, "Save").One().Activate();
var alert = await Driver.NextRequestAsync(ScriptedRequestKindROP.Alert);
alert.Choose("OK");
```

The app enables the `MIMI_ROP_testing` extension
(`ApplicationOptions.Extensions`). With `Driver.UseScriptedServices()` in
`ApplicationOptions.Created`, alerts, file dialogs, the trash and other apps
wait for the test's answer, and the clipboard, notifications, menu bar and
tray are stand-ins. `samples/Showcase.Tests` tests the whole showcase this way.

## Extensions Mitsuamia.Interop doesn't have

An app that uses an extension of mitsuami's C API that isn't libmitsuami's
(bemtvi's editor, say) generates its raw layer itself, from the
extension's registry fragment, with `mitsuamia-gen`:

```sh
dotnet run --project ../mitsuamia/gen/Mitsuamia.Generator -- \
    mimi_btv_editor.xml --namespace SourceGit.Native --out Native
```

Run from the checkout the app references Mitsuamia from, it reads the
registry that checkout's Mitsuamia.Interop was generated from, so only the
extension's fragment is given. Once the packages are published, the same is
the dotnet tool `mitsuamia-gen`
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
and they're there. `--check` fails if the file is stale.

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
