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
  platform's input and accessibility. `Mitsuamia` has a class for each
  control extras makes; testing's makes none, and is written by hand over
  these calls (`Mitsuamia.Testing`, §2.2). A fragment names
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
  kinds that hold children have `Add` and collection initialisers,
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
  `window.CaptureAsync`: each request's `userData` is a number from a table
  (`Tokens.cs`), as posts' and timers' are, and `mimiGetEventRequest` finds
  it from any answer, so there's no case per answer type. A number not in the
  table is the app's own, from the raw layer, and is left alone, where a
  pointer would be followed. Cancelling the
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
  the node's own `NSView*`, `GtkWidget*`, `QObject*`, WinUI element or `HWND`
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
  - What a test can't do, by design: focus or
    double-click a row (`FocusAsUser` the list, `Activate` the row; a
    platform's rows aren't focusable controls), or press a column that
    doesn't sort (`ErrorFeatureUnsupported`, as for a key nothing takes).
    A node the user can't see refuses every action and key, as a disabled
    one does (`ErrorCallOrderInvalid`): hidden, on a tab not chosen, or in
    a sidebar folded away. One hidden from assistive technology alone is
    still reached, as the user still clicks it.
    A search field's whole value searches at once; typed text waits for
    the pause, but on WinUI, which searches at each letter.
  - Keys the scripted menus don't take: a menu bar's shortcuts are tested
    without the scripted services, on the platform's own menus.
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
  it needs nothing. Checked by eye on macOS 26 (2026-10-21). An app started
  as `dotnet App.dll` runs in the `dotnet` command's program, which isn't
  marked, and gets the older controls: `dotnet run` and the app's own program
  don't.

### 2.3 What the registry doesn't say yet

Nothing known now. What was found while generating these layers
(2026-12-12) came with mitsuami c-api: which kinds a call takes and makes
with `608b48d`; property defaults, the header's inline helpers, a setter
that mirrors an output's property, and an extension's outputs and inputs
in the tree with `2625f5b` (libmitsuami `650ac28`); which property an
event reports, and the layout's defaults, with `f7d9687` (libmitsuami
`74467be`).

## 3. The XAML converter

Not started. A one-shot migration tool, not a runtime loader: it would turn
Avalonia (later WPF) `.axaml` into mitsuamia C# views, and report what it
dropped.

- Elements map to classes (`TextBlock` to `TextBlock`, `StackPanel` to
  `Column` or `Row`, `Grid` definitions to grid tracks, `DataGrid` to
  `TableView`).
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

### What it needed

- **In mitsuami,** where every platform has it natively: splits (on WinUI
  built as File Explorer's pane edge), a tree (branches, tags, changed
  files) and popovers. All are there. Text with inline runs (upstream has
  116 `Run`s) isn't.
- **In mitsuami-extras:** a text area with a placeholder, for the commit, tag,
  stash and rebase messages: Qt's and XAML's show one, AppKit's and GTK's
  don't, so extras lays a hint over them (`Mitsuamia.Extras.TextArea`).
- **In the port:** what it draws itself, on `DrawnView`: the commit graph and
  the charts, among others.
- **The code view is an embedded bemtvi,** for diffs, blame, files, the
  merge editor and the commit message, on every platform: an extension of
  mitsuami's C API (`MIMI_BTV_editor`), in the port's own libmitsuami beside
  the core, as two copies of mitsuami in one process would be two cores. Its
  raw C# layer comes from `mitsuamia-gen`, and its features are Lua plugins in
  the port (`mitsuami/codeview`, whose README has the design). A `GpuSurface`
  shows screen readers nothing; SourceGit's own code views don't either
  (AvaloniaEdit has no automation peers), so it isn't a step back.
- **Accessibility gets better for free.** SourceGit sets no
  `AutomationProperties` and none of its 25 drawn controls has an
  automation peer; its 125 or so icon-only buttons likely read as unnamed.
  On mitsuami, native controls carry their roles, and a button's label is
  its accessible name even when only its icon shows.
- **Icons:** SourceGit's own, its 171 vector icons (`Resources/Icons.axaml`,
  path data on a 1024 grid), not the platforms' sets. Every platform shows
  an app's vector icon in its icon colour natively: WinUI's `PathIcon` takes
  the same path data, GTK recolours symbolic SVGs, Kirigami's `Icon` an SVG
  mask, AppKit template images. So mitsuami's `Icon` takes an icon the app
  gives, next to named ones.

## 5. Where the plan stands

- **The layers are done** as far as mitsuami's C API goes, and follow it as it
  changes. `samples/Showcase` has every page of mitsuami's showcase but the GPU
  surface's, and `samples/Showcase.Tests` drives each. Everything passes on
  GTK, Kirigami, AppKit and WinUI (2026-12-28). On Win32, mitsuami's fallback
  for older Windows, what fails is what mitsuami lists as missing there.
- **SourceGit's port** was rewritten on these layers on 2026-12-13, its code
  views on bemtvi. Its README says what it has, how to build and test it, and
  what's been checked on which platform: mostly GTK. It was last checked
  against mitsuamia of 2026-12-13, so it has yet to follow what changed since.
- **Not started:** the XAML converter (§3), and publishing the packages.

What the port found that holds for any app:

- **Rows' cells are padded on GTK and WinUI,** and AppKit's tables put no
  space between rows. A drawing that joins from row to row (a commit graph)
  joins only where cells fill their rows.
- **A canvas draws no text.** A label with an outline is a `DrawnView` behind
  the platform's own text and icons.
- **Let the platform draw a tree** (`TreeView`), rather than flatten it into a
  list with a chevron of your own, which GTK's padding crowds. Which items are
  open can stay the view model's (`ExpandedItems`, `ExpandedChanged`).
- **Key rows by what makes them the same** (`KeyComparer.By`): a refresh then
  keeps their nodes and the selection, and a key that holds an item's state
  gives a changed item a new row.
- **A platform's text view has no guide line or suggestions,** and a failed
  command is the platform's alert, not a notice floating over the page.
