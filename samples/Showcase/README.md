# The showcase, in C#

mitsuami's showcase (`examples/showcase` in `../mitsuami`) on Mitsuamia: one
window lists every example in its sidebar and shows the chosen one beside
it. The C showcase (`../mitsuami-c-showcase`) is the same on the C API.
This one finds what Mitsuamia, the layer apps write, lacks.

```sh
MITSUAMI_LIBRARY=../libmitsuami/target/debug/libmitsuami.so dotnet run --project samples/Showcase
SHOWCASE_PAGE=Table ...            # start on a page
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
  layer should do. The gap goes in `docs/ARCHITECTURE.md`'s list, and the
  part of the page that needs it waits.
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
  Rust, OpenGL in C), not a test of the layer.
- Only Linux runs here, on GTK. The other platforms' code is written to the
  Rust page's calls and checked by compiling only.

## Checking

- `dotnet build samples/Showcase -warnaserror` builds clean, and
  `dotnet csharpier format .` formats it.
- `capture.sh <folder> <title>` shows the page on a private display and
  fails if it throws. Look at the PNG beside the C port's of the same page.
  Captures are cut at the window's height.
