# Building and running

## Building

| Command | Shortcut |
|---|---|
| Build Solution | `Ctrl+Shift+B` |
| Rebuild Solution | |
| Clean Solution | |
| Build, Rebuild or Clean a project | Solution Explorer context menu, or the Build menu (acts on the selected project or the active document's project) |
| Cancel the build | `Ctrl+Break`, or click the build item in the status bar |

- Builds use the active configuration, restore packages first, and save modified documents before they start (setting **Build and Run → Save All Before Build**).
- The output is in View → Output → Build. Errors (`error CS1002:`, *Build failed*, an exception and its stack trace) show in red, warnings (`warning CS0168:`, `warning NU1603:`) in amber, and a build that succeeded in green, in each theme's colors.
- Errors and warnings go to the **Error List**, which opens when a build fails. A problem that both the build and the language service report is listed once. While a build runs, the list updates at most four times a second, a selected row staying selected, and at once when the build ends.
- Only one build runs at a time.

Builds run MSBuild in its own worker processes, the same way `dotnet build` does, and only in trusted folders. With an SDK from 2.1.200 to 5.0 pinned in `global.json`, they run in the build host's own process instead ([Older .NET versions](dotnet-versions.md)).

### Build settings

Under **Settings → Build and Run**:

- **Build Output Verbosity**: how much MSBuild writes to Output → Build: *quiet*, *minimal* (the default), *normal* (the projects, command lines and copies), *detailed* or *diagnostic*.
- **Build Log File Verbosity**: also write each build's log to `build.log` in the logs folder (Build → Open Build Log).
- **Maximum Parallel Project Builds**: how many projects build at once (0: one per processor).
- **Fast Up-to-Date Check** (on): see below.
- **Before Running**: what `F5` and `Ctrl+F5` do first: build the project (the default; quick when nothing changed), ask when it is out of date, or never build.
- **Write a Binary Log for Every Build**, **Run Code Analysis on Build** (analyzers during builds; the editor's live analysis isn't affected) and **Run Custom Tools on Save**.

### The fast up-to-date check

After each build, Codalus IDE records what every project was built from (its files, project file and imports, packages, and the projects it references) and what it built. The next Build skips MSBuild entirely when none of it changed: Output → Build then says *up to date, so MSBuild didn't run*. When something did change, it names the first out-of-date project and why, and MSBuild builds as usual. **Build → Check Whether Projects Are Up to Date** lists each project's verdict. A project can opt out with `<DisableFastUpToDateCheck>true</DisableFastUpToDateCheck>`; files a custom target reads can be declared as `UpToDateCheckInput` items.

### Batch Build

**Build → Batch Build…** lists every project with each configuration and platform it has. Check the ones you want and choose Build, Rebuild or Clean: they build one after another, each with a result. Your checks are kept until you close Codalus IDE.

### Build timings and binary logs

- **Build → Build Timings** shows the last build: each project build on a timeline with its node and duration, the **critical path** (the chain of project builds that decided how long the build took), and the slowest targets and tasks.
- **Build → Build Solution with Binary Log** builds with MSBuild's binary logger and opens the log; **Build → Open Binary Log…** opens any `.binlog`. The viewer shows the build as a tree (projects, targets, tasks, messages, properties and items), loads it a level at a time, and searches it: pick a result to reveal it in the tree; `Enter` or double-click on a node with a file opens the file. Logs are kept in the logs folder (`binlogs`, the newest 20).

### Build events

The project properties' **Build Events** page edits the commands that run before and after the project builds, and when the post-build event runs (on a successful build, always, or when the build updates the output). They are stored the way the classic IDE stores them: `PreBuild` and `PostBuild` targets with an `Exec` command. MSBuild macros such as `$(TargetDir)` work in them.

### Custom tools

A file whose **Custom Tool** is set (Properties window) generates another file: **Run Custom Tool** (Solution Explorer context menu) or saving the file runs it, writes the output next to it and nests it underneath.

- `ResXFileCodeGenerator` and `PublicResXFileCodeGenerator`: a `.resx` file's strongly typed resource class (`Resources.Designer.cs`).
- `TextTemplatingFileGenerator`: a T4 text template (`.tt`), with its `include`, `import`, `assembly` and `output` directives. Templates run code, so they run only in trusted folders, in a process of their own. `.tt` files are colored, and snippets cover the directives and blocks.
- Plugins can add custom tools.

Errors go to Output → Custom Tool.

### Resource files

A `.resx` file opens in the **resource editor**, a table of its resources:
- **Strings:** edit the name, value and comment in place. **Add Resource** adds one, and **Remove** deletes the selected one.
- **Other resources** (images, files, typed values) are listed read-only.
- **Search** filters the rows by name, value or comment.
- **Saving** (`Ctrl+S`) rewrites only the strings that changed and keeps the rest of the file as it was. Then the file's custom tool runs as after any save, so `Resources.Designer.cs` follows.
- **View Code** opens the XML in the text editor. **Open With Resource Editor** (Solution Explorer context menu) comes back.

## Running

**Debug → Start Without Debugging** (`Ctrl+F5`) builds the startup project, then starts it:

- **The startup project** is the first executable project in the solution, unless you chose another with **Set as Startup Project** (Solution Explorer) or Debug → Startup and Launch → **Select Startup Project…**, which also lists your [sets of startup projects](debugging.md#launch-profiles-of-several-projects). Your choice is remembered per solution.
- **Launch profiles** come from `Properties/launchSettings.json`. Pick one from the arrow beside the toolbar's Start button, or with Debug → Startup and Launch → **Select Launch Profile…**. The choice is saved with the solution. The Start button's drop-down, as in the classic IDE:
  - **Start**, with the startup project and its profile;
  - the startup project's **launch profiles**, the one Start uses checked. A profile Codalus can't run (`IISExpress`) is listed dimmed, and its tooltip says why;
  - for a web app (a profile with an `applicationUrl`): **Web Browser**, the browser `F5` debugs the page in (the `debug.browser` setting: Automatic, Chrome, Edge or Chromium; a browser that isn't installed is dimmed), and **Script Debugging** (the `debug.javaScript` setting, [JavaScript debugging](web.md#debugging-the-server-and-the-page-together));
  - ***Project* Debug Properties**, which opens Project Properties on its Debug page, where you edit the profiles.

  The drop-down reads `launchSettings.json` again each time it opens, so profiles you add in the editor show at once. `Project` and `Executable` profiles are supported:
  - command-line arguments
  - working directory
  - environment variables
  - `applicationUrl`
  - `launchBrowser`, which opens the app's URL once it is listening
- **Output**: the program's output appears in View → Output → Run: *project*. What it writes to standard error shows in red, and its ANSI colors (a logger's levels, a test runner's results) show as colors, made readable on the theme's background, instead of escape codes. Bold text shows in the bright color at the regular weight. It has no console input there (reads see end of input). A channel holds the last 4 million characters: while a program floods it, the oldest lines drop off steadily, and if you've scrolled up or turned on Scroll Lock your lines stay where they are. On Windows, the setting **Run Console Apps in an External Console** gives console apps a window of their own instead. Where `run.console` sends a console app (a console window, the integrated terminal), a Hot Reload run goes too ([Hot Reload](web.md#hot-reload)).
- **While it builds and starts**: from the click, the toolbar shows what it's doing ("Building Hello…", then "Starting Hello…") over a running bar in the Start buttons' place, with **Stop** beside it. Stop (or `Shift+F5`) then cancels the build, and the program doesn't start. The same goes for Start Debugging (`F5`) and Start with Hot Reload.
- **Stop**: Debug → Stop Running Programs (`Shift+F5`), the toolbar's Stop, or the status bar item. This ends the program and the processes it started. Closing the IDE ends them too.
- **The runtime**: a program runs on the runtimes of the SDK the solution builds with, as with `dotnet run`: its apphost gets that SDK's folder in `DOTNET_ROOT` unless you set it. On Apple silicon, .NET 5 and earlier run as x64 programs on the x64 runtime; on Linux, .NET Core 2.x and 3.x get the system's ICU. The output says when Codalus changed something, and [Older .NET versions](dotnet-versions.md) says why.
