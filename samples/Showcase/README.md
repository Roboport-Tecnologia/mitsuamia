# The showcase, in C#

mitsuami's showcase (`examples/showcase` in `../mitsuami`) on Mitsuamia: one
window lists every example in its sidebar and shows the chosen one beside
it. The C showcase (`../mitsuami-c-showcase`) is the same on the C API.
This one finds what Mitsuamia, the layer apps write, lacks.

```sh
MITSUAMI_LIBRARY=../libmitsuami/build/lib/libmitsuami.so dotnet run --project samples/Showcase
SHOWCASE_PAGE=Table ...            # start on a page (Program.cs lists the variables)
samples/Showcase/capture.sh <folder> [title]   # every page (or one) to NN.png
```

## Porting a page

- Port a page from `../mitsuami/crates/mitsuami/examples/<name>.rs`: same
  sections, same order, same text. Its file is `Pages/<Name>Page.cs`, a
  static class whose `Build(Shell shell)` returns the page; `Shell.cs`
  lists every page already. Say at the top of the file what the page does,
  as the Rust file's doc comment does, and what's left out and why.
- The C port of the page (`../mitsuami-c-showcase/src/pages/<name>.c`)
  shows how each part is done on the C API, and its capture is the
  reference: `scripts/capture.sh build/showcase <folder>` there, page NN
  is the same page as here.
- Write it with Mitsuamia, as an app would: a class per control, its
  properties and C# events, requests as tasks, `ListView<T>` and friends
  for rows. `Mitsuamia.Interop` only in a platform option, through `Ui`.
- When Mitsuamia lacks something a page needs, the layer gains it, not the
  page: no workaround on raw calls, and no hand-rolled copy of what the
  layer should do. The part of the page that needs it waits. A fact the
  registry lacks goes in `docs/ARCHITECTURE.md` §2.3.
- A page's state is its closures' and its nodes': nothing static and
  mutable. What a page sets outside itself (the window's menu bar, its
  toolbar items, other windows) it undoes when its root is `Destroyed`.
  The page reaches the window through `shell.Window`.
- `Ui` has the layout every page shares: `Ui.Page(sections…)`,
  `Ui.Section(title, content…)`, `Ui.Row`, `Ui.Grid(columns)`,
  `Ui.Form()`, `Ui.Heading`, `Ui.Caption`, and `Ui.Icon(macos, gtk, kde,
  windows)` for an icon on each platform.
- A page's "A platform option" sets what the Rust page's tweak sets on
  each platform, with the Rust page's caption for it, through
  `Node.SetNativeTweak(toolkit, view => …)`, on `Ui.Toolkit`, the one
  running:
  - GTK: `Ui.GtkAddClass`, `Ui.GtkSetInt`, or a tweak calling
    `Ui.GtkFunction`'s pointers. GTK is looked up in the process, never
    built against.
  - AppKit: `ObjC.Send…`, the Objective-C runtime's calls.
  - Qt: `Ui.QtReal` and the like, the `mimiSetQt*PropertyROP` calls.
  - WinUI: `Ui.WinUiProperty`, a XAML property by name, its value in
    XAML's syntax.

  Where the tweak isn't set (another toolkit), the caption is
  `Ui.NotHere`. A tweak runs again after each property change: keep it
  idempotent.
- GPU surface is left out: its scene is a graphics port of its own (wgpu in
  Rust, OpenGL in C), not a test of the layer. Its page says so.
- Where you work, only that platform's code runs: the others' is written to
  the Rust page's calls and checked by compiling. `tests/run.sh` runs the
  pages on Linux (GTK and Kirigami) and on macOS, `tests/run.ps1` on Windows.

## Checking

- `dotnet build samples/Showcase -warnaserror` builds clean, and
  `dotnet csharpier format .` formats it.
- `capture.sh <folder> <title>` shows the page on a private display and
  fails if it throws. Look at the PNG beside the C port's of the same page.
  Captures are cut at the window's height.

## Driving it

`samples/Showcase.Tests` uses each page as its user does, as an app's own
tests would: it opens the page from the sidebar, works its controls through
`Mitsuamia.Testing`'s Driver, and checks what the page says back, read as a
screen reader reads it. `tests/run.sh` runs it (`tests/run.ps1` on Windows).

```sh
SHOWCASE_FLOW=Table,Tree dotnet samples/Showcase.Tests/bin/Debug/net10.0/Showcase.Tests.dll
SHOWCASE_MENUS=platform ...        # the shortcuts' flows, on the platform's menus
```

The session must be in English (`LANG=C.UTF-8` on Linux): the Languages flow
starts from it.

On macOS run the program beside the DLL instead (`…/Showcase.Tests`), or
`dotnet run`: started with the `dotnet` command, an app gets the controls of
an older macOS.

- A page's flow is in `Flows/<Section>.cs`, the sidebar's section, in its
  order. Its heading, the page's first, says the page is shown.
- Nothing leaves the app: dialogs, alerts, the clipboard, the trash and other
  apps are the testing extension's scripted ones, which the flow answers. Files
  are the flow's own, in a temporary folder. A step left out says why.
- A flow leaves nothing behind: a request nobody answered or a window left
  open fails it.
- Where platforms differ (their keys, when rows are built), the flow asks
  `Application.Toolkit`, and says what each does.
- No fixed waits: a page's answer that comes later (a timer, a row the
  platform builds as it shows it) is waited for with `Shows` or `Until`.
- A flow that finds something the page or the layer gets wrong doesn't work
  around it: that gets fixed, here or in mitsuami.
