# Settings, themes and keyboard shortcuts

## The window

- **Title bar**: the menu, the search box and the open solution's name. On Windows and Linux they're in the window's title bar; drag its empty part to move the window, double-click it to maximize. On Linux, Codalus IDE draws the window's minimize, maximize and close buttons and a thin line round its edge, and you resize the window from its outer few pixels; the window manager still moves, resizes, snaps and maximizes it. **Merge Menu into Title Bar** (below) turns this off, and the window manager's own title bar comes back above the menu. On macOS the system's title bar stays above them. In a narrow window the solution's name shortens (hover it for the whole name), the search box shrinks to its magnifier, and then the menu wraps onto a second row with the search box at its end; the minimize, maximize and close buttons keep their place at the top right, with room to drag the window beside them. The window's own title, which the taskbar, Alt+Tab and the window list show, is the solution's name, then the active document's, then "Codalus IDE" ("Shop - Program.cs - Codalus IDE"), so windows with different solutions open tell apart; either part is left out while nothing is open there, down to "Codalus IDE" alone.
- **Search** (`Ctrl+Q`): Feature Search, in the Code Search window: commands, settings and Options pages. Its other tab, Code Search (`Ctrl+T`), finds files, types, members and text ([Code Search](editing.md#code-search)).
- **Toolbar**: back and forward, open, save and save all, undo and redo, the solution configuration and platform, the startup project, and Start (`F5`) and Start Without Debugging (`Ctrl+F5`). From a Start's click until its program runs, it shows what it's doing ("Building Hello…") and Stop, which cancels it. While debugging it shows Continue, Break All, Stop, Restart and the step commands. It stays on one row: in a narrow window its groups fold from the right into **…** buttons, each listing the commands its group couldn't show.
- **Status bar**: purple without a solution, blue with one, orange while debugging. The right side shows the caret's line and column, indentation, line endings, encoding, language, Git branch and notifications. Notifications show as toasts at the bottom right: an informational one hides after 15 seconds (the setting **Auto-Hide Informational Toasts**), but not while the pointer is over it, and not at all once you click in it; warnings, errors and toasts with buttons stay until you dismiss them or press `Escape`. All of them stay in the Notifications window (the bell at the right of the status bar).
- **Layout**: the Solution Explorer is on the right, the Error List and Output at the bottom. Window → Reset Layout brings this layout back.
  - Drag a tab to move a tool window to another group, a window's edge, a floating window or among the documents, where it gets a document tab. Dropped beside another group or at a window's edge, it keeps the width (or height) it had, or takes a quarter of the window, and never less than 200 pixels. A tool window you open goes back where you last closed it, or opens as a tab in the group for its usual place (most at the bottom, with the Output), wherever you moved that group.

## Settings

Tools → Options… lists every setting in a tree of groups (Environment, Text Editor, Projects and Solutions, Debugging, Source Control, Testing, Terminal and Interactive), each with its icon and how many settings it has, and a search box (`@modified` shows only the changed ones). Choosing a group shows all its settings under a header with its name and how many of them are changed. Changes apply immediately: a changed setting is marked at its left edge and with a **Modified** chip, and **Reset** puts it back. An on/off setting is one check box labelled with its name.

- **User settings** live in `settings.json` in the user configuration folder:
  - Windows: `%APPDATA%\Codalus`
  - macOS: `~/Library/Application Support/Codalus`
  - Linux: `~/.config/codalus`
- **Solution settings** live in `.codalus/settings.json` next to the solution and override the user settings for that solution. While a solution is open, **User | Workspace** next to the search box chooses where your changes go; the line under it names the file. Settings that only make sense per user can't be changed on the Workspace side.
- **Editing the JSON**: open it with "Open User Settings (JSON)" in the command palette.
- **A settings file that can't be written** (another program, such as an antivirus or a sync client, keeps it locked, or it is read-only): the change you made still applies, a warning names the file and the reason, and Codalus IDE writes the change as soon as the file can be written (it tries again after a second, then less often, and once more when it exits). The warning goes away once the change is saved.
- **Settings for one language**: as in VS Code, a `"[languageId]"` block in either file sets values for that language's documents only, and wins over the general value in any file:

  ```jsonc
  {
    "editor.tabSize": 4,
    "[markdown]": { "editor.wordWrap": true, "editor.tabSize": 2 },
    "[csharp][vb]": { "editor.formatOnSave": true }
  }
  ```

  "Configure Language-Specific Settings…" in the command palette picks a language (the active document's first), adds its block to your settings and opens the file there. The `editor.*` settings, Format on Save and Code Cleanup on Save follow the block; an `.editorconfig` file still overrides the tab size and indentation.

Settings you may want first:

| Setting | What it does |
|---|---|
| Text Editor → Font Family, Font Size, Word Wrap, Minimap, Rulers, Render Whitespace | The editor's look. |
| Appearance → UI Font Family, UI Font Size, Text Rendering, UI Scale | The look of menus, tool windows, tabs and dialogs ([below](#the-uis-font-text-and-scale)). |
| Appearance → Merge Menu into Title Bar | Linux only. On (the default): the menu, the search box and the solution's name are the window's title bar, as on Windows. Off: the window manager draws its title bar above them ([below](#the-uis-font-text-and-scale)). |
| Appearance → CodeLens Style | `popup` (the default): counts read `usages` and `inheritors`, and list their results in a popup under the count. `window`: they read `references` and `implementations`, and open in the References window ([CodeLens](editing.md#inline-information)). |
| Text Editor → Format on Type | Formats statements and blocks as you type `;` and `}`, and in C# puts an empty block's opening brace where `.editorconfig` says when you press Enter between its braces. |
| Text Editor → Completion: Commit on Space | On (the default): Space inserts the completion list's selected item, as `(`, `.` and `;` do. Off: Space just types a space ([IntelliSense](editing.md#intellisense)). |
| Language Services → Analysis Scope | `openDocuments` (default), `currentProject` or `solution` (also runs analyzers on closed files). Also in the Error List's toolbar. |
| Projects → Restore on Open | Restore packages when a trusted solution opens. |
| Build and Run → Save All Before Build, Run Console Apps in an External Console | |
| Debugging → Just My Code | Step and break only in your own code. |
| Privacy → Save Crash Reports | Off by default. See [Troubleshooting](troubleshooting.md). |

## Themes

Codalus IDE has five **theme families**: Classic, the default, in Blue, Light, Dark and High Contrast, and Harbor, Graphite, Daylight and Ember, each in Light, Dark and High contrast. The [first-run setup](getting-started.md#the-first-run-setup) offers them at the first start, Classic first (Help → Set Up Codalus IDE shows it again):

| Family | What it looks like |
|---|---|
| **Classic** (the default) | The classic IDE's familiar look, the themes from before 0.3: Blue, Light, Dark and High Contrast. Since 0.6 it has the classic IDE's current shapes and editor colors: tool windows, the document well and the toolbar are cards with 4 px corners, 6 px apart on the window's color; the selected tab is outlined and flows into a frame around the active document, and the focused tool window is framed in the accent; lists inset their rows, with a pill beside Solution Explorer's selected item. The editor has its control keywords, comments and strings, gray line numbers with the caret's line number brighter, its CodeLens and current line, and no bracket pair colors unless you turn them on. |
| **Harbor** | The closest to a classic IDE: a deep navy title bar in Light, tool windows docked with gaps between them, the focused tool window's caption and the status bar in cobalt, a bar across the top of the active tab. |
| **Graphite** | Compact and dense: the title bar and toolbar in the window's color, hairlines between tool windows, a bold title with a teal dot on the focused one, an underline on the active tab, a dark teal status bar. |
| **Daylight** | Flat and airy: hairlines between tool windows, rounded tabs with the active one tinted violet, the Start button filled with the accent. |
| **Ember** | Warm, with floating panels: tool windows and documents as rounded cards with gaps on the window's background, rounded tabs, and a status bar in the window's color with a dot for the state, orange only while debugging. |

Choose one in either place; the IDE switches at once:
- **Tools → Options → Environment → Appearance → Color Theme**: the families as cards, Classic first, each with a picture of it, and a **mode**: Follow System, Light, Dark or High Contrast (Classic also has Blue). Follow System follows the operating system's light or dark setting and its high-contrast setting as they change, within the family.
- **Tools → Color Theme** (`Ctrl+K Ctrl+T`): every family following the system and in each mode, Classic first, then the plugins' themes. Moving through the list shows each theme; Enter keeps it, Escape goes back.

In `settings.json`, `workbench.colorTheme` is a family (`"classic"`, following the system) or a family and its mode (`"ember.dark"`, `"graphite.highContrast"`, `"classic.blue"`). Without the setting, Codalus IDE uses Classic following the system: Classic Light or Dark as your system is light or dark, and Classic High Contrast when its high-contrast setting is on. In 0.3.0 that default was Harbor, so if you never chose a theme, 0.4 shows Classic: pick Harbor once to keep it. A theme you chose stays as it is, and a setting saved by an earlier version (`"dark"`, `"blue"`, `"followSystem"`…) keeps its look: it reads as Classic.

Plugins can add color themes, which are listed with these; a plugin's theme goes over Classic's Light, Dark or High Contrast.

**File icon themes**: Options → Environment → Appearance → File Icon Theme (`workbench.iconTheme`) chooses the icons of files and folders in the Solution Explorer, tabs and pickers: the built-in classic icons (outline pages with a small colored badge, outline folders and project boxes, the default), Material Icon Theme's colored icons (`material`, also built in), or a plugin's. Icon themes use VS Code's format. Their SVG icons are converted the first time a theme is chosen (a moment, once per theme); an SVG icon that uses more than plain shapes with fills shows the built-in icon instead.

**Fonts and Colors** (Tools → Fonts and Colors): change any color over the theme's:
- **Syntax**: comments, strings, keywords, numbers, types, functions and variables, or one semantic token type.
- **The editor**: selection, current line, highlighted references, matching braces, find matches, the error and warning squiggles, and the info and hint dots.
- **The window**: its background, text, borders, accents and the other main colors. The setting below takes any of the theme's `Shell.*` resource keys.

Type a color as `#RRGGBB`, or `#RRGGBBAA` with transparency. **For every theme** applies it to every theme instead of the current one, and Reset goes back to the theme's color. The colors are saved in VS Code's shape, so they can also be edited as JSON:
- `editor.tokenColorCustomizations`: `{ "comments": "#6A9955", "semanticTokenColors": { "property": "#9CDCFE" } }`.
- `workbench.colorCustomizations`: `{ "editor.selectionBackground": "#26496980" }`, alpha last.
- Put either under `"[Dark]"` (a theme's name: `"[Harbor Dark]"`, `"[High Contrast]"`) to apply to that theme only, or under a family's name (`"[Harbor]"`) to apply to its three modes.

Its **Editor Font…** and **UI Font…** buttons open the editor's font settings and the UI's.

### The UI's font, text and scale

Options → Environment → Appearance, or Fonts and Colors → UI Font…:
- **UI Font Family** (`workbench.fontFamily`): the font of menus, tool windows, tabs and dialogs, as a comma-separated list (`"Inter, Noto Sans"`); the first installed one is used. Empty, the default, is the system's UI font. The editor's font is Text Editor → Font Family.
- **UI Font Size** (`workbench.fontSize`): the UI's text in pixels, 8 to 24; 12, the default, is 9 pt. Headings and small text grow and shrink with it, and so do the rows of lists and trees. Both change at once.
- **Text Rendering** (`workbench.textRendering`): how text is smoothed, in the UI and the editor.
  - **System**, the default, does what the system's other apps do: on Linux, fontconfig's settings (your desktop's font settings: grayscale or subpixel, and the hinting); on Windows, ClearType when it's on; on macOS, grayscale.
  - **Grayscale** smooths edges with no colored fringes. **Subpixel** is sharper on most LCD screens, with colored fringes. **Aliased** doesn't smooth.
- **UI Scale** (`workbench.uiScale`, Linux only): makes the whole window larger or smaller, over the display's own scale: `1.25` is a quarter larger. The window is drawn at that resolution, so text stays sharp. It takes effect when Codalus IDE starts again, and changing it offers **Restart**. Windows and macOS use the system's display scale. If you set Avalonia's `AVALONIA_GLOBAL_SCALE_FACTOR` or `AVALONIA_SCREEN_SCALE_FACTORS` yourself, yours wins.
- **Merge Menu into Title Bar** (`workbench.titleBar.merged`, Linux only): on, the default, the menu, the search box and the solution's name are the window's title bar, with its minimize, maximize and close buttons, as on Windows, which leaves more room for code. Off, the window manager draws its own title bar above them, with its own buttons. It takes effect when Codalus IDE starts again, and changing it offers **Restart**. It works the same on X11 and on Wayland, where Codalus IDE runs through XWayland. Merged, the window has no shadow.

Text that looks blurry on a Linux desktop with fractional scaling: see [Troubleshooting](troubleshooting.md#common-problems).

## Moving your settings

- **From VS Code** (Tools → Import Settings from VS Code): its user `settings.json` and `keybindings.json` (VS Code, Insiders or VSCodium; the first one found).
  - Settings that are also ours come over with their values, including the two color settings and the ones in language blocks (`"[markdown]": { … }`). Its built-in themes become ours.
  - Key bindings whose commands exist here come over too.
  - You confirm first. The Codalus IDE log (Help → Show Logs) lists each skipped setting and why.
- **From the classic IDE** (Tools → Import Visual Studio Settings (.vssettings)): a file exported with that IDE's Import and Export Settings.
  - The text editor's font and size, and its colors for syntax and editor elements. Colors are added to yours; "automatic" colors stay with the theme.
  - Tab size, tabs or spaces, word wrap and line numbers (All Languages, else C#).
  - Your own keyboard shortcuts, for commands with an equivalent here.
  - Everything else in the file, such as tool window layouts and other components' options, has no counterpart. The log lists what was skipped.
- **Between machines** (Tools → Export Settings, Import Settings): one JSON file with your settings, keyboard shortcuts and saved window layouts.
  - Importing asks which of the three to take. Settings this version doesn't know are skipped and logged, shortcuts replace yours, and layouts are added.

## System integration

Tools → Options → Environment → **System Integration** has two choices, both **off until you turn them on**, and each removable: turning one off removes exactly what it added, and leaves anything else (another app's entries, your own scripts) alone. The first-run setup offers them too, on its Tools step. They change your operating system's settings, for you alone (no administrator rights), not `settings.json`: the check boxes show what's actually registered, read back each time, so they can't disagree with the system.

| | **Open Folders from the File Manager** | **Open Solutions and Project Files** (`.sln`, `.slnx`, `.slnf`, `.csproj`, `.vbproj`, `.fsproj`) |
|---|---|---|
| Windows | **Open with Codalus IDE** on a folder's right-click and on a folder's empty space in File Explorer (with the app's icon; on Windows 11 under **Show more options**). | Codalus IDE is registered as an app for each type, under your user's classes. Windows doesn't let an app make itself the default, so the first time you open one Windows may ask which app to use: choose Codalus IDE (and **Always**). It's also in **Open with**. |
| macOS | An **Open with Codalus IDE** Quick Action on a folder's right-click in the Finder (under **Quick Actions**, or **Services**). | Codalus IDE becomes each type's default app. Turning it off gives each type back to the app that opened it before (or another app that opens it). The installed app only: a copy that doesn't run from `Codalus IDE.app` shows why it can't. |
| Linux | **Open with Codalus IDE** in Dolphin's and Nemo's right-click menus, under **Scripts** in GNOME Files, and in Thunar's custom actions (when Thunar has been run). | The types are registered for you (`~/.local/share/mime`), with a desktop entry that opens them, and Codalus IDE becomes their default application (`xdg-mime`, or `~/.config/mimeapps.list`). A default you choose later for one of them stays yours. |

On Linux, either choice also puts the Codalus IDE logo in your icon theme (`~/.local/share/icons/hicolor`), so the menus, the file managers and a taskbar entry pinned from the window show it when you run the AppImage or the tarball, which install no icon of their own. It goes when both choices are off.

What it starts is this copy of Codalus IDE (the installed app, the AppImage file, or a development build), with your `--user-data-dir` if you started it with one. The folder or solution opens in a running window that has nothing open; otherwise in a new window. When a check box is neither on nor off, the entries are partly there (one was removed by hand, or a file manager was installed since) or start another copy of Codalus IDE: clicking it removes them, and clicking again registers them all for this copy.

## Window layouts

- **Save and apply** (Window → Save Window Layout, Apply Window Layout, Delete Window Layout): name the current arrangement of tool windows and bring it back later. Default is the layout Codalus IDE starts with. Layouts are kept in the state folder's `layouts.json`.
- **Resize** a tool window or the document area by dragging the edge between them. Each edge takes the mouse across 8 px, whatever its theme draws there (Graphite's and Daylight's 1 px hairlines too), and so do an auto-hidden tool window's edge and the dividers inside tool windows.
- **Auto Hide**: an auto-hidden tool window slides out at the size you last dragged it to, and keeps that size when Codalus IDE restarts and in saved layouts. One that has no size yet slides out at its side's default share of the window.
- **Full Screen** (Window → Full Screen, `Shift+Alt+Enter`, `⌃⌘F` on macOS).
- **Distraction-Free Mode** (Window): only the documents, full screen, without the toolbar or status bar. Run it again to get your tool windows and window back as they were.

## Menus and toolbars

**Tools → Customize** changes the menus, context menus and toolbars:
- **What you can change**: choose a toolbar, a menu or one of its submenus, or the editor's or Solution Explorer's context menu.
- **Add Command…**: put any command there (the same list as the command palette).
- **Remove**: take an item out. A removed button of the standard toolbar shows as removed, and **Restore** brings it back.
- **Move Up, Move Down**: change the order. In menus the items then form one group, without the separators between groups. On the standard toolbar the built-in buttons keep their places and your commands move among themselves.
- **Reset**: the menu as it was.
- **New Toolbar…, Delete Toolbar**: your own toolbars, shown after the standard toolbar's buttons.

Plugins can add controls of their own to the standard toolbar, to toolbars of theirs (shown after yours, their name on the separator's hover) and to the status bar: buttons, drop-downs, search boxes, check boxes and labels. Customize doesn't list those; turning the plugin off removes them.

Changes apply at once and are the setting `workbench.commandBarCustomizations`, so they belong to the profile and sync with it.

## Profiles

A **profile** is a named set of your settings, keyboard shortcuts, snippets, saved window layouts and the window's current layout. Settings include the keyboard scheme, the theme and the plugins you turned off. File → Profiles:
- **Switch Profile** (or click the profile's name in the status bar): settings, shortcuts, snippets and layouts change at once. If the profiles turn different plugins off, a restart applies that, and the IDE offers it.
- **New Profile**: start from a copy of the current profile or from the defaults, then switch to it.
- **Delete Profile**: any but Default and the active one.
- **Export Profile, Import Profile**: one file, the same as Tools → Export Settings. Importing creates a new profile and switches to it.

The status bar names the active profile unless it's Default. Each profile's files are kept in `profiles/<name>/` in the user configuration folder while another one is active.

## Settings Sync

Settings Sync keeps your settings, keyboard shortcuts, snippets and saved window layouts the same on several machines. There's no Codalus IDE service: you choose where they're kept, and nothing syncs until you turn it on.
- **Turn on** (Settings Sync: Turn On in the command palette): pick a folder that another tool syncs (OneDrive, Dropbox, iCloud Drive, Syncthing…), or give a Git repository's URL. A private repository works, and so does a secret gist's clone URL. Git uses your own credentials.
- **When it syncs**: when Codalus IDE starts, a few seconds after you change something, and with Tools → Settings Sync: Sync Now. A change on one side goes to the other. If both changed since the last sync, you choose **Use Synced** or **Keep Mine**.
- **What stays on each machine**: the sync settings themselves, and the settings you list in Settings Sync → Settings Not Synced (`settingsSync.ignoredSettings`), such as paths that differ between machines. The window's current layout isn't synced either.
- **Profiles**: each profile syncs on its own, to the target set in it.
- **Turn off** (Settings Sync: Turn Off): what was synced stays where it is.

## Display language

Environment → Display Language (`workbench.locale`) chooses the language of menus, commands, settings and windows. It's English unless you choose another: Codalus IDE never picks one from your operating system. Each language is listed by its own name (Italiano, Deutsch). The [first-run setup](getting-started.md#the-first-run-setup)'s welcome page asks too, also when Help → Set Up Codalus IDE runs it again. A change applies when Codalus IDE starts again, so a notification offers **Restart** (File → Restart does the same). `--locale <name>` overrides it for one run.

Codalus IDE comes in English, Deutsch (German), Ελληνικά (Greek), Français (French) and Italiano (Italian). The four translations are first versions made by machine translation, to be corrected by native speakers; [Translating](../translating.md) explains how to help, and how to add a language. Notifications, dialogs, quick picks, the status bar, progress lines and the labels windows build in code are translated too. Log lines and output, product names and a few labels that are also values (Find in Files' Look in choices, Add New Item's categories) are still in English, as is any string a translation doesn't have yet. Two pseudo-languages are for checking translations. Display Language doesn't list them: start Codalus IDE with `--locale <name>` (or set `CODALUS_LOCALE`) to use one.
- `qps-ploc` shows every translatable string accented and longer, so untranslated or clipped text stands out.
- `qps-plocm` does the same and lays the window out right to left, as Arabic or Hebrew would.

## Plugins

**The Plugins page** (View → Other Windows → Plugins) opens as a tab of the main document group, shaped like the NuGet Package Manager: **Browse** (the Plugin Gallery), **Installed** and **Updates** over a search box, the plugins on the left and the selected one's details on the right: who publishes it, its state, where it runs, the permissions it declares and what it contributes. On the Installed tab your own plugins come first and the built-in ones under them, and the search box filters them as you type. A plugin's details have **Turn Off**, which keeps it from loading, and **Turn On**, which brings it back. It takes effect at the next start, and the plugin's row and details say so until then. The list is the setting `plugins.disabled`, so profiles can differ, and a workspace can turn more plugins off for itself in its own settings (the lists add up). Every change that waits for the next start is listed in a bar above the plugins, with **Restart Now**; File → Restart restarts Codalus IDE on the same solution.

**The Plugin Gallery** (the Browse tab; Tools → Browse Plugins… opens it) finds plugins on NuGet: nuget.org, and any other feed in **Plugin Sources** (`plugins.sources`; the gear opens the plugin settings).
- **Installing.** The Browse tab lists the gallery when you first open it; type and press Enter to search, with **Include prerelease** for prerelease versions (`plugins.prerelease`). Pick a plugin, choose its version in the details, and choose **Install**. Before it installs you see who publishes it, whether it's signed, and the permissions it declares: the network, starting programs, files outside the workspace, stored secrets. They tell you what it does. They can't be enforced, because a .NET plugin runs with your rights, so install plugins you trust. A new plugin works at once.
- **Signatures.** Packages from nuget.org must be signed (**Require Signed Plugins**, `plugins.requireSignature`: nuget.org's, every source's, or none), checked with `dotnet nuget verify`.
- **Updates.** Once a day Codalus IDE checks the plugins you installed from the gallery. With **Update Plugins Automatically** (`plugins.autoUpdate`, on by default) it downloads the newer versions, which apply at the next start. Without it, the Updates tab lists them, with **Update to** in a plugin's details and **Update All**; its refresh button (or **Check for Plugin Updates**) checks now.
- **Uninstalling.** **Uninstall** is in the details of a plugin installed from the gallery, on the Installed tab. It also applies at the next start. Until then, the plugin's row and details say so, with **Cancel This Change**.

**Performance.** Each installed plugin's details say how long it took to start, how many of its commands ran and the slowest, and how much memory its host uses (the host's, shared by the plugins in it). When a plugin keeps slowing the start (more than two seconds, in three sessions), Codalus IDE says so and offers to turn it off.

**Bisect Plugins** finds the plugin behind a problem. Codalus IDE restarts a few times, each time with half of the remaining plugins turned off (for the workspace, or for you when no folder is open), and asks whether the problem is still there. It ends by naming the plugin, and puts your plugin settings back. Built-in plugins stay on.

## Components

Some tools are downloaded the first time a feature needs them: Node.js, the web language servers, the F# language service (FsAutoComplete and Fantomas), the browser debugger, netcoredbg for remote machines, and converted icon themes. **Tools → Components…** lists them with their version, size and licence. **Download Now** gets one ahead of time, and **Remove** frees its space; it comes back when a feature needs it.

The parts of Codalus IDE that only some features use aren't in the package either. They come from the release of your version, checked against the checksum your package lists:
- the **remote server** for Linux x64 and Arm64, and the build, C#, markup and plugin **hosts for other platforms**, for a [remote window](remote.md#the-server);
- the **Codalus debugger** for remote Linux machines, Android devices and emulators, and iPhones and iPads;
- the Codalus debugger's other builds for this machine: for x64 programs on Apple silicon, and for 32-bit .NET Framework programs on Windows.

The first feature that needs some of them asks once for all of them, with their size: **Download**, **Always Download** (sets `components.download` to `always`) or **Cancel**. The setting **Download Components** (`components.download`, Environment → Components) is `ask`, `always` or `never`. An update downloads the new version's builds of the ones you have before it offers to restart, so the updated IDE has them too.

**Offline layout**: on a machine with internet access, **Export Offline Layout…** copies the downloaded components to a folder. On a machine without it, **Import Offline Layout…** copies them in, so no feature tries to download anything. The .NET SDK has its own offline installer, and the layout doesn't include it.

**Import Downloaded Component…** installs one of the parts above from a file downloaded by hand from your version's release page (`codalus-server-…`, `codalus-hosts-…`, `codalus-debugger-…`): it's recognized by its checksum, whatever the file is called, and another version's is refused. An administrator can also point `CODALUS_COMPONENTS_SOURCE` at a shared folder of them.

## Keyboard shortcuts

**Keyboard scheme** (setting Environment → Keyboard → Keyboard Scheme):
- **Default**, the classic IDE's keys: `F6` builds, `Ctrl+Q` searches, `Ctrl+,` goes to anything, `F1` is help, `Ctrl+K Ctrl+S` surrounds with a snippet, `Ctrl+F4` closes a document, `Alt+F6` moves between panes, `Ctrl+Alt+L` shows the Solution Explorer and `Ctrl+Alt+O` the Output.
- **VS Code**: `F1` opens the command palette, `Ctrl+,` Settings, `Ctrl+K Ctrl+S` Keyboard Shortcuts, `Ctrl+W` closes a document, `F6` moves between panes.
- **ReSharper**: the default scheme with ReSharper's keys on top: `Ctrl+Shift+R` refactors (quick actions), `Alt+Enter` fixes, `Alt+F7` finds usages (`Shift+Alt+F12` on Linux, where GNOME takes `Alt+F7`), `Ctrl+W` and `Ctrl+Shift+W` expand and shrink the selection, `Ctrl+Alt+Enter` reformats, `Ctrl+E Ctrl+C` cleans up code, `Ctrl+P` shows parameter info, `Alt+End` goes to derived types, `Alt+PageDown`/`PageUp` to the next and previous problem, `Ctrl+Alt+Shift+Up`/`Down` move lines, `Ctrl+Alt+J` surrounds, `Shift+Alt+L` locates the file in the Solution Explorer.
- **Emacs**: the default scheme with Emacs's keys in the editor: `Ctrl+F`/`B`/`N`/`P` move by character and line, `Alt+F`/`B` by word, `Ctrl+A`/`E` to the line's start and end, `Ctrl+V`/`Alt+V` by page, `Alt+<`/`>` to the file's start and end; `Ctrl+Space` sets the mark (moves then select), `Ctrl+G` cancels it; `Ctrl+K` kills to the line's end, `Ctrl+W`/`Alt+W` cut and copy, `Ctrl+Y` pastes, `Ctrl+D` deletes, `Ctrl+/` undoes; `Ctrl+S` searches, `Alt+%` replaces, `Alt+;` comments, `Alt+G G` goes to a line; `Alt+X` runs a command; and `Ctrl+X` chords: `Ctrl+S` saves, `S` saves all, `Ctrl+F` opens a file, `B` switches (Go To All), `K` closes, `H` selects all, `U` undoes, `2`/`3` split, `O` moves to the next pane, `Ctrl+C` quits. There is no kill ring beyond the clipboard ring (`Ctrl+Shift+V`).

Only the chosen scheme's own keys are bound, so menus and the shortcuts list show its keys.

Tools → Open Keyboard Shortcuts lists every command with its shortcut.
- **Change a shortcut**: select a command and press the new key combination. Conflicts are shown.
- **Where changes go**: `keybindings.json` in the user configuration folder (also editable as JSON).
- **Chords**: shortcuts can be two-key chords, like `Ctrl+K Ctrl+D`.
- **Context**: many shortcuts apply only in a context, such as an editor having focus.

## Accessibility

- **Keyboard**: every function is reachable from it. `Alt+F6` and `Alt+Shift+F6` (`F6` and `Shift+F6` in the VS Code scheme) move between panes, and every command is in the command palette and the search box.
- **Screen readers**: lists, trees and buttons have accessible names. The Solution Explorer, Git Changes, the Document Outline, the Git Repository tree, a commit's changed files, Compare, the Test Explorer and Coverage Results are trees to a screen reader: each row is a tree item that says whether it's expanded or collapsed, which a screen reader's own expand and collapse commands change, as `Right` and `Left` do. On macOS a folder's name also ends in "expanded" or "collapsed", for VoiceOver. On Linux (AT-SPI) a row also says its place among its siblings ("3 of 12"); on Windows and macOS the IDE doesn't pass a row's level or place yet.
- **Color**: every theme family has a High contrast mode, and Classic has High Contrast; Follow System switches to it when the operating system's high contrast is on. Icons are monochrome there. A family's High contrast mode has black surfaces, white text with at least 7:1 contrast, and white borders around every tool window and field. Diffs mark lines with `+` and `−`, not only with color.

## Updates and network access

**Updates** (Environment → Updates):
- **Updates** (`update.mode`): installed builds (the Windows Setup.exe, the macOS .pkg, the AppImage, winget) download new releases in the background and apply them when the IDE restarts: a status bar item offers **Restart to update**, which reopens your solution (on macOS, an app that an older .pkg installed in `/Applications` asks once for an administrator's password, because that installer left it owned by the system). **notify** only says that a release is available; **off** stops all update traffic. Help → Check for Updates checks right away in every mode.
- **Update Channel** (`update.channel`): stable releases or nightly builds. Empty follows the channel the build came from. Switching from nightly builds to stable releases installs the newest stable release, even when it is older, after you confirm. For the `.deb`, `.rpm` and Arch packages it only chooses which releases you're told about: it doesn't change the repository your package manager reads.
- **Other installs**: the `.deb` and `.rpm` update with the system (`apt upgrade`, `dnf upgrade`, `zypper update`) from the repository you added. The notice that a release is out gives the command to run, and **Copy Command** copies it: your package manager's own upgrade when its stable repository has the release; otherwise (a nightly build, an older stable release, or no stable repository) one that downloads the release's package and installs it ([Nightly builds](getting-started.md#nightly-builds-on-linux)). On Arch Linux, the install command run again updates `codalus-bin` to the newest stable release ([Getting started](getting-started.md#arch-linux)); the zip, `.app` zip and tar.gz say that a release is out and link to it. Development builds never check.
- **A release that needs another .NET runtime**: each release's signed update feed says which .NET runtime its helper processes need. When that runtime isn't installed, the release isn't downloaded; a warning says "Codalus IDE X is available, but it needs the .NET … runtime, which isn't installed", with **Install .NET …** (which then checks again and downloads it) and **Update Anyway**.
- **What's New** (Help → What's New): the release notes of the versions you skipped, shown once after an update.

**Network access.** Codalus IDE connects to these places, and each can be turned off:

| What | Where | When | Off |
|---|---|---|---|
| Update checks and downloads | `api.github.com`, GitHub's release downloads | after startup, then every 4 hours | Updates → off |
| NuGet | your NuGet feeds (nuget.org by default) | restore, the package manager | your `NuGet.Config` |
| Node.js and the web language servers | `nodejs.org`, the npm registry | the first web file, after asking | Web → Web Language Servers → off |
| The browser debugger (vscode-js-debug) | GitHub's release downloads | the first browser debug session | don't debug in the browser |
| JSON schemas | `www.schemastore.org` | JSON files without a bundled schema, when downloads are allowed | the bundled schemas only |
| Help for a keyword (F1) | `learn.microsoft.com` | when you press F1 | — |

Codalus IDE itself has no telemetry. Some tools it runs have their own, and Codalus turns it off for every host and tool it starts: builds, tests, `dotnet watch`, `dotnet ef`, `dotnet new`, `dotnet tool`, publishing, the previewers and designers, the language and REPL hosts, and the hosts on a remote machine. It sets these variables in their environment:

| Variable | Turns off |
|---|---|
| `DOTNET_CLI_TELEMETRY_OPTOUT=1` | the .NET SDK's telemetry (the CLI, and MSBuild through it) |
| `AVALONIA_TELEMETRY_OPTOUT=1` | Avalonia's build task (`Avalonia.BuildServices`, in every Avalonia 12 package), which otherwise reports each build of an Avalonia project |
| `TESTINGPLATFORM_TELEMETRY_OPTOUT=1` | Microsoft.Testing.Platform's test programs |
| `DOTNET_SVCUTIL_TELEMETRY_OPTOUT=1` | `dotnet-svcutil` (Add Service Reference) |

- A value already in the environment Codalus starts with wins: set one to `0` to opt that tool back in.
- The integrated terminal, the programs you run and debug, external tools, AI agents' commands and external agents get nothing new: what they send is your choice. A program `dotnet watch` starts inherits the variables from it.
- Avalonia Accelerate's Community and Trial tiers don't allow Avalonia's opt-out: the build says "requires telemetry", and Codalus adds a line after it saying how to build (set `AVALONIA_TELEMETRY_OPTOUT=0`, or use a tier that allows it).
- Git talks to your remotes and NuGet to your feeds, as the table above says.
