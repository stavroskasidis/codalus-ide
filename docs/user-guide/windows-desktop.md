# WPF, Windows Forms and WinUI 3

Codalus IDE opens, edits and builds WPF and Windows Forms projects on modern .NET (`net8.0-windows` and later) on Windows, Linux and macOS. They run, debug, test and use Hot Reload on Windows, where WPF XAML also gets a previewer, running WPF apps the Live Visual Tree, and forms the Windows Forms designer. On Linux and macOS, starting one says that it runs only on Windows. [WinUI 3](#winui-3) apps (the Windows App SDK) open and edit everywhere, and build, run and debug on Windows, packaged or not. Windows Forms and WPF apps on .NET Framework (`net48`) are covered in [.NET Framework](net-framework.md).

| | Windows | Linux and macOS |
|---|---|---|
| Open the project, IntelliSense, WPF XAML editing | ✓ | ✓ |
| Build | ✓ | ✓ |
| Run, debug, Hot Reload | ✓ | Windows only |
| Run their tests (`net*-windows` test projects) | ✓ | Windows only |
| WPF XAML Previewer, Live Visual Tree and Live Property Explorer, XAML Hot Reload, failed bindings | ✓ | Windows only |
| WPF XAML rename across C# and XAML, Extract Resource and Style, generate from use | ✓ | ✓ |
| Windows Forms designer and Toolbox | ✓ | Windows only (forms open as code) |
| WinUI 3: open the project, IntelliSense, WinUI XAML editing | ✓ | ✓ |
| WinUI 3: build, run, debug, Hot Reload, packaged (MSIX) apps | ✓ | Windows only |

## Opening and building on Linux and macOS

The .NET SDK refuses to restore or build a project that targets Windows on another OS (error NETSDK1100), unless the `EnableWindowsTargeting` property is `true`. Codalus IDE sets it for its own restores, design-time builds and builds there, so these projects load with IntelliSense and build without any change to them. The SDK downloads the Windows Desktop reference assemblies from NuGet the first time.

A project, or an `EnableWindowsTargeting` environment variable you set yourself, keeps its own value. On the command line, outside the IDE, pass `-p:EnableWindowsTargeting=true` to `dotnet build`.

## Running, debugging and testing on Windows

WPF and Windows Forms apps on modern .NET run on CoreCLR, so they take the same paths as other .NET apps (see [Building and running](build-and-run.md) and [Debugging](debugging.md)):
- **Start Without Debugging** (`Ctrl+F5`) builds the app and starts it; its window opens on the desktop.
- **Start** (`F5`) debugs it with breakpoints, stepping, locals and the other debugger windows.
- **Hot Reload** runs it under `dotnet watch`: C# changes apply when you save (or **Apply Code Changes**, `Alt+F10`). A WPF app started with `Ctrl+F5` or `F5` takes saved XAML changes through [XAML Hot Reload](#xaml-hot-reload-failed-bindings-and-xaml-breakpoints-for-wpf-apps).
- **Tests** in `net*-windows` test projects (xUnit, NUnit, MSTest) show in the Test Explorer and run there.

On Linux and macOS, Start, Start Without Debugging and the Performance Profiler say that the app runs only on Windows, and build nothing. The Test Explorer shows these projects' tests from their source and says on the project that they run only on Windows.

## New projects and items

File → New Project lists **WPF Application**, **WPF Class Library**, **WPF User Control Library**, **WPF Custom Control Library**, **Windows Forms App**, **Windows Forms Class Library** and **Windows Forms Control Library** (the **Desktop** project type filter shows them). On Linux and macOS they have a **Windows only** tag: their projects build there but run on Windows.

**Add New Item** (`Ctrl+Shift+A`) offers, in a WPF project:
- **Window**, **Page** and **User Control**: the `.xaml` file and its `.xaml.cs` code-behind;
- **Resource Dictionary**: a `.xaml` file of resources to merge.

In a Windows Forms project:
- **Form** and **User Control**: the `.cs` file and its `.Designer.cs`; in a Visual Basic project, the `.vb` file and its `.Designer.vb`, in the project's root namespace as the classic IDE's Visual Basic templates make them.

Solution Explorer nests a window's `.xaml.cs` under its `.xaml`, and a form's `.Designer.cs` and `.resx` under its `.cs` (a Visual Basic form's `.Designer.vb` and `.resx` under its `.vb`). A strongly typed resource class (`Resources.Designer.cs`) nests under its `.resx`.

## Editing WPF XAML

`.xaml` files in a WPF project get the same editing as [Avalonia's XAML](avalonia.md#editing-xaml), with WPF's conventions:
- **Completion** of elements (WPF's controls through their XML namespace, and yours through `clr-namespace:` prefixes), properties, events and dependency properties. It also completes attached properties (`Grid.Row`, `ToolTipService.ShowDuration`, and your own: a `DependencyProperty` field with static `GetX`/`SetX` methods) and attached events.
- **Values:** enums, `True`/`False`, named colors, and WPF's well-known values (`FontWeights`, `Cursors`…).
- **Markup extensions:** `Binding`, `StaticResource`, `DynamicResource`, `TemplateBinding`, `RelativeSource`, `x:Static`, `x:Type`, `x:Null` and `x:Reference`, with their arguments (binding modes, `UpdateSourceTrigger`, `RelativeSource` modes and ancestor types).
- **Styles and templates:** a setter's or trigger's `Property` and `Value` from the style's or template's `TargetType`, or from the element its `TargetName` names; `TemplateBinding` from the template's target type.
- **Resources:** `StaticResource` and `DynamicResource` keys from the file, `App.xaml`, and the dictionaries they merge (`<ResourceDictionary Source="Themes/Colors.xaml"/>`, also as `/Assembly;component/…` pack URIs of the solution's projects).
- **Binding paths** from the data context the editor can see:
  - `d:DataContext="{d:DesignInstance Type=vm:MainViewModel}"`;
  - a `<Window.DataContext>` element;
  - a `DataContext="{Binding …}"`, followed from the data context above it;
  - a data template's `DataType`;
  - the source a binding names (`ElementName`, `RelativeSource Self`, `TemplatedParent` or `AncestorType`).

  Without one of these (a data context set in code), paths aren't completed or checked.
- **Live errors:** syntax errors, unknown types, properties and setter properties, and invalid enum values. WPF resolves bindings and resources when the XAML loads, not when it builds, so a binding path the data context lacks, and a `StaticResource` key that the file, `App.xaml` and their merged dictionaries don't define, are **warnings**. Resource keys aren't checked in a class library (its resources come from the app that uses it), nor when a merged dictionary is in another assembly.
- **The markup compiler's errors** (`MC…`) from the last build show in their `.xaml` files at their lines, until the file changes or the next build.
- **Hover** and **Go to Definition** into WPF's types, your view models, controls and resources, the event handlers and the code-behind (`x:Class`); the markup compiler's generated `obj/*.g.cs` is left out.
- **Rename** across C# and XAML, both ways, as [in Avalonia](avalonia.md#rename-across-c-and-xaml): a view model property renamed in C# renames its binding paths (from `d:DataContext` and data templates' `DataType`), and so do types (`{x:Type}`, `x:Class`, elements) and event handlers; in XAML, renaming a binding path, a type or a `Click="…"` handler renames the C# symbol and its uses. A resource key renames its `x:Key` and its lookups through `App.xaml` and merged dictionaries. An `x:Name` renames the name, `ElementName=` references, and its uses in the code-behind. The markup compiler's `obj/*.g.cs` is never edited: the next build writes it again.
- **Code actions** (`Ctrl+.`), as [in Avalonia](avalonia.md#xaml-code-actions): **Extract Resource** (to the file's resources or `App.xaml`, with `sys:` primitives, optionally for every equal value), **Extract Style** (a keyed `Style` with a `TargetType` in the root's resources, and `Style="{StaticResource …}"` on the element), and **generate from use** (a property, an `ICommand` property or a `[RelayCommand]` method with CommunityToolkit.Mvvm, a converter class).
- **Formatting**, folding and the Document Outline.

## The WPF XAML Previewer

On Windows, View → Other Windows → **XAML Previewer**, or `Shift+F7` in a WPF `.xaml` editor, shows the file as WPF draws it, next to the editor. It's the same tool window as [Avalonia's](avalonia.md#the-xaml-previewer):
- It runs your app's own .NET and WPF: the first preview builds the app, and saving a C# or XAML file of the app rebuilds it. App.xaml's resources and the dictionaries it merges apply, and your own controls (a user control the window uses) show as they're built.
- It follows the editor: the preview updates 150 ms after you stop typing. A XAML error shows with its line above the last good preview.
- **Design-time data:** `d:DataContext="{d:DesignInstance Type=vm:MainViewModel, IsDesignTimeCreatable=True}"` on the root creates your view model for the preview, so bindings show its data. Without `IsDesignTimeCreatable=True` the bindings show nothing, as in the classic IDE. `d:DesignWidth` and `d:DesignHeight` set the size; without them, a window's `Width` and `Height`, else the content's size.
- **Zoom** and **render scale** (100–200 %) are on its toolbar. WPF has no theme variants, so the theme picker hides.
- **Click** an element in the preview to select its tag in the XAML; a click on a button's text, or on an item of a list, selects the button or the list. The caret's element is outlined in the preview.

What the preview shows is your XAML, not your compiled class: the code-behind's constructor and event handlers don't run (`Click="…"` and `EventSetter`s are left out, as designers do). A window or page shows its content at its size, without the window's frame. A resource dictionary or `App.xaml` shows a short description; their resources show in the previews that use them. Pointer hover isn't shown.

The previewer needs an app on .NET 8 or later. A WPF class library's XAML previews through a WPF app in the solution that references it (the startup project first). It runs your code, so it works only in folders you trust.

On Linux and macOS the XAML Previewer says that the WPF previewer runs only on Windows, and builds and starts nothing; WPF XAML still edits with completion, errors and navigation.

## The Live Visual Tree for WPF apps

On Windows, run or debug a WPF app (`Ctrl+F5` or `F5`) and open Debug → Windows → **Live Visual Tree** and **Live Property Explorer**. They work as for [Avalonia apps](avalonia.md#the-live-visual-tree-and-live-property-explorer):
- **Live Visual Tree** shows the app's windows and the elements your XAML declares (WPF's logical tree); **Show Visual Tree** adds the parts that control and data templates make, in gray. Selecting an element highlights it in the app. **Select Element in the App** makes your next click in the app select the element under it, without clicking it. **Go to XAML** opens the window's `.xaml` file with the element's tag selected.
- **Live Property Explorer** lists the selected element's dependency properties, and the attached properties set on it (`Grid.Row`, `DockPanel.Dock`), with where each value comes from: **Local** (set on the element, or bound, in bold), **Style**, **Style trigger**, **Implicit style**, **Theme style**, **Template**, **Template trigger**, **Inherited** or **Default**. Type a new value to set it in the running app, written as in XAML (`8,4`, `Red`, `Auto`, `Center`). It isn't written back to your XAML.

Running or debugging a WPF app loads a small agent into it (a .NET startup hook). It connects only to this IDE, on this machine, and your app needs no package or code for it. It needs .NET 8 or later. To turn it off, set **Live Visual Tree for Avalonia and WPF apps** off (Settings → Debugging, `debug.liveVisualTree`). While the app is paused in the debugger, the tree can't refresh.

## XAML Hot Reload, failed bindings and XAML breakpoints for WPF apps

On Windows, with a WPF app running from the IDE (`Ctrl+F5` or `F5`) and its agent:
- **Saving** a `.xaml` file loads it again into each window or user control of its `x:Class` on screen, as [for Avalonia](avalonia.md#xaml-hot-reload): the data context and what XAML doesn't set stay; named fields and the event handlers the XAML names are connected again. An edit the running app can't take (a changed `x:Class`, a handler or type it doesn't have, XAML that doesn't parse) is an Error List error at its line, with **Restart** offered. **XAML Hot Reload** (Settings → Debugging, `debug.xamlHotReload`) turns it off.
- **A binding that fails** (WPF's binding errors, `BindingExpression path error…`) is an Error List warning (source **Binding**) at the attribute that declares it: the property's binding with that path, on an element of that type and name.

- **XAML breakpoints** (while debugging, `F5`; [as for Avalonia](avalonia.md#xaml-breakpoints)): a breakpoint on an element's start tag in a `.xaml` file stops the app when the element **joins the visual tree** (WPF tells nothing earlier: XAML has set its properties by then; an element that never shows doesn't stop). One on an attribute's line stops when its **binding or dynamic resource** sets the property; a plain value can't be stopped at (its tooltip says so). The stop shows the XAML line. They need a Debug build: WPF's line information comes from its BAML, and the IDE turns on WPF's XAML diagnostics (`ENABLE_XAML_DIAGNOSTICS_SOURCE_INFO`) for the app.
- **Break When Value Changes** on a property's context menu in the Live Property Explorer, and **Break when a binding fails** (`debug.breakOnFailedBinding`), as for Avalonia.
- **Styles** in the Live Property Explorer: the element's style (its `Style` or the implicit one of its type) and the styles it's based on, with their setters (those a local value, a template or a trigger overrides marked) and their triggers: a property trigger with the condition that's false now and the element's value, a data trigger by whether its setters are in effect.

These run only on Windows, like the app, and are checked by the Windows test runs.

## The Windows Forms designer

On Windows, a form's or user control's `.cs` file opens in the **Windows Forms designer**: double-click it in Solution Explorer (it has a form icon) or open it. **View Code** (`F7`) shows its code, and **View Designer** (`Shift+F7`, or the Solution Explorer's and the editor's context menu) shows the designer again. The `.Designer.cs` file itself opens as code. A Visual Basic form's `.vb` file opens in it the same way ([Visual Basic forms](#visual-basic-forms)). To open forms as code by default, turn **Open Forms in the Designer** off (Settings → Windows Forms, `windowsForms.openInDesigner`).

The designer draws the form with your app's own .NET and Windows Forms, as the classic IDE's does: the first time it builds the project, your own controls (a user control on the form) show as they're built, and the form's resources apply. A form you open while its project is still loading opens in the designer too; once the project has loaded, the designer reads it again.
- **Select** a control with a click; `Ctrl+click` or `Shift+click` adds it to the selection or takes it out; drag on the form's background (or `Alt`+drag on a container) for a rubber band. `Esc` selects the parent (for a control in a split container, that panel). `Ctrl+A` (or Edit → **Select All**) selects every component of the form, as the classic IDE does: the controls inside containers and the [component tray](#the-component-tray)'s components too. Moved with the arrow keys or a drag, a control inside a selected container moves with its container.
- **Move** the selected controls by dragging them; dropped on a panel, a group box, a tab page or a split container's panel, a control moves into it. The arrow keys move them a pixel, `Shift`+arrows resize them.
- **Resize** the selected control with its grab handles (the form from its right and bottom ones).
- **Snap lines** show while you move or resize a control, as in the classic IDE: its edges line up with its neighbours' (blue), its text with theirs (a magenta baseline: a label with its text box), and it keeps their margins and the form's padding (dashed: 12 pixels from the form's edge, 6 between two controls). Hold `Alt` to move freely.
- **Delete**, **Cut** (`Ctrl+X`), **Copy** (`Ctrl+C`), **Paste** (`Ctrl+V`) and **Duplicate** (`Ctrl+D`), also from the Edit menu and the [context menu](#the-context-menu-and-locked-controls). Paste puts the copies into the selected container, or into the container of the selected control (a group box, a panel, a split container's panel), else the form, a little lower and to the right, with new names, as the classic IDE does. Deleting a container deletes what's inside. Pasted controls keep their items, tool tips and data bindings; their event handlers stay hooked up when you paste into the same form (in another form the handlers aren't there, so they're left out).
- **Undo** (`Ctrl+Z`, or Edit → Undo) and **Redo** (`Ctrl+Y`) are the designer file's own: the designer's changes are edits of `.Designer.cs`, so they undo in the code view too, and the designer loads the form again from the code.
- **Double-click** a control to go to its default event's handler (a button's `Click`, a form's `Load`), written in the form's code file when it doesn't exist yet.
- A docked control shows its dock, and an anchored one (other than top and left) lines to the edges it's anchored to.

**Every change is written as code**, the way the classic IDE's designer writes it, in your file's own style (for .NET, or for .NET Framework with `this.` and full type names): a moved button changes its one `Location` line; a new one adds its field, its creation, its commented section with its properties in the classic IDE's order and its `Controls.Add`. The rest of the file doesn't move, so source control and local history show only what changed. The changes are in the designer file's editor until you save (`Ctrl+S` saves the designer).

**Building while a form is open.** The designer runs on a copy of your build output (in your temp folder), as the classic IDE does, so you can build while a form is open. After a build that changes your app, the designer loads the form again on the new build, so your own controls show their changes; a designer that isn't the active tab does it when you switch to it. While it loads again, the form takes no clicks or drops; changes you make in the Properties window, or with a Toolbox double-click or `Enter`, apply once it's back; your unsaved changes and the selection stay. A designer you open while a build runs waits for the build to finish (closing it stops the wait). When the designer can't start (your project doesn't build yet, or a file of the output is in use), the status line says why, and it starts after your next successful build, or when you switch to it after a build outside the IDE; **Load the form again** on the designer's toolbar tries at once. The copy goes when you close the form or exit; a publish folder or another build's output inside your output folder (a `dotnet publish -r win-x64` folder) isn't copied.

### The context menu and locked controls

Right-click a control (or press `Shift+F10` or the Menu key) for the classic IDE's context menu:
- the control's own commands from its Windows Forms designer, first (a tab control's **Add Tab** and **Remove Tab**, a list box's **Edit Items...**), with **Show Smart Tag** (`Shift+Alt+F10`) when it has [smart tag tasks](#smart-tags);
- **View Code** (`F7`), **Bring to Front**, **Send to Back**, **Align to Grid**, **Lock Controls**;
- **Select '_parent_'**, which selects the control's container (`Select 'shippingGroupBox'`, `Select 'OrderForm'`);
- **Cut**, **Copy**, **Paste**, **Delete**, and **Properties** (`F4`).

Entries that don't apply are grayed, as in the classic IDE: with the form selected there's nothing to cut, copy, delete, order or align; **Paste** is grayed until you copy something; a component that isn't a control (a timer in the tray) grays the commands for controls. A command its designer turns off is grayed too (**Remove Tab** when there are no tab pages). Two or more selected controls have no commands of their own. A command keeps its designer's words, and the underlined letter a Windows Forms command has (**Insert Standard Items** on a menu strip) chooses it while the menu is open. A menu or tool strip's item gets the same menu for now, with **Select** naming its strip (for an item in a drop-down, the menu item it's in, which `Esc` selects too).

A component in the tray has its own commands first (an image list's **Choose images**, which opens its **Images** editor), then **View Code**, **Cut**, **Copy**, **Paste**, **Delete**, **Rename** (`F2`), **Line Up Icons** and **Properties**; right-clicking it keeps a selection it's in, so **Delete** takes them all. Its smart tag opens just above the tray. The tray's background has **Paste** and **Line Up Icons**.

**Lock Controls** (in the context menu, and at the bottom of the Format menu) locks every control of the form, so a drag, the arrow keys and the grab handles can't move or resize them by mistake. A locked control shows a small lock on its top-left corner and no grab handles; its smart tag stays. **Lock Controls** is checked while the form or any control on it is locked, and choosing it then unlocks them all. A control's **Locked** property (Properties window, Design) locks it alone. The Properties window still changes a locked control's location and size, and **Bring to Front**, **Send to Back**, cut, copy and delete still work on it. Locks are kept in the form's `.resx`, as the classic IDE keeps them (`button1.Locked`), not in the code, and undo takes them back; a form without a `.resx` gets one.

### The Format menu and tab order

With the designer active, the **Format** menu lines up the selected controls against the primary selection (the one with white grab handles), as the classic IDE's does:
- **Align**: Lefts, Centers, Rights, Tops, Middles, Bottoms, and to Grid (8 pixels);
- **Make Same Size**: Width, Height, both, and Size to Grid;
- **Horizontal Spacing** and **Vertical Spacing**: Make Equal, Increase, Decrease, Remove;
- **Center in Form**: Horizontally, Vertically;
- **Order**: **Bring to Front** and **Send to Back**, which change the order of the parent's `Controls.Add` (its z-order). Controls that overlap are drawn in that order, the front one over the others, as your app shows them.

The primary selection stays the reference even when it's locked; locked controls themselves aren't moved or resized. The entries are grayed when the selection doesn't suit them, as in the classic IDE: Lefts to Bottoms and Make Same Size need two controls or more, the spacing commands two or more in one container, and a selection with a component that isn't a control (or the form) grays the commands for controls. **Align to Grid** and **Size to Grid** stay available whatever the snap lines do. **Lock Controls** is at the bottom (see [above](#the-context-menu-and-locked-controls)).

View → **Tab Order** numbers every control with its `TabIndex` (a group box's controls as `5.0`, `5.1`…). Click the controls in the order the `Tab` key should visit them: each container counts from 0. `Esc` or View → Tab Order again ends it.

### Smart tags

A control or component with designer tasks shows a small arrow at its top right when it's selected (or press `Shift+Alt+F10`). It opens **_Type_ Tasks**, the tasks its Windows Forms designer offers: a list box's **Edit Items…** and **Use Data Bound Items**, a tab control's **Add Tab** and **Remove Tab**, a panel's **Dock in Parent Container**, a menu strip's **Insert Standard Items**. They run in the designer and what they change is written as code. A task that opens one of Windows Forms' own dialogs opens the IDE's editor instead (a collection's editor, or importing an image), or says it isn't available here.

### Menus and tool strips

Select a menu strip, a tool strip, a status strip or a context menu strip to edit it on the form: **Type Here** at its end adds an item. In a menu, type the item's text (`&File`; a `-` makes a separator); in a tool strip or a status strip, choose the item's type (a button, a label, a combo box, a drop-down button…). Items are named as in the classic IDE (`fileToolStripMenuItem`, `toolStripButton1`). Only these strips have **Type Here**: a list box's, combo box's, domain up-down's or list view's items are edited in its **Items** [collection editor](#collections) (a list box's, combo box's and list view's smart tag also has **Edit Items…**).
- Select a menu item to open its drop-down, with its own **Type Here**; `Enter` or a click on the selected item edits its text in place.
- `Ctrl`+arrows move the selected item among its siblings; `Delete` deletes it (and its drop-down's items).
- An item's properties are in the Properties window; its items are also in the **Items** collection editor.

The items are written as the classic IDE writes them: their fields, creations and sections, and the strip's `Items.AddRange(new ToolStripItem[] { … })` in their order.

### The component tray

Components that don't show on the form (a timer, a tool tip, a binding source, an image list, an error provider, and the form's menu and tool strips) are in the **component tray** under it, with their icons. Click one to select it; `F2` (or its [context menu](#the-context-menu-and-locked-controls)'s **Rename**) renames it in place; `Delete` deletes it; drag one to move it among the others, or **Line Up Icons** to arrange them in rows. The arrangement is kept in the form's `.resx` (the classic IDE's `TrayLocation`), so both IDEs show the same order.

### Collections

Properties that are collections show **(Collection)** and a **…** button in the Properties window (or the smart tag's **Edit Items…** task), which opens their editor:
- **items as text**, one a line: a list box's, a combo box's or a domain up-down's `Items`;
- **members**, added (of a type you choose), removed and moved up and down, each with its properties: a list view's `Columns`, a tab control's `TabPages`, a tool strip's or menu's `Items` and `DropDownItems`, a data grid view's `Columns`;
- a list view's `Items` (by text, written as `ListViewItem` locals), a table layout panel's `ColumnStyles` and `RowStyles` (size type and size), an image list's `Images`;
- a text box's or combo box's `AutoCompleteCustomSource`, as text, one string a line (written as `AutoCompleteCustomSource.AddRange(new string[] { … })`).

A member's properties are in the same grid as the Properties window's (categories, parts, editors), read again after each change.

The code gets the classic IDE's form for each: `Items.AddRange(new object[] { … })`, `Columns.AddRange(new ColumnHeader[] { … })`, `ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F))`, `Images.SetKeyName(0, "save.png")`.

### Localizable forms and images

Set the form's **Localizable** property to `True` to translate it, as in the classic IDE: its localizable properties (texts, sizes, locations, images…) move from the code to the form's `.resx`, and each control's section starts with `resources.ApplyResources(button1, "button1")`. The form's **Language** property (in the Properties window, with the form selected) chooses the language you design: **(Default)**, or a culture (`fr`, `fr-CA`, `de`…, from the list or typed). In a culture, the form shows its translation, and what you change goes to that culture's file (`OrderForm.fr.resx`, created when needed), only where it differs from the default. Renaming a control renames its resource keys in every culture's file; deleting it removes them. Setting **Localizable** back to `False` moves the values back to the code.

An **image** property (`Image`, `BackgroundImage`, a form's `Icon`) opens **Select Resource** from its "…", as in the classic IDE, with a preview of the image and its file name and size under it (`cart.png · 32 × 32`). Choose where the image comes from; the other side's buttons are grayed:
- **Local resource**: **Import…** an image file into the form's `.resx` (written as `(Image)resources.GetObject("button1.Image")`), or **Clear** the image;
- **Project resource file**: choose the resources file (`Properties\Resources.resx`), then one of its images (the files it references and the images it holds), or **(none)** for no image, or **Import…** a file, which OK copies into the project's `Resources` folder and adds there; the code reads `Properties.Resources.save`. Opened again, the image the code uses is the one picked.

The `.resx` files are saved with the form (`Ctrl+S`), and undo takes back the code and the resources together.

### Data binding

A form with a `BindingSource` (from the Toolbox's **Data** category, its `DataSource` set to one of your classes, such as `typeof(Customer)`) can bind its controls' properties to the class's members: the Properties window's **(DataBindings)** row, at the top of **Data**, expands into a control's bindable properties (`Text`, `Checked`, `Tag`…), each with a list of the binding sources' members (`customerBindingSource - Name`). The code gets `textBox1.DataBindings.Add(new Binding("Text", customerBindingSource, "Name", true))`; **(none)** removes it. The classic IDE's Data Sources window isn't there: set the binding source's `DataSource` in the Properties window or the code.

### Visual Basic forms

A Visual Basic project's forms and user controls (`Form1.vb` with `Form1.Designer.vb`) open in the designer and work as C#'s do: the Toolbox, the Properties window, menus, collections, localizable forms and data binding. The designer writes Visual Basic as the classic IDE does, in your file's own style (for .NET, or for .NET Framework with `Me.` and full type names):
- a new control is a `Friend WithEvents` field, named as Visual Basic names it (`Button1`, `FileToolStripMenuItem`);
- an event handler is a method in `Form1.vb` with a `Handles` clause: `Private Sub Button1_Click(sender As Object, e As EventArgs) Handles Button1.Click`, and `Handles MyBase.Load` for the form's own events. A method that already exists gets the event added to its `Handles` clause. Removing an event, or deleting its control, takes it out of the clause and leaves the method;
- a form whose fields aren't `WithEvents` and whose events are hooked with `AddHandler` in `InitializeComponent` (written by hand for .NET Framework) opens too: those events keep their `AddHandler`, and a control that gets a new event handler becomes `WithEvents`, which .NET's Windows Forms analyzers ask for (`WFO3011`, `WFO3012`);
- names ignore case, as Visual Basic's do: a name that differs from another only in case is taken, renaming a control renames its uses and its `Handles` clauses in the form's code, and a property written in another case than its declaration's (`button1.text = "Go"`) is that property, changed where it is.

An image from the project's resources is a Visual Basic project's `My Project\Resources.resx`, written `Global.WinFormsApp1.My.Resources.Resources.Logo`.

**Code the designer can't read** (an `if` or a loop in `InitializeComponent`, a lambda as an event handler, a call to one of the form's own methods, a field that isn't a component) opens as code instead, at that line, and a notification says why, as in the classic IDE. The .NET SDK's `WFO3000` analyzers already flag most of it as errors.

### The Toolbox

View → **Toolbox** (`Ctrl+Alt+X`) lists Windows Forms' controls and components by the classic IDE's categories: **Common Controls**, **Containers**, **Menus & Toolbars**, **Data**, **Components**, **Printing** and **Dialogs**. Your project's own controls and components (and those of the projects it references) come first, under **_Project_ Components**; mark a class `[ToolboxItem(false)]` to leave it out. The public controls and components of the packages and assemblies your project references follow, as their library marks them: what it marks `[ToolboxItem(false)]` or `[DesignTimeVisible(false)]`, itself or on a base class, isn't listed, and a library's own Toolbox attribute derived from `ToolboxItem` (DevExpress's `[DXToolboxItem]`) counts as it does. Each goes in the tab its library names with `[ToolboxTabName]` (DevExpress's **DX.26.1: Common Controls**, **DX.26.1: Data & Analytics**…, across its packages), else under **_Package_ Components** for its package. Two items of a group with the same name show their namespaces (**StackPanel (DevExpress.Utils.Layout)**). The search box filters them.

A form can derive from a package's form, as the forms of a vendor's project template do (`public partial class MainForm : Contoso.WinForms.ContosoForm`): the designer finds the base form and the package's controls in your build output, so build the project once after adding the package. A vendor names its controls' designers in a design-time assembly of its own; when your build output doesn't have it (its design-time package isn't referenced), the designer designs the form and those controls as what they derive from (a `Form`, a `Button`), so the form opens and its controls can be selected, moved and edited, without the vendor's own smart tags and editors. Each control and component has an icon of its own (a button, a check box, a tree, a grid, a timer…). A library's control shows the picture its library gives it with `[ToolboxBitmap]`, as in the classic IDE; one without a picture, or one of yours, takes the icon of the control its name ends with (`OrderTextBox` a text box's), else a generic control's or component's.

#### A control library's own designers

A control library can ship its own designers with its packages, as DevExpress's do (its design-time package, `DevExpress.Win.Design`, brings them): a grid that creates its view when you drop it, smart tags with the library's tasks (DevExpress's **Run Designer**, **Add Column**, **Choose Data Source**), the library's verbs in the context menu, and dialogs such as the Grid Designer. The library builds them for the classic IDE's designer; Codalus IDE loads them through replacements of that designer's API of its own, so they design your form here too. Build the project once after adding the packages: the designer finds the designers from your project's restore.

- A dialog a library's designer opens shows over the IDE. The designer waits until you close it, and what it changed is written as code, one undo step.
- A library's design-time buttons on a control take a click, as in the classic IDE: DevExpress's grid's level designer (**Add level**, **Change view**, **Retrieve Details**, **Run Designer**). The first click selects the control and clicks the button; a menu a button opens (**Change view**) shows where you clicked, and a click outside it closes it. The levels you add are written to your code as the classic IDE writes them (`GridLevelNode gridLevelNode1 = new GridLevelNode();` and `gridControl1.LevelTree.Nodes.AddRange(…)`).
- What a library's designer would do with a drag or a hover on the form (dragging inside a grid's columns, a layout's customization handles) isn't there: the designer moves, sizes and selects as it does for every control. A library's own root designer (a form that is its own document, such as a ribbon form's designer) isn't used: the form is designed as the Windows Forms form it derives from.
- What a library's designer puts in the library's own collections (a grid's views, columns and levels) is written as the classic IDE writes it (`gridView1.Columns.AddRange(new GridColumn[] { … })`; a level, which isn't a component, as a local); deleting an item takes it out. A collection holding something the code can't say is left as your code has it. Those collections have no editor in the Properties window: edit them with the library's own designer (its smart tag or its dialog).
- A library's designer that fails is dropped for that control, which is designed as what it derives from, and the **Windows Forms Designer** output says why. To design every library's controls as what they derive from, turn off **Control libraries' designers** (`windowsForms.designer.vendorDesigners`) in Settings; it applies to forms opened afterwards.

**Right-click the Toolbox** for its menu, as the classic IDE's:
- **Choose Items…** (also Tools → **Choose Toolbox Items…**) lists your project's items by group, with check boxes: uncheck one to leave it out of the Toolbox (the `windowsForms.toolbox.hiddenItems` setting). **Browse…** adds an assembly's controls by its path (the `windowsForms.toolbox.assemblies` setting), under **_Assembly_ Components**, for every project: dropping one on a form adds the reference to the project (a `Reference` with its `HintPath`), and the designer loads it from there until a build copies it to your output. Windows Forms' own controls are always listed.
- **Sort Items Alphabetically** sorts every group's items by name instead of their own order.
- **Show All** keeps the Toolbox's groups listed, grayed, while no form is open in the designer.
- **Collapse All** closes every group; a group stays as you leave it while the items change.
- **Refresh** lists your project's items again (after you add a package, say).

Click an item (or press `Space` on it), then click on the form (it gets its default size) or drag a rectangle (it gets that size): the item stays highlighted until then, and the designer's status line says what a click on the form does. Or drag the item onto the form; a component that doesn't show on the form (a timer, a tool tip) can also be dropped on the component tray. It's named as in the classic IDE (`button1`, `textBox2`…) and selected; `Esc` or the **Pointer** cancels.

**Double-click** an item, or press `Enter` on it, to add it at once, as in the classic IDE: into the selected container (the form when nothing is selected, or the container of the selected control), at its top-left corner, or a little below and to the right of the selected control, so repeated double-clicks cascade. The designer then has the focus, so the arrow keys move the new control and `F4` shows its properties. Nothing is added in tab order mode, and nothing can be dropped there.

Items are created as the classic IDE creates them, whichever way you add them: a label sizes itself to its text, a split container added to a container whose other controls are all docked fills it, the first menu strip becomes the form's main menu, and a control added to a tab control goes to its selected page.

### Properties and events

With the designer active, the **Properties** window (`F4`) is the classic IDE's property grid for the selected component:
- **The component list** at the top names the selection and its type; open it to select the form or any of its components by name (each with its type, the list as wide as its longest entry). It is blank with several components selected.
- **The toolbar**: **Categorized** and **Alphabetical**, then **Properties** and **Events**, then **Property Pages**, which is grayed for a form's components (it opens a project's properties, or Configuration Manager for the solution, when Solution Explorer has one selected).
- **Categories collapse** (click a header or its chevron, or press `Left` on it), and stay so as you select other components. In Alphabetical, **(DataBindings)** and **(Name)** come first, as there.
- **Values the code sets are bold**, read-only values muted, and a clipped name or value shows whole in a tooltip. With several components selected, the grid has the properties they share, and a value they differ in is blank (Location's X blank and its Y 8 when only their Ys match).
- **Expandable properties** open into their parts (Font, Location, Size, Padding, Margin, FlatAppearance…): edit one part (`Font` → `Bold` → `True`) and the code gets one assignment of the whole value (`button1.Font = new Font("Segoe UI", 9F, FontStyle.Bold, GraphicsUnit.Point, 0);`), the other parts kept.
- **Type any value in place**, converted as the property's type reads it (`12, 9` for a point, `255, 128, 0` or a name for a color): `Enter` commits, `Esc` puts the value back. A property with standard values has an arrow: an exclusive list for **AcceptButton**, **CancelButton**, **ContextMenuStrip** and **ImageList** (**(none)**, then the form's components of a fitting type) and for `True`/`False` and enums, and the font's **Name** lists the computer's font families (type a family in the font editor's **Font** box); **Cursor** (with each cursor's picture) also takes typing.
- **The editors** open from the arrow on the selected row (or `F4` or `Alt+Down` there):
  - colors in three tabs: **Custom** (48 basic colors and 16 slots; right-click a slot for **Define Color**), **Web** (the named colors) and **System**;
  - **TextAlign**'s nine positions in a 3×3 grid; **Dock**'s five positions and **Anchor**'s four sides;
  - **multi-line text** (a `Text`, or any text such as a **ToolTip on toolTip1**, with line breaks shows each as `⏎` and is edited only here, so its lines are never joined; `Ctrl+Enter` commits);
  - a menu item's **ShortcutKeys** as Ctrl, Shift and Alt with a key; flags as check boxes; a **date** as a month calendar with **Today** (picking a day keeps the time).
- **Editors behind "…"** open as panels over the form, as the classic IDE's dialogs, with OK and Cancel; while one is open, the Properties window shows the component but takes no input:
  - **Font**: the family, the style, the size, Strikeout and Underline, with a sample; OK writes only what changed, as one undo step;
  - **String Collection Editor** for a string array (a text box's **Lines**), a line each;
  - **Select Resource** for an image (see [Localizable forms and images](#localizable-forms-and-images));
  - the **collection editor** for a collection (see [Collections](#collections)), whose item properties use the same grid.
- **An invalid value** (`abc` for a location's X) opens **Property value is not valid.** with the reason: **OK** goes back to the cell with what you typed, to correct it; **Cancel** puts the old value back.
- **Right-click a row** for **Reset** (the property's default, its assignment removed, or an extender property cleared; grayed when there's nothing to reset) and **Description**, which shows or hides the description pane at the bottom (drag the line above it to resize it, and the line between names and values to move it).
- **Double-click a value** to cycle it (`True` and `False`, an enum's values) or open its editor. Select a read-only value's text to copy part of it, or press `Ctrl+C` (`⌘C` on macOS) on a row to copy its whole value.
- **Several edits at once** (the font editor's OK) apply all or none: when one value isn't valid, nothing changes.
- **(Name)** renames the component, in the designer file and wherever the form's code uses it; **extender properties** that other components give it (a tool tip's **ToolTip on toolTip1**, written as `toolTip1.SetToolTip(button1, "…")`, a help provider's, an error provider's) are in the grid too.
- **The keys**: `Up` and `Down` move between rows (over category headers), `Right` and `Left` expand and collapse a row or a category, `Enter` commits, `Esc` reverts, and `F4` or `Alt+Down` opens the selected row's drop-down. Elsewhere, `F4` still shows the Properties window.

An editor that is one of Windows Forms' own dialogs has no "…": a value its converter reads from text (a masked text box's **Mask**) is typed in its cell, and the description says so; one it can't (a data grid view's **DefaultCellStyle**) is read-only, and the description says to set it in the code.

**Events** (its toolbar) lists the component's events with their handlers. Type a method's name to hook the event to it; clear it to unhook the event (the method stays). Double-click an event's name, or press `Enter` on it, to go to its handler, writing `button1_Click` in the code file first when there's none. Select another component and the events are its own, the view staying on Events. With several components selected the grid shows their shared properties, **Properties** checked and **Events** grayed.

### Limits

- Not yet: the classic IDE's Data Sources window (bind through a `BindingSource` instead), complex data binding's designer (a grid's `DataSource` is an ordinary property), the component designer (a class that is a component but not a control opens as code), and a design surface for WPF (its XAML Previewer shows the window, and selects both ways).
- The Properties window doesn't have **Modifiers**, **GenerateMember** and **Locked** yet (Design shows **(Name)** only; use **Lock Controls** to lock controls), the events of several selected components, a list of the code's compatible methods in an event's cell, **(ApplicationSettings)**, **(Advanced)** data bindings, a control's component editor (its **Property Pages**), or a search box; editors that are Windows Forms' own dialogs are typed in their cell or set in the code, as above.
- Smart tag tasks and collection items that open one of Windows Forms' own dialogs (a data grid view's **Add Column…**, a binding source's data source wizard) aren't available; set those properties in the Properties window.
- The designer runs your code (your controls' constructors), so it works only in folders you trust.
- A menu or tool strip item's own context menu (Convert To, Insert, Set Image…, Edit DropDownItems…) isn't there yet: it gets the form's menu. Copy and paste work within Codalus IDE only (not through the system clipboard), and bringing several controls to the front is one undo step each.
- No outline or snap lines show while you drag an item from the Toolbox over the form (they show once it's there, when you move it), and a control dropped on a flow layout panel isn't inserted at the point you drop it.
- The copies of your build output live in your temp folder's `codalus-winformsdesigner` folder and are removed when the designer closes (or, after a crash, the next time a designer starts). A file another program holds open in your output (a LocalDB database, your running app's log) isn't copied, which the **Windows Forms Designer** output lists. At design time your controls see the copy's folder as theirs (`AppContext.BaseDirectory`, `Assembly.Location`).

On Linux and macOS, forms open as code (the status bar says once that the designer is Windows only), View Designer says so, and the code edits, completes and builds as usual.

## WinUI 3

WinUI 3 apps (`<UseWinUI>true</UseWinUI>`, the Windows App SDK's `Microsoft.WindowsAppSDK` package) open on every OS with IntelliSense for their C# and their XAML. Their packages restore everywhere (Codalus IDE sets `EnableWindowsTargeting`, as for WPF), but WinUI's XAML compiler is a Windows program, so they build, run and debug on Windows. On Linux and macOS, Start, Start Without Debugging, Build and Rebuild say so and build nothing, and the code-behind shows errors for `InitializeComponent` and the named elements' fields (the XAML compiler writes them, on Windows).

### Running and debugging unpackaged apps

An unpackaged app (`<WindowsPackageType>None</WindowsPackageType>`) runs on CoreCLR like any .NET program: **Start Without Debugging** builds and starts it, **Start** (`F5`) debugs it with breakpoints, stepping and the debugger windows, and **Start with Hot Reload** runs it under `dotnet watch`, where C# changes apply when you save. It needs the Windows App SDK runtime installed, unless it carries it (`<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>`, which needs a runtime identifier: `win-x64`, `win-arm64`…). Help → Check Environment lists the runtime each app's `Microsoft.WindowsAppSDK` version needs, and installs it with winget when you agree.

### Packaged apps and Developer Mode

A packaged app (MSIX, the default when the project has a `Package.appxmanifest` and doesn't set `WindowsPackageType`) can't be started as a plain program: Windows gives it its identity when it starts it. So **Start Without Debugging** and **Start**:
1. check that **Developer Mode** is on, since Windows registers a build's files as an app only then. When it's off, Codalus IDE says why and opens **Settings → System → For developers** for you (Help → Check Environment does too). The other way is to set `WindowsPackageType` to `None` and run it unpackaged;
2. build the app, then register its build's layout (the `AppxManifest.xml` next to its output) with `Add-AppxPackage -Register` in PowerShell, with the Windows App SDK runtime it depends on, from the restored package. The command and its output are in the app's Run channel;
3. start it the way Windows starts packaged apps (the application user model id, `<package family name>!App`), and follow it until it exits (**Stop** ends it), or, with **Start**, attach the debugger to it.

The app stays registered afterwards, as after a deployment from the classic IDE; remove it from Settings → Apps. Breakpoints in code that runs before the debugger attaches (the app's start-up) aren't hit: attach to a running app's later code, or debug it unpackaged. Hot Reload isn't available for packaged apps.

### Editing WinUI XAML

`.xaml` files in a WinUI project get WinUI's XAML, on every OS:
- **Completion** of WinUI's controls (`Microsoft.UI.Xaml.Controls` and the other `Microsoft.UI.Xaml` namespaces, from the default XML namespace) and yours through `using:` prefixes, properties, events, attached properties (`Grid.Row`, `ToolTipService.ToolTip`, your own), values (enums, named colors, `FontWeights`), and WinUI's directives: `x:Load`, `x:Phase`, `x:DefaultBindMode`, `x:DataType`, `x:Uid`, `x:FieldModifier`.
- **Markup extensions:** `x:Bind`, `Binding`, `StaticResource`, `ThemeResource`, `CustomResource`, `TemplateBinding`, `RelativeSource` and `x:Null`, with their arguments (`Mode`, `BindBack`, `UpdateSourceTrigger`…).
- **`x:Bind` paths** start from the page's (or user control's, or window's) own class: its properties, fields, methods (function bindings like `{x:Bind Format(ViewModel.Count)}`) and named elements, private ones included; in a data template, from its `x:DataType`. They're compiled, so a path the class doesn't have is an **error**, as WinUI's XAML compiler reports it. `{Binding}` paths are resolved when the app runs, so they're **warnings**, from `d:DataContext` or a data template's `x:DataType`.
- **Resources:** `StaticResource` and `ThemeResource` keys from the file, `App.xaml`, and the dictionaries they merge (`ms-appx:///Themes/Colors.xaml`, or a relative path). Keys aren't reported missing, since WinUI's own theme resources (`XamlControlsResources`) aren't listed in any file.
- **Live errors:** syntax errors, unknown types and properties, setter properties, invalid enum values, `x:Load` and `x:DefaultBindMode` values, and `x:Bind` paths. WinUI's XAML compiler's errors (`WMC…`) from the last build show in their `.xaml` files when they name one; from `dotnet`'s MSBuild (the one Codalus builds with) the Windows App SDK's compiler loses its own messages and reports each error as `WMC9999` ("Could not find any resources…") without its file, so the live `x:Bind` check is what points at the path.
- **Hover**, **Go to Definition** (into WinUI's types, your classes, the code-behind, resources, event handlers and `x:Bind` paths), `x:Name` rename, formatting, folding and the Document Outline.

`.xaml` files of WPF, .NET MAUI and Avalonia projects keep their own XAML; a MAUI app's `Platforms/Windows/App.xaml` is WinUI's.

### New items

**Add New Item** in a WinUI project offers **Blank Window**, **Blank Page** and **User Control** (the `.xaml` file and its `.xaml.cs` code-behind) and **Resource Dictionary**. File → New Project has no WinUI 3 template: the .NET SDK has none, and there's no maintained open-source template pack yet. Create one in the classic IDE, or start from a [WinUI sample](https://github.com/microsoft/WindowsAppSDK-Samples).

There's no WinUI previewer (Microsoft has none either), and XAML Hot Reload isn't available.

## Not available yet

- XAML Hot Reload for WinUI 3, and for WPF resource dictionaries without an `x:Class`.
- A WinUI 3 previewer, WinUI templates in New Project, and building WinUI apps on Linux and macOS.
- The WPF previewer and the Live Visual Tree on Linux and macOS (through a Windows machine), and for WPF on .NET Framework.
- The Windows Forms designer on Linux and macOS (through a Windows machine).
- Running and debugging these apps from Linux and macOS through a Windows machine.
- The Windows Forms designer with .NET Framework apps hasn't been validated yet ([.NET Framework](net-framework.md#not-supported)).
