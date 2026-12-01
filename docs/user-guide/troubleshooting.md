# Troubleshooting, logs and crash reports

## Which version you have

**Help → About Codalus IDE**, the Help menu's last entry (on macOS also the first entry of the **Codalus IDE** menu), opens a window with the version and what Codalus IDE runs on: the .NET runtime, the operating system and its architecture. **Copy Info** puts them on the clipboard, for a bug report or a question; the links open the website, the source code, the license and the third-party notices. **OK**, `Enter` or `Esc` closes it. From a terminal, `codalus --version` prints the same.

## Output channels

View → Output (`Ctrl+Shift+U`) has a channel per component:

| Channel | Shows |
|---|---|
| Codalus IDE | The IDE's own log: unexpected errors and plugin messages. |
| Build Host | Solution loading, evaluation and design-time builds. |
| Restore | `dotnet restore` output. |
| Build | The last build. |
| Language Services | The C# language service: analyzers that failed to load, project problems. |
| Run: *project* | A program started with Ctrl+F5. |
| Debug | The debug session (also in the Debug Console). |
| Git | Every git command Codalus IDE ran, and its errors. |
| Plugins | Plugin activation and plugin logs. |

Help → Show Logs opens the Codalus IDE channel. Crash reports are saved in the logs folder:

- Windows: `%LOCALAPPDATA%\Codalus\Logs`
- macOS: `~/Library/Logs/Codalus`
- Linux: `~/.local/state/codalus/logs`

## Common problems

| Symptom | What to check |
|---|---|
| "No .NET SDK was found" | Install the .NET SDK. If the solution has a `global.json`, install the SDK version it asks for. |
| Something you installed while Codalus IDE ran is still "not found" | Choose **Check Again** (Check Environment, the setup's Tools step, or Connect): it reads your login shell's `PATH` again (the registry's on Windows) before it checks. If it's still missing, the folder isn't on the `PATH` a new login shell gets: `bash -lc 'command -v node'` (or `zsh -lc …`) should find it. A line added only to a file that login shells don't read (for bash, `~/.bashrc` on a system whose `~/.profile` doesn't read it) isn't seen; put it in `~/.profile` (`~/.zprofile` for zsh). With `CODALUS_NO_SHELL_PATH` set, the login shell isn't read. |
| Check Environment shows a .NET SDK that `dotnet --list-sdks` in a terminal doesn't | Codalus IDE uses the SDK it finds, even in a folder your terminal doesn't have on its `PATH` (an earlier Install .NET put it in `~/.dotnet`, while the terminal's `dotnet` is in `/usr/local/share/dotnet`). Check Environment shows the folder it uses. Install it again where the terminal's `dotnet` is: Install .NET recommends that way (Microsoft's `.pkg` on macOS, your distribution's package on Linux). Or put the other folder first on your `PATH` in your shell's profile. |
| "Codalus IDE needs the .NET … runtime, which isn't installed" | The helper processes (build host, language service, plugin host and the others) run on .NET 11 or newer: choose **Install .NET 11.0** in the notification, or Help → Check Environment. SDKs of older versions alone can't start them, and neither can an earlier release candidate: a Linux distribution's `dotnet-sdk-11.0` can still be one (`11.0.100~rc.3`) after .NET 11 is out, and Install .NET then installs the release into `~/.dotnet` instead. On Windows on Arm, the x64 build needs the x64 .NET (`C:\Program Files\dotnet\x64`): the Arm64 .NET doesn't count, and Install .NET installs the x64 one. If you're sure the runtime is installed and the check is wrong, set `CODALUS_SKIP_RUNTIME_CHECK=1` and report it. |
| A helper process stops at start, with an error that quotes what it wrote | It exited while starting (a missing file, a bad setting, a runtime the check didn't catch): the error has its exit code and the first lines it wrote to standard error (for a helper that crashes later, the exception it reports, from its `Unhandled exception.` line), and its Output channel has all of them. It isn't started again, because it would stop the same way: fix the cause, then reopen the solution or restart Codalus IDE. |
| Projects stay in "Restricted mode" | The folder isn't trusted. Click the status bar item to trust it. |
| Packages show as unresolved | Restore failed: see Output → Restore. |
| Restore fails with "a package source couldn't be reached (NU1301)", and the Error List fills with errors | A feed in the solution's `NuGet.Config` didn't answer, often a company feed when its VPN is off. Projects that need its packages can't compile, so every file that uses them shows errors. Connect, then run **Restore Packages** (command palette, category Solution). |
| No IntelliSense in a project | Its design-time build failed (Output → Build Host). It is often a missing restore or SDK. Codalus restores once by itself when the packages can't be read ([Restore](solutions.md#restore)); if the project is built again elsewhere with another SDK, open the solution again or use Project → Restore Packages. |
| An error shows in the Error List right after opening a solution, then goes away by itself | To open fast after a pull, a project changed only in a project it references is first checked against what it looked like in the last session. Where that change altered something it uses (a constant, an inherited member), its first results can be wrong; Codalus IDE checks those projects again from source at once, and Output → Language Services says so ("checked again from source"). Nothing of the first check is kept. |
| "The debugger (netcoredbg) was not found" | You chose netcoredbg (`debug.adapter`) in a source build: run `eng/get-netcoredbg.sh`. Packages include it. |
| Something doesn't work under the debugger that worked before | Set `debug.adapter` to `netcoredbg` (Options › Debugging), the debugger of earlier versions, kept in 1.0 as a fallback, and report what didn't work: Report a Problem attaches the end of the last debug session's log (the `debugger` folder under the logs folder). For more, start Codalus IDE with `CODALUS_CLR_DEBUGGER_LOG` set to a folder and attach the session's full log. |
| A debug session or Codalus IDE itself went away (macOS) | macOS writes a crash report for any process that crashes: Console.app → Crash Reports, or `~/Library/Logs/DiagnosticReports/*.ips`. The process's name says which one: `codalus` is the IDE, `codalus-debughost` the debugger, and your program's name your program. Attach it to the report with the last debug session's log ([Debugging](debugging.md)). |
| On Linux under Wayland with fractional scaling (125%, 150%), the window's text is blurry | Codalus IDE runs on Wayland through XWayland. Unless the desktop lets X11 apps scale themselves, it draws their windows at 100% and scales the picture up. On KDE Plasma, choose System Settings → Display Configuration → Legacy Applications (X11) → **Apply scaling themselves**. On GNOME 47 or newer, turn on Xwayland's native scaling: `gsettings set org.gnome.mutter experimental-features "['scale-monitor-framebuffer', 'xwayland-native-scaling']"`, then log in again. Codalus IDE then reads the scale and draws at full resolution. If the scale still isn't the one you want, set **UI Scale** ([Settings](settings.md#the-uis-font-text-and-scale)). Text with colored fringes, or that looks unlike other apps' text: set **Text Rendering** to Grayscale. |
| On Linux, the window's title bar or its minimize, maximize and close buttons don't look or behave like your desktop's other windows (no shadow, other buttons, a window manager feature missing) | Codalus IDE draws its own title bar there, with the menu in it. Turn off **Merge Menu into Title Bar** (`workbench.titleBar.merged`, Options → Environment → Appearance) and restart: the window manager's title bar comes back above the menu ([Settings](settings.md#the-uis-font-text-and-scale)). |
| Git features missing | Install git and make sure it is on the `PATH` (or set `CODALUS_GIT`). |
| On macOS, git or restore fails with "Failed to connect to … port 443" or "Couldn't connect to server", though the same command works in Terminal | macOS's local network privacy may be blocking Codalus IDE: turn it on in System Settings → Privacy & Security → Local Network. Servers on your company network or a VPN count as local. Codalus IDE also takes the proxy and certificate variables your login shell exports (`HTTPS_PROXY`, `NO_PROXY`, `SSL_CERT_FILE`, …); a proxy set only in `~/.zshrc` reaches it after a restart. |
| Push or pull fails with an authentication error | Configure a git credential helper or SSH keys; when none answers, Codalus IDE asks in a dialog ([Git](git.md#credentials-and-ssh-passphrases)). |
| While debugging a Blazor Web App, a notification says its server keeps the code it started with, or a breakpoint says "The server runs the code it started with" | With Hot Reload while debugging, the server runs under the debugger, and the .NET runtime doesn't apply edits to it: WebAssembly components update in the browser, the server's code after Restart (`Ctrl+Shift+F5`). The page still stops at those breakpoints ([Web development](web.md#debugging-the-server-and-the-page-together)). |
| "Address already in use" after an edit restarted a Blazor Web App | A server from before the restart still holds the port: one held at a breakpoint by a debugger other than Codalus IDE's, or left by a crash. Codalus IDE ends the ones it started. Find the process listening on the port (`lsof -i :5000` on Linux and macOS, `netstat -ano` on Windows) and end it. |
| `Ctrl+F5` on a Blazor Web App opens nothing, or the page is "not found" | The startup project is the `.Client` project, whose dev host serves nothing at `/` in a Blazor Web App: set the server project as the startup project. Codalus IDE picks the server by default. |
| The browser doesn't open after Run | No program opens URLs here (on Linux, `xdg-open`): Output → Run says so, with the address to open yourself. |
| On Windows, **Restart to update** starts the same version again | A program still running holds a file or folder of the install, so the update can't replace it: `%LOCALAPPDATA%\velopack\velopack_Codalus.log` ends with "one or more running processes prevented it". Before 0.7.0 it was usually adb's server, started when the IDE listed Android devices: run `adb kill-server` (or restart Windows), then **Restart to update**. |

A helper process that crashes (build host, language service, plugin host) is restarted automatically, and a notification tells you. One that exits while it starts isn't restarted (see above).

## Crash reports

Crash reports are **off by default** and **never leave your computer**. To turn them on, set Settings → Privacy → **Save Crash Reports**.

- **What a report contains**: the version, OS and runtime, the error with its stack trace, and the last lines of the IDE's log. These can include file paths.
- **Where it goes**: a text file in the `crashes` folder under the logs folder. Unexpected errors the IDE recovered from, and helper processes that died, are saved there too.
- **After a crash**: the next start tells you a report was saved. Help → Open Crash Reports Folder shows them.

To report a problem, use **Help → Report a Problem…** (below) and attach the report after reading it.

## Reporting a problem or suggesting a feature

**Help → Report a Problem…** and **Help → Suggest a Feature…** (also in the command palette) open a new issue on [the project's GitHub repository](https://github.com/codalus-dev/codalus-ide/issues), filled in from a dialog. The IDE sends nothing itself: **Open in Browser** opens the issue's form in your browser, where you review it, sign in to GitHub and submit it, or close the tab.

The dialog asks for:

- a **title** and a description (**What happened** for a problem, **The problem** for a feature);
- **Steps to reproduce** for a problem, or a **Proposal** for a feature.

Under them, **What's attached** shows exactly what goes into the issue besides your text:

| Report | Attaches |
|---|---|
| A problem | The version of Codalus IDE, the OS and its architecture, the .NET runtime, the .NET SDK (`dotnet --version` in the solution's folder) and, unless you clear **Include the last 200 lines of the IDE's log**, the end of the Codalus IDE log (Help → Show Logs) and the last 100 lines of the last debug session's log, when there is one ([Debugging](debugging.md)). |
| A feature | Only the version and the OS. |

The log is **redacted** first: secrets the IDE recognizes (tokens, private keys, the values of password, secret, token and key settings and connection-string parts) become `[redacted]`, and your home folder becomes `~`. Redaction works by patterns, so read the preview before you open the issue.

A link can carry about 8,000 characters. When the log doesn't fit, **Open in Browser** saves it to `feedback/codalus-log-<date>-<time>.txt` in the logs folder (above), shows the file in your file manager, and leaves a line in the issue's logs field asking you to attach it: drag the file onto the field. A description too long for the link is cut, with a note; **Copy** puts the whole report on the clipboard as Markdown, to paste instead.

A crash report isn't attached automatically: if one was saved, attach it from Help → Open Crash Reports Folder after reading it. A security problem goes through private reporting instead, as [SECURITY.md](../../SECURITY.md) describes.
