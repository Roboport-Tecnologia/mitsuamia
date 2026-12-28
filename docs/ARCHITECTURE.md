# Architecture

## 1. Goals

- **C# apps on every desktop platform with native controls.** A Windows
  developer's app keeps WinUI 3 on Windows and gains AppKit on macOS and
  GTK 4 or Kirigami on Linux. Avalonia gets there by drawing its own
  controls; mitsuamia gets there with each platform's.
- **Apps keep their view models.** Avalonia and WPF apps are MVVM: their
  models, view models and logic stay; their views are replaced.
- **Native always wins,** as in mitsuami. What has no native control on some
  platform comes from mitsuami-extras, which decides what each platform shows.

## 2. Layers

```
 C# app (view models, models)          e.g. SourceGit
 ─────────────────────────────
 Mitsuamia                             a class per kind, events, tasks,
                                       bindings, the app's thread
 ─────────────────────────────
 Mitsuamia.Interop                     mimi*, one to one
 ─────────────────────────────
 libmitsuami (C API)                   mitsuami's core, the platforms'
                                       extensions, mitsuami-extras
```

Both layers are generated from mitsuami's registry, as libmitsuami's C
helpers and `mitsuami.hpp` are: `gen/Mitsuamia.Generator` reads the copy
in `registry/` (`scripts/update-registry.sh` takes it from a libmitsuami
build) and writes the `*.g.cs` files, which are committed.
`tests/run.sh` fails when they're stale. A fact the registry lacks is
added in mitsuami-ffi-gen, not guessed here (§2.3).

### 2.1 Mitsuamia.Interop

The C API one to one, under the header's own names: `using static
Mitsuamia.Interop.Mimi;` and `mimiCreateNode(instance, &info, &node)`
reads as it does in C, so mitsuami-ffi's docs and C examples carry over
line for line. `samples/Counter.Raw` is mitsuami's `counter.c` on it.

- Handles are `readonly record struct`s over a `ulong`, so each is its own
  type and passes as C's pointer does.
- Structs are blittable. `new MimiWindowCreateInfo { ... }` fills its
  `type` (`default` doesn't). Function pointers are `delegate* unmanaged[Cdecl]`,
  as C# can't name a function pointer type; every call and callback says
  cdecl, libmitsuami's `extern "C"`, which only 32-bit Windows tells apart.
- C's enums keep their values' names (`MimiNodeKind.MIMI_NODE_KIND_BUTTON`,
  and `MIMI_NODE_KIND_BUTTON` on `Mimi`); a bitmask's bits and its 64-bit
  flags are one `[Flags]` enum.
- The core's functions are `LibraryImport`s of `mitsuami`, which the
  resolver finds as `MITSUAMI_LIBRARY` names it, else the library of this
  API's major (`libmitsuami.so.1`, `libmitsuami.1.dylib`, `mitsuami.dll`).
  A library found by search is taken only if its major is this one's, and
  never from the working directory: on Windows it's beside the app or in
  the system's folders, not on PATH. An extension's functions come from
  `mimiGetInstanceProcAddr` through `LoadInstanceFunctions(instance)`;
  until then, and for an extension not enabled, they return
  `MIMI_ERROR_FUNCTION_UNSUPPORTED`. Each call reads its pointer once: a
  surface's may come from a render thread as the instance ends.
- **libmitsuami's extensions** are all here: the platforms' native and
  surface ones, mitsuami-extras' (`MIMI_ROP_extras`) and
  `MIMI_ROP_testing`, which finds nodes by their accessible names, reads
  their accessibility state and text, and acts on them through the
  platform's input and accessibility. `Mitsuamia` has no class for
  testing's: it makes no node, so its calls stay these. A fragment names
  its own enums' values in `require` without a value, as references; the
  generator skips them and reads the values with their enum.
- **An app's extensions.** An extension Mitsuamia.Interop doesn't have
  (bemtvi's editor) gets its raw layer in the app's own project, from its
  registry fragment, by `mitsuamia-gen` (the generator as a dotnet tool,
  carrying the core's registry): a file per extension, its values in the
  core's enums as typed constants, and a loader its class registers with
  `Mimi.RegisterInstanceFunctionLoader` as its assembly loads. The tests
  make extras' this way (`tests/Mitsuamia.Tests/Generated`) and call it.
  The generator writes only the raw layer for such an extension; the app
  writes its class, on what `Mitsuamia` opens for code that mixes the two
  layers: `Node.Adopt` gives the node for the extension's handle, whose
  `RawEventReceived` has the events its class has no member for (the
  extension's own); `Requests.Start` makes an extension's request a task,
  its `failure` reading the message a `FAILED` answer carries; `Utf8` has
  the strings and paths in the C API's encodings; and
  `MitsuamiException.ThrowIfFailed` throws with the library's message.
- The header's inline helpers (`mimiLengthSpacing`, `mimiColorRgba`…)
  are generated from the registry's `<helpers>`; its macros
  (`MIMI_MAKE_VERSION`, `MIMI_SUCCEEDED`…) are written by hand.

### 2.2 Mitsuamia

What people write. `samples/Counter` is the counter on it;
`samples/Clone` a form on a CommunityToolkit.Mvvm view model;
`samples/Showcase` every page of mitsuami's showcase, which is how this
layer finds what it lacks: a page that needs something the layer doesn't
have waits for it, and the layer gains it.

```csharp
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

- **A class per kind,** generated: that kind's properties (each property's
  kinds are the registry's) and its events, so a property its kind
  doesn't take doesn't compile. What every kind takes is on `Node`, the
  layout included (a property per `MimiLayoutInfo` member, each setting
  its mask's bit alone). A grid's child is placed as CSS places it:
  `GridColumn = 2` is a line, `GridPlacement.Spanning(2, 3)` a line and a
  span. Containers take their children as arguments:
  `new Column(a, b) { Gap = Spacing.Md }` (C# can't mix a collection
  initialiser with properties).
- **Hand-written members go where the registry says.** What's more than
  a property (children, keys, file drops, pixels, vector icons, scroll
  offsets) is written once in `Node`, and the generator puts its public
  members on the classes of the kinds its call takes (`kinds=` on the
  call's node parameter, `FeatureMembers` in `ApiWriter.cs`): only the
  eight kinds that hold children have `Add` and collection initialisers,
  only `Image` has `SetPixels`. An output that's always one kind
  (`kind=`) has its class: extras' `TextArea.Area` is a `TextArea`.
- **Names read as C#'s** (`IsEnabled`, `TextBlock`, `Button.Role`), from a
  vocabulary in `ApiWriter.cs`. A name is changed when .NET's implicit
  usings already bring it into every file: a drawing's path is
  `VectorPath` (`System.IO.Path`), and `LIST` is `ListView`. `Container`
  keeps mitsuami's name, though `System.ComponentModel` has one too: a
  file that imports both writes `using Container = Mitsuamia.Container;`.
- **Properties read the library,** through the getter each setter has
  (`gets=`): what the node holds as the platform shows it, the user's
  changes included, so C# keeps no copy to drift. The library skips a
  value equal to the node's own; a setter reads the value it replaces
  only when something listens to `PropertyChanged`, to say whether it
  changed. Short strings are read on the stack, long ones in a pooled
  buffer. The layout's members
  read the node's layout (`mimiGetLayout`) and set theirs alone, without
  reading it first unless their bit applies others too (position's). A
  destroyed node can't be read: read what's needed before (a window's
  `Closing`). Every node raises `PropertyChanged`, for its own sets, for
  the user's changes an event reports (`reports=`) and for an
  extension's setter that sets it (`mirrors=`), so nodes bind as view
  models do.
- **Events are C# events** taking the event's fields
  (`TextChanged += text => ...`). One that a property turns on (a box's
  `Clicked`, `MIMI_BOOL_PROPERTY_CLICKABLE`) sets it while it has handlers.
- **The tree is the library's.** `Parent` and `Children` read it
  (`mimiGetParent`, `mimiEnumerateChildren`), so they're in its order and
  hold what its own calls placed: a scroll view's content, an extension's
  parts. `Destroy` marks what goes with it from the library's subtree.
  `IsDestroyed` asks the library too (`mimiIsNodeValid`) on the app's
  thread: a node gone with a window the user or the platform closed,
  or the platform took down as the run ended, is gone before its
  NODE_DESTROYED reaches this layer.
- **The tree owns nodes.** A node lives, its handlers too, until it's
  destroyed: by `Destroy()`, with its parent, or with the app.
  `Detach()` takes it out of its parent alive, to be added elsewhere;
  `SetChildren(...)` sets a parent's whole list in one call, those left
  out kept alive as `Detach()` keeps them.
  A `Fragment` holds nodes laid out as its parent's own, to add, move or
  take away a group at once. Nodes are
  found by handle in a table that holds them until `NODE_DESTROYED`: the C
  API fixes `userData` at creation, before the C# object exists. A node
  destroyed by the app leaves the tree as the call returns; its
  `Destroyed` comes on the next turn, as `NODE_DESTROYED` does.
- **Errors throw.** A refused call throws `MitsuamiException`, whose
  message is the one the debug messenger gave for it, with its id
  (`MessageId`) and result. Warnings go to `Application.Message`, or
  standard error.
- **Requests are tasks.** `await window.AlertAsync(...)`,
  `Dialogs.OpenFileAsync`, `Clipboard.GetTextAsync` and `SetTextAsync`, `Launcher.OpenAsync`,
  `window.CaptureAsync`: each request's `userData` is a
  `TaskCompletionSource` in a `GCHandle`, and `mimiGetEventRequest` finds
  it from any answer, so there's no case per answer type. Cancelling the
  token calls `mimiCancelRequest`; a dialog the user cancels answers null,
  anything else cancelled cancels the task.
- **Threads.** `Application.Run` takes the main thread (on Windows a
  single-threaded apartment of its own, as WinUI needs, and the same one
  for each app a process runs, since XAML starts once a process). A
  `SynchronizationContext` posts through `mimiPostEvent`, so `await`
  resumes on the app's thread; `Application.Post` and `InvokeAsync` get
  there from any other. Handlers' exceptions go to
  `Application.UnhandledException`, or end the app and `Run` throws them.
- **Rows are items.** `ListView<T>`, `TableView<T>` and `TreeView<T>` take
  items and a template per row (or cell), which the platform asks for as
  it shows them; each item gets a key while it stays, so its row keeps its
  nodes. Items are the same by their equality, or by the view's
  `ItemComparer` (`KeyComparer.By(c => c.Sha)`): a refresh's new object for
  the same commit keeps its row and the selection, which then gives the
  newest object. Equal items each get a row, so a log can repeat a line.
  What the platform takes as a view is made (an estimated row
  height, `RowsCreateFlags.NoRowAnimations` for one set again whole) is its
  constructor's. An `ObservableCollection` is followed: its adds and removes cross
  alone (`mimiInsertRows`, `mimiRemoveRows`), as a log or a chat grows,
  and anything else sets every row again, as do changes from another
  thread, at most once per turn of the app's loop. A tree's children are read when
  the user first opens an item.
- **Paths are strings,** in the platform's encoding on their way
  (`path="true"` in the registry): WTF-8 on Windows, so a name's lone
  surrogates survive, and UTF-8 on Unix. A Unix name that isn't UTF-8 is
  out of reach, as it is to .NET's own `File` APIs, which read names the
  same way.
- **Bindings** (`Binding.cs`): `field.Bind(TextInput.TextProperty, vm,
  () => vm.Url, v => vm.Url = v)`. The view model's property is named by
  the getter's own source (`CallerArgumentExpression`), so there are no
  strings and no reflection, and it's AOT-safe. Only the source given is
  listened to: a getter that's a chain (`vm.Repo.Name`) updates when the
  source raises any of its members (`Repo` from `vm`, `Name` from
  `vm.Repo`); anything else updates on every change of its source. Buttons take an `ICommand`, disabled while it
  can't execute, from whatever thread it says so. A binding ends with its
  node, and so does a button's hold on its command.
- **Extensions' controls** get a class per create call, generated, in a
  namespace per extension: `Mitsuamia.Extras.TextArea`, whose
  `mimiSetTextAreaValueROP` (`made=` its node) is its `Value`. That value
  mirrors its `Area`'s text (`mirrors=`), so it reads the user's edits
  there and raises `PropertyChanged` for them. What the call makes inside
  its node (`parent=`) and moves into it (`reparents=`) are its children,
  as `Children` and `Destroy` see them. A create info's flags with no bits
  yet ("Reserved: 0") are no input; they become one when a bit comes. Controls
  made with a callback (a platform's native view) are made through
  `Mitsuamia.Interop` and adopted (`new ForeignNode(handle)`).
- **The platform underneath.** `Application.Toolkit` is the toolkit the
  app runs on (`mimiGetToolkit`), which a library built for several
  chooses as it starts, among those `ApplicationOptions.Toolkits` allows
  (none: any; starting fails if none can run): for what differs by
  toolkit, as an icon's name. `Node.SetNativeTweak(toolkit, view => ...)` runs on
  the node's own `NSView*`, `GtkWidget*`, `QObject*` or WinUI element
  after its properties, through the native extension the app enabled.
  `Application.Metrics` has the platform's scale, text sizes and
  appearance.
- **Translations and formats.** `Translations` takes the app's Fluent
  catalogs and translates from them, its arguments strings, numbers,
  moments or none (null); `FormatNumber` and `FormatDateTime` write a
  number or a moment outside any message as the user's region writes
  them, by the platform's formatter. An extension's own catalogs
  (`mimiSetExtensionLocales`) are its plug-in's, in the raw layer.
- **Testing as the user does.** `Mitsuamia.Testing`'s `Driver` drives an
  app through libmitsuami's `MIMI_ROP_testing`: it finds nodes as a
  screen reader's search does (`window.ByRole(A11yRole.Button,
  "Save")`, `ByText`, `ByLabel`, `ByTestId`), acts on them through the
  platform's accessibility and input (`Activate`, `Enter`, `SelectRow`,
  `ExpandRow`, `ChooseMenuItem("Rename")`, `PressKey`, `Type`,
  `AddRowToSelection`, `list.MoveRows(items, drop, target)`, `Click` for a
  box that hears clicks, which isn't a control to `Activate`), and reads
  back what a screen reader would (`AccessibleState`). Menu items are
  chosen by title: the layer keeps each menu's ids by title, and asks a
  builder for a menu built as it opens. Rows are moved by item, as the
  view's `ItemsMoved` gives them. Its members are extensions in a
  namespace of their own, so an app sees them only where it asks.
  - The app's other windows: `Driver.Windows()`, `WindowsTitled("About")`,
    its own dialogs included.
  - The platform's services are the testing extension's scripted ones,
    given in `ApplicationOptions.Created` (`Driver.UseScriptedServices()`):
    an alert, a file dialog, the trash or a launch waits as a request the
    test takes (`TakeRequest`, `NextRequestAsync`) and answers as the user
    or the platform would (`Choose("Delete")`, `Open(paths)`, `Save(path)`,
    `Answer(outcome)`); the clipboard, notifications, the menu bar and the
    tray are faked (`ClipboardText`, `Notifications()`,
    `ChooseMenuBarItem("Open")`, `Tray()`). The menu bar's and tray's items
    are chosen by title as other menus' are, the app's bar looked in before
    the windows' own, as the extension looks; the app hears them a turn
    later.
  - What a test can't do, as mitsuami-agent ruled (2026-12-20): focus or
    double-click a row (`FocusAsUser` the list, `Activate` the row; a
    platform's rows aren't focusable controls), or press a column that
    doesn't sort (`ErrorFeatureUnsupported`, as for a key nothing takes).
    A node the user can't see refuses every action and key, as a disabled
    one does (`ErrorCallOrderInvalid`): hidden, on a tab not chosen, or in
    a sidebar folded away. One hidden from assistive technology alone is
    still reached, as the user still clicks it.
    A search field's whole value searches at once; typed text waits for
    the pause.
- **Sidebar items' menus** come with the sections (`SidebarItem.Menu`),
  one table of actions for all of them: their items' ids differ.
- **Drawn views:** `new DrawnView(size, (canvas, size) => ...)` draws with
  the canvas' rectangles, ellipses and paths, in the platform's colours.
- **macOS's current controls need the current SDK.** AppKit gives an app
  macOS 26's controls only if its executable was linked against the 26
  SDK; .NET's prebuilt app host is linked against 15.5.
  `buildTransitive/Mitsuamia.targets` marks the app host after each build
  and publish as linked against the installed SDK (`vtool`) and signs it
  again ad hoc. NativeAOT links the executable with the installed SDK, so
  it needs nothing. Checked by eye on macOS 26 (2026-10-21).

### 2.3 What the registry doesn't say yet

Nothing known now. What was found while generating these layers
(2026-12-12) came with mitsuami c-api: which kinds a call takes and makes
with `608b48d`; property defaults, the header's inline helpers, a setter
that mirrors an output's property, and an extension's outputs and inputs
in the tree with `2625f5b` (libmitsuami `650ac28`); which property an
event reports, and the layout's defaults, with `f7d9687` (libmitsuami
`74467be`).

## 3. The XAML converter

A one-shot migration tool, not a runtime loader: it turns Avalonia (later
WPF) `.axaml` into mitsuamia C# views, and reports what it dropped.

- Elements map to widgets (`TextBlock` to `Text`, `StackPanel` to `Column`
  or `Row`, `Grid` definitions to grid tracks, `DataGrid` to `Table`).
- `{Binding}`s map to the bridge: two-way on editable props, one-way
  elsewhere; `Command` to events; converters and `StringFormat` to TODOs.
- Styles, themes, templates and brushes are dropped: native controls can't
  be restyled (mitsuami §5).

## 4. SourceGit, the stress test

SourceGit (MIT, a Git client on Avalonia 11.3, .NET 10) is ported in place,
in `Roboport-Tecnologia/sourcegit` on the `mitsuami` branch, so upstream
releases can still be merged. Surveyed at `cb11d687` (v2026.22):

| Part | Size | Plan |
|---|---|---|
| `Commands` (git), `Models`, `AI` | ~12k lines | Kept. `Commands` doesn't use Avalonia |
| `ViewModels` | 136 files, ~22k lines | Kept, with small changes |
| `Views` | 148 `.axaml` (18k lines), 183 `.cs` (27k lines) | Replaced |
| `Resources` (themes, styles, icons) | 17k lines of `.axaml` | Dropped, except its icons |

- **View models use Avalonia** in 45 files, mostly for
  `Avalonia.Threading` (28, the dispatcher), `Avalonia.Collections` (19,
  `AvaloniaList`, to become `ObservableCollection`) and `Bitmap` (7). 59
  classes are CommunityToolkit `ObservableObject`s.
- **The code-behind is half the views:** 27k lines of C#, which the converter
  doesn't touch. 25 controls draw themselves; the largest are the text diff
  view (1.7k lines), the branch tree (1.5k), the merge conflict editor, the
  commit message box and the commit graph.
- **What the views use,** by count: `TextBlock` 1098, `Path` 578 (icons),
  `Grid` 490, `StackPanel` 439, `Border` 326, `Button` 232, `TextBox` 104,
  `CheckBox` 96, `ComboBox` 37, `ListBox` 33, `TabItem` 32, `MenuItem` 32,
  `ToggleButton` 25, `GridSplitter` 17, `RadioButton` 11, `TabControl` 9,
  `TextEditor` (AvaloniaEdit) 8, `MenuFlyout` 7, `Popup` 4, `DataGrid` 1.
- **70 popups** (clone, create branch, add remote, …) show inside the
  repository view in Avalonia. They become window-modal sheets and dialogs
  (mitsuami §14.1), as each platform's Git clients show them.
- **The launcher's repository tabs** are mitsuami's document tabs (§14.13).
- **Toolbars stay upstream's band,** not the window's toolbar. A window's
  toolbar is the native place for a page's buttons, but the repository
  page's band has far more buttons than a toolbar holds (and toolbars only
  share trailing items), so both pages keep upstream's 36-point band:
  borderless icon buttons in 32-point slots, each icon padded in its view
  box to upstream's size and nudge (`Icons.Get(key, size, down)`), so they
  line up as upstream's do. The band is the window's header
  (`Container.IsHeader`): on macOS it's in the title bar's glass under the
  tabs, spanning the window, with no line between them, as Safari's bars
  are; elsewhere it's the content's top. Checked by eye on macOS 26
  (2026-10-21).
- **Captures for checking the look:** `SOURCEGIT_CAPTURE=<file.png>`
  (with `SOURCEGIT_CAPTURE_TAB=new` for a welcome page) writes the main
  window's content to a PNG once it settles, through mitsuami's offscreen
  capture, which needs no screen-recording permission.

### What it needs

- **In mitsuami** (if every platform has it natively): splits (`Split`:
  native on three platforms, and on WinUI built as File Explorer's pane
  edge, so they went into mitsuami, not extras); a tree (branches,
  the welcome page's groups, changed files), text with inline runs (116
  `Run`s), popovers (`Popup`, `MenuFlyout`).
- **In mitsuami-extras:** the commit graph and charts, drawn; the avatar.
  The first to come through: `TextAreaWithPlaceholder` (2026-10-24), for
  the commit, tag, stash and rebase messages, whose placeholder Qt's and
  XAML's text areas show and AppKit's and GTK's don't (extras lays a hint
  over them). It's now extras' C API extension (`MIMI_ROP_extras`), in
  libmitsuami, and its class is `Mitsuamia.Extras.TextArea`.
- **The code view is an embedded bemtvi** (`../nxvim`), for diffs, blame,
  the merge conflict editor and the commit message, on every platform.
  `bemtvi-gui` already runs on mitsuami (a `GpuSurface` painted with wgpu);
  what embedding needs:
  - a widget, not a window: an editor surface several of which share a
    window (a side-by-side diff, the conflict editor's three panes), from
    `mitsuami/codeview` in the port's repository, one C ABI library with
    mitsuami's and extras', and the features Lua plugins beside it rather
    than `bemtvi-diff`;
  - the server in process, one per app, with a session per surface;
  - diffs through the `bemtvi-diff` plugin, a Meld-style renderer you feed
    a diff to: 2 or 3 read-only panes in lockstep, tints and intra-line
    spans as extmarks, hunk navigation, and conflict resolution (ours,
    theirs, both, picked lines), which covers SourceGit's conflict editor.
    It diffs whole sides itself (LCS); SourceGit's diff comes from git with
    its options (whitespace, context lines), and staging lines turns
    selected lines into a patch for git's hunks. So its spec should also
    take a diff already made (git's hunks), with the selection reported
    back. It has one session at a time, and side-by-side only: SourceGit
    also shows a unified diff;
  - a modeless mode for people who don't use vim, coming to bemtvi's core,
    and read-only buffers for diffs and blame;
  - accessibility, later: a `GpuSurface` shows screen readers nothing.
    SourceGit's own code views don't either (AvaloniaEdit has no automation
    peers), so it isn't a step back.
- **Accessibility gets better for free.** SourceGit sets no
  `AutomationProperties` and none of its 25 drawn controls has an
  automation peer; its 125 or so icon-only buttons likely read as unnamed.
  On mitsuami, native controls carry their roles, and a button's label is
  its accessible name even when only its icon shows.
- **Icons:** SourceGit's own, its 171 vector icons (`Resources/Icons.axaml`,
  path data on a 1024 grid), not the platforms' sets. Every platform shows
  an app's vector icon in its icon colour natively: WinUI's `PathIcon` takes
  the same path data, GTK recolours symbolic SVGs, Kirigami's `Icon` an SVG
  mask, AppKit template images. So it's an addition to mitsuami's `Icon`
  (an icon the app gives, next to named ones), not an extra.

## 5. Plan

1. **Proof of concept:** the C ABI in mitsuami, the C# layer, the MVVM bridge
   and the dispatcher, on macOS. SourceGit's `Welcome` page with its real
   view model.
   - Done: `samples/Clone`, a form on a CommunityToolkit.Mvvm view model,
     ran on AppKit and was checked by eye (2026-10-21): typing a URL
     enables the button through `CanExecute`, and the command's
     background work reports back on the UI thread. Windows and Linux
     only type-check, on mitsuami's side.
2. **The launcher:** welcome page, repository tabs, opening a repository,
   clone, preferences. Brings the tree, the first popups and the app's icons.
   - Found on Windows (2026-10-22): `Application.Run` starts WinUI on a
     thread of its own when `Main`'s is multithreaded (.NET's default),
     since WinUI needs a single-threaded one. The preferences stay
     read-only for now (no `Preferences.SetCanModify()`, which upstream's
     startup calls): the port doesn't risk corrupting a user's file, so
     its changes last until it quits. The welcome list doesn't animate
     its rows (`itemAnimations: false`), as upstream's just show.
3. **The repository view:** history (`Table` and the drawn graph), local
   changes, committing, branches, the split.
   - The history (2026-10-22): a `TableView` (the C ABI's `Table`) of the
     commits, upstream's columns as the repository shows them, rows 26
     points high. The graph isn't drawn over the list as upstream's is:
     each row's first cell is a `DrawnWidget` with the row's part of it
     (upstream's lines and curves, split where they cross the row's edges,
     and its dots), as native Git clients' tables draw theirs. AppKit's
     tables put no space between rows, so the lines join; checked by eye
     on a repository with merges. GTK's and WinUI's cells are padded, so
     there the graph will need cells that fill their rows: a mitsuami
     addition, not tried yet. A refresh keeps the rows of commits still
     there (they're keyed by SHA), and their cells show the new commits.
     A commit's branches and tags are upstream's labels: the outline, tint
     and lines are a `DrawnWidget` placed behind the row (`Inset`), the
     icons and names the platform's `Icon`s and `Text`s, as the canvas
     draws no text.
   - Local changes and committing (2026-10-24): the unstaged and staged
     changes in `ListView`s (list, grid or tree, as upstream's
     `ChangeCollectionView`, which flattens its tree into rows itself), a
     row's key holding the change's state so a change that turns from
     modified to deleted gets its new mark; upstream's menus built as they
     open, its keys, its stash, discard and ignore popups; the commit
     message in the platform's text view, without upstream's guide line
     and suggestions (a native text view has neither), its subject count
     under it. The diff pane waits for the code view (4). Upstream's
     notifications float over the page; here they're the platform's
     alerts, one at a time, as Git clients on each platform show a failed
     command (the maintainer's choice). Ran on AppKit: staging and
     committing on a scratch repository, and a pre-commit hook's refusal
     reaching an alert.
   - Stashes (2026-10-24): upstream's page, the stashes in a `ListView`
     (the branch a stash was made on a chip: a `DrawnWidget` pill behind
     the platform's text) over the selected one's changes, untracked
     files included; its menus, keys and the apply, drop, clear and
     branch popups. Upstream hides the branches beside it, and beside the
     local changes when the user collapses them: mitsuami's split
     collapses a hidden pane, as the platforms' own splits do. The diff
     pane waits for the code view (4). Ran on AppKit in captures; not
     yet tried by hand.
   - Trees (2026-10-27): upstream's trees (branches, tags, submodules,
     changes, a commit's files, the groups to move a repository into) are
     `TreeView`s, mitsuami's `Tree`: the platform draws the disclosures,
     indents the levels and opens rows with its keys, where the port had
     flattened them into a `ListView` with a drawn chevron in a button per
     row, which GTK's padding crowded. A `TreeView` takes the roots and an
     item's children (null for a leaf, so a list or grid of changes is a
     tree no row of which opens), keeps the open items both ways
     (`ExpandedItems`, `ExpandedChanged`), and counts the rows that show
     as its `ItemCount`, which the sidebar's groups size by. Which folders
     are open stays the view model's, as upstream's. The welcome page's
     repositories stay a `ListView`: its rows are dragged into groups,
     and `Tree` doesn't move rows yet. Ran on GTK (Broadway), opened and
     closed with the pointer.
4. **Diffs, blame and conflicts:** the code view, the largest single piece.
5. **The remaining popups and windows,** the converter making the first pass.

**The port moves to the new layers.** Everything above in the plan was
built on the old ABI (`mitsuami_*`) and the hand-written C# layer over it,
both gone since 2026-12-12. SourceGit's port is rewritten on `Mitsuamia`;
what it found about the platforms stands.
