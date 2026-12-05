# Post-MVP roadmap

This is the plan for everything after the MVP, M0–M7. The MVP's milestones came from the original project brief, `ide-prompt.md`, which was removed after M7. It turns the mission's one-line post-MVP list into milestones that future sessions can plan and build one at a time. It also covers the rest of the classic IDE's feature set that the mission's "parity is reachable" goal implies. The [classic IDE parity matrix](#classic-ide-parity-matrix) maps every classic IDE feature area to the milestone that delivers it, or records it as a gap or a non-goal. It is the checklist that keeps this plan complete.

- **Status:** written 2026-10-08 while M1 was in progress, and checked against the classic IDE (2026) on 2026-10-09. The MVP (M0–M7) is done; M8 was built on 2026-10-09 (checkpoints [M8a](checkpoints/m8a.md) and [M8b](checkpoints/m8b.md)), and M9 the same day ([M9a](checkpoints/m9a.md), [M9b](checkpoints/m9b.md)). On 2026-10-09 the maintainer gave a standing go-ahead for M9 through M16, built in order with each milestone validated on Windows, Linux and macOS. On 2026-10-10 the maintainer added a platform and release phase (M30–M33), placed next, after M16b and before M16c. The same day they added UI polish (M34) as the last milestone before Visual Basic and F#, which were renumbered M35 and M36 so that they stay last. The repository went public on 2026-10-11 (D29). By 2026-10-14 phases 1–9 were built except M28 and M30b (M28 followed on 2026-10-15), M34a–e were pulled forward, M37–M39 were added and built, and 0.1.0, 0.2.0 and 0.2.1 were released; the [status table](#status) is the current state.
- **Authority:** the original project brief's fixed decisions and non-goals still apply. The brief (`ide-prompt.md`) was removed after M7. Its non-goals are restated under [Out of scope](#out-of-scope), and its decisions live on in the ADRs. ADRs win over this document once they are accepted.
- **Licences:** the licences given below are what we believe them to be when this was written. Check each one again before adopting it, and record it in `THIRD-PARTY-NOTICES.md`. If a licence is ambiguous, stop and ask the maintainer.

## How future sessions use this document

1. Read `CLAUDE.md`, then the latest checkpoint summary, then this document's [status table](#status).
2. Pick the next milestone allowed by the [dependency graph](#dependency-graph) and the maintainer's instructions. The numbers are identifiers, not a strict order. The maintainer may reorder phases.
3. Check the milestone's **Decisions** entries against the [decision register](#decision-register). Every decision there is closed as of 2026-10-10, except D31 (2026-10-13). If a new question comes up, don't start work that depends on it. Add it to the register and raise it with the maintainer.
4. Follow the milestone workflow:
   - plan mode
   - ADRs before code
   - task breakdown
   - the definition of done (unit, integration and headless UI tests, CI green on three OSes, budgets met, docs updated, and a screenshot review of the milestone's own panels against [M34's checklist](#m34--ui-polish), D25)
   - **stop at the checkpoint**
5. The scope lists here are the **target**. At plan time, split a milestone (for example M12a/M12b) if it is too big to ship in one checkpoint. Move items out explicitly with a `TODO(issue)`. Never drop them silently.
6. When planning a milestone, also go through the parity matrix rows that point at it. A row can only move to "gap" or to another milestone with a stated reason.
7. After each checkpoint, update the status table, the parity matrix, the decision register and the [change log](#change-log) at the end of this file.

## Status

| Milestone | Title | Status |
|---|---|---|
| M0 | Scaffold and UI stack spike | done (ADR 0001, 0002) |
| M1 | Shell and plugin foundation | done |
| M2–M7 | MVP (the original project brief) | done (checkpoints for M3–M7 in `docs/checkpoints/`; M7 is the MVP) |
| M8 | Testing: Test Explorer and code coverage | done (M8a and M8b at checkpoint): Test Explorer ([m8a](checkpoints/m8a.md)) and coverage ([m8b](checkpoints/m8b.md)), ADR 0010 and 0011 |
| M9 | Packages and project management | done (M9a and M9b at checkpoint): NuGet ([m9a](checkpoints/m9a.md)), properties and solution management ([m9b](checkpoints/m9b.md)), ADR 0012 and 0013 |
| M10 | Integrated terminal and interactive windows | done (at checkpoint, [m10](checkpoints/m10.md)): terminal and C# Interactive, ADR 0014 and 0015 |
| M11 | Language platform: LSP bridge, grammars, file-type editing | done (at checkpoint, [m11](checkpoints/m11.md)): language registry, TextMate grammars, LSP bridge, markup host, ADR 0016 |
| M12 | Editor and code-navigation depth | done (M12a and M12b at checkpoint): M12a ([m12a](checkpoints/m12a.md), navigation and inline information, ADR 0017) and M12b ([m12b](checkpoints/m12b.md), editing, refactoring UI and analysis, ADR 0018) |
| M13 | Git depth and hosting integration | done (M13a and M13b at checkpoint, [m13a](checkpoints/m13a.md), [m13b](checkpoints/m13b.md)): history, merge editor, operations (ADR 0020); GitHub, Azure DevOps and GitLab plugins (sign-in through the OS credential store, pull requests, review comments, CI status, work items, publishing), askpass, worktrees, Git LFS, several repositories (ADR 0031) |
| M14 | Debugger depth | done (M14a–M14c at checkpoint). M14a: exception settings, Run to Cursor, breakpoint depth, QuickWatch, visualizers, Threads and Modules, PerfTips, ADR 0021; M14b ([m14b](checkpoints/m14b.md), ADR 0032): the debug companion host, `[DebuggerDisplay]`, grid, image and plugin visualizers, pinned data tips, Parallel Stacks and Watch, Processes and Debug Location, breakpoint filters, exception module conditions, dumps; M14c ([m14c](checkpoints/m14c.md), ADR 0039 and 0040): multiple startup projects in one session, debugging in the integrated terminal (Detach All for launched programs), attach over SSH, in containers and in WSL, the WSL launch profile, Roslyn components, Just-In-Time crash dumps, the Hot Reload-while-debugging research |
| M15 | ASP.NET Core and Hot Reload | done (M15a–M15c at checkpoint, [m15a](checkpoints/m15a.md), [m15b](checkpoints/m15b.md), [m15c](checkpoints/m15c.md)): Endpoints Explorer, `.http` files, environment selector, development certificate, user secrets, Hot Reload through `dotnet watch` (ADR 0022); scaffolding through the user's `dotnet-aspnet-codegenerator` and the SDK's item templates, OpenAPI and gRPC service references (ADR 0041) |
| M16 | Razor, Blazor and web front-end | done (M16a–M16d at checkpoint, [m16a](checkpoints/m16a.md)–[m16d](checkpoints/m16d.md)): Razor editing through the Razor source generator, Blazor run and Hot Reload (ADR 0023); HTML, CSS and JavaScript/TypeScript language servers on an on-demand Node.js (ADR 0024); Blazor WebAssembly debugging in the browser through vscode-js-debug (ADR 0026); compound server-and-page debugging, Debug a Web Page, HTML and CSS inside Razor, scoped CSS, npm scripts in the Task Runner Explorer, ESLint and Prettier (ADR 0027) |
| M17 | Containers, Aspire and publishing | done (M17a–M17c at checkpoint): M17a ([m17a](checkpoints/m17a.md), ADR 0042): the Containers window, Add Docker Support, run and debug in a container (fast mode), compose up, down and debug, `.dcproj` as a solution item, the compose schema, Docker and Podman; M17b ([m17b](checkpoints/m17b.md), ADR 0043): Aspire AppHosts run and debug their projects through the IDE execution protocol, the Aspire window from the resource service, the dashboard; M17c ([m17c](checkpoints/m17c.md), ADR 0042): publish profiles and the Publish page, folder, self-contained, single-file, trimmed, ReadyToRun, Native AOT and container publishing |
| M18 | Profiling and diagnostics tools | done (M18a and M18b at checkpoint). M18a ([m18a](checkpoints/m18a.md), ADR 0044 and 0045): the supervised, lazy `codalus-diaghost` (EventPipe through Microsoft.Diagnostics.NETCore.Client, traces through TraceEvent), the Performance Profiler with saved sessions, CPU Usage (call tree, bottom-up, functions with caller/callee, flame graph, time and thread filters, hot lines in the editor), .NET Counters (EventCounters and meters, CSV and JSON export), the Diagnostic Tools window; M18b ([m18b](checkpoints/m18b.md), ADR 0046): memory snapshots and diffs, allocations, .NET Async, threads and contention, exceptions, file I/O, the events viewer and exports, activity views, BenchmarkDotNet |
| M19 | Avalonia XAML editing and live previewer | done (M19a and M19b at checkpoint). M19a ([m19a](checkpoints/m19a.md), ADR 0047 and 0048): `.axaml` editing in the C# host on Roslyn's type information (completion, compiled binding paths, live diagnostics and the XAML compiler's errors from builds, hover, definition, `x:Name` rename, formatting), the XAML Previewer on Avalonia's designer host and remote protocol (debounced edits, design-time data, zoom, scale, theme variants, selection both ways through a startup-hook agent, rebuilds on code changes); M19b ([m19b](checkpoints/m19b.md), ADR 0052): the Live Visual Tree and Live Property Explorer for running Avalonia apps (the previewer's agent in a live mode: trees, properties with their sources, editing, highlight, pick, Go to XAML), the Avalonia templates in New Project |
| M20 | .NET MAUI | done (at checkpoints [m20a](checkpoints/m20a.md) and [m20b](checkpoints/m20b.md); D6: Android, iOS and Mac Catalyst). M20a (ADR 0064): devices, emulators and simulators, the device picker and the Devices window, runs through the platform SDK's `Run` target, the workloads and the Android SDK installed with consent, MAUI XAML in the C# host, the MAUI templates. M20b (ADR 0065): the Mono debugger adapter (`codalus-debughost --mono-dap`, on a vendored Mono.Debugger.Soft) for F5 on Android, iOS simulators and Mac Catalyst. Gaps: iPhone debugging, CoreCLR on mobile (.NET 11), C# Hot Reload on devices (M30b), a XAML previewer and XAML Hot Reload |
| M21 | Remote development | done (M21a and M21b at checkpoint). M21a ([m21a](checkpoints/m21a.md), ADR 0050 and 0051): `codalus-server` (self-contained per platform, version-locked, copied and checked into `~/.codalus-server/<version>/`), multiplexed channels with flow control over one stdio stream, remote windows over SSH (the system OpenSSH, keys and agents only) and WSL with the build, C# and markup hosts, terminals, netcoredbg and a file-system provider on the server, path mapping, port forwarding with detection, the Ports window and the remote status; M21b ([m21b](checkpoints/m21b.md), ADR 0053, 0054, 0055, 0057): containers and Dev Containers as remote windows, reconnecting after a network drop (a server that outlives its link), remote test environments (`testenvironments.json`) and plugin placement (`runsOn`); M21b needs checking on the Mac (no result recorded) |
| M22 | Plugin platform 1.0 and marketplace | done (M22a–M22d at checkpoint). M22a ([m22a](checkpoints/m22a.md), ADR 0058): plugin API 1.0 frozen (the proved proposed APIs on `IPluginContext`, `PublicAPI.txt`, `CODALUS0001`), progress and running tasks in the status bar, color and file icon themes in VS Code's formats, debug adapter contributions, declarative views and custom editors, file system, authentication and source control providers; M22b ([m22b](checkpoints/m22b.md), ADR 0059): `Codalus.Plugins.Testing`, `dotnet new codalus-plugin`, Run and Debug Plugin in Development Instance, the generated API reference, SVG icons in icon themes; M22c ([m22c](checkpoints/m22c.md), ADR 0060): plugins as NuGet packages (`CodalusPlugin`), the Plugin Gallery (search, install with permissions and signatures shown, updates, uninstall), per-workspace turning off, Bisect Plugins; M22d ([m22d](checkpoints/m22d.md), ADR 0061): the Components window (on-demand components with version, size and licence; download, remove; offline layouts), plugin performance attribution (activation, commands, host memory; slow plugins offered to turn off) |
| M23 | Personalization, settings sync and localization | done (M23a–M23c at checkpoint). M23a ([m23a](checkpoints/m23a.md)): Fonts and Colors over the theme (VS Code's two color settings), the ReSharper and Emacs keyboard schemes, importers for VS Code and `.vssettings`, Export and Import Settings, named window layouts, full screen and distraction-free mode, onboarding on the Start page with tips; M23b ([m23b](checkpoints/m23b.md)): profiles, settings sync with a folder or a Git repository, Tools → Customize for menus and toolbars, turning plugins off and File → Restart, the localization foundation (catalogues, the display language, pseudo-languages and right to left, plugin manifest placeholders, the test that stops new hard-coded strings); M23c ([m23c](checkpoints/m23c.md)): every view's text and the messages built in code in the catalogues, plugins' own text through `context.Localize` (API 0.2.9); translations come as pull requests (D11) |
| M26 | Build and project-system depth | done (M26a and M26b at checkpoint). M26a ([m26a](checkpoints/m26a.md), ADR 0033): the Properties window, Show All Files, Include and Exclude, links and moves between projects, Add New Item, Export Template, the template manager, folder mode with tasks and launch configurations, External Tools; M26b ([m26b](checkpoints/m26b.md), ADR 0034, 0035): build settings, the fast up-to-date check, Batch Build, Build Timings with the critical path, binary logs and their viewer, build events, custom tools (ResX, T4 in its own host, plugins) |
| M27 | Data and Entity Framework Core tooling | done (M27a and M27b at checkpoint): the Entity Framework window over the user's dotnet-ef (migrations with their SQL shown first, scripts, bundles, compiled models, reverse engineering, the model view; [m27a](checkpoints/m27a.md), ADR 0036); the Database Explorer in `codalus-datahost` (SQL Server, PostgreSQL, MySQL/MariaDB, SQLite), table data with explicit commit, CSV/JSON export and import, the query editor with results, messages, cancel, history and plans, the SQL language service (ScriptDom), `.sqlproj` loading and builds ([m27b](checkpoints/m27b.md), ADRs 0037 and 0038); schema compare and publish are a gap (D15: DacFx is proprietary) |
| M28 | AI assistance | M28a at checkpoint ([m28a](checkpoints/m28a.md), ADR 0062), 2026-10-15: the language model provider API (proposed), the OpenAI-compatible (with Ollama) and Anthropic provider plugins, the data boundary (off by default, a workspace can only turn it off, ignored files and secrets never sent, the request log), AI Chat with the context the user chooses and code applied after a preview; validated on Linux only, so it needs checking on Windows and the Mac. M28b at checkpoint ([m28b](checkpoints/m28b.md)), 2026-10-15: inline suggestions and next edit suggestions (each with its own switch, off by default), and AI actions (commit messages, pull request descriptions, Ask AI in the exception helper and for a failing test, Fix with AI, Generate Tests, profile summaries); also Linux only. M28c at checkpoint ([m28c](checkpoints/m28c.md), ADR 0063), 2026-10-15: agent mode (workspace-confined tools, every change in the preview, every command and MCP tool after an approval whose default is Reject, trusted folders only, a step limit), the MCP client for user-configured servers, and `codalus mcp` exposing the IDE's context to external agents; Linux only. M28 is done |
| M29 | Classic IDE look and feel | done (at checkpoint, [m29](checkpoints/m29.md)): title row and search, standard toolbar, themes, keyboard schemes, Solution Explorer, Options tree, ADR 0019 |
| M30 | .NET 11 and following .NET releases | M30a at checkpoint ([m30a](checkpoints/m30a.md)): .NET 11 projects on the release candidate, the hosts on any SDK (ADR 0025); M30b at checkpoint ([m30b](checkpoints/m30b.md)), 2026-10-16, moved forward by the maintainer onto the .NET 11 release candidate: Codalus on .NET 11 RC2 (`allowPrerelease`), Native AOT on 11 with no new warnings, Roslyn 5.12 (the RC2 SDK's compiler) with C# 15 and the .NET 11 SDK's Razor generator, the hosts still rolling forward (ADR 0025 amended), the .NET 11 SDK as the prerequisite, `net11.0` in the regular fixtures; validated on Linux only (Windows and macOS by CI). Finished on the GA SDK in November 2026 (`TODO(issue)`) |
| M31 | Automated release cycle and installers | done (M31 and M31b at checkpoint). M31 ([m31](checkpoints/m31.md), ADR 0028): `develop`/`master`, `VERSION` and `codalus-release`, Velopack installers on every platform, `.deb`/`.rpm`, signed apt and dnf repositories, the release workflows (since 2026-10-14 the one `pipeline.yml`, with `pages.yml`); M31b ([m31b](checkpoints/m31b.md)): the first published releases, pulled forward by the maintainer on 2026-10-13: nightlies from `develop`, 0.1.0 from `master`, Linux ARM64 packages, the apt and dnf repositories on Pages; unsigned until certificates (D19) |
| M32 | Self-update | done (at checkpoint, [m32](checkpoints/m32.md), ADR 0029): Velopack updates from signed feeds (ECDSA P-256), stable and nightly channels, Restart to update, What's New, notifications for the other installs |
| M33 | Older .NET: .NET Core 2.0 to .NET 10 | done (at checkpoint, [m33](checkpoints/m33.md)): every target framework from .NET Core 2.0 to .NET 10 with the current SDK, older SDKs in `global.json` down to 2.1.200, the support table in the user guide, ADR 0030; validated on Windows, WSL and the Mac |
| M34 | UI polish | M34a at checkpoint ([m34a](checkpoints/m34a.md)), pulled forward by the maintainer on 2026-10-12: Fluent UI System Icons compiled at build time (D24) with command-family colors, every menu a tree like a classic IDE's, output windows that follow new output, the minimap docked at the editor's edge, completion keys per OS (the editor's key bindings now match a focused editor), then Material Icon Theme's file, folder and project icons, a flat navigation bar and themed outlining markers; M34b at checkpoint ([m34b](checkpoints/m34b.md)), pulled forward the same day: batched project loading in the language host, no false errors while loading, a parallel background pass, parallel design-time builds and their persisted cache, restore on open only when needed; M34d at checkpoint ([m34d](checkpoints/m34d.md)), 2026-10-13: spacing, size and type tokens, document tabs and captions in every state (selected without the focus, pinned, preview on the right, colored by project), toolbars that overflow instead of wrapping, High Contrast's black menus, the gallery in the smoke test, clipped-text and WCAG AA contrast tests, the UI guide (needs checking on the Mac: no result recorded); M34e at checkpoint ([m34e](checkpoints/m34e.md)), 2026-10-13: document tabs that fit their group, Window → Open Documents…, our own tab context menu, toolbar overflow in the remaining windows, the Error List's project names; M34c at checkpoint ([m34c](checkpoints/m34c.md)), 2026-10-13: the language host keeps diagnostics and reference assemblies between sessions, open documents compile against unchanged projects' assemblies, and CS4014 the build wouldn't report is left out (ADR 0049; needs checking on the Mac: no result recorded); M34f, the final pass, at its checkpoint ([m34f](checkpoints/m34f.md)), 2026-10-15: the checklist on the documents that work as dialogs and the in-window dialog's forms at their minimum sizes, accessible names in every tool window, document and dialog (two layouts fixed), and the dialogs in the gallery; M34g at checkpoint ([m34g](checkpoints/m34g.md)), 2026-10-17: the checklist on M40–M47's views in every theme (39 findings fixed, 12 of them in M43's views once M43 was merged in; readable error text and selections in every theme among them), contrast as rendered, palette icons, squeezed inputs, overlapping text and Tab order checked, the new views in the gallery; M34h ([m34h](checkpoints/m34h.md)), 2026-10-18: the maintainer's gallery review (AI Chat's code block buttons wrap, Add New Item's one-line rows and its preview in the editor's colors, NuGet's rows without overlapping text and with colored initials and version badges, the Keyboard Shortcuts selection in the accent, a preview of changes at three quarters of the window, the Windows Forms designer's pixel-aligned selection frame and handles), and the gallery in Classic's four themes and Harbor's three; then the control set the maintainer asked for after reviewing the gallery ([design](design/controls.md), D33): one look for buttons, fields, choices, segmented controls, tabs, rows, chips and dialogs, its tokens in all sixteen themes and the in-window dialog's new frame and checklist, then the views built on it (Find Results, HTTP Response, the WCF Test Client, AI Chat, Options and the tool windows' toolbars), merged and released in 0.4.0, with two of its open items (a combo box list's check and the tab strips' line) built for 0.6; still open in M34h: Windows and macOS for its parts, the Windows Forms designer's picture of overlapping controls, NuGet's verified-owner marker, AI Chat's Native AOT publish and docked width, Peek Definition's colors, the component tray's icons, a success token and dashed High contrast outlines (Avalonia draws none); M34 closes when the maintainer approves the gallery on three OSes and the display scales are checked (D25) |
| M39 | Rename to Codalus IDE | done (no checkpoint of its own; ADR 0056 is the record; the name chosen 2026-10-13; validated on Windows, WSL, the Mac and CI; the repository renamed to `stavroskasidis/codalus-ide`, and moved to `codalus-dev/codalus-ide` on 2026-11-30): the clean rename of everything from Daedalus Studio (code, CLI, hosts, protocols, plugins, data folders, installers, repository, site, docs) with `eng/rename.py`, with no compatibility (no users yet); the new mark (violet and ember wings). The NuGet prefix is requested for the nuget.org organization `codalus-dev` (2026-11-30), which owns the packages, and waits for nuget.org's answer (`docs/release/nuget-prefix-reservation.md`); the AUR package (the pipeline's `aur` job, skipped until the `AUR_SSH_PRIVATE_KEY` secret exists) waits for the maintainer |
| M37 | Environment setup | done (at checkpoint, [m37](checkpoints/m37.md)): a missing or mismatched .NET SDK (a solution's `global.json`), git, Git LFS, Docker, Podman and WSL found, Help → Check Environment, installs with the user's consent (winget, `dotnet-install` into `~/.dotnet`, `xcode-select`, the distribution's packages in the terminal); MAUI's workloads come with M20 |
| M38 | Start window | done (at checkpoint, [m38](checkpoints/m38.md)): "What would you like to do?" at startup, with recent solutions, projects and folders (search, pinned, grouped by date, missing entries) and Create, Open, Open Folder and Clone; File → Start Window; On Startup chooses it, an empty window or the last solution |
| M40 | WinForms and WPF projects, WPF XAML and previewer | done (M40a and M40b at checkpoint), 2026-10-16, Windows only (D31). M40a ([m40a](checkpoints/m40a.md), ADR 0071): WinForms and WPF projects open, edit and build on every OS (the build host sets `EnableWindowsTargeting` off Windows), run, debug, test and Hot Reload on Windows and say "Windows only" elsewhere; the WPF and Windows Forms templates in New Project and Add New Item with their code-behind nested; WPF XAML editing on the M19a engine (WPF's dialect, styles, triggers and setters, resources through `App.xaml` and merged dictionaries, binding paths from `d:DataContext` as warnings, the markup compiler's `MC` errors in their files). M40b ([m40b](checkpoints/m40b.md), ADR 0072): the WPF previewer, a designer host of our own (`codalus-wpfpreviewer`, `net8.0-windows`, on the app's own .NET and WPF, trusted folders only) behind the same `PreviewerSession` and remote protocol as Avalonia's: WPF's loader on the edited text without `x:Class` and event handlers, App.xaml's resources, `d:DesignInstance` and the design size, frames from `RenderTargetBitmap`, zoom and scale, selection both ways; the Live Visual Tree and Live Property Explorer for WPF apps through the same assembly as a startup hook (`LogicalTreeHelper`, `VisualTreeHelper`, `DependencyPropertyHelper.GetValueSource`, editing, highlight, pick, Go to XAML); off Windows both say Windows only; the Windows package alone ships it. Validated on Linux only (the Windows-only tests and smoke step by CI) |
| M41 | Windows Forms designer | done (M41a and M41b at checkpoint), 2026-10-17, Windows only (D31). M41a ([m41a](checkpoints/m41a.md), ADR 0073), 2026-10-16: a Roslyn reader of `InitializeComponent` into a CodeDOM-like model and a writer of minimal edits in the classic IDE's style (both in the C# host, round-trip tests on every OS), a designer host of our own on the app's Windows Forms (`codalus-winformsdesigner`, Windows Forms' `DesignSurface`, frames to the shell, changes back as code), the surface (selection, rubber band, move into containers, grab handles, nudge, delete, copy, paste, duplicate, undo through the designer file's text), the Toolbox with the project's own controls, the Properties window and its Events view over the designer's selection, View Code and View Designer; off Windows forms open as code. M41b ([m41b](checkpoints/m41b.md), ADR 0073 amended), 2026-10-17: snap lines and the Format menu (align, same size, spacing, center, z-order as `Controls.Add`'s order), tab order mode, Dock and Anchor pickers and adorners, the component tray (`TrayLocation`), extender properties (`toolTip1.SetToolTip`), smart tags run in the host, menus and tool strips edited with Type Here, collection editors, localizable forms per culture into each `.resx` (edited as text by the C# host, saved and undone with the code), images into the form's or the project's resources, simple data binding (`DataBindings.Add`), paste with event hookups within a form; the designer host answers with the surface's state difference. Gaps: the Data Sources window, the component designer, the WPF design surface (deferred). Validated on Linux only (the Windows-only tests and smoke steps by CI) |
| M42 | WCF | done (at checkpoint, [m42](checkpoints/m42.md), ADR 0069), 2026-10-16: Add Service Reference for WCF through the user's `dotnet-svcutil` (local or global tool, installed with consent, trusted folders only) into `Connected Services/<name>/` with the classic IDE's `ConnectedService.json`, Update and Remove; the CoreWCF templates in New Project, and running CoreWCF services' metadata found; the WCF Test Client of our own (WSDL and XSD read with `System.Xml.Linq`, SOAP 1.1 and SOAP 1.2 with WS-Addressing over `HttpClient`, a form per operation, raw XML, the response as a tree and XML); the `system.serviceModel` schema for `app.config` and `web.config`. Gaps: message security, duplex, NetTcp and MEX-only metadata in the test client. Validated on Linux; Windows and macOS from CI |
| M43 | .NET Framework | done: M43a ([m43a](checkpoints/m43a.md), ADR 0075) and M43b ([m43b](checkpoints/m43b.md), ADR 0076), 2026-10-17, Windows only (D31). M43a: SDK-style `net4x` projects and non-SDK-style ones open, restore and build on every OS through the `Microsoft.NETFramework.ReferenceAssemblies` packages (MIT; for old-style projects through a targets file the build host imports with `CustomBeforeMicrosoftCommonTargets`), C# 7.3 and binding redirects; `packages.config` packages restored by the build host through the SDK's NuGet libraries, the Dependencies node from `<Reference>`, `HintPath` and `packages.config`; projects on the classic IDE's own targets open with IntelliSense and say why they can't build; Convert to SDK-Style (our own converter, a preview diff, golden files); Start Without Debugging runs the `.exe` on Windows, "Windows only" elsewhere; New Project's .NET Framework console app and library; the installed .NET Framework in Check Environment. M43b: after its spike, the desktop-CLR debugger is a managed DAP adapter of our own (`codalus-debughost --netfx-dap`) on the installed .NET Framework's ICorDebug through ClrDebug (MIT), not a netcoredbg port: breakpoints (conditions, function breakpoints), stepping with Just My Code, stacks, threads, locals and members, a C# expression evaluator with func-eval, exceptions with M14a's settings, attach; F5, multiple startup projects, Attach to Process and Debug Test route to it; VSTest's .NET Framework test hosts (xUnit 2, NUnit 3, MSTest v2, old-style test projects by `ProjectTypeGuids`); old-style projects build portable PDBs. Validated on Linux (the DAP layer against a fake ICorDebug); the ICorDebug side and the tests on .NET Framework by Windows CI |
| M44 | MAUI on Windows and WinUI 3 | done (at checkpoint, [m44](checkpoints/m44.md), ADR 0074), 2026-10-16, Windows only (D31): MAUI's Windows target on "Windows Machine" in the device picker (first on Windows when nothing is chosen; Windows only elsewhere); WinUI 3 projects load on every OS (the build host leaves out WinUI's XAML compiler's design-time pass off Windows) and build, run, debug (netcoredbg) and Hot Reload on Windows; packaged (MSIX) apps registered from their build's layout (`Add-AppxPackage -Register`, the Windows App SDK runtime from the restored package), started through `IApplicationActivationManager` (`codalus-debughost --activate-app`), followed or attached to, with Developer Mode explained and its Settings page; Developer Mode and the Windows App SDK runtime in Check Environment; WinUI XAML on the M19 engine (`Microsoft.UI.Xaml`, `x:Bind` paths as errors against the page's class or `x:DataType`, `x:Load`, `x:DefaultBindMode`, `ThemeResource`, resources through `App.xaml` and `ms-appx:///`, `WMC` errors in their files); WinUI items in Add New Item. Gaps: a previewer, XAML Hot Reload, WinUI project templates, building off Windows, start-up breakpoints in packaged apps. Validated on Linux only (the Windows-only tests and smoke step by CI) |
| M45 | Theme families | done (at checkpoint, [m45](checkpoints/m45.md), ADR 0077), 2026-10-17, taken up while M43 is in progress: Harbor, Graphite, Daylight and Ember, each Light, Dark and High contrast, from the [designs](design/shell-themes.md) (every color, read by the tests), as Avalonia theme variants inheriting Classic's of their kind; Blue, Light, Dark and High Contrast kept as the Classic family; `workbench.colorTheme` takes `<family>` (follows the system, high contrast included) or `<family>.<variant>`, today's values read as Classic, Harbor following the system for new installs; the shapes as tokens applied by `ShellStyles.axaml` (gutters, Ember's rounded cards, Daylight's and Ember's rounded tabs, the active tab's indicator, bold focused captions and Graphite's dot, Ember's status dot, Daylight's filled Start); the editor's C# classification colors, current line and debugger lines, the terminal's colors; the family picker with pictures in Options and every variant in Color Theme, previewed; the `themeFamily` context key; contrast pairs in all sixteen themes (7:1 for text in the families' High contrast); the smoke step `shell.themeFamilies`. Gaps: Daylight's rail and toolbar groups, Ember's run controls in the title bar, Graphite's search box in the title row and modified-tab dot, tool window tabs in the header, the full gallery in every family on CI. Validated on Linux only |
| M47 | Code Search | done (at checkpoint, [m47](checkpoints/m47.md), ADR 0078), 2026-10-17, on top of M46: the classic IDE's Code Search window in place of Go To All's list and the search box's: one floating, resizable window under the title row (`Ctrl+T`, `Ctrl+,`; Feature Search on `Ctrl+Q` and the search box), dockable as the Code Search tool window, its size, position, pin and preview remembered; the chips and prefixes (`f:`, `t:`, `m:`, `x:`, `:` for a line, `Alt` and the letter); two-line results from the files, the persistent index, every language service's `workspace/symbol`, external items (`codalus/externalSymbols`) and Find in Files' engine, ranked by match, kind, recent files and the active project, interleaved or grouped; the editable preview on the document's own model (`Ctrl+S`, undo, an unsaved edit opens the document); the scope; Incomplete results while projects load or the index builds, then a refresh; the persistent index (`codalus/symbolIndex` from syntax, kept in `.codalus/state/<solution>/`, files changed since left out), so a second open searches before the host loads; a 140,000-symbol query within the 100 ms budget; Go To File, Type, Member and Text; the smoke step `navigation.codeSearch`. No plugin API change (none existed for search providers). Gaps: members of external types, a harness scenario for the budget, a proposed search-provider API. Validated on Linux only |
| M49 | The hosts' .NET runtime | at checkpoint ([m49](checkpoints/m49.md), [ADR 0080](adr/0080-the-hosts-dotnet-runtime.md)), 2026-10-18, on `claude/m49-host-runtime`: each framework-dependent host's runtime checked before it starts by hostfxr's own rules (`rollForward`, `DOTNET_ROLL_FORWARD`, pre-releases), so a missing one is named instead of a process that exits at once; the IDE's runtime as a Check Environment row, and the .NET root that has it preferred; one notification ("Codalus IDE needs the .NET … runtime, which isn't installed (found: …)") with Install .NET through M37's flow, then the failed plugins, language services and solution started again without a restart; a host that exits says why (its standard error's first lines in the error and the Output channel) and isn't restarted when it exits during startup; each release's runtime in its signed feed, and an update whose runtime isn't installed warned about instead of downloaded (D35: not self-contained hosts or a bundled runtime). Validated on Linux only; the Mac's check with the broken 0.4.0 nightly is the maintainer's to hand over |
| M46 | First-run setup | done (at checkpoint, [m46](checkpoints/m46.md); no ADR: its state is a setting), 2026-10-17, on top of M45: the setup in a window of its own at the first start of a user data folder, before the start window (`workbench.setupCompleted` records Done or Skip setup); not for a command line that opens something, `--skip-setup` or `CODALUS_SKIP_SETUP=1`, the smoke test, benchmarks and screenshots, a synced profile (sync's target set) or a folder used before it existed (settings or a saved window), which isn't written to; Appearance (the four families as cards with pictures, Light, Dark, High contrast or Match system, Harbor following the system preselected, the window and the IDE repainting through `ThemeService.Preview`), Keyboard (Default, VS Code, ReSharper, Emacs), Your settings (VS Code, `.vssettings`, an export, settings sync from a folder or a Git repository, the synced settings winning), Tools (M37's check of the .NET SDK and git, the exact command shown and nothing run without the yes); Next and Back save a step, Skip setup keeps what's saved, Done opens the start window; keys (arrows, Alt+Right, Alt+Left, Esc), accessible names, the catalogue; Help → Set Up Codalus IDE and Help → Get Started (the Start page's Get Started list folded in); AI not asked about; the smoke step `shell.setup` and the website's `setup.png`. Validated on Linux only |
| M48 | External agents over ACP | done (at checkpoint, [m48](checkpoints/m48.md), ADR 0079, D34), 2026-10-18: an Agent Client Protocol client (protocol version 1, schema 1.12.0) on `Codalus.Rpc` with newline-delimited framing and source-generated JSON; `ai.agents` (user settings only); AI Chat's agent picker (Built-in, then each agent), the external agent label, one agent process per chat session (stopped on New Chat, another agent, the workspace closing, exit), AI on and a trusted workspace required; `session/new` with the workspace as `cwd` and `codalus mcp` by its absolute path with a pipe of the session's own (`--agent-session`); messages, thoughts, plans, tool calls with locations, diffs and live output, slash commands, modes, notices and compaction; `fs/read_text_file` (the editor's buffer, confined, excluded files refused, redacted), `fs/write_text_file` through the preview into the buffer, `session/request_permission` without always-allow and Reject the default, `terminal/*` approved and timed out, sign-in through the agent; Stop as `session/cancel`; a stand-in agent for the tests. Gaps: HTTP MCP servers, elicitation, terminal sign-in, `session/load`. Validated on Linux only. 0.6 (#79, D43, [ADR 0083](adr/0083-connecting-external-agents-from-templates.md), [checkpoint](checkpoints/connect-agents.md)): Connect to *agent* from templates (requirements, installs with the user's package managers, sign-in, a connection test, then the entry written), terminal sign-in, `secretEnv` keys in SecretStorage, Disconnect; validated on Linux, Windows and macOS open. |
| M35 | Visual Basic | done (at checkpoint, [m35](checkpoints/m35.md), ADR 0066): VB in the C# host's workspace (completion, Quick Info, signature help, live diagnostics, classification with XML literals, navigation, references and rename across C# and VB, code fixes and refactorings, formatting, outline and folding), our own pretty listing (`End` constructs, keyword casing, XML end tags), VB snippets and item templates, New Project in any language, VB property pages, VB tests from source, debugging tested on netcoredbg. Gaps: VB expressions in Watch (netcoredbg reads C#), automatic line continuation, a page for project imports |
| M36 | F# | done (at checkpoints [m36a](checkpoints/m36a.md) and [m36b](checkpoints/m36b.md), ADR 0067 and 0068), 2026-10-15. M36a: FsAutoComplete (D10) and Fantomas installed with the user's `dotnet tool install` on the first F# file, trusted folders only; completion, Quick Info, diagnostics with FSharpLint, navigation, rename, fixes, inlay hints, CodeLens and formatting through the LSP bridge; the compile order in Solution Explorer (`items/move`, Move Up/Down, Add Above/Below, `.fsi` nesting), F# item templates and property pages. M36b: F# Interactive as `dotnet fsi` in a terminal (send a selection, line, file or project references; reset; run script), scripts with `#load` and `#r "nuget:"`, type providers, F# analyzers, Expecto in the Test Explorer, debugging F# tested. Gaps: F# tests from source, F# expressions in Watch, F# → C# references before a build, remote windows |
| M50 | 0.7: fixes and polish from the 0.6 release | built, 2026-10-25 ([m50](checkpoints/m50.md)), with .NET 11 RC3; the 0.6 release's platform-only items moved to M51 (the maintainer's decision); 0.7.1, 2026-10-26, fixed what 0.7.0's validation found from Linux, the rest in M51. Planned 2026-10-24: the maintainer's list after the 0.6.0 release, decided that day (the release's open items, no name of the classic IDE in the current files, dock drop width, CPU, header icons, SEO, Back and Forward, Blazor parameters, sync with the active document, Output text, the Help menu) |
| M51 | 0.8: AI, feedback and OS integration | built, 2026-10-26 ([m51](checkpoints/m51.md)), validated on Windows, Linux (WSL) and macOS. Planned 2026-10-24: external agents across a restart and their model, more AI (inline completions, debugging help, code actions, commit text), Report a Problem through a prefilled GitHub issue, opt-in OS integration on all three OSes |
| M52 | 0.9: All Repositories, large solutions and UI fixes | built, 2026-10-27 ([m52](checkpoints/m52.md)), validated on Windows, Linux (WSL) and macOS. All Repositories in Git Changes (ADR 0085), the freeze with an unreachable feed, a large solution's first analysis about twice as fast (server GC for 20 projects or more), packages another SDK restored repaired by a restore, tree row spacing, auto-hidden tabs and Output's links |
| M53 | 0.10: M52's deferred work | built, 2026-10-28 ([m53](checkpoints/m53.md)). Restores in the solution's folder, without the projects that fail them (the other repository's 41 projects of the maintainer's solution load), a missing assets file restored on open, `dialog_shown` bench events; the build host's server GC and more parallel first passes measured and declined |
| M54 | A managed CoreCLR debugger, phase 1 | done (M54a and M54b at checkpoint), 2026-10-29 ([m54a](checkpoints/m54a.md), [m54b](checkpoints/m54b.md)): the Codalus debugger behind `debug.adapter` (a preview), netcoredbg the default; launches through its launcher, the integrated terminal's on every OS; the parity set and the smoke test's debug steps pass under it on Windows, Linux x64, macOS and Linux arm64. Planned 2026-10-28 (D48, [ADR 0086](adr/0086-a-managed-coreclr-debugger.md)): `codalus-debughost --clr-dap` on dbgshim, opt-in behind `debug.adapter` with netcoredbg the default; launches through `codalus-debughost --launch`, the integrated terminal's too; every debugger suite passes under it on Windows, Linux x64, macOS and Linux arm64. M54a, the adapter; M54b, parity |
| M55 | A managed CoreCLR debugger, phase 2: Apply Code Changes while debugging | done (M55a and M55b at checkpoint), 2026-10-29 ([m55a](checkpoints/m55a.md), [m55b](checkpoints/m55b.md)): under the Codalus debugger edits apply to the program being debugged through Apply Code Changes, Continue and a save: launched, in the terminal or a console window, tests, attached with `DOTNET_MODIFIABLE_ASSEMBLIES`, libraries loaded later, and a Blazor Web App's server in place; rude edits ask to restart; netcoredbg offers the Codalus debugger once. Roslyn's Edit and Continue service in the language host, publicized (`ExternalAccess.HotReload` is internal). Planned 2026-10-29 (D48's phase 2, [ADR 0086](adr/0086-a-managed-coreclr-debugger.md)) |
| M56 | 0.11: Large solutions, performance pass round 3, and CodeLens rows from the first frame | built, 2026-10-30 ([m56](checkpoints/m56.md)), validated on Linux, not yet on Windows and macOS: CodeLens rows kept (empty) from a C# file's first frame, estimated from its text; no reaction to a project's evaluation that walks every project (connection discovery, the Solution Explorer's tree, the toolbar, project contexts), no whole-solution Code Search index nor refresh of hidden editors after each pause in typing, no git status after writes under `obj/`; startup without the single-instance wait, the optional tools' checks and editors for hidden tabs, with the login shell taken while the window loads |
| M57 | 0.11: Document sync off the UI thread, Open Folder listed as you expand, virtualized Git trees | built, 2026-10-31 ([m57](checkpoints/m57.md)), validated on Linux, not yet on Windows and macOS: each JSON-RPC connection writes on its own loop, the editor hands language services a snapshot; the folder view lists each folder when it's expanded, with `node_modules`, `.vs` and `.idea` dimmed; the Git Repository, Commit Details and Compare trees virtualized, nothing read while hidden; a tree item automation peer for the eight trees shown as rows |
| M58 | The Codalus debugger by default, and its gaps closed | M58a and M58b built, 2026-11-11 ([m58a](checkpoints/m58a.md), [m58b](checkpoints/m58b.md)), each validated on Linux before its pull request, on Windows and macOS by the pull request's CI; since 2026-11-12 CI runs a session under the debugger's 32-bit build for Windows (it debugs) and under its x64 build for Apple silicon (it crashed in dbgshim; with a held start it debugs x64 programs of .NET Core 3.1 to .NET 11, see the change log). M58a, with the adapter still opt-in: hit counts, logpoints, filters and dependent breakpoints applied by the debugger; Set Next Statement, Step Into Specific, returned values, frozen threads; `new`, generic methods, object IDs, type proxies and Results View in its evaluator, and lambdas, LINQ and Visual Basic through expressions the language host compiles; the Disassembly, Registers and Memory windows; symbol paths and servers (off until listed); Edit and Continue (the stopped frames go on in the new code); a stop in one of several startup programs pauses the others; Windows PDBs. M58b: `debug.adapter` defaults to `codalus`, with netcoredbg a fallback for one release; the debugger's self-contained bundle copied to Linux targets over SSH, in containers and in WSL, and its display attributes read there; its x64 build for Apple silicon and 32-bit build for .NET Framework as downloaded components; remote windows get the same bundle. Decided 2026-11-11 (D49, [ADR 0094](adr/0094-the-codalus-debugger-by-default.md)) |
| M59 | No telemetry from the tools the IDE runs | done ([m59](checkpoints/m59.md), [ADR 0098](adr/0098-no-telemetry-from-the-tools-the-ide-runs.md), D51): `ToolTelemetry` adds the .NET SDK's, Avalonia's build task's, Microsoft.Testing.Platform's and `dotnet-svcutil`'s opt-outs for every host and tool the IDE starts (here and on a remote server), keeping a value the user set; the repository's scripts and CI set them, and a source scan keeps new process starts on the helper |
| M60 | The IDE's tools for agents, round 2 | done ([m60](checkpoints/m60.md), [m60b](checkpoints/m60b.md), [ADR 0099](adr/0099-the-ides-tools-for-agents-round-2.md), D52): tools for code changes, Hot Reload, profiling, services, packages, migrations, Git and the IDE's commands; progress for long calls, per-folder consent for agents outside the IDE, setups to copy; M60b (2026-11-14): the desktop-app tools (windows with pictures, the control tree, input inside the app; Avalonia, and WPF on Windows; off-screen under Xvfb on Linux) and the headless mode (`codalus mcp --folder`) |
| M61 | Debugging runtime-async code (.NET 11) | done ([m61](checkpoints/m61.md), [m61b](checkpoints/m61b.md), [ADR 0100](adr/0100-debugging-runtime-async-code.md), D53): the spike (`samples/Debugging/Async.slnx`, state-machine and runtime-async builds) found every step across a suspending `await` running the program on; fixed for both kinds: Step Over an `await`, Step Into a state machine, Step Out of a resumed method with its result. Limits reported upstream: Step Out of a resumed runtime-async method without its value, and no async call stack for runtime async; M61b (2026-11-14, [m61b](checkpoints/m61b.md)): the async call stack for state machines (`[Async]` frames out to `Main`, with their locals) |
| M62 | Inline values while debugging | done ([m62](checkpoints/m62.md), [ADR 0101](adr/0101-inline-values-while-debugging.md), D54): the language host answers `textDocument/inlineValue` for C# and Visual Basic, and the editor draws each line's values after it at a stop, for the selected frame, changed values highlighted; `debug.inlineValues`, on by default |
| M63 | Services under the debugger: compose and Aspire | done ([m63](checkpoints/m63.md), [ADR 0102](adr/0102-services-under-the-debugger.md), D55): compose fast mode by default (Debug builds mounted on the `base` stage through the IDE's override in the state folder; reruns and builds restart only changed services); Debug Compose debugs every .NET service in one session; one service restarted, stopped, debugged or detached alone; Apply Code Changes in containers; every Aspire project under the debugger (64 programs), one resource debugged alone. Profiling in containers, Hot Reload without the debugger, Blazor WebAssembly in containers and a smoke step deferred |
| M64 | XAML depth: Hot Reload, refactorings and XAML debugging | done ([m64](checkpoints/m64.md), [m64b](checkpoints/m64b.md), [ADR 0103](adr/0103-xaml-depth.md), D56): rename across C# and XAML both ways (binding paths, `x:Class`, types, `{x:Static}`, handlers, resource keys); Extract Resource, Extract Style and generate from use; failed bindings from the running app in the Error List at their XAML lines; XAML Hot Reload on save through the live agent (Avalonia; WPF on Windows only); XAML breakpoints (element creation, attribute set), Break When Value Changes, break at a failed binding (`debug.breakOnFailedBinding`) and the Live Property Explorer's style explanation built in M64b ([m64b](checkpoints/m64b.md)); binding values while stopped deferred |
| M65 | 1.0: hardening and the 1.0.0 release | planned 2026-11-15 (D57): after the 0.14.0 release, `develop` moves to 1.0.0 under a feature freeze; every open flake and bug fixed, M34 closed for 1.0, the 1.x promise (settings, the command line, user data) written down, netcoredbg kept as a fallback, macOS notarization verified (Windows signing in 1.0.x), one validation pass on every platform, then `release/1.0.0` after five green nightlies in a row |
| M66 | 1.1: performance pass, round 4 | built 2026-11-24 ([m66](checkpoints/m66.md)), validated on Linux, Windows and macOS (CI), with a same-runner A/B on each: every project type's load (no evaluation for the Start drop-down, design-time cache lookups once per batch, parsing while loading, critical events only in design-time builds), code analysis (one bind per project, dependents kept across method-body edits, reference assemblies written after the pass), a C# file's first colors from its syntax, and scaling with solution size and project size in files (Solution Explorer, Find in Files, Task List, Code Search, Test Explorer); round 2 took every deferred item: the Start page as the shell's own (no plugin host at launch), mapped package assemblies, partial and resumable background passes, an incremental Code Search index; sticky scroll's runs and streamed Git history closed with reasons |

New milestones get the next free number and join the phase they belong to, so the numbers stay stable. The phase tables give the order.

**Visual Basic and F# are always the last two milestones** (the maintainer's rule, 2026-10-10). They keep the two highest numbers: a new milestone takes Visual Basic's current number, and Visual Basic and F# each move up by one. The change log records every such renumbering. M24 and M25 are retired: they were Visual Basic and F# until 2026-10-10 and aren't reused.

## Baseline: what the MVP is assumed to deliver

This plan assumed that M7 would end with what the original project brief described. **At the M7 checkpoint, compare this list with what was actually built, and carry any deferred `TODO(issue)` items into the right post-MVP milestone.**

- **Shell** (`Codalus.Shell`, Avalonia 12, Native AOT): docking with persisted layouts, commands, key bindings, the palette and menus, JSON settings with a UI, themes (light, dark, high contrast), status bar, Output window, notifications.
- **Workbench services** (`Codalus.Workbench`) and the platform layer (`Codalus.Platform`: paths, file watching, process launching, shell integration, keys).
- **Language service host** (`codalus-lshost`): Roslyn C# with the M3 feature set (highlighting, completion, navigation, rename, code fixes with preview, formatting, Go To All, Find in Files, analyzers, source generators).
- **Build host**: MSBuild evaluation and builds, solution and project model, file nesting, project edits, `dotnet new` templates, configurations, multi-targeting.
- **Debugging**: a DAP client plus netcoredbg, with the M5 feature list and a documented list of known gaps.
- **Git**: the M6 feature set, using LibGit2Sharp or the git CLI as decided in the M6 ADR.
- **Plugins**: plugin API 0.x (ADR 0003): out-of-process hosts, declarative contributions, tree and Markdown views. The rich-UI ADR (webview or remote UI) is due by M6.
- **Release**: installers for three OSes, local opt-in crash reporting, performance gates in CI, a public repository. M7 delivered packages rather than setup installers (installers are M31), and the repository stayed private until after M32 (D29); it went public on 2026-10-11.

## Principles for post-MVP work

These add to the architecture principles of the original project brief, which live on in the ADRs and in `CLAUDE.md`'s conventions. They don't replace them.

- **Every feature names its process.** Each milestone says where its code runs: shell, an existing host, a new supervised host, or the user's process. A new host starts lazily, never at startup, so the idle-memory budget (ADR 0002, ≤ 250 MB) holds. It is supervised by `SupervisedProcess` and follows the crash-loop policy.
- **Plugin first, where latency allows.** As ADR 0003 says, a new feature is a built-in plugin unless it sits on a latency-critical path. When a feature needs an API that doesn't exist yet, it is added under `Codalus.Plugins.Proposed` first. Built-ins using proposed APIs is how the API gets proved before 1.0 (M22).
- **The shell owns generic UI, providers own data.** Examples: the shell renders Test Explorer, and test controllers supply tests. The shell renders language features, and language services (Roslyn, LSP servers) supply data. This keeps large views virtualized and AOT-clean, and lets third parties plug in.
- **Reuse before writing.** Prefer maintained MIT, Apache-2.0 or BSD components. When a classic IDE feature is backed by something proprietary, say so, and either build an open replacement or record a known gap.
- **Every interactive surface gets a budget.** Each milestone adds harness scenarios, measures VS Code where relevant, and proposes absolute budgets at its checkpoint. Editor surfaces must be at least as good as VS Code (ADR 0002). Rider is no longer a reference (D28): where a milestone below says "compare with Rider", it sets an absolute target instead.
- **Every protocol extension is documented** in `docs/protocol.md` or `docs/plugin-protocol.md` with the `codalus/` prefix. Plugin API changes are listed in the plugin changelog.

### Known proprietary traps

These come up repeatedly in post-MVP areas. They are **off limits** unless a later licence check shows otherwise:

- **vsdbg** and the **C# Dev Kit** (named in the mission).
- **Debugging and diagnostics:** the classic IDE's debugger engines, the classic IDE's profiler and diagnostics hub, IntelliTrace.
- **Code coverage:** `Microsoft.CodeCoverage` and `Microsoft.Testing.Extensions.CodeCoverage`. Verify their licences. Treat them as excluded unless they are OSI-licensed.
- **AI and collaboration:** IntelliCode, the GitHub Copilot language server and Copilot's integrations with the classic IDE, Live Share.
- **Testing:** Microsoft Fakes, IntelliTest (Pex), and the classic IDE's test adapters' proprietary extensions.
- **Remote and cloud debugging:** the classic IDE's remote debugger (msvsmon) and the Snapshot Debugger.
- **UI designers:** the .NET MAUI extension for VS Code and the classic IDE's XAML designer and XAML Hot Reload, and its Windows Forms designer.
- **Windows desktop and .NET Framework:** the classic IDE's WCF Test Client and Service Configuration Editor, and the classic IDE's MSBuild and targets (Build Tools): only ever the user's own install, and only if its licence allows it (M43).
- **The classic IDE's packages:** most `Microsoft.VisualStudio.*` packages, which ship under the classic IDE's licence terms. Check each one. Some, such as `Microsoft.VisualStudio.Threading`, are MIT.
- **Hosted services:** Dev Tunnels and other Microsoft-hosted services. Don't depend on them by default. If one is ever offered, it is an opt-in plugin.

## Foundational decisions to settle early

These decisions get more expensive with every milestone. **Raise them at the M7 checkpoint at the latest.** Some of them (F1 and F4) affect public contracts that become harder to change once the repository is public and plugins exist.

| # | Decision | Why it matters | Recommendation |
|---|---|---|---|
| F1 | **Document identity: file paths or URIs.** The M0–M3 protocols identify documents by file path. | Remote development (M21), decompiled and Source Link documents (M12), Git revisions in diff views (M13), virtual and generated documents (Razor, M16), and untitled buffers all need non-file documents. LSP uses URIs. | Switch every shell↔host and plugin contract to URIs (`file:`, `untitled:`, `codalus-decompiled:`, `codalus-git:`, `codalus-remote:`) before the plugin API reaches 1.0, ideally before going public. Keep path helpers in the SDK. |
| F2 | **Virtual file system.** `Codalus.Platform` has a file watcher, but there is no file-system abstraction. | The same features as F1. Without this, remote development becomes a rewrite. | Add `IFileSystemProvider`, chosen by URI scheme, in `Codalus.Platform`. Route every editor, Solution Explorer and search read through it. |
| F3 | **Rich plugin UI.** ADR 0003 requires a webview or remote-UI ADR by M6. | NuGet UI (if built as a plugin), test result details, profiler views, the previewer, and third-party tools. | Follow the M6 ADR. This plan assumes some rich surface exists by M9. If it doesn't, those UIs are built into the shell and move later. |
| F4 | **Node.js policy.** | The best open web language servers (HTML, CSS, JSON, TypeScript) and debuggers (`vscode-js-debug`, which also bridges Blazor WebAssembly debugging) run on Node. So do the Dockerfile language server and the Dev Containers CLI. | Download a pinned, checksum-verified Node runtime on demand, the first time a feature needs it. Don't bundle it, and don't require a user install. This needs an ADR (D3). |
| F5 | **Language host topology.** | VB, F#, Razor and LSP servers need a home. | Roslyn C# and VB share `codalus-lshost`. Razor is cohosted in the same Roslyn host. F# runs in its own process (FsAutoComplete or our own FCS host). Everything else goes through the generic LSP bridge (M11). |
| F6 | **Workspace trust.** | Opening a solution runs MSBuild evaluation, analyzers and source generators, all of which can run arbitrary code. Plugins and tasks add more. That matters once the repository is public. | Add a "restricted mode" for untrusted folders before or with the public release. It parses but doesn't evaluate, build or load analyzers, generators or workspace plugins until the user trusts the folder. Raise this at the M7 checkpoint (D4). |
| F7 | **Per-solution state.** | Breakpoints, open documents, layouts, test playlists, profiles and caches need a home. | `.codalus/` next to the solution (git-ignored, like `.vs/`) for state the user may want to inspect or share. User-local caches go in the platform data directory, keyed by a solution hash. |

All seven are settled:
- F1–F4 and F6 are D1–D4 in the [decision register](#decision-register).
- F5 and F7 are as built:
  - F5: Razor is cohosted in the C# host, F# runs on FsAutoComplete (D10), and the LSP bridge serves the rest.
  - F7 ([ADR 0070](adr/0070-per-solution-state.md), the maintainer's decision of 2026-10-16): `.codalus/` sits next to the solution. Shared files (`settings.json`, `tasks.json`, `launch.json`, `playlists/`) sit directly in it. Per-user state sits in `.codalus/state/<solution file name>/` (`folder/` in folder mode): the session (documents, breakpoints, Watch, startup projects, the configuration and platform, Solution Explorer's expansion, the Error List's filters, the Test Explorer's grouping), bookmarks and unloaded projects. The state folder ignores itself in Git through its own `.gitignore` with `*`. When the solution's folder can't be written, the state falls back to the user's state folder. User-local caches stay in the platform data directory or in `obj/`.

## Phase overview

| Phase | Milestones | Theme |
|---|---|---|
| 1. Daily driver | M8, M9, M10 | What a C# developer misses most on day one after the MVP: tests, packages, a terminal. |
| 2. Language platform | M11 | Pluggable languages (LSP bridge, grammars) and editing for the non-C# files every .NET repository has. |
| 3. Depth | M12, M29, M13, M14, M26, M54, M55, M61, M62 | Bringing the editor, Git, the debugger and the build and project tooling from "MVP" to the classic IDE's class, and the look and feel from VS Code's to the classic IDE's (M29). |
| 4. Platform and release | M30, M31, M32, M33, M59 | The newest .NET (11, then each new release), automated nightly and stable releases with setup installers, self-update, and proof that .NET Core 2.0 to .NET 10 projects work. |
| 5. Web, data and cloud-native | M15, M16, M27, M17, M63 | ASP.NET Core, Blazor, Hot Reload, EF Core and databases, containers, Aspire, publishing. |
| 6. Diagnostics | M18 | Profiling, counters, memory analysis, dumps, benchmarks. |
| 7. UI frameworks | M19, M64 | Avalonia XAML with a live previewer. |
| 8. Remote | M21 | SSH, WSL, Dev Containers. |
| 9. Ecosystem | M22, M23, M28, M60 | Plugin API 1.0, marketplace, profiles, sync, localization, and AI assistance (opt-in, with any provider). |
| 10. Mobile | M20 | .NET MAUI for Android, iOS and Mac Catalyst. |
| Windows desktop | M42, M40, M41, M44, M43 | WinForms, WPF, WCF, .NET Framework and MAUI's Windows target, on Windows (D31, 2026-10-16); the other OSes are decided later. |
| 11. Polish | M34, M39, M37, M38, M45, M46, M47, M50, M51, M65 | Every panel, window and feature brought to one finished standard; a setup that installs what's missing (M37); a start window (M38); four theme families (M45) and a first-run setup that offers them (M46); the hardening before 1.0 (M65). |
| 12. Visual Basic and F# | M35, M36 | Rich editing for the mission's other .NET languages, on top of the language platform. Always last. |

Phase 4 was added on 2026-10-10, after M15, M16a and M16b (phase 5) were built. After M30a, the maintainer moved M16c ahead of the rest of phase 4 (M31–M33).

**Why this order.**
- Tests, NuGet and a terminal are what stop people from using the IDE every day.
- The language platform (M11) comes early, because it proves the "pluggable language services" requirement and every later language and file type builds on it.
- Platform and release (phase 4) came next, by the maintainer's choice:
  - .NET 11 (M30) goes first, so that Codalus is ready when .NET 11 is released.
  - Automated releases (M31) and self-update (M32) come before the repository goes public, so that the first public users get installers and updates.
  - The older-.NET validation (M33) builds on M30's hosts, which must start with any SDK.
- Web development is the biggest .NET workload. It comes after depth work because Hot Reload and Blazor debugging build on M12 and M14. Data tooling (M27) sits with it, because EF Core and a database are part of most web apps.
- AI assistance (M28) is a headline feature of the classic IDE (2026). D7 settles it as opt-in, with any provider. It goes after the plugin API freeze (M22), because it should be built on public provider APIs.
- .NET MAUI (M20) comes after everything except polish, VB and F#, by the maintainer's choice (D6). It builds on the XAML engine (M19), and the polish pass then covers its panels too.
- Remote development comes late because it touches every host. F1 and F2 make sure it doesn't need a rewrite.
- UI polish (M34) comes after every other milestone except VB and F#, so that one pass covers all the UI, MAUI's included. Until then, each milestone reviews its own panels against M34's checklist. The maintainer pulled M34a–e forward on 2026-10-12 and 2026-10-13; only M34's final pass stays last.
- VB and F# come last, after everything else, and stay last when milestones are added. Solutions with VB and F# projects already load, build and run from the MVP, and the C# depth, web and tooling work serves more users first. M11 keeps them cheap whenever they are picked up.

### Dependency graph

```mermaid
graph LR
  MVP[M7 MVP release] --> M8 & M9 & M10 & M11 & M12 & M13 & M14 & M26
  F1[F1/F2 URIs + VFS] --> M12 & M13 & M16 & M21
  M9 --> M26
  M11 --> M27
  M15 --> M27
  M22 -.-> M28
  M11 --> M28
  F3[F3 rich plugin UI] -.-> M9 & M18 & M22
  F4[F4 Node policy] --> M16
  M8 --> M12
  M9 --> M11
  M9 --> M17
  M10 --> M36
  M10 --> M21
  M11 --> M16 & M19 & M22 & M35 & M36
  M30 --> M33
  M31 --> M32
  M32 -.-> M21 & M22
  M29 --> M34
  M12 --> M14
  M14 --> M15
  M15 --> M16 & M17
  M14 --> M17
  M14 --> M20
  M19 --> M20
  M17 --> M21
  M19 --> M40
  M40 --> M41 & M43 & M44
  M15 --> M42
  M33 --> M43
  M20 --> M43 & M44
  M21 -.-> M40 & M41 & M43 & M44
  M8 & M11 & M14 --> M22
  M29 & M34 --> M45
  M45 & M37 & M38 --> M46
  M12 & M29 --> M47
  M14 & M43 --> M54
  M54 & M15 & M16 --> M55
  M58 --> M61 & M62
  M17 & M18 & M55 & M58 --> M63
  M19 & M40 & M58 --> M64
  M62 -.-> M64
  M48 --> M60
  M19 & M18 -.-> M60
```

A dashed edge means "better with", not "blocked by".

---

## Phase 1: Daily driver

### M8 — Testing: Test Explorer and code coverage

**Status.** Built as M8a and M8b ([m8a.md](checkpoints/m8a.md), [m8b.md](checkpoints/m8b.md)). Deferred, each with a `TODO(issue)` in the checkpoint notes: the HTML coverage report (ReportGenerator), coverage in the Solution Explorer, CodeLens test entries (M12), Rider comparison numbers, and test hosts the IDE doesn't start itself.

**Goal.** Discover, run, debug and analyse tests across the solution, with coverage shown in the editor. This should be at least as capable as Rider's unit-test runner for the mainstream frameworks.

**Depends on.** M4 (builds), M5 (debugging). A split into **M8a** (Test Explorer) and **M8b** (coverage) is allowed.

**Scope.**
- **Frameworks:**
  - xUnit v2 and v3, NUnit 3 and 4, MSTest 3 and later.
  - Both test platforms: VSTest, and Microsoft.Testing.Platform (MTP) for projects that opt into it.
  - TUnit (MTP only), if its licence checks out.
  - F# frameworks (Expecto) are added in M36.
- **Discovery:**
  - **Source-based** discovery from Roslyn gives a tree immediately after the solution opens, before any build. It finds methods with known test attributes.
  - **Runner-based** discovery runs after a build and is authoritative: data rows, theories, dynamic tests.
  - The two are merged by fully qualified name and source location.
- **Test Explorer tool window:**
  - A virtualized hierarchy: project, namespace, class, method, data row.
  - Grouping by project, namespace, class, trait, outcome or duration.
  - A filter syntax: free text, `trait:`, `outcome:`, `project:`.
  - Run all, failed, selected or not-run tests. Repeat the last run. Cancel.
  - Playlists, saved as JSON under `.codalus/`. The classic IDE's `.playlist` files can be imported.
- **Results:**
  - outcome, duration, message, stack trace with clickable frames, stdout and stderr, attachments
  - the history of the last N runs per test
  - export to TRX and import TRX files (for example from CI), shown in the same views
  - snapshot-testing support: Codalus can be registered as the diff tool for Verify and similar libraries, through the `codalus diff` command line (see [Release, updates and the command line](#release-updates-and-the-command-line))
- **Create Unit Tests:** a command on a method or type that generates a test stub in a chosen (or new) test project for the chosen framework, like the classic IDE's command.
- **Remote test environments** (running tests in WSL, a container or over SSH, like the classic IDE's `testenvironments.json`) come with M21.
- **Editor integration:** run, debug and status glyphs in the gutter. CodeLens entries ("Run | Debug | ✓ 12 ms") come once CodeLens lands in M12. Failed tests can be navigated to with F8-style "next failure" commands.
- **Debugging tests:**
  - **VSTest:** the IDE launches the test host itself through the translation layer's custom-launcher API, under netcoredbg.
  - **MTP:** the test application runs under the debugger with a filter by test UID.
- **Settings:**
  - the `.runsettings` selection and MTP `testconfig.json`
  - the target framework for multi-targeted test projects, the architecture, environment variables, parallelism
  - an option to run affected tests after a build
- **Coverage (M8b):**
  - **Coverlet:** the VSTest collector, and Coverlet's MTP integration if it is available. Otherwise `coverlet.console`.
  - **Coverage Results window:** a tree by assembly, namespace, class and method, with line and branch percentages.
  - **Editor:** covered, partially covered and uncovered gutter colouring.
  - **Results:** merged across test projects, exported as Cobertura, and optionally turned into an HTML report.

**Out of scope.** Live Unit Testing (see [candidates](#unscheduled-candidates)) and test impact analysis.

**Architecture.**
- **Shell:** owns the Test Explorer view, the gutter glyphs, the result details view and the coverage overlay (generic, AOT-clean, virtualized).
- **New plugin API (proposed):** a **test controller** API, modelled on VS Code's `TestController`, to report items, run requests, results and output. Test providers are plugins.
- **Built-in plugin `Codalus.Plugins.DotNetTest`:**
  - implements the controller with the VSTest translation layer and an MTP client
  - runs in a **dedicated** plugin host, because it can be heavy
  - gets two other new plugin APIs (proposed): `IBuild` to request builds, and `IDebug` to start a debug session with a launch configuration
- **`codalus-lshost`:** adds `codalus/testCandidates` for source-based discovery: test methods per document, with ranges. The shell forwards the results to the controller.
- **Coverage:** runs inside the test plugin. Line data is pushed to the shell as a decoration layer, keyed by document URI.

**Dependencies.**
- `Microsoft.TestPlatform.TranslationLayer` (MIT)
- An MTP server-mode client. MTP (`microsoft/testfx`) is MIT. Implement against its documented JSON-RPC protocol, and reference packages only where needed.
- `coverlet.collector` and `coverlet.console` (MIT)
- ReportGenerator (Apache-2.0, optional)

**Decisions needed.** None beyond the standing ones. The ADR covers the VSTest/MTP split.

**ADRs.** "Test platform integration" (process model, controller API, VSTest vs MTP, debugging tests). "Code coverage engine".

**Fixtures and tests.**
- `samples/Testing/`:
  - xUnit v2, xUnit v3 (MTP), NUnit, MSTest in both VSTest and MTP modes
  - theories and data rows, a multi-targeted test project
  - failing, skipped, hanging (for cancellation) and output-writing tests
- A `FixtureGen` target that generates 5,000 tests across 20 projects.
- Integration tests drive the plugin against the fixtures. A headless UI test checks tree population and filtering.

**Budgets to propose** (measure Rider first):
- Source-based tree for Solution50 plus the 5k-test fixture: ≤ 1 s after the solution tree appears.
- Discovery after a build: compare with Rider.
- Filtering 10k nodes: no frame > 50 ms.
- Run → first result shown: compare with Rider.

**Risks.**
- Different VSTest and MTP behaviour across framework versions.
- Timing of the test-host debug launch.
- Stability of the MTP server protocol across .NET SDK versions.
- Coverlet's support for MTP.

**Exit criteria.** All four frameworks discover, run, debug and report on three OSes. Coverage is shown in the editor for the fixtures. The controller API is documented as proposed.

### M9 — Packages and project management

**Goal.** The NuGet Package Manager, project properties, and the solution-management dialogs the classic IDE's users rely on. No more hand-editing XML for routine work.

**Depends on.** M2 (project system), M4 (build/restore). F3 is helpful but not required.

**Scope.**
- **NuGet Package Manager**, at project and solution level:
  - Browse, Installed, Updates and Consolidate tabs.
  - Search across all sources from the effective `NuGet.Config`. Prerelease toggle and version picker.
  - Package details: dependencies per TFM, licence, README rendered as Markdown, links, download counts.
  - Badges for vulnerabilities, deprecation and the alternative package.
  - Licence acceptance for packages that require it.
  - Transitive packages view with "why is this here".
  - Restore progress and errors.
- **Central Package Management:**
  - edits `Directory.Packages.props`
  - understands `VersionOverride`, `GlobalPackageReference` and package source mapping
- **Package sources UI:** add, remove, enable and order sources, and map package patterns to sources.
- **Credential providers:** use the NuGet cross-platform credential-provider protocol, and invoke installed providers such as the Azure Artifacts provider. Don't bundle them.
- **Project properties UI.** Each page shows evaluated values, where a value comes from (the project file, `Directory.Build.props` or the SDK default), and its conditions. It writes the minimal change.
  - **Application:** TFMs, output type, assembly name, root namespace, nullable, implicit usings, language version.
  - **Build:** defines, warnings as errors, `NoWarn`, platform target, optimisation, debug symbols, deterministic builds.
  - **Package:** pack metadata, icon, README, licence expression, symbols.
  - **Code analysis:** `AnalysisLevel`, `EnforceCodeStyleInBuild`, analyzer packages.
  - **Signing:** strong naming.
  - **Debug:** a launch profile editor for `launchSettings.json` (command name, arguments, environment, working directory, application URL, launch browser).
- **References:**
  - add project and assembly references, with a filter
  - analyzer references
  - shared projects (`.projitems` imports), as display and edit only, at low priority
- **Solution management:**
  - Configuration Manager: solution-to-project configuration and platform mapping, written to `.sln` and `.slnx`.
  - Project build dependencies and build order.
  - Load and unload projects. Solution filters (`.slnf`): open, create and save.
  - `global.json` SDK selection, and status of installed SDKs and workloads.
- **Pack:** a `dotnet pack` command with output navigation.
- **Local .NET tools:** view and edit the `.config/dotnet-tools.json` manifest, install and update tools, and restore them. Global tools are listed too.
- **Package Manager Console:** the classic IDE's PowerShell console isn't reproduced. Its main uses are covered elsewhere: package commands by this UI, EF Core commands by M27, and `dotnet` commands in the integrated terminal (M10).

Build-level and file-level project features (the Properties window, Show All Files, batch build, the binlog viewer, custom tools) are in M26.

**Architecture.**
- **Build host:**
  - `codalus/packages/*`: search, metadata, install, update, uninstall and consolidate. Built on NuGet.Protocol. Edits go through MSBuild's `ProjectRootElement`, followed by a restore.
  - `codalus/projectProperties/*`: read evaluated and unevaluated values with provenance, and write them with a condition scope.
  - All network access happens here. It is cancellable, uses the system proxy, supports an offline mode, and caches results.
- **UI:**
  - **NuGet manager:** if F3 delivered a rich plugin surface, the UI is a built-in plugin and the first real consumer of that surface. Otherwise it is a built-in shell view.
  - **Property pages:** built into the shell and generated from a page schema, so F# and VB pages reuse the same machinery.
- **Edits must match the CLI.** The resulting file content must match what `dotnet add package` and `dotnet remove package` would produce. Tests compare the two.

**Dependencies.** NuGet.Protocol, NuGet.Configuration, NuGet.Versioning and NuGet.Packaging (Apache-2.0). Reuse the Markdown renderer chosen in M1.

**ADRs.** "Package management architecture", covering the NuGet API surface used, CPM, credentials and offline mode. "Project property pages schema".

**Fixtures and tests.**
- `samples/Packages/`: plain PackageReference, CPM, multi-targeted, and package source mapping.
- A local file feed generated by `FixtureGen`, with packages that need licence acceptance, prerelease packages and deprecated packages.
- An in-process mock NuGet V3 server (Kestrel) in tests, for search and vulnerability data.
- Golden-file tests that check project file edits preserve formatting.

**Budgets to propose.**
- Browse, first page rendered after the response arrives: ≤ 200 ms.
- Install → restored and IntelliSense updated: ≤ restore time + 2 s.
- Property pages open: ≤ 300 ms.

**Risks.**
- Preserving formatting and comments in project files.
- CPM edge cases.
- Credential providers on macOS and Linux.
- Large `Directory.Build.props` hierarchies make provenance hard to show clearly.

### M10 — Integrated terminal and interactive windows

**Goal.** A fast, accessible integrated terminal, and a C# Interactive window.

**Depends on.** M1 (shell), M3 (the editor control, its automation peer and themes). M9 is optional (`#r "nuget:"`).

**Scope.**
- **Terminal tool window:**
  - Several instances and splits.
  - Profiles: pwsh, bash, zsh, fish and cmd, plus a "dotnet developer" profile with the SDK environment.
  - The working directory defaults to the solution directory.
- **Shell integration:**
  - cwd tracking (OSC 7) and command marks (OSC 133)
  - clickable paths with `file:line:col` that open in the editor
  - clickable URLs
- **Emulation:** xterm-compatible.
  - true colour, wide and emoji characters, combining marks
  - alternate screen (vim and htop work), mouse reporting, bracketed paste
  - IME, resizing, configurable scrollback, find
- **Theme and fonts:**
  - IDE theme colours, including high contrast
  - font settings
  - configurable key passthrough: which shortcuts go to the terminal and which go to the IDE
- **Accessibility:** a screen-reader mode that exposes the buffer through the same UIA/AX text-pattern peer the editor got in M3.
- **Run in terminal:** console apps run with "Run without debugging" can use the integrated terminal for stdin and stdout, controlled by a setting (the external console is the alternative). The same option exists for debugging, through a netcoredbg console redirect.
- **C# Interactive:**
  - A REPL on Roslyn scripting, with its own editor input (highlighting, completion and signature help served by `codalus-lshost` as script documents) and a history.
  - Supports `#r` and `#load`. `#r "nuget:"` uses the M9 package service.
  - "Initialize Interactive with Project" and "Send selection to Interactive".

**Architecture.**
- **PTY:** lives in `Codalus.Platform`, using ConPTY on Windows and `openpty` with `posix_spawn` on Unix through P/Invoke (never `forkpty`: managed code must not run in a forked child; ADR 0014). This is AOT-safe and needs no extra host.
  - **Justification to record:** terminal I/O is latency-critical but light, and child processes are already isolated from the shell.
  - If the ADR concludes that PTY handling must leave the shell (for example for crash isolation), it becomes `codalus-ptyhost`.
- **VT engine and renderer:** a VT parser and screen model, plus a custom Avalonia control that renders glyph runs with dirty-row invalidation and a glyph cache.
- **REPL host:** a new `codalus-replhost`, out of process. It runs user code, which must never run in the shell or the language host. It is supervised, so a crash or `Environment.Exit` in a script only restarts the REPL.

**Dependencies (candidates for the ADR).**
- XtermSharp (MIT): VT engine. Check its maintenance and AOT compatibility.
- `vs-pty.net` (MIT): PTY. Check its AOT compatibility, or write our own P/Invoke.
- `Microsoft.CodeAnalysis.CSharp.Scripting` (MIT).

**ADRs.** "Terminal emulator: engine, renderer, PTY placement". "Interactive (REPL) host".

**Fixtures and tests.** Recorded VT streams (`ls --color`, vim, htop, a progress bar, `dotnet build`) are replayed into the engine and compared with screen snapshots. PTY integration tests run on all three OSes. REPL tests cover crash and restart.

**Budgets to propose** (compare with VS Code's terminal and Windows Terminal):
- Keystroke echo → displayed frame: p99 within the editor typing budget.
- `cat` of a 1M-line file: no frame > 50 ms, and throughput comparable to VS Code.
- Memory per terminal with 10k scrollback lines: ≤ 30 MB.

**Risks.**
- ConPTY differences between Windows versions. The supported floor is Windows 11 (D26).
- The macOS login-shell environment.
- IME in a custom-drawn control.
- Screen-reader support for a live buffer.

---

## Phase 2: Language platform

### M11 — Language platform: LSP bridge, grammars and file-type editing

**Goal.** Make "a language" a pluggable unit, as the mission requires for F# and VB. Give first-class editing to the non-C# files every .NET repository has.

**Status.** Built ([m11.md](checkpoints/m11.md), [ADR 0016](adr/0016-language-platform.md)). Deviations: LSP types stay narrowed and source-generated, with a normalizer instead of a `metaModel.json` generator; JSON, XML, MSBuild and YAML services run in a new `codalus-markuphost`, which asks the build host for evaluated MSBuild values through the shell; JSON Schema validation is our own subset (JsonSchema.Net is no longer OSI-licensed). Deferred, each with a `TODO(issue)` in the checkpoint: XSD validation, the `.resx` editor, YAML completion, package completion in MSBuild, Go to Definition across imports, inlay hints, hierarchies, pull diagnostics, selection ranges, linked editing, CodeLens and document symbols for non-C# languages, snippet tab stops, several servers per language, and the PowerShell Editor Services sample (a smaller `.todo` sample with its own server proves the same path).

**Depends on.** M3 (the language-service abstraction), M9 (package and property data for MSBuild editing). F1 strongly recommended.

**Scope.**
- **Language registry.** Plugins contribute these through `contributes.languages`, `contributes.grammars` and `contributes.languageConfigurations`:
  - language ids, extensions, file names and first-line patterns
  - TextMate grammars
  - language configuration: comments, brackets, auto-closing pairs, indentation rules, word pattern, folding markers
- **Generic LSP bridge.** A plugin declares a language server (`contributes.languageServers`: command, arguments, transport, activation, initialization options, settings section). The shell supervises it and maps LSP 3.17 onto the same UI C# uses:
  - completion, hover, signature help
  - definition, declaration, implementation, references, rename
  - code actions, formatting (document, range and on-type)
  - semantic tokens, inlay hints, call and type hierarchy
  - push and pull diagnostics
  - document and workspace symbols (which feed Go To All)
  - folding, selection ranges, linked editing, CodeLens
- **Built-in file types:**
  - **MSBuild** (`.csproj`, `.fsproj`, `.vbproj`, `.props`, `.targets`, `Directory.Packages.props`):
    - Completion for elements, properties, items, metadata and well-known targets. Value completion for TFMs, RIDs, package ids and versions (from M9), and enums.
    - Hover shows the **evaluated value and its origin** from the build host.
    - Go to definition across imports.
    - Diagnostics for unknown items and invalid values.
    - This is a strength no other cross-platform editor has, because we own the evaluation.
  - **JSON with schemas:**
    - `global.json`, `launchSettings.json`, `appsettings*.json`, `.config/dotnet-tools.json`, `codalus-plugin.json`
    - `testconfig.json` and `runtimeconfig.template.json`
    - any file mapped through the SchemaStore catalogue (cached, with an offline fallback)
  - **XML with XSD validation:** `.runsettings`, `nuget.config`, `.slnx`, `.resx`, `.xsd` and `.xml`.
  - **`.editorconfig`:** key and value completion from Roslyn's option metadata, plus hover documentation.
  - **`.resx` editor:** a grid editor for string resources (name, value, comment), with an "open as XML" toggle. Image and file resources can be viewed and replaced. It also generates the strongly typed resource class, which the classic IDE does with its `ResXFileCodeGenerator` custom tool. Use the SDK's own strongly-typed resource generation where the project allows it, and the M26 custom-tool mechanism otherwise. A multi-language view shows the neutral and localized `.resx` files side by side, with missing translations highlighted. The WinForms resource designer is a non-goal.
  - **YAML with schemas:** GitHub Actions and Azure Pipelines.
  - **Markdown** with a live preview.
- **Language-agnostic features:**
  - word-based completion as a fallback
  - indentation folding, bracket matching
  - encoding and BOM detection, binary-file detection
- **Other languages.** the classic IDE's other workloads (Python, Node.js, C++, PowerShell, Bicep and so on) aren't first-party goals. The bridge makes each of them a plugin over an existing open-source language server. Only the web languages (M16) and SQL (M27) are built in.
- **Samples:** a sample plugin that contributes a grammar plus an LSP server (for example PowerShell Editor Services, MIT) as an end-to-end proof, shipped under `samples/plugins/`.

**Architecture.**
- **New library `Codalus.LanguageServices.Lsp`:** LSP types are **source-generated from the LSP `metaModel.json`** (MIT, from `vscode-languageserver-node`), which keeps them AOT-safe. It also holds the client and the adapter to the shell's language-service abstraction.
- **LSP servers:** supervised child processes of the shell. They are declared by manifests, so no plugin code is loaded to start a server.
- **TextMate tokenization:** runs off the UI thread, viewport first, like semantic tokens.
- **MSBuild language service:** lives in the **build host**, next to the evaluator. JSON, XML and YAML services run in a small `codalus-markuphost`, or in the plugin host. The ADR decides.

**Dependencies.**
- TextMateSharp (MIT; AvaloniaEdit already integrates it).
- TextMate grammars: check each one. Most of VS Code's are MIT.
- JsonSchema.Net or NJsonSchema (MIT).
- YamlDotNet (MIT).
- Markdig (BSD-2-Clause), if it isn't adopted earlier.

**ADRs.** "Language service abstraction v1 and the LSP bridge" (feature mapping, multi-server per language, ordering and merging). "MSBuild language service". "Schema-based editing".

**Fixtures and tests.**
- A **conformance test LSP server** in `tests/`, with a scripted subset per feature, for the bridge tests.
- MSBuild editing tests against `samples/Solution50` and CPM fixtures.
- Grammar tokenization snapshot tests.

**Budgets.** Typing budget 2 must hold in every file type, since tokenization and LSP calls are async. Opening a 100k-line XML or JSON file must meet budget 3a.

**Risks.**
- LSP servers that only work well in VS Code (custom client capabilities).
- Grammar licences.
- Merging results from several providers (for example C# plus a plugin's CodeLens).

---

## Phase 3: Depth

### M12 — Editor and code-navigation depth

**Goal.** Close the gap between the MVP editor and the classic IDE or Rider for daily C# work. This milestone is large. **Plan it as M12a** (navigation and inline information) **and M12b** (editing, refactoring UI and analysis).

**Status.** M12a built ([m12a.md](checkpoints/m12a.md), [ADR 0017](adr/0017-navigation-and-inline-information.md)). Deviations: CodeLens shows at the end of the declaration's line (AvaloniaEdit has no variable line heights). Deferred, each with a `TODO(issue)` in the checkpoint: members and generated sources in Solution Explorer, Class View and the Object Browser, symbol servers, Git and test CodeLens, and the persistent Go To All index. M12b built ([m12b.md](checkpoints/m12b.md), [ADR 0018](adr/0018-editing-refactoring-ui-and-analysis.md)), with its own deferred list in the checkpoint.

**Depends on.** M3, M8 (test CodeLens), M6 (Git CodeLens), F1 (decompiled and Source Link documents).

**Scope, M12a (navigation and inline information).**
- **Navigation:**
  - Peek Definition, Go to Base and Go to Derived, Call Hierarchy, Type Hierarchy
  - a navigation bar (project, type and member drop-downs), breadcrumbs, Document Outline
  - navigation history, if it wasn't finished in M3, plus go to the last edit location
  - **Code Definition window:** a tool window that follows the caret and shows the definition of the symbol under it
  - **Find All References depth:** grouping (project, definition, path), read and write classification, filters, and kept result sets
  - **Solution Explorer members:** expand a file node to see its types and members, as the classic IDE does
  - **Generated sources:** files produced by source generators are listed under each analyzer in Solution Explorer and open as read-only documents
  - **F1 help:** opens the API documentation page for the symbol under the caret (learn.microsoft.com for framework types, the package's project URL otherwise)
- **Metadata navigation:**
  - Go to definition on a library symbol opens **Source Link** sources, or embedded sources from the PDB, when they are available.
  - Otherwise it opens **decompiled C#** (ICSharpCode.Decompiler).
  - Symbol servers (the Microsoft and NuGet symbol servers) are an opt-in setting, because they make network calls.
- **Class View and Object Browser:** browse the solution's types and the referenced assemblies, with search.
- **Inline information:**
  - **CodeLens:** reference counts, implementations, tests (M8), and Git authors and changes (M6). Computed lazily, for the viewport only, off the UI thread.
  - inlay hints for parameters and types
  - sticky scroll, structure guides, bracket-pair colourization, reference highlighting
  - an **inheritance margin**: gutter glyphs for implemented, implementing, overridden and overriding members, with navigation
  - **inline diagnostics**: messages shown at the end of the line, as an option
  - **scroll-bar annotations** (the classic IDE's "map mode"): changes, errors and warnings, breakpoints, bookmarks, find results and the caret
  - **embedded languages:** Roslyn's highlighting, completion and diagnostics for regular expressions, JSON and date-format strings inside string literals (`StringSyntax`)
  - a document health indicator (error and warning counts for the file, with navigation)

**Scope, M12b (editing, refactoring UI and analysis).**
- **Snippets:**
  - our JSON format, and import of the classic IDE's `.snippet` XML
  - Insert Snippet and Surround With
  - snippets as completion items
  - snippet contributions from plugins
  - a Code Snippets Manager (browse, import, edit, per language)
- **Editing:**
  - paste with automatic usings, smart paste
  - duplicate line, move line, box selection (if it wasn't done in M3)
  - expand and shrink selection (Roslyn selection ranges)
  - format on save, paste and type
  - XML doc comment generation
  - a clipboard ring (paste from the last N copies)
  - Paste JSON as classes and Paste XML as classes
  - per-language text editor options for what `.editorconfig` doesn't cover: word wrap, whitespace display, column guides, line numbers, font ligatures, zoom per editor
- **Safety:**
  - **AutoRecover / hot exit:** dirty buffers are saved to a backup location periodically, and restored after a crash or when the IDE closes with unsaved changes (if it wasn't done in M3)
  - **local history:** a timeline of saved versions of each file, kept independently of Git, with diff and restore (a Rider feature that the classic IDE lacks, cheap given the M6 diff viewer)
- **Tabs and windows:**
  - pinned tabs, vertical tabs, tab colouring by project or file type
  - "close all but this", "close all to the right"
  - the Ctrl+Tab window switcher (most-recently-used documents and tool windows)
  - documents floating on other monitors (Dock supports floating windows)
- **Refactorings that need UI.** Roslyn's "options services" need dialogs:
  - Change Signature, Extract Interface, Extract Class, Pull Members Up, Move Type and Move Static Members
  - Generate Overrides, Generate Equals/GetHashCode and Generate Constructor (member pickers)
  - Encapsulate Field, Introduce Parameter
  - **Protocol:** a generic `codalus/codeAction/resolveOptions`. The host returns an options schema, the shell renders a generic, accessible dialog, and the host applies the result with the usual diff preview.
- **Code Cleanup:** profiles (sets of fixers, as in `dotnet format`), run on demand or on save.
- **Analysis configuration:**
  - "Configure severity" writes to `.editorconfig` or `.globalconfig`.
  - An EditorConfig settings UI, generated from Roslyn's option metadata.
  - Suppressions: in source, in a suppression file, or in `.editorconfig`.
- **Error List depth:**
  - grouping and filtering by project, document, severity, code, and build vs live diagnostics
  - full-solution analysis scope: open documents, the current project, or the whole solution
- **Task List:** the `TODO`, `HACK` and `UNDONE` tokens, which can be configured.
- **Code Metrics:**
  - maintainability index, cyclomatic complexity, depth of inheritance, class coupling, lines of code
  - per project, type and member
- **Other:**
  - bookmarks, with names and folders
  - a compare-any-two-files command (reuses the M6 diff viewer)
  - encoding and line-ending UI
  - a hex viewer for binaries, and an image viewer (PNG, JPEG, GIF, SVG, ICO) with zoom
- **Spell checking** in comments and strings (D9: the en-US dictionary from SCOWL is bundled, and other languages download on demand).
- **Roslyn component authoring**, for people who write analyzers and source generators:
  - a **Syntax Visualizer** tool window: syntax tree, tokens, trivia and the `IOperation` tree for the caret position, plus semantic information (symbol, type, converted type)
  - templates for analyzer, code fix and source generator projects
  - debugging a generator or analyzer by running the compiler under the debugger (the classic IDE's `DebugRoslynComponent` launch profile) is in M14

**Architecture.**
- Mostly `codalus-lshost` (Roslyn) and the shell.
- Decompilation and Source Link resolution run in `codalus-lshost` and produce `codalus-decompiled:` and `codalus-sourcelink:` documents (F1).
- **Go To All index:** a persisted cache for fast reopen. Investigate Roslyn's own persistent storage before writing our own.

**Dependencies.**
- ICSharpCode.Decompiler (MIT).
- Microsoft.SymbolStore (MIT, `dotnet/symstore`).
- The Code Metrics implementation from `roslyn-analyzers` (MIT; verify which package exposes it).
- Spell checking: WeCantSpell.Hunspell (verify the licence), with dictionaries per D9.

**ADRs.** "Rich refactoring UI over the language protocol". "Metadata navigation: decompilation, Source Link, symbol servers". "Persistent index storage".

**Budgets to propose.**
- CodeLens and inlay hints must not regress budget 2.
- Inlay hints for the viewport: ≤ 100 ms.
- Decompiling a type: ≤ 1 s.
- First level of the call hierarchy on Solution50: compare with Rider.

### M29 — Classic IDE look and feel

**Goal.** Make the shell look and work like the classic IDE rather than VS Code: a classic IDE user should feel at home without relearning the layout, the toolbars, the colors or the keyboard. The maintainer asked for this on 2026-10-10. It goes right after M12b, because every later milestone adds UI that should be built in the new style.

**Depends on.** M1 (shell, themes, keybindings), M12 (the editor chrome it restyles).

**Scope.**
- **Themes:** the classic IDE's Blue, Dark and Light themes as the defaults (High Contrast stays), with the classic IDE's chrome colors: title bar, menus, toolbars, document well, tool window captions, status bar states (ready, building, debugging), and the editor's default C# colors.
- **Title bar and search:** a custom title bar with the menu inline, the solution name, and the search box ("Search (Ctrl+Q)") for commands, settings, files and symbols, as the classic IDE's Feature Search.
- **Standard toolbar:** back and forward; new, open, save and save all; undo and redo; solution configuration and platform; the startup project and the Start button (▶ with the launch profile) and Start Without Debugging; while debugging, the Debug toolbar (continue, break all, stop, restart, step). Customizable toolbars stay in M23.
- **Document well:** the classic IDE's tab shapes and colors, the preview tab on the right, pinned tabs, the tab overflow drop-down, and colored tabs by project as an option.
- **Tool windows:** captions with the window menu, auto-hide (pin) and close; auto-hidden windows as side tabs that slide out; the classic IDE's default layout (Solution Explorer and Properties on the right, Output and Error List at the bottom). Dock already supports these; the work is the styling and the defaults.
- **Solution Explorer:** the classic IDE's node icons for solutions, projects and file types, its toolbar (home, sync with active document, show all files, collapse all, properties), and its search box.
- **Keyboard:** the classic IDE's keyboard scheme as the default (F6 or Ctrl+Shift+B build, Ctrl+Q search, Ctrl+, Go To All, Ctrl+K Ctrl+C/U comments, F5/Ctrl+F5, Ctrl+Alt+L Solution Explorer, Ctrl+\ Ctrl+E Error List…), with VS Code's scheme as an option (settings → Keyboard).
- **Options:** the settings UI as the classic IDE's Tools → Options tree (Environment, Text Editor → C#, Debugging, Projects and Solutions…), still backed by settings.json.
- **Status bar:** the classic IDE's layout: ready/progress on the left, Ln/Col/Ch/INS and the Git branch and repository on the right, the notification bell.
- **Fonts and density:** Segoe UI 9 pt (system UI fonts elsewhere) and Cascadia Mono 10 pt in the editor, with the classic IDE's spacing.

**Constraints.**
- No the classic IDE's branding or trade dress copied as is (product rule). Colors and layout follow the classic IDE's conventions, but icons are our own or come from libraries whose license allows it. The classic IDE's Image Library's license must be checked before any of its images are used, and recorded in THIRD-PARTY-NOTICES.
- Accessibility: the High Contrast theme and screen-reader names stay complete; the contrast of the new themes is checked against WCAG AA.
- Native AOT and compiled bindings, as everywhere in the shell.

**Tests.** Headless UI tests for the toolbar's state (configuration, startup project, start/stop while debugging), the search box, the keyboard schemes and the theme switch; screenshots of each theme in the smoke test.

**Budgets.** The startup and typing budgets must not regress.

### M13 — Git depth and hosting integration

**Goal.** Cover the Git workflows people currently leave the IDE for, starting with merge conflicts.

**Depends on.** M6 (and its LibGit2Sharp-or-CLI ADR), F1 (`codalus-git:` documents for revisions).

**Scope.**
- **Repository lifecycle** (whatever M6 didn't cover):
  - clone, with a URL and a destination, plus browsing the user's repositories once a hosting provider is signed in
  - create a repository for a solution, with a `.gitignore` for .NET
  - publish a local repository to a hosting provider
- **External tool integration:** `codalus diff` and `codalus merge` can be configured as git's `difftool` and `mergetool`, and `codalus --wait` as `core.editor` (see [Release, updates and the command line](#release-updates-and-the-command-line)).
- **Conflict resolution:**
  - a **3-way merge editor**: base, ours, theirs and the result
  - accept per hunk or per line, conflict navigation
  - abort and continue for merge, rebase and cherry-pick
- **History:**
  - a graph view with filters (branch, author, path, message, date)
  - file history and line history
  - navigation from blame to the commit, and "compare with branch or commit"
- **Operations:**
  - stash: create, partial stash, apply, pop and drop
  - cherry-pick, revert
  - reset (soft, mixed or hard, with a confirmation)
  - rebase, including an **interactive rebase** todo editor
  - tags: create, push and delete
  - remotes management
  - per-line staging (per-hunk staging is MVP)
- **Repository features:**
  - worktrees, submodules (status, update, init)
  - Git LFS awareness (status, locks shown)
  - commit signing (honours the user's git configuration for GPG or SSH signing)
  - commit message templates
  - "Add to .gitignore" from Solution Explorer
  - solutions spanning several repositories
- **Authentication:** honour the user's credential helper, such as Git Credential Manager (MIT). An IDE askpass prompt handles HTTPS and SSH passphrases. **Never store credentials ourselves.** Anything that must be stored goes through a `Codalus.Platform` credential-store abstraction: Windows Credential Manager, macOS Keychain, or libsecret on Linux.
- **Hosting integration** (D8). This is a built-in plugin for GitHub, GitLab and Azure DevOps. It stays inactive until the user signs in (OAuth device flow, with the token in the OS credential store).
  - list and check out pull requests
  - review comments shown inline in the editor
  - create a pull request
  - CI status for the current branch
  - issues and work items: link them in commit messages (completion for `#123`), and show the ones assigned to you
- **Not planned:** Team Foundation Version Control (TFVC). It is a legacy centralized system tied to Azure DevOps Server. Git is the only built-in source control. Other systems (Mercurial, Perforce, TFVC) can come as plugins through the SCM provider API.

**Architecture.** The Git UI is a built-in plugin (ADR 0003). The merge editor and the history graph are shell components, because they are rendering-heavy and reusable. Graph layout is computed in the Git backend and streamed in pages.

**Fixtures and tests.**
- Scripted repositories created in temporary directories by test helpers: merge, rebase and cherry-pick conflicts, submodules, LFS pointer files.
- A generated repository with 100k commits for graph performance.

**Budgets to propose** (compare with Rider and VS Code):
- Graph of 100k commits, first page: ≤ 300 ms. Scrolling has no frame > 50 ms.
- Status refresh on a 50k-file working tree: ≤ 500 ms.

### M14 — Debugger depth

**Goal.** Close the gaps between the M5 debugger and the classic IDE as far as netcoredbg allows, and fill the rest with our own components. **Start by re-reading the M5 known-gaps list.**

**Split (ADR 0021).** **M14a** (done): what netcoredbg allows plus client-side features: per-type exception settings, the exception helper, Run to Cursor and Run to Click, function, temporary and dependent breakpoints with labels and import/export, QuickWatch, editing values, interactive data tips, string visualizers, PerfTips, the Threads and Modules windows, Reattach. **M14b** (done, ADR 0032): the companion host (`DebuggerDisplay`; type proxies and Make Object ID are gaps), the visualizer plugin API with grid and image visualizers, Parallel Stacks and Watch, dumps, pinned data tips; symbol settings are a gap. **M14c** (done, ADR 0039 and 0040): multiple startup projects as one compound session, programs in the integrated terminal (a startup hook holds them until netcoredbg attaches, so Detach All applies), attach over SSH, into Docker or Podman containers and into WSL through pipe transports with netcoredbg copied on first use, the WSL launch profile, Roslyn components, Just-In-Time debugging as per-user crash dumps, and the Hot Reload research (not possible under netcoredbg's DAP today). Anything netcoredbg can't do is either contributed upstream (MIT, Samsung), worked around in a companion host, or documented.

**Depends on.** M5, M12 (Source Link and decompilation).

**Scope.**
- **Display:**
  - `DebuggerDisplay`, `DebuggerTypeProxy` and `DebuggerBrowsable`. Check netcoredbg's support, and fill gaps in the companion.
  - Pinned data tips with comments.
  - The exception helper, with the inner-exception chain.
  - Return values after a step-out, if netcoredbg exposes them.
  - **PerfTips:** the elapsed time since the last break, shown at the end of the line after each step or breakpoint.
  - **QuickWatch:** a dialog for evaluating one expression and adding it to Watch.
  - **Edit values** in Locals, Watch and data tips (DAP `setVariable` and `setExpression`).
  - **Make Object ID:** pin an object as `$1`, `$2` and so on, so it can be watched outside its scope. If netcoredbg can't keep the handles, the companion host keeps them.
- **Visualizers:**
  - Built-in: text, JSON, XML and HTML source.
  - A grid visualizer for `IEnumerable` and `DataTable`.
  - An image visualizer for byte arrays with image headers.
  - A **visualizer plugin API**: the object is serialized by evaluation and rendered by the plugin through a declarative view, or through F3's rich surface.
- **Windows:**
  - Threads (flag, and freeze if supported)
  - **Parallel Stacks**: thread view, plus a task view built from async state where possible
  - **Parallel Watch:** one expression evaluated across all threads
  - Modules (symbol status, load symbols)
  - **Processes:** every process in the session, with detach, terminate and switch
  - a **Debug Location** toolbar to pick the process, thread and frame
  - Immediate window
  - a Memory window, if netcoredbg implements DAP `readMemory`
  - **Known gaps** unless netcoredbg gains them: Disassembly, Registers, and mixed-mode (managed plus native) debugging. Debugging native dependencies through `lldb-dap` (Apache-2.0 with LLVM exception), as a separate session, is a candidate.
- **Symbol settings:** symbol server list and cache folder, "load only specified modules", and the symbol load status per module.
- **Breakpoints:**
  - function, temporary and dependent breakpoints
  - labels, groups, import and export
  - exception conditions per type and module
  - filters by process, thread or machine
  - data breakpoints, if supported (likely a gap)
- **Execution:**
  - Run to Cursor, Force Run to Cursor, Run to Click (a gutter glyph), Step Into Specific, Set Next Statement (if supported)
  - Just My Code settings, and step filters (skip properties and operators)
  - stepping into Source Link sources (from M12)
  - stepping into decompiled code is a stretch goal: it needs PDB generation for decompiled assemblies
- **Sessions:**
  - multiple startup projects and compound launches
  - attach by name or PID with a filter, and re-attach to the last process
  - attach over SSH (pipe transport), into a Docker container (`docker exec` with netcoredbg mounted or copied in), and into WSL
  - a **WSL launch profile**: run and debug a console or web project inside a WSL distribution from Windows, like the classic IDE's WSL launch profile
  - **Roslyn components:** debug a source generator or analyzer by running the compiler on a target project under the debugger (the `DebugRoslynComponent` launch profile)
  - **Just-In-Time debugging:** optionally register Codalus as the OS just-in-time debugger, so a crashing .NET process can be attached to. It is off by default, and needs explicit user consent on each OS.
- **Dumps:**
  - Open Windows minidumps and Linux or macOS core dumps with **ClrMD**: threads, managed stacks, the faulting exception, heap statistics and object inspection. This is a read-only "dump session" with the same windows.
  - "Create dump" for a running process, through DiagnosticsClient.
- **Hot Reload while debugging:** research only in this milestone. The goal is to know whether runtime metadata updates (M15) can be applied while netcoredbg is attached. Record the result in an ADR. Edit and Continue parity with the classic IDE is **not** promised.
- **Not planned:** IntelliTrace and time-travel debugging (proprietary in the classic IDE, with no open-source .NET equivalent), and the Snapshot Debugger (an Azure service). They are listed as gaps.

**Architecture.**
- A new **debug companion host** (`codalus-debughost`) sits between the shell and netcoredbg, or next to it. It:
  - proxies DAP
  - adds `codalus/` debug extensions (visualizer payloads, parallel stacks aggregation, dump sessions through ClrMD)
  - downloads Source Link files
- netcoredbg stays an unmodified adapter, unless we contribute upstream.

**Dependencies.** Microsoft.Diagnostics.Runtime (ClrMD, MIT), Microsoft.Diagnostics.NETCore.Client (MIT).

**ADRs.** "Debug companion host and DAP extensions". "Visualizer plugin API". "Dump analysis".

**Fixtures.** `samples/Debugging/`:
- a multithreaded app and an async deadlock
- nested exceptions
- large collections
- `DebuggerDisplay` and type-proxy types
- an app that crashes on purpose, for dumps
- a two-project compound launch

**Budgets to propose** (compare with Rider):
- F10 → UI updated with locals: p95 ≤ 150 ms.
- Data tip: ≤ 100 ms.
- Expanding a collection with 10k elements: paged, with no frame > 50 ms.

**Risks.** Whatever netcoredbg can't support is a permanent gap until it is contributed upstream. The checkpoint must list each gap with an issue link.

### M26 — Build and project-system depth

**Goal.** The rest of the classic IDE's project and build features: per-file properties, build diagnostics, custom tools, templates, and folder workflows. After this, nothing in a .NET project needs the classic IDE or hand-editing.

**Depends on.** M2, M4, M9 (property-page machinery). M11 helps (MSBuild editing).

**Split** (rule 5, 2026-10-11): **M26a** is the project system (the Properties window, Show All Files, include and exclude, linked files, drag and drop between projects, templates, folder mode, External Tools; [ADR 0033](adr/0033-project-items-templates-and-folder-mode.md), [checkpoint](checkpoints/m26a.md)). **M26b** is build depth (Batch Build, build settings, the fast up-to-date check, timings and the critical path, binary logs and the structured log viewer, pre- and post-build events, custom tools and T4; [ADR 0034](adr/0034-build-depth.md), [ADR 0035](adr/0035-custom-tools-and-text-templates.md), [checkpoint](checkpoints/m26b.md)).

**Scope.**
- **Properties window** (F4) for the selected Solution Explorer item:
  - for files: Build Action (`Compile`, `None`, `Content`, `EmbeddedResource`, `AdditionalFiles`, …), Copy to Output Directory, Custom Tool and its namespace, Link, and any item metadata
  - for folders, projects and the solution: a read-only summary with links to the property pages
  - For SDK-style globs, edits write `Update` items, never duplicate `Include` items. Tests compare the result with what the classic IDE writes.
- **Show All Files,** and include or exclude from project. With globbing, exclusion writes a `Remove` item, or `None Remove` where that is the convention.
- **Linked files** (add as link), and drag-and-drop between projects (copy or move, with the project files updated).
- **Build depth:**
  - **Batch Build:** pick any set of project × configuration × platform and build, rebuild or clean them together.
  - **Build settings:** MSBuild verbosity for the Output window and the log, maximum parallel project builds, "build only startup projects and dependencies on Run", "on Run when projects are out of date" (always build, never build, prompt), and code analysis on build.
  - **A fast up-to-date check** (the classic IDE's "FUTD"): the build host skips MSBuild for projects whose inputs haven't changed. It is built on design-time data (M2/M3), and verified against real builds in tests. MSBuild's own incrementality stays the source of truth: a wrong skip is a bug, not a trade-off.
  - **Build timings:** a per-project and per-target timeline, the critical path of the solution build, and the slowest targets and tasks.
  - **Binary logs:** capture a `.binlog` for any build (a setting, or "build with log"), and view it in an integrated **structured log viewer**. Reuse MSBuild Structured Log Viewer's `StructuredLogger` library (MIT, already Avalonia-based upstream) in the build host, and render the tree, search and timeline in the shell.
  - pre-build and post-build events in the property pages (M9), stored as MSBuild targets the same way the classic IDE stores them
- **Custom tools and text templates:**
  - **Custom tools** (the classic IDE's single-file generators): "Run Custom Tool" on a file, and running on save, from the item's `Generator` metadata. Built-in generators: T4 (`TextTemplatingFileGenerator`) and ResX (`ResXFileCodeGenerator`, public and internal). A plugin contribution point covers other generators.
  - **T4 text templates** (`.tt`, `.ttinclude`): highlighting and basic completion for directives, design-time transformation through Mono.TextTemplating (MIT) in a supervised process (it runs template code, so workspace trust applies), and build-time transformation through its MSBuild integration.
- **Templates:**
  - an **Add New Item** dialog with item templates (`dotnet new` item templates plus the built-in .NET set), search and a preview, filtered by project type and language
  - **Export Template:** turn a project or item into a `dotnet new` template (`.template.config/template.json`) and install it locally
  - a template management page: installed template packages, with install, update and uninstall
- **Folder mode** (the classic IDE's "Open Folder"), for repositories without a solution:
  - file tree, search, Git and the terminal work without one
  - discovered projects can be opened individually, or as a generated in-memory solution
  - per-folder build and launch configuration in `.codalus/` (the equivalent of `tasks.vs.json` and `launch.vs.json`)
- **External Tools:**
  - user-defined commands with argument macros (`$(ItemPath)`, `$(SolutionDir)`, `$(CurLine)`, …)
  - options to capture output in the Output window and to prompt for arguments
  - they appear in a Tools menu group and the command palette, and can get key bindings

**Architecture.** Everything that touches MSBuild stays in the build host (ADR 0004): item edits, the up-to-date check, binlog capture and parsing, and template instantiation. T4 transformation runs in its own supervised process. The shell gets the Properties window, the batch build dialog, the timeline and the log viewer views.

**Dependencies.**
- `MSBuild.StructuredLogger` (MIT).
- Mono.TextTemplating (MIT).

**ADRs.** "Fast up-to-date check". "Custom tools and generators". "Folder mode".

**Fixtures.** `samples/ProjectSystem` gets more cases:
- files with every common Build Action
- a project with linked files, a `.tt` template with an include, a `.resx` with a generated class
- a folder-only repository with no solution

The fast up-to-date check is tested with a matrix of edits (source, project file, imported props, referenced project, content file), and each skip decision is compared with an MSBuild run.

**Budgets to propose.**
- No-op build of Solution50 with the up-to-date check: compare with Rider and with `dotnet build`.
- Opening a 100 MB binlog: tree shown ≤ 3 s, with search staying responsive.

---

### M54 — A managed CoreCLR debugger, phase 1

**Why.** D48 ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md), accepted 2026-10-28) replaces netcoredbg with a debug adapter of our own, in three phases. This milestone is phase 1: the adapter, opt-in behind a setting, with netcoredbg still the default. Phase 2 (Apply Code Changes while debugging) and phase 3 (the new adapter the default, then netcoredbg's removal) are later milestones.

**Depends on.** M43b (ADR 0076's adapter: `NetFxDebugSession`, the evaluator, `ClrModuleInfo`, `CorDebugTarget`), M14 (the debugger suites it has to pass), M10 and ADR 0039 (the integrated terminal's held start), M33 and ADR 0030 (x64 programs on Apple silicon), M21 (remote targets, which keep netcoredbg).

**Decisions** (the maintainer, 2026-10-28, before planning):
1. **The integrated terminal and Windows' console window go through the launcher** under the new adapter: the terminal runs `codalus-debughost --launch` in its pty. The program stops on `Main`'s first line, needs no startup hook, and on macOS gets the terminal (it falls back to the Debug Console there under netcoredbg). netcoredbg keeps ADR 0039's attach after the startup hook.
2. **Parity runs in a shard of its own.** `CODALUS_DEBUG_ADAPTER` (`netcoredbg` or `codalus`) overrides `debug.adapter` for DebugService and picks the adapter in the test fixtures. A fourth test shard, `debug-codalus`, runs only the debugger classes with it set to `codalus`, on every pull request and on every CI OS. The other shards keep running them under netcoredbg.
3. **Linux arm64 gets the `debug-codalus` shard** on GitHub's `ubuntu-24.04-arm` runner, on every pull request; no other shard runs there. netcoredbg's arm64 coverage stays the smoke test's.
4. **The smoke test runs every debug step again under the new adapter**, all but `debug.remote` (remote targets keep netcoredbg), on every package platform.
5. **A visible preview.** `debug.adapter` is in Options › Debugging; its description calls `codalus` a preview. Each session's first Debug Console line names its adapter, and why it fell back to netcoredbg when it did. The user guide has a section for it, the Features page a line.
6. **Every debugger test passes under the new adapter before phase 1 closes**: no skips for the new adapter. A missing feature is built in this milestone. Tests of netcoredbg itself (`NetcoredbgTests`, the x64 netcoredbg, remote targets) aren't part of the parity set.
7. **Two parts, about five pull requests**: M54a (the adapter) and M54b (parity), each with its checkpoint.

**Scope.**

*M54a, the adapter.*

1. **PR 1: dbgshim, the target and the launcher.**
   - **Packages:** `Microsoft.Diagnostics.DbgShim.<rid>` 10.0.750501 (MIT; the spikes' version) for each package platform (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`), through central package management; the debug companion takes the one for its runtime identifier, and a build without one (tests, `dotnet run`) takes the build machine's. ClrDebug's `Publish="false"` off Windows goes. Both get their rows in `THIRD-PARTY-NOTICES.md`. `eng/package.sh` signs `libdbgshim.dylib` with the rest of the macOS package.
   - **Size gate:** the Linux and macOS packages grow by ClrDebug (about 8 MB) and dbgshim (0.3 to 0.4 MB). The new sizes are accepted from CI runs only, with the evidence (`benchmarks/accepted.json`, `docs/benchmarks/net11-release-gate.md`).
   - **The target:** a second `IClrDebugger` beside the desktop CLR's `CorDebugger`, on dbgshim. Launch: the launcher's pid, `RegisterForRuntimeStartup`, the startup callback's `ICorDebug`, `DebugActiveProcess`, then "resume" to the launcher. Attach: `EnumerateCLRs`, `CreateVersionStringFromModule`, `CreateDebuggingInterfaceFromVersion`; breakpoints bind on the `LoadModule` events that arrive after `DebugActiveProcess` returns. `CorDebugTarget` and its threads, frames and values serve both runtimes. What only the desktop CLR needs (the bitness check, `supportedRuntime`, `clr.dll` on attach) stays on its path.
   - **`codalus-debughost --clr-dap`:** ADR 0076's session, evaluator and `ClrModuleInfo` over that target, on every OS.
   - **`codalus-debughost --launch <pipe> <program> [args]`:** it inherits the launch's environment, working directory and standard handles. It starts the program through `CreateProcessForLaunch`, suspended, and sends its pid over the pipe. It resumes the program on "resume", and sends the exit code when the program ends (`waitpid` off Windows, the process handle on Windows; the spike's `ChildExit.cs`), then exits with that code itself. If the pipe closes first, it ends the program: `SIGKILL` for a program that was never resumed (it ignores `SIGTERM`), `ProcessTree.Kill` after the resume. A "detach" message leaves the program running, and the launcher still waits for it and reports its exit code. The launcher ignores Ctrl+C (the program gets it).
   - **Tests** (`Codalus.Debugging.Tests`, on every OS): launch, attach and the first line on .NET 9, 10 and 11, the exit code on every OS (not 0 on macOS); the launcher's environment, working directory and standard input; a program never resumed killed when the pipe closes; a resumed one ended with its children; detach; children not held.

2. **PR 2: the setting, routing and the shard.**
   - **`debug.adapter`** (`netcoredbg`, the default, or `codalus`), localized, with `CODALUS_DEBUG_ADAPTER` over it (a row in `docs/environment-variables.md`).
   - **Routing** stays in DebugService, as ADR 0076 set it up: a .NET Framework program or process goes to `--netfx-dap`; a remote target to netcoredbg; an x64 program on Apple silicon (`RunsAsX64`, the Mach-O check) to netcoredbg 3.1.3; any other launch or attach to the adapter the setting names. Test debugging and plugins' launches follow, as they go through DebugService. The Debug Console's first line names the adapter and any fallback's reason.
   - **The new adapter's log:** a folder variable like `CODALUS_NETCOREDBG_LOG`, which CI sets per shard and keeps, for ADR 0086's silent attach failure.
   - **CI:** `debug-codalus` in `pipeline.yml`'s test matrix for `ubuntu-latest`, `windows-latest` and `macos-latest`, and `ubuntu-24.04-arm` for that shard only; `eng/ci-test.sh` runs its class list with `CODALUS_DEBUG_ADAPTER=codalus`; the `ci` check counts the new jobs; `actionlint`. In this PR the list has `Codalus.Debugging.Tests`' debugger classes. The shard's time on each OS goes in the checkpoint, and it has to fit the test step's limit.
   - **Docs:** the user guide's preview section and settings list, the Features page's line.

*M54b, parity.*

3. **PR 3: the terminal and the console window through the launcher.** Under the new adapter the terminal and Windows' console window run the launcher, which stops on `Main`'s first line, gives macOS the integrated terminal, and keeps Detach All's behavior: the program goes on, and its exit code still reaches the terminal. `TerminalLaunchTests` and `ConsoleWindowLaunchTests` join the shard; the smoke test's `debug.terminal` runs under the new adapter on macOS too.
4. **PR 4: every suite.** The shell's debugger classes (`DebugTests`, `DebugSessionsTests`, `CompoundDebugTests`, `BlazorWebAppHotReloadDebugTests`), test debugging (`DotNetTestRunControlTests`), the F# and Visual Basic debugging tests, the visualizer and data tip tests join the shard. What they find missing is built here. A Blazor Web App's server is detached from and attached to again around a restart, as under netcoredbg (in-place updates are phase 2). The smoke test's debug steps run a second time under the new adapter.
5. **PR 5: the rest.** The user guide's gaps for the preview (what it adds: macOS exit codes, the first line in the terminal, casts and operators in expressions; what it lacks), the Features page, ADR 0086's phase 1 status, ADR 0007's and 0076's "amended by" lines, and the checkpoint.

**Tests.** Each PR's tests are above. `debug-codalus` runs every class of the parity set on four OSes; the other shards keep running them under netcoredbg, which stays the default. Platform-sensitive: each PR is validated on Windows, on Linux through WSL (`eng/wsl-test.sh`) and on the Mac through the `codalus-mac` Remote Control session, each reported on its own. Linux arm64 runs only on CI.

**Exit criteria.**
- Every test of the parity set passes under the new adapter on Windows, Linux x64, macOS and Linux arm64 on CI, and under netcoredbg as before.
- The smoke test's debug steps pass under the new adapter in the packages of every platform.
- A program debugged under the new adapter returns its own exit code on macOS, and stops on `Main`'s first line in the integrated terminal.
- The size gate accepts the packages with ClrDebug and dbgshim, from CI.
- With `debug.adapter` left alone, nothing changes for the user.

**Out of scope.** Apply Code Changes while debugging (phase 2); the new adapter as the default, remote targets under it, and netcoredbg's removal (phase 3); x64 programs on Apple silicon under the new adapter (the companion would run as x64 there) `TODO(issue)`; the .NET Framework adapter in the terminal (ADR 0076's gap).

**Risks.** ICorDebug off Windows is known only from the spikes; ADR 0086's one silent attach failure on Linux (`TODO(issue)`) is watched for in the shard with the adapter's log. netcoredbg's features the suites test and the spikes didn't try (exceptions, threads, async methods, Just My Code on CoreCLR) are built in M54b, which makes M54b the larger part.

**Status.** Done 2026-10-29: M54a ([m54a](checkpoints/m54a.md), #220 and #221) and M54b ([m54b](checkpoints/m54b.md), one pull request for the plan's PRs 3 to 5). On develop after the merge, CI [run 40819398319](https://github.com/stavroskasidis/codalus-ide/actions/runs/40819398319) passed every job: the packages' smoke tests with the `.codalus` steps on each package platform, and its sizes `ok` under the size gate's comparison on every OS (the gate's own verdict, on `master`, is the next stable release's). Planned 2026-10-28.

### M55 — A managed CoreCLR debugger, phase 2: Apply Code Changes while debugging

**Why.** D48's phase 2 ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)): Hot Reload while a program is debugged. The runtime refuses Hot Reload's updates while a debugger is attached (ADR 0040), so Start with Hot Reload and Start Debugging are separate runs today; the debugger has to apply them itself, which netcoredbg does only through its MI interpreter. ADR 0086's spike 2 applied Roslyn's deltas through `ICorDebugModule2::ApplyChanges` on every OS, launched or attached to (with `DOTNET_MODIFIABLE_ASSEMBLIES=debug`). This milestone builds that under the Codalus debugger (M54); netcoredbg stays the default, and phase 3 is a later milestone.

**Depends on.** M54 (the Codalus debugger, its launcher and the `debug-codalus` shard), M15 and ADR 0022 (Hot Reload: Apply Code Changes, the status bar item, `dotnet watch`), M16 and ADR 0040's updates (a Blazor Web App's server under `dotnet watch`, `WatchedServerSession`), M11 and the language host (the workspace, source generators, Razor).

**Decisions** (the maintainer, 2026-10-29, before planning):
1. **Hot Reload's semantics, not Edit and Continue's remap.** An edit applies to every later call; frames already running a changed method finish in the old version, and the current line doesn't move into the new code. Remapping active frames (the classic IDE's Edit and Continue) is out of scope.
2. **Three triggers.** Apply Code Changes (`Alt+F10`, the toolbar's Hot Reload button) applies at any time. While stopped, Continue and the steps apply pending edits first. While running, saving applies them when `debug.hotReload` ("Hot Reload while debugging", on by default) is on: the existing setting, no new one.
3. **Every program the Codalus debugger runs:** programs it launches (the Debug Console, the integrated terminal, a console window), test debugging, programs the IDE starts in order to attach to them later, and a Blazor Web App's server, which takes its edits in place beside `dotnet watch` (ADR 0086's open question, settled by this milestone's spike). A process attached to with Attach to Process takes edits only when it runs with `DOTNET_MODIFIABLE_ASSEMBLIES=debug`; otherwise Apply Code Changes says why.
4. **Rude edits ask.** An edit the runtime can't apply (Roslyn's rude edits) opens a prompt naming it, with Restart (stop, build, debug again) and Continue with the old code (later edits apply once the rude one is undone); the rude edits are errors in the Error List at their lines. A Blazor Web App's server keeps `dotnet watch`'s own restart (ADR 0040).
5. **A one-time offer under netcoredbg.** The first edit saved while debugging under netcoredbg shows an info bar: edits apply while debugging under the Codalus debugger (a preview), with Use It (sets `debug.adapter`; the next start takes it) and Don't Show Again. Apply Code Changes under netcoredbg says the same.
6. **C#, Visual Basic and Razor.** Razor's edits come through its source generator, which the language host already runs. F# and XAML have no Roslyn deltas: their edits get a Debug Console line and the status bar's "not applied".
7. **A spike, then two parts:** the spike on all three OSes; M55a (the core, about two pull requests) and M55b (the other programs, the Blazor server and the rest, about two), each with its checkpoint.

**Scope.**

*Spike* (a branch, not merged; its findings go in M55a's checkpoint and ADR 0086).
- **Roslyn's Hot Reload service in the language host:** `Microsoft.CodeAnalysis.ExternalAccess.HotReload` (MIT, from the `dotnet-tools` feed `nuget.config` already has, at `$(RoslynVersion)`), whose `HotReloadService` is what `dotnet watch` uses. *Found 2026-10-29:* it is internal; the language host calls the Edit and Continue service it wraps instead, compiled against Features publicized (ADR 0086's update). Its session started from the language host's solution against the build the debugger runs, an edit's deltas (metadata, IL, PDB, updated types) and its rude edits, for C#, Visual Basic and a Razor component. The package depends on `Microsoft.CodeAnalysis.Workspaces.MSBuild`: MSBuild must stay out of the language host (ADR 0004), so the spike finds whether `HotReloadService` needs it at run time and what the language host's size gains (`lshost_mb`).
- **A Blazor Web App's server** under `dotnet watch` with the Codalus debugger attached: `dotnet watch` sends the server its update, which the runtime refuses, and the browser its own; the debugger applies the server's deltas from the IDE. What `dotnet watch` then does (it stops sending that process updates, ADR 0040), whether its rude-edit restart and the IDE's agree on which edits are rude, and an edit to a component the server prerenders. SDK 10.0.401 and 11 RC3, Linux, Windows and macOS.

*M55a, the core.*

1. **PR 1: deltas and `codalus/applyChanges`.**
   - **The language host:** Roslyn Features' Edit and Continue service through a publicized reference (Krafs.Publicizer, build-time, through central package management, its row in `THIRD-PARTY-NOTICES.md`); an LSP extension (`docs/protocol.md`) that starts a Hot Reload session for the projects a debug session runs, returns the pending edits' deltas or their rude edits, and ends the session. The baseline is the build the debug session started from; edits made before the build don't count.
   - **The adapter:** a DAP request of ours, `codalus/applyChanges` (in `docs/protocol.md` beside the other `codalus/` requests): per module (its MVID) the metadata, IL and PDB deltas and the updated types. `ICorDebugModule2::ApplyChanges` applies them; `ClrModuleInfo` takes the PDB delta, so the sequence points, locals and source lines of updated methods are the new version's, and breakpoints in them bind again in the new version (its EncMap gives the method). Every module of a launched program gets `CORDEBUG_JIT_ENABLE_ENC` as it loads; a refused update (`CORDBG_E_ENC_*`) answers with the runtime's reason.
   - **Tests** (`Codalus.Debugging.Tests`, the `debug-codalus` shard, every OS): a launched program stopped before a call, an edit applied, a breakpoint on a line only the new version has stops with a new local's value; a second edit on the first; a frame on the stack finishes in the old version; a module without EnC (attached without the variable) refuses with the reason; Visual Basic.
2. **PR 2: the triggers and rude edits in the IDE.**
   - **DebugService:** a session under the Codalus debugger starts the language host's Hot Reload session when its program starts, and ends it with the session. Apply Code Changes, Continue and the steps (while stopped, with pending edits) and a save (with `debug.hotReload` on) ask the language host for deltas and send them to every Codalus debug session running the changed projects; Continue waits for the answer.
   - **The UI:** Apply Code Changes and the Hot Reload button enabled during a Codalus debug session; the status bar's Hot Reload item ("applied", "not applied", the edit's time); a rude edit's prompt (Restart, Continue with the old code) and its errors in the Error List; F# and XAML's line. UI text localized.
   - **Tests:** the Shell's debugger tests for each trigger, the prompt's two answers, Restart, and the Error List; under netcoredbg nothing changes (`debug.adapter` left alone).

*M55b, the other programs and the rest.*

3. **PR 3: the terminal, the console window, test debugging and attached programs.** The launcher's programs (the integrated terminal, Windows' console window) get `CORDEBUG_JIT_ENABLE_ENC` as their modules load; test debugging's test host and programs the IDE starts in order to attach later get `DOTNET_MODIFIABLE_ASSEMBLIES=debug`; Attach to Process says why a process without it can't take edits. Tests for each, in the shard.
4. **PR 4: the Blazor server, the offer and the docs.**
   - **A Blazor Web App's server:** under the Codalus debugger, its edits apply in place through the debugger as the spike found; the browser keeps getting `dotnet watch`'s updates; the status bar says "applied" for the server and "sent to the browser" for the page; rude edits keep `dotnet watch`'s restart, followed by the debugger as today; under netcoredbg nothing changes. `BlazorWebAppHotReloadDebugTests` cover both adapters.
   - **The offer under netcoredbg** (decision 5), its "don't show again" kept in user settings.
   - **The smoke test:** `debug.applyChanges.codalus` (an edit while stopped applied on Continue, and one while running applied by Apply Code Changes) and the server's edit in `blazor.compoundHotReload.codalus`, on every package platform.
   - **Docs:** ADR 0040's and ADR 0086's updates (phase 2 built, its limits), the user guide's debugging and Hot Reload pages, the Features page and its screenshot, `docs/protocol.md`, the checkpoints, the parity matrix's Hot Reload row.

**Tests.** Each PR's tests are above; they run in the `debug-codalus` shard on four OSes, and the default shards prove nothing changed under netcoredbg. Platform-sensitive: each PR is validated on Windows, on Linux through WSL (`eng/wsl-test.sh`) and on the Mac through the `codalus-mac` Remote Control session, each reported on its own; Linux arm64 runs only on CI.

**Exit criteria.**
- Under the Codalus debugger, an edit applies to a program launched (the Debug Console, the integrated terminal, a console window), debugged as a test, started for an attach, and to a Blazor Web App's server, on Windows, Linux x64, macOS and Linux arm64 on CI.
- A breakpoint on a line only the new version has stops there, with the new version's locals.
- A rude edit asks, and both answers do what they say.
- The smoke test's Apply Code Changes steps pass in the packages of every platform.
- Under netcoredbg nothing changes but the one-time offer; the default shards pass as before.
- The size gate accepts the language host with Roslyn's Hot Reload service, from CI.

**Out of scope.** Remapping active frames into the new version (the classic IDE's Edit and Continue) `TODO(issue)`; F# and XAML edits; Hot Reload for remote targets and x64 programs on Apple silicon, which keep netcoredbg (phase 3); the Codalus debugger as the default (phase 3).

**Risks.** `HotReloadService`'s dependencies (MSBuild workspaces) in a host that mustn't run MSBuild, and the language host's size: the spike decides. The baseline must match the binaries the debugger runs: a build the language host didn't see (an edit between the build and the start, a `dotnet watch` rebuild) gives deltas the runtime refuses, which the IDE reports instead of applying. `dotnet watch` and the debugger both updating a Blazor Web App's server is unproven until the spike.

**Status.** Done 2026-10-29: M55a ([m55a](checkpoints/m55a.md): the deltas and `codalus/applyChanges`, then the triggers and rude edits in the IDE) and M55b ([m55b](checkpoints/m55b.md): the terminal, the console window, test debugging, attach, libraries loaded later, the Blazor Web App's server, the offer, the smoke step and the docs; the plan's PRs 3 and 4 as one). The spike found Roslyn's Hot Reload service internal: the language host calls the Edit and Continue service it wraps. Planned 2026-10-29.

### M56 — 0.11: Large solutions, performance pass round 3, and CodeLens rows from the first frame

**Why.** The maintainer's request of 2026-10-30: a performance pass on large solutions with many projects (startup, indexing, responsiveness), and CodeLens that doesn't move the code when it loads, as the classic IDE keeps the rows' room from the start (their screenshots: a file before and after its lenses arrived, and the classic IDE's empty rows).

**Scope.**
1. CodeLens rows kept from a C# file's first frame, where the text says the C# service will list them (ADR 0017's amendment).
2. The shell and workbench while a large solution opens and while it's edited: find the costs (a generated 300-project solution, the UI thread profiled), fix the largest, with tests.
3. Startup: the same.

**Status.** Built 2026-10-30 ([m56](checkpoints/m56.md)). The startup and large-solution items the surveys found but this pass didn't take are its checkpoint's deferred work.

### M57 — 0.11: Document sync off the UI thread, Open Folder listed as you expand, virtualized Git trees

**Why.** The three suggestions left after M56, which the maintainer asked for on 2026-10-31 ("do the three you suggested, grill me"): the UI thread still built and encoded a file's whole text for its language service, Open Folder listed and built the whole folder at each change, and the Git Repository, Commit Details and Compare trees were M56's "windows not virtualized yet".

**Scope.**
1. `didOpen` and `didChange` built and serialized off the UI thread: one writer loop per JSON-RPC connection, the editor's snapshot handed over, whole texts coalesced, Razor's HTML projected in the background (ADR 0005's amendment).
2. Open Folder lists each folder when it's expanded, one level through `fs/listTree`; the search box takes one whole listing off the UI thread; `node_modules`, `.vs` and `.idea` dimmed and listed only when expanded, in Show All Files too (ADR 0033's amendment).
3. The Git Repository, Commit Details and Compare trees as virtualized rows, with Git Changes' rows and keys; nothing read while the Git Repository document is hidden; a tree item automation peer for every tree shown as rows (ADR 0089's amendment).

**Status.** Built 2026-10-31 ([m57](checkpoints/m57.md)), one pull request. The work left is its checkpoint's deferred list.

### M58 — The Codalus debugger by default

**Why.** The maintainer's request of 2026-11-11: make the Codalus debugger the default and close its gaps. After M54 and M55 it passed the debugger suites on every OS and applied edits, but it was a preview behind `debug.adapter`, handed remote targets and x64 programs on Apple silicon to netcoredbg, and had netcoredbg's gaps: hit counts and logpoints with a stop per hit, no Set Next Statement, no type proxies, no lambdas in expressions, no machine-level windows, no symbol servers, and edits that a running method never saw. D49 ([ADR 0094](adr/0094-the-codalus-debugger-by-default.md)) is the maintainer's answers to the ten questions of that day.

**Scope.** Two pull requests, each opened once when complete.

1. **M58a: the adapter's features**, with the adapter still opt-in.
   - Breakpoints: hit counts, logpoints, filters and dependent breakpoints are applied by the debugger, so the program doesn't stop for a hit that doesn't count.
   - Stepping: Set Next Statement, Step Into Specific, the value a step out returned, frozen and thawed threads.
   - Expressions: `new`, generic methods, `$exception`, `$ReturnValue` and object IDs in the adapter's evaluator; `[DebuggerTypeProxy]`, Results View and Raw View; what the evaluator doesn't read (lambdas, LINQ, the rest of C#, Visual Basic) compiled by the language host against the stopped frame and run in the program.
   - The Disassembly, Registers and Memory windows over JIT-compiled managed code (Iced on x64, a decoder of our own on arm64), with steps of one instruction.
   - Symbols: Options › Debugging › Symbols (paths, servers, a cache, include and exclude lists), Load Symbols in the Modules window. Nothing is asked of a server until one is listed.
   - Edit and Continue: an edit made while stopped moves the stopped frames into the new code.
   - Several startup projects: a stop in one program pauses the others (`debug.breakAllProcesses`).
   - Windows PDBs, through a managed reader.
2. **M58b: remote targets and the default.**
   - A self-contained, trimmed adapter bundle per platform: copied to SSH, container and WSL targets with consent and carried by `codalus-server`; for `osx-x64` (x64 programs on Apple silicon) and `win-x86` (32-bit .NET Framework processes) an on-demand component.
   - The adapter on a remote target reads the modules there: `[DebuggerDisplay]`, icons and grouping in remote sessions.
   - `debug.adapter` defaults to `codalus`; `netcoredbg` stays one release as a fallback.
   - The user guide's limits rewritten as the Codalus debugger's own.

**Left as documented limits (D49).** Data breakpoints, mixed-mode (native) debugging, dumps from another operating system, Windows remote targets, start-up breakpoints in packaged WinUI apps, F# expressions, and the Mono adapter's gaps.

**Status.** M58a built 2026-11-11 ([m58a](checkpoints/m58a.md)), one pull request, validated on Linux. M58b built 2026-11-11 ([m58b](checkpoints/m58b.md)), one pull request after M58a's, validated on Linux; what it left is in the deferred table. A later release removes netcoredbg (ADR 0094).

### M61 — Debugging runtime-async code (.NET 11)

**Why.** The maintainer's request of 2026-11-13. .NET 11 can run `async` methods compiled for runtime async, which have no compiler-made state machine: the runtime suspends and resumes them itself. The Codalus debugger was built for state machines (`MoveNext`, hoisted locals, the PDB's async stepping information), in:
- async stepping;
- async frames;
- the value Step Out returns;
- the call stack at an exception stop.

Whether each of these still works on runtime-async code hasn't been tested. Neither the code nor the user guide mentions it.

**Depends on.** M58 (the Codalus debugger by default), M30 (.NET 11). M18b's .NET Async view is checked too.

**Decisions.** [D50](#decision-register): this milestone comes third. Settled at plan time (skill `grill-me`), after the spike: what the runtime's debugging interfaces give for runtime-async methods, and what needs the runtime's own changes. Those are reported upstream and recorded as limits until they ship.

**Scope.**
1. **A spike on all three OSes.** A runtime-async fixture in `samples/` (`net11.0`, runtime async on in the project, the framework's libraries as they ship) runs through the debugger suites' scenarios. Its findings go in an ADR. Each gap is fixed below or recorded as a limit.
2. **Stepping:**
   - Step Over an `await` stops on the method's next line once it resumes, on whichever thread it resumes.
   - Step Into an awaited call, and Step Out back to the awaiting caller with the value it returned (`$ReturnValue`, Locals' first row).
3. **After an `await`:**
   - breakpoints and Run to Cursor stop there;
   - Set Next Statement and Edit and Continue are allowed or refused as the runtime allows, and a refusal says why.
4. **Values and the stack:**
   - Locals, parameters and `this` of a method that has resumed;
   - the call stack shows the user's frames, with the runtime's resumption frames folded into external code under Just My Code;
   - an exception stop's stack starts at the frame that threw.
5. **Mixed code:** state-machine code awaiting runtime-async code and the reverse, as libraries built either way meet.
6. **Other windows:** Parallel Stacks, the Threads window and the profiler's .NET Async view and call trees (M18b) are checked on runtime-async code, fixed where cheap, and given a `TODO(issue)` otherwise.
7. **The user guide's** debugging page says what works and what is a limit.

**Tests.** The runtime-async fixture in the debugger suites on every OS (the `debug-codalus` shard), each scenario also run on a state-machine build of the same code. A smoke step.

**Exit criteria.** On Windows, Linux x64 and arm64, and macOS, runtime-async code behaves as state-machine code does for stepping, Step Out with its returned value, breakpoints after an `await`, and exception stops. Any difference is a documented limit linked to its runtime issue.

### M62 — Inline values while debugging

**Why.** The maintainer's request of 2026-11-13. At a stop, a method's values are in Locals, Autos and data tips, one hover at a time. Drawing each line's values after it in the editor shows the method's state at a glance.

**Depends on.** M58 (the Codalus debugger and its evaluator), M12 (inline hints in the editor), M14 (PerfTips' placement).

**Decisions.** [D50](#decision-register): after M61, in any order with M63 and M64. Settled at plan time (skill `grill-me`):
- On or off by default (`debug.inlineValues`)?
- Which values are read? Recommended: locals, parameters and fields; an auto-property through its backing field, with no call; other properties on a click.
- How many lines above the stop?
- Do the values follow the frame selected in the Call Stack?

**Scope.**
- **The language host** answers LSP 3.17's `textDocument/inlineValue` for C# and Visual Basic. For each line of the stopped method up to the stop, it returns the variables and member accesses the line reads or writes, found with Roslyn's syntax and semantic model, as variable lookups and evaluatable expressions. F# gets them through FsAutoComplete if it answers.
- **The shell** asks for the stopped frame's range:
  - It takes values from the variables already read for Locals where it can.
  - It evaluates the rest with the debugger, each with a timeout and without side effects.
  - It draws them after each line's end as `name = value` in the editor's inline-hint style. A value changed since the last step gets the changed-value color, and the text is cut to the editor's width.
- **At the stop:**
  - Hovering a value shows its data tip, which expands.
  - Values follow the selected frame, if decided, and clear on Continue.
  - In a loop, the value is the one at the stop.
- **Switches:** one for all languages, one per language.
- **The budget:** values never block typing or stepping. They arrive after the stop's first frame is drawn.
- **Other languages:** LSP servers that answer `textDocument/inlineValue` through the M11 bridge get the same drawing.
- **M64** uses the same drawing for binding values in XAML.

**Tests.**
- The language host's answers on fixtures: locals, parameters, fields, properties, lambdas, pattern variables, tuples, `out` variables.
- The drawing, in headless shell tests against the scripted debugger.
- A benchmark: a stop's time to first frame is unchanged within noise.
- A smoke step.

**Exit criteria.** On Windows, Linux and macOS, a stop under the Codalus debugger shows each line's values after it, updated on each step, with stepping's latency budget unchanged.

---

## Phase 4: Platform and release

The maintainer added this phase on 2026-10-10 and put it next, after M16b and before M16c. It has four goals:
- keep Codalus on the newest .NET
- prove that the older versions of .NET work
- automate releases and updates
- have all of this in place before the repository goes public

### M30 — .NET 11 and following .NET releases

**Goal.** Codalus runs on .NET 11. On the day .NET 11 is released (GA is expected in November 2026), it fully supports .NET 11 projects. After that, Codalus moves to every new .NET release (D22).

**Split (ADR 0025, [checkpoint](checkpoints/m30a.md)).**
- **M30a** (done, on the first release candidate): the hosts on any SDK, and .NET 11 projects while Codalus still runs on .NET 10.
- **M30b** (at checkpoint on the second release candidate, [checkpoint](checkpoints/m30b.md); finished on the GA SDK): Codalus on .NET 11, and the .NET 11 SDK's Roslyn (5.12 at RC2) in the language host and C# Interactive, which brings C# 15 and the .NET 11 SDK's Razor generator. Also the `net11.0` targets in the regular fixtures.

**Depends on.** Nothing new, but it touches every host.

**Decisions.** D22: Codalus moves to each new .NET major version when it ships, starting with .NET 11.

**Scope.**
- **Codalus on .NET 11:**
  - `global.json` uses the .NET 11 SDK, and `Directory.Build.props` targets `net11.0` for the shell and every host. The shell is Native AOT on 11, with no new trimming warnings.
  - Check every dependency on 11: Avalonia, Dock, the Roslyn, MSBuild and NuGet client packages, Microsoft.Testing.Platform, Coverlet, Velopack (M31) and the TextMate engine. Record any version changes in `THIRD-PARTY-NOTICES.md`.
  - CI, `eng/validate.sh`, `eng/wsl-test.sh` and the Mac validation install the .NET 11 SDK.
- **The hosts and the user's SDK.**
  - The build host loads MSBuild from the user's SDK. An SDK's MSBuild needs that SDK's runtime or a newer one.
  - The hosts must start with whatever SDK the user has installed, from the oldest one M33 supports to the newest.
  - The ADR picks one of two options:
    - the hosts carry the runtime they target: one private runtime in the package, shared by all hosts
    - the hosts roll forward onto the newest installed runtime
  - The installers' prerequisites (M31) change to match.
- **.NET 11 projects** (`net11.0` with the .NET 11 SDK):
  - **Opening:** projects open and evaluate. `net11.0` appears in the New Project dialog, the target framework lists and the property pages.
  - **C# 15 in the language host:** the host's Roslyn tracks the compiler of the newest SDK. New syntax doesn't show false errors, and analyzers and source generators built against the new Roslyn load.
  - **Build and run:** build, run, Hot Reload (`dotnet watch` from SDK 11) and Razor (the SDK 11 source generator).
  - **Debugging:** a netcoredbg release that supports the .NET 11 runtime.
  - **Tests and C# Interactive:** tests and coverage on 11 (VSTest, MTP, Coverlet), and C# Interactive with C# 15.
  - **Markup host schemas:** the new `global.json`, `runtimeconfig` and MSBuild properties.
  - **SDK status:** the SDK and workload status (M9) shows 11 and marks SDKs that are out of support.
- **The upgrade checklist.**
  - `docs/release/dotnet-upgrade.md` lists every step above.
  - Each later major version of .NET (12 in November 2027, and so on) follows it as a milestone-sized task. The task starts at the first release candidate and finishes at GA.

**Fixtures.**
- `net11.0` targets in `samples/BuildAndRun` and `samples/Debugging`.
- A multi-targeted `net10.0;net11.0` project in `samples/Testing`.
- C# 15 features in `samples/LanguageFeatures`.

**Budgets.** Measure startup, typing, idle memory and the size of the shell's binary before and after the move. None of them may regress.

**Risks.**
- netcoredbg can lag behind a new runtime. If no netcoredbg release supports 11 at GA, debugging on 11 is a documented gap until one does.
- Avalonia, Dock or another dependency may not support the new runtime or its AOT compiler on day one.
- Work can start on the release candidate, with `allowPrerelease` in `global.json` for the time being. The milestone isn't done until it builds on the GA SDK.

**Exit criteria.**
- Codalus builds on .NET 11 and passes its tests and the smoke test on three OSes.
- The `net11.0` fixtures open, build, run, debug, test and Hot Reload.

### M31 — Automated release cycle and installers

**Goal.** Releases are fully automated.
- Work lands on `develop`, which publishes nightly builds.
- A merge into `master` publishes a stable build.
- Each release is a GitHub release, with setup installers for every platform.

**Depends on.** M7 (packaging, ADR 0009). M31 replaces the manual packages of `release.yml`.

**Decisions.**
- D17: installers built with Velopack
- D18: the Linux formats
- D19: no code signing for now
- D20: switched on when the repository goes public
- D21: branches and versioning

**Scope.**
- **Branches** (D21):
  - `develop` is the default branch. Day-to-day commits land there directly. Every pull request runs CI (`pipeline.yml`); since 2026-11-14 a push to `develop` starts no run, and the nightly tests its head on Windows, macOS and Linux.
  - `master` only receives merges from `develop` (each one is a stable release) and hotfixes. After a hotfix release, the workflow merges `master` back into `develop`. (Since 2026-10-21 a release reaches `master` through a `release/X.Y.Z` branch cut from `develop`: [ADR 0028](adr/0028-release-cycle-and-installers.md), [docs/release/releasing.md](release/releasing.md).)
  - `CLAUDE.md`, `CONTRIBUTING.md` and the go-public checklist change from committing to `master` to committing to `develop`. The `validate` scratch branch stays.
- **Versioning** (D21):
  - A one-line `VERSION` file at the repository root holds the version of the next release (for example `0.2.0`). `Directory.Build.props` and the workflows read it. The shell's `VersionPrefix` moves there.
  - **Stable:** the version as it is, tagged `v0.2.0`. The release fails if the tag already exists.
  - **Nightly:** `0.2.0-nightly.20261011.1` (the date and the run number), so it sorts before the stable `0.2.0`.
  - After a stable release, the workflow commits the next minor version (`0.3.0`) to `develop`. A new major version or a patch is a manual edit of the file.
  - Local builds keep the `-dev` suffix and never update themselves (M32).
  - Versions stay 0.x until the maintainer says otherwise, even after the repository goes public (D14).
- **Builds** (D27): Windows x64, macOS on Apple silicon, Linux x64 and Linux ARM64. The Linux ARM64 packages use GitHub's ARM64 Linux runners.
- **Workflows:**
  - **Nightlies**: once a night (`pipeline.yml`'s schedule, 00:17 UTC, since 2026-11-14), `develop`'s head is published as a nightly when its run passes and it has none yet. From 2026-10-14 to 2026-11-13 every push to `develop` whose run passed was one; before that `release.yml` with kind `nightly`, and `nightly.yml` until 2026-10-13. A push to `develop` starts no run: its pull request ran CI.
    - It builds the installers on three OSes and smoke-tests the installed packages.
    - It publishes a GitHub prerelease, `v0.2.0-nightly.20261011.1`, with the commits since the previous nightly as its notes.
    - Only the last 14 nightlies are kept.
  - **Stable releases**: `pipeline.yml` runs on every push to `master` (`release.yml` until 2026-10-14).
    - It runs the same build and smoke test.
    - It publishes a GitHub release `v0.2.0` with release notes, the update feed (M32), the apt and dnf repositories, and the winget manifests.
  - **Release notes** are generated from the commits since the previous stable tag. They are grouped by milestone (commit subjects name the milestone) and link to the checkpoint summaries. If `CHANGELOG.md` has a hand-written section, it goes first.
  - **While the repository was private** (D20, until 2026-10-11) the workflows ran on manual dispatch only; since it went public every push to `master` runs them, and every push to `develop` did until 2026-11-14 (now the nightly's schedule).
- **Installers** (D17, D18):
  - **Windows:**
    - a Velopack `Setup.exe`: per-user, no administrator rights, a Start menu entry, an uninstall entry, and the `codalus` command on the `PATH`
    - the portable zip, which stays
    - the winget manifests, which point at the installer
  - **macOS:** a Velopack `.pkg`, which replaces the `.dmg`, plus a zip of the `.app`.
  - **Linux:**
    - an **AppImage** (Velopack), which updates itself
    - **`.deb` and `.rpm`** packages, served from an apt repository and a dnf repository that the release workflow publishes on GitHub Pages. They are signed with the project's repository key. These packages update with the system (`apt upgrade`, `dnf upgrade`).
    - the **`.tar.gz`**, which stays
    - Flatpak stays a `TODO(issue)` (ADR 0009). The manifest is kept.
  - **Prerequisites:**
    - The installers don't install the .NET SDK or git. The installer or the first run checks for them and links to their downloads.
    - The `.deb` and `.rpm` declare them as dependencies.
- **Signing** (D19):
  - The installers aren't code-signed for now.
  - Every asset has a SHA-256 checksum in the release, and the update feed is signed with the project key (M32).
  - The user guide shows how to get past SmartScreen ("More info → Run anyway") and Gatekeeper (right-click → Open).
  - **Revisit when going public:**
    - Windows: SignPath Foundation (free for open source) or Azure Trusted Signing
    - macOS: an Apple Developer ID, with notarization
    - The workflows already contain the signing steps. They wait behind secrets that aren't set yet.
- **Secrets:**
  - Repository secrets hold the signing key of the apt and dnf repositories and the feed signing key.
  - The public halves are in the repository and in the app.

**Architecture.**
- The only change in the app is where the version comes from.
- `eng/package.sh` becomes the per-OS build step that the workflows call. It can still be run locally.

**ADRs.** "Release cycle and installers". It replaces ADR 0009's packaging table.

**Tests.**
- `eng/smoke-test.sh --packages` installs each package the way a user would, runs the smoke test on the installed app, then uninstalls it and checks that nothing is left behind:
  - a silent `Setup.exe` on Windows
  - `installer -pkg` on macOS
  - the AppImage on Linux, plus the `.deb` and `.rpm` in containers
- A dry-run mode (`pipeline.yml`'s `dry_run` dispatch input) builds and verifies without publishing, so the workflow itself can be tested.
- The version stamping, the tag check and the version bump are scripts with unit tests.

**Exit criteria.** One nightly release from `develop` and one stable release from `master` are published by the workflows. Both install and pass the smoke test on Windows, macOS and Linux.

### M32 — Self-update

**Goal.** Codalus keeps itself up to date without getting in the way. Updates download in the background and are applied at the next restart (D16).

**Depends on.** M31 (releases and the update feed).

**Decisions.**
- D16: Velopack, a silent download, applied at restart
- D19: the feed has its own signature while the installers are unsigned

**Scope.**
- **Channels:**
  - stable (from `master`) and nightly (from `develop`)
  - The installed build sets the default. Options → Environment → Updates switches it.
  - Moving from nightly to stable installs the newest stable release, even though its version is lower, after a confirmation.
- **Checks:**
  - after startup, once the shell is interactive, off the UI thread
  - then every four hours
  - Help → Check for Updates checks right away.
- **Download and apply:**
  - Velopack's delta packages download in the background, at low priority.
  - The update is applied when the IDE next restarts.
  - A status bar item offers "Restart to update (0.3.0)". The restart reopens the solution and the documents (the AutoRecover state, M12).
  - Nothing is modal, and the restart isn't offered while debugging or building.
  - While the single instance has more than one window, the update waits until the last one closes.
- **Settings:**
  - `update.mode`: `auto` (the default), `notify` or `off`
  - `update.channel`
  - Turning updates off stops all update traffic. The update check is listed with the other network calls (Security track).
- **Feed verification:**
  - The release manifest is signed with the project key (ECDSA P-256 as built, since .NET 10 has no Ed25519; ADR 0029). The public key is built into the app.
  - The updater refuses a manifest whose signature doesn't verify, and a package whose hash doesn't match the manifest.
  - The ADR confirms that a custom Velopack update source is the place for this check.
- **Other kinds of install:**
  - **`.deb` and `.rpm`:** no self-update. A notification says that a new version is available through the package manager.
  - **`.tar.gz`:** Velopack only updates Windows and macOS installs and AppImages. The tar.gz build gets "update available" notifications with a link to the release, unless the ADR finds a way to update it in place.
  - **winget:** winget installs are Velopack installs, and they update themselves.
  - **Development builds** (`-dev` versions, `dotnet run`) never check.
- **What's new:** after an update, the release notes of every version since the previous one open once in a document. Help → What's New opens them again.
- **Everything ships together:**
  - The helper hosts, the built-in plugins and netcoredbg are inside the package, so they update with the shell.
  - M21's server bundles follow the client's version.
  - M22's plugin updates and components reuse the download and verification code.
- **Pulled releases:** a bad release can be pulled from the feed. Clients that haven't installed it skip it, and the next release fixes the clients that have.

**Architecture.**
- The Velopack client (the `Velopack` NuGet package, MIT) runs in the shell:
  - its startup hook runs at the start of `Main`
  - the checks and downloads run in a workbench `UpdateService`
- Velopack's own update process applies the packages after the shell exits.
- The ADR checks that the client works under Native AOT. If it doesn't, the update logic moves to a small supervised helper process.

**ADRs.** "Self-update": channels, verification, kinds of install.

**Tests.**
- **Integration tests against a local folder feed.**
  - Install version N, publish N+1 to the feed, then check, download and restart, and verify that N+1 runs.
  - Cover a delta update and a refused unsigned manifest.
- **Headless UI tests** for the status bar item, the settings and What's New.
- **Release workflows:** they run the same update test against the installed packages on three OSes.

**Budgets.**
- Startup must not regress. Velopack's hook is measured in the cold-start scenario.
- The background download doesn't affect the typing budget.
- Idle memory doesn't change.

**Exit criteria.**
- On each OS, an installed nightly updates itself to the next nightly through the published feed.
- The same works for a stable install updating to the next stable release.
- While the repository is private, the feed is read with a token (D20).

**Then: going public** (D29, done 2026-10-11). After M32's checkpoint, work through the go-public checklist. The maintainer changes the visibility. That switches on the automatic releases (D20) and hosted Weblate (D11), and starts the review of code signing (D19).

### M33 — Older .NET: .NET Core 2.0 to .NET 10

**Goal.** Prove that projects targeting every version of .NET (Core) from 2.0 to 10.0 work in Codalus. Fix what doesn't work, or document it (D23).

**Status ([ADR 0030](adr/0030-older-dotnet.md), [checkpoint](checkpoints/m33.md)).** Built on 2026-10-11, in one checkpoint. The support table is [Older .NET versions](user-guide/dotnet-versions.md) in the user guide; the SDK floor is 2.1.200.

**Depends on.**
- M30 (the hosts start with any SDK)
- It relies on M4 (build and run), M5 and M14 (debugging), and M8 (tests).

**Decisions.** D23: what is validated.

**Scope.**
- **Target frameworks:**
  - `netcoreapp2.0`, `2.1`, `2.2`, `3.0` and `3.1`
  - `net5.0`, `net6.0`, `net7.0`, `net8.0`, `net9.0` and `net10.0`
  - `netstandard2.0` and `netstandard2.1` libraries referenced from them
  - Out of scope: `netcoreapp1.x`, and .NET Framework (a non-goal).
- **With the current SDK** (the common case: an old project in a new IDE), each target framework goes through:
  - **Opening:** evaluation, the Dependencies node (including the package-based `Microsoft.NETCore.App` of 2.x) and the property pages.
  - **IntelliSense:** references are resolved from targeting packs or packages, and the default language version of each framework applies (C# 7.3 for 2.x, 8 for 3.x, …), so diagnostics match the compiler.
  - **Build, run and debug.**
  - **Tests:** the test SDK and adapter versions that these frameworks support (VSTest for the old ones), and coverage.
  - **Hot Reload:** works from .NET 6. For older frameworks the command is disabled, and the reason is given.
  - **NuGet:** the package manager offers the versions that are compatible with the framework.
- **Older SDKs pinned by `global.json`:**
  - Opening and building are checked down to the oldest SDK the build host can load. That floor is recorded in the ADR and the user guide.
  - Below the floor, Codalus names the SDK the solution asks for and says why it can't load it, instead of failing silently.
- **Operating systems:** every OS where the framework's runtime installs.
  - **Windows x64:** all of the frameworks.
  - **Linux x64:**
    - The old runtimes (2.x to 5.0) need OpenSSL 1.x and an old ICU, which current distributions don't have.
    - Test them in containers of the distributions they supported.
    - Document what users on current distributions need.
  - **macOS on Apple silicon:**
    - .NET 6 and later run natively. 2.x to 5.0 run as x64 under Rosetta.
    - Run and Debug must launch the x64 `dotnet`.
    - Debugging an x64 process needs the x64 netcoredbg. Ship it, download it, or record a gap.
- **A support page** in the user guide: a table of target framework × feature × OS, with every gap and its reason.
- **Keeping it checked:** the matrix becomes a test suite. It runs at every milestone checkpoint and for every new .NET release (M30's checklist).

**Fixtures.** `samples/TargetFrameworks/`, standalone like every sample:
- a console app, a library and an xUnit test project for each framework
- a multi-targeted library (`netstandard2.0;netcoreapp3.1;net8.0`)
- an ASP.NET Core 2.1 app (the old hosting model) and an ASP.NET Core 3.1 app
- folders that pin older SDKs in `global.json`

**Tests.**
- `eng/get-runtimes.sh` installs the runtimes and SDKs into `.work/dotnet-compat`, locally and in CI. The versions are pinned, and the official install script does the installing.
- The suite runs on Windows, in WSL and on the Mac.
- Hosted CI runs it on manual dispatch only, because installing a dozen runtimes is slow.

**Risks.**
- netcoredbg's support for 2.x and 3.x runtimes: its `dbgshim` and the runtimes' debugging interfaces.
- Old test SDKs and adapters may not work with the current VSTest or MTP clients.
- MSBuild from very old SDKs may not load in a host on a new runtime. That sets the `global.json` floor.

**Exit criteria.**
- The support table is filled in from test results on three OSes.
- Every "no" in it has a reason, and either a `TODO(issue)` or a documented gap.

### M59 — No telemetry from the tools the IDE runs

**Why.** The maintainer's request of 2026-11-13. Codalus sends no telemetry and turns none on in what it ships ([Out of scope](#out-of-scope)), but some tools it starts send their own unless an environment variable stops them:
- **Avalonia's build task.** Every Avalonia 12 package brings `Avalonia.BuildServices` (11.3.2). Its `AvaloniaStats` target runs before `CoreCompile` in every build that isn't a design-time build. Its collector posts to `av-build-tel-api-v1.avaloniaui.net`, by the package's README:
  - a machine identifier it keeps, and the machine name, hashed;
  - the project's name, hashed;
  - the output type, target framework, runtime identifier and Avalonia version;
  - the development environment, the operating system and any CI it detects.

  Its only opt-out is the environment variable `AVALONIA_TELEMETRY_OPTOUT=1`: no MSBuild property turns it off. Codalus sets that variable nowhere:
  - not for the build host, where users' Avalonia projects build;
  - not for `dotnet watch`, `dotnet test` or `dotnet ef`;
  - not for its own builds in `pipeline.yml`, `.github/actions/setup`, `eng/validate.sh` and the smoke test.
- **The .NET SDK.** Each call site sets `DOTNET_CLI_TELEMETRY_OPTOUT=1` itself: templates, the previewer, web development, Check Environment, benchmarks, the Windows Forms designer, the REPL host's NuGet restore and remote test environments. The build host's start (`BuildHostRuntime` sets only `DOTNET_NOLOGO`) and the pipeline don't set it.
- **Other tools.** Microsoft.Testing.Platform's `TESTINGPLATFORM_TELEMETRY_OPTOUT` is set only in `eng/validate.sh`; `dotnet-svcutil`'s is set where it runs. Any other tool the IDE starts may have a switch of its own.

**Depends on.** Nothing.

**Decisions.** [D50](#decision-register): this milestone comes first. Settled at plan time (skill `grill-me`) and recorded as new entries:
- Does a value already in the user's environment win? Recommended: yes, so a user who opted in stays opted in.
- Do the integrated terminal's shells get the variables? Recommended: no, the terminal is the user's own.
- What happens to a project on an Avalonia Accelerate tier that refuses the opt-out? The task says its Community and Trial tiers require telemetry. Find out how it reports that and say so in the build output.

**Scope.**
- **One helper** in `Codalus.Platform` adds the opt-outs to a process's environment:
  - the variables: `DOTNET_CLI_TELEMETRY_OPTOUT`, `AVALONIA_TELEMETRY_OPTOUT`, `TESTINGPLATFORM_TELEMETRY_OPTOUT`, `DOTNET_SVCUTIL_TELEMETRY_OPTOUT`, and any the sweep finds;
  - the hosts: build, language, debug, diagnostics, previewer, designer, REPL, T4, and the remote server, which passes them on to what it starts;
  - the tools: `dotnet watch`, `test`, `ef`, `new`, `tool` and `publish`.

  It replaces today's separate call sites. The programs the user runs and debugs get nothing new: their telemetry is the user's choice.
- **A sweep of every tool Codalus starts** (`eng/`, `src/`) for telemetry of its own, each one found added to the helper or recorded with why it can't be.
- **The repository's own builds:** the variables in `.github/actions/setup` for every job, and in `eng/validate.sh`, `eng/smoke-test.sh`, `eng/wsl-test.sh` and the benchmark scripts. `CONTRIBUTING.md` says to set them for a build outside the scripts.
- **A source-scan test,** like `ProcessTreeTests`: every place that starts a `dotnet` process or a host goes through the helper.
- **The user guide** names the variables the IDE sets, and says the terminal is left alone. The Security track's network-call list gains the line.

**Tests.**
- The helper keeps a value the user already set.
- The build host's and `dotnet watch`'s environments carry the variables.
- The source scan.
- A CI step fails a job that runs without them.

**Exit criteria.** On Windows, Linux and macOS, every process the IDE starts to build, test, watch, migrate or preview an Avalonia fixture runs with both opt-outs, CI's jobs run with them, and the scan test keeps new process starts on the helper.

---

## Phase 5: Web and cloud-native

### M15 — ASP.NET Core and Hot Reload

**Goal.** A productive ASP.NET Core loop: run, browse, call endpoints, change code, and see the change without a restart.

**Split (ADR 0022).** **M15a** (done): the Endpoints Explorer (`codalus/aspnet/endpoints`), `.http` files with environments, request variables and an HTTP Response window, the environment selector, the HTTPS development certificate and user secrets. **M15b** (done, [checkpoint](checkpoints/m15b.md)): Hot Reload through `dotnet watch` (Roslyn's hot-reload packages aren't on nuget.org), with browser refresh. **M15c** (done, [ADR 0041](adr/0041-scaffolding-and-service-references.md)): Add New Scaffolded Item, with the Entity Framework and Identity scaffolders run by the user's `dotnet-aspnet-codegenerator` (the ADR's pick over `dotnet scaffold`) as a child of the build host, empty items from the SDK's item templates, and a form generated from each scaffolder's parameters with M27's DbContext discovery; service references as `OpenApiReference` (NSwag, the ADR's pick over Kiota) and `Protobuf` (`Grpc.Tools`) items, from a file or a URL, with Refresh.

**Depends on.** M4, M5, M14 (only for the Hot-Reload-while-debugging result), M11 (JSON schemas).

**Scope.**
- **Templates:** web, webapi, mvc, razor, blazor, grpc and worker (through the M2 `dotnet new` support).
- **Run:**
  - Launch profiles with application URLs and launch-browser (the system default or a chosen browser).
  - **Kestrel only**: IIS and IIS Express are Windows-only and a non-goal.
  - An environment selector (`ASPNETCORE_ENVIRONMENT`).
- **HTTPS development certificates:**
  - check, create and trust them through `dotnet dev-certs`
  - platform-specific guidance for Linux trust stores
- **User secrets:** initialize `UserSecretsId` and edit `secrets.json`.
- **Configuration:** completion for `appsettings*.json` keys and values. This uses the ASP.NET schema, plus keys discovered from options classes where Roslyn can find them.
- **Endpoints Explorer:**
  - minimal API routes and controller actions, found by Roslyn analysis (`codalus/aspnet/endpoints`)
  - navigation from a route to its handler
  - "generate request" into a `.http` file
- **`.http` files:**
  - an editor (grammar, variables, environments in `http-client.env.json`)
  - a request runner, with the response shown in a tool window (headers, body formatted by content type, timing)
  - request history
- **Scaffolding** (the classic IDE's "Add > New Scaffolded Item"):
  - controllers (empty, with read/write actions, API controllers with EF Core), Razor Pages, MVC views, minimal API endpoint groups
  - Blazor CRUD pages, and ASP.NET Core Identity pages
  - built on the open-source scaffolders (`dotnet scaffold` and `dotnet-aspnet-codegenerator`, MIT; the ADR picks one), with a dialog generated from each scaffolder's parameters
  - The EF Core parts need M27's DbContext discovery. Until M27 ships, the dialog takes the context type by name.
- **Service references:**
  - OpenAPI client generation through Kiota (MIT) or NSwag (MIT); the ADR decides
  - gRPC client and server generation through `Grpc.Tools`, with `.proto` editing (grammar)
- **Hot Reload**, for all project types (console, web, worker, Blazor Server):
  - Applies code edits to a running process without a restart, on save (configurable).
  - **Rude edits** offer a restart.
  - Web apps get **browser refresh** and CSS hot reload.
- **Library manager and npm:** listed as candidates. Not committed in this milestone.

**Architecture.**
- **Hot Reload, the same way `dotnet watch` (MIT) does it:**
  - **Delta computation:** `codalus-lshost` computes deltas with Roslyn's hot-reload service (the `ExternalAccess` watch/hot-reload API), comparing the current solution with the baseline from the launch.
  - **Delivery:** an agent assembly is injected with `DOTNET_STARTUP_HOOKS`, and `DOTNET_MODIFIABLE_ASSEMBLIES=debug` is set. It is based on `Microsoft.Extensions.DotNetDeltaApplier` from `dotnet/sdk` (MIT; vendor or reference it). The agent applies deltas through `MetadataUpdater.ApplyUpdate`.
  - **Browser refresh:** for web apps, the agent cooperates with the browser-refresh middleware script (from `dotnet/sdk`, MIT).
  - **Orchestration:** the shell decides when to apply. The launcher (build host or shell) owns the process.
- **Protocol:** `codalus/hotReload/*` (start a session, apply, report rude edits, restart).

**Dependencies.**
- The Roslyn `ExternalAccess` hot-reload packages (MIT). **Availability risk:** they may only be published on the .NET engineering feeds. Decide between the feed, building from source and vendoring, and record the supply-chain decision.
- Delta applier and browser refresh (MIT, `dotnet/sdk`).
- Kiota or NSwag (MIT).

**ADRs.** "Hot Reload architecture" and "HTTP file format and runner" ([ADR 0022](adr/0022-aspnet-core-loop.md)). "Service reference generation" ([ADR 0041](adr/0041-scaffolding-and-service-references.md), with scaffolding).

**Fixtures.** `samples/Web/`: minimal API, MVC, Razor Pages, gRPC and worker apps. A hot-reload app with scripted edits: a method body change (supported), a signature change (rude) and a CSS change.

**Budgets to propose** (compare with `dotnet watch` and Rider):
- Save → change active in the running app, for a single-method edit: ≤ 1 s.
- Endpoints Explorer populated: ≤ 1 s after the solution loads.

**Risks.**
- The `ExternalAccess` APIs change with every SDK.
- Combining the startup-hook agent with netcoredbg.
- Trusting development certificates on Linux.

### M16 — Razor, Blazor and web front-end

**Goal.** Rich editing for `.razor` and `.cshtml`, Blazor run, debug and hot reload, and good HTML, CSS and JavaScript editing.

**Split (ADR 0023).** **M16a** (done): Razor through the Razor source generator in the C# host (C# features mapped through the generated code, component, parameter and directive completion, diagnostics), Blazor Web App run and Hot Reload. **M16b** (done): HTML, CSS and JavaScript/TypeScript language services on a pinned, on-demand Node runtime (D3, ADR 0024). **M16c** (done, ADR 0026): Blazor WebAssembly run and Hot Reload, and WebAssembly and JavaScript debugging through `vscode-js-debug`. **M16d** (done, ADR 0027): compound sessions (server and browser together), debugging a URL, npm scripts as tasks, scoped CSS, HTML and CSS inside Razor, ESLint and Prettier.

**Depends on.** M15, M11, F1 (generated and virtual documents), F4 (Node policy).

**Decisions.** D3 (Node), decided in ADR 0024.

**Scope.**
- **Razor language services** from `dotnet/razor` (MIT):
  - **Recommended approach:** "cohosting" inside the Roslyn language host, which is upstream's direction.
  - **C# inside Razor:** completion, diagnostics, navigation, rename and code actions, mapped through generated documents.
  - **Razor syntax:** tag helper and component completion, directives, component parameters, formatting, and go to a component's definition.
- **HTML, CSS and JavaScript/TypeScript:**
  - **Inside Razor:** HTML and CSS editing.
  - **Standalone files:** `.html`, `.css`, `.js`, `.ts` and `.json`.
  - **Recommended under D3:** the VS Code HTML, CSS and JSON language services (MIT) and the TypeScript language server (TypeScript is Apache-2.0; `typescript-language-server` is MIT), all running on the on-demand Node runtime through the M11 LSP bridge.
- **Blazor:**
  - Run Server, WebAssembly and Web App (interactive render modes).
  - Hot Reload for components (M15).
  - **WebAssembly debugging:** the BrowserDebugProxy (`dotnet/runtime`, MIT) speaks the Chrome DevTools Protocol to Chromium-based browsers, and the DAP side is bridged through `vscode-js-debug` (MIT, Node). Firefox is a gap.
- **JavaScript debugging** for web apps, through `vscode-js-debug`: breakpoints in `.js` and `.ts` with source maps, and compound sessions with the server-side C# debugger.
- **Static web assets and scoped CSS** (`.razor.css` nesting and completion).
- **npm:** `package.json` scripts shown as runnable tasks, and npm restore. Library Manager (`libman.json`) is a candidate.

**Dependencies.**
- `dotnet/razor` (MIT). **Availability risk:** the packages are on the .NET engineering feeds, and the APIs are `ExternalAccess`.
- The VS Code HTML, CSS and JSON language services (MIT).
- TypeScript (Apache-2.0) and `typescript-language-server` (MIT).
- `vscode-js-debug` (MIT).
- Node.js (MIT), downloaded on demand under D3.

**ADRs.** "Razor integration (cohosting)". "Web language services and the Node runtime". "Browser debugging".

**Fixtures.** `samples/Web/Blazor*`: Server, WebAssembly, Web App, a Razor class library, an MVC app with tag helpers, and a site with TypeScript.

**Budgets to propose.**
- Typing budget 2 holds in `.razor` files.
- Razor completion: compare with Rider.
- Diagnostics updated ≤ 500 ms after the user pauses typing.

**Risks.**
- Razor's coupling to specific Roslyn versions.
- The size of the Node download and keeping it up to date.
- CDP debugging differences between browsers and OSes.

### M27 — Data and Entity Framework Core tooling

**Goal.** Replace what the classic IDE's Server Explorer, SQL Server Object Explorer, SQL editor and EF Core integration give a .NET developer, for the databases .NET developers actually use.

**Split (rule 5).** **M27a** (EF Core, [ADR 0036](adr/0036-ef-core-integration.md), [checkpoint](checkpoints/m27a.md)): DbContext discovery, migrations, scripts, bundles, reverse engineering, the model view and compiled models, all through the user's `dotnet-ef` run by the build host. **M27b** (ADRs 0037 and 0038, [checkpoint](checkpoints/m27b.md)): the database explorer in `codalus-datahost`, the data grid, the query editor and plans, the SQL language service and SQL database projects.

**Depends on.** M11 (language registry, LSP bridge), M15 (scaffolding uses DbContext discovery). M13's credential store (in `Codalus.Platform`) holds connection secrets.

**Decisions.** D15: SQL Server, PostgreSQL, SQLite and MySQL/MariaDB first, T-SQL through SQL Tools Service, and DacFx only if its licence is OSI-approved.

**Scope.**
- **Entity Framework Core:**
  - discover `DbContext` types and their providers in the solution (Roslyn plus design-time builds)
  - **migrations:** add, remove, list, apply to a chosen connection, revert to a migration, generate an idempotent SQL script, and bundles (`migrations bundle`), with each migration's SQL shown before it is applied
  - **reverse engineering** (`dbcontext scaffold`): pick a connection, tables and options, then generate entities and the context
  - a **model view:** entities, keys, relationships and owned types as a read-only diagram, plus the `DbContext` debug view
  - **compiled models** (`dbcontext optimize`)
  - All of these run the user's own `dotnet-ef` (MIT, EF Core) against the user's projects, in a separate process, never inside a host. Workspace trust applies, because design-time EF runs the user's code.
- **Database explorer:**
  - **connections:** SQL Server, PostgreSQL, SQLite and MySQL/MariaDB at first, with connection strings taken from `appsettings*.json`, user secrets and Aspire resources
  - browse the schema: databases, schemas, tables, columns, keys, indexes, views, procedures and functions
  - a data grid to view and edit table data (paged, with explicit commit), and import and export as CSV or JSON
  - **a query editor:** run all or the current statement, with results grids, messages, execution time, cancel, and history. It also shows the estimated and actual execution plan where the engine offers one (SQL Server XML plans, PostgreSQL `EXPLAIN`).
- **SQL language service:**
  - highlighting, completion of keywords and of schema objects from the active connection, diagnostics and formatting
  - **T-SQL:** Microsoft's SQL Tools Service (`microsoft/sqltoolsservice`, MIT; it powers the open-source mssql extension) through the M11 LSP bridge (D15).
  - **Other dialects:** grammar-based highlighting plus schema completion from the connection
- **SQL database projects:** SDK-style `.sqlproj` (Microsoft.Build.Sql) loads and builds through MSBuild like any project. Add schema compare and publish to a database, if the DacFx licence allows it (verify; D15).
- **Secrets:** connection passwords never go in settings. They stay in the source the user chose (user secrets, environment), or in the OS credential store.

**Architecture.**
- A new lazy `codalus-datahost` holds the ADO.NET providers, the connections and query execution. It is supervised, so a hung query or a provider crash never reaches the shell. Every query is cancellable.
- The shell renders the explorer tree, the grids (virtualized) and the plan viewer.
- EF commands run `dotnet-ef` as a child process of the build host, which has the project context.

**Dependencies.**
- Microsoft.Data.SqlClient (MIT), Npgsql (PostgreSQL licence, which is OSI-approved and permissive), Microsoft.Data.Sqlite (MIT, with SQLitePCLRaw Apache-2.0 and SQLite in the public domain), MySqlConnector (MIT).
- `microsoft/sqltoolsservice` (MIT) or ScriptDom (MIT).
- `dotnet-ef` is the user's tool, not our dependency. We install it as a local tool on request (M9).

**ADRs.** "Data host and providers". "SQL language service". "EF Core integration".

**Fixtures.**
- `samples/Data/`: a web app with an EF Core context and migrations for SQLite (runs everywhere, including CI), plus a reverse-engineering source database.
- SQL Server and PostgreSQL tests use containers on the Linux runner only (see M17's CI note).

**Budgets to propose.**
- Opening a table with 1M rows: first page ≤ 500 ms after the server responds, with scrolling smooth.
- Completion from the schema: ≤ 100 ms after the schema is cached.

### M17 — Containers, Aspire and publishing

**Goal.** Get an app from the IDE to a deployable artefact or container, and develop multi-service apps with .NET Aspire.

**Depends on.** M15, M14 (container attach), M9 (property pages).

**Decisions.** D12: integrate with Aspire only through the IDE execution protocol, and never redistribute its orchestrator (DCP).

**Scope.**
- **Publish profiles** (`.pubxml`), with a UI:
  - folder output
  - framework-dependent or self-contained, RID
  - single-file, trimmed, ReadyToRun, **Native AOT** (trim and AOT warnings are surfaced in the Error List)
  - **container images** through the SDK's built-in container support (`PublishContainer`, MIT), to the local daemon or a registry
  - Cloud-specific targets (Azure, AWS, GCP) are opt-in plugins, not core.
- **Docker:**
  - **Files:** Dockerfile and `compose.yaml` editing (grammar, schema, and optionally the Dockerfile language server under D3).
  - **Add Docker support:** generates a Dockerfile that matches the official .NET templates.
  - **Build and run:** build and run a container, and run compose.
  - **Compose projects:** load the classic IDE's Docker Compose project files (`.dcproj`) as solution items, so solutions created in the classic IDE open without errors. Also run and debug the compose file directly, with no project file needed.
  - **Debugging:** debug a project running in a container (netcoredbg made available in the container and attached through `docker exec`, using M14).
  - **Containers tool window:** containers, images, logs, environment, ports and files.
  - **Engines:** Docker and Podman, through their CLIs or the Engine API.
  - "Fast mode" (mount the build output into a base image, as the classic IDE does) is a candidate.
- **.NET Aspire:**
  - Detect AppHost projects, and run the AppHost.
  - Show the **resource tree** (projects, containers and executables, with state, endpoints and logs) inside the IDE, and open the Aspire dashboard (MIT).
  - Implement the IDE side of Aspire's **IDE execution protocol**, so the AppHost asks Codalus to launch, and optionally debug, each project.
  - Debug all services as one compound session.

**Dependencies.** Docker.DotNet (MIT), if the Engine API is used rather than the CLIs. The Aspire packages are the user's dependencies, not ours.
- **D12:** check the licence of Aspire's orchestrator (DCP). It runs as part of the user's app, and we don't redistribute it. Our integration must not need to ship it.

**ADRs.** "Publishing and container tooling". "Aspire integration".

**Split (rule 5, 2026-10-11).** **M17a** (containers, [ADR 0042](adr/0042-container-tooling-and-publishing.md), [checkpoint](checkpoints/m17a.md)): Dockerfile and compose editing, Add Docker Support, run and debug in a container, compose files and `.dcproj`, the Containers window, Docker and Podman. **M17b** (Aspire, ADR 0043, [checkpoint](checkpoints/m17b.md)): AppHost run, the resource tree, the dashboard, the IDE execution protocol, compound debugging. **M17c** (publishing, ADR 0042, [checkpoint](checkpoints/m17c.md)): publish profiles and their UI, folder, self-contained, single-file, trimmed, ReadyToRun, Native AOT and container publishing.

**Fixtures.** `samples/Containers/`: a web app with a Dockerfile, a compose app, and an Aspire AppHost with two projects plus a Redis container.

**CI note.** Container tests run on Linux runners only, because GitHub's macOS runners have no Docker and Windows runners don't run Linux containers. Other OSes are covered by manual checkpoint testing.

### M63 — Services under the debugger: compose and Aspire

**Why.** The maintainer's request of 2026-11-13. Today:
- Debug Compose Service debugs the one service the user picks.
- An Aspire debug session holds up to seven projects.
- Hot Reload and profiling don't reach into containers (remote profiling is M21a's deferred work).
- A compose service runs from its image, so a code change needs an image build.

A solution of services needs every .NET service debugged at once, each one restarted, attached to or profiled alone while the others run, and code changes reaching them without an image build.

**Depends on.**
- Containers and Aspire: M17a (compose, fast mode) and M17b (the Aspire window, the IDE execution protocol).
- The debugger: M58b (its bundle copied into containers), M55 (Apply Code Changes), M14c (several programs in one session).
- M18 (`codalus-diaghost`) and M16 (Blazor WebAssembly debugging).

**Decisions.** [D50](#decision-register): after M61, in any order with M62 and M64. Settled at plan time (skill `grill-me`):
- Where does the IDE's compose override live (`.codalus/state/<solution>/`), and how is it shown?
- Is fast mode the default for compose?
- How does profiling reach a container: a collector copied in, as the debugger's bundle is, or the diagnostics port's socket shared through a mount?
- Does Aspire's seven-project limit go?

**Scope.**
1. **Compose in fast mode:**
   - Each .NET service is found by its build context and Dockerfile, a `.dcproj`'s `DockerServiceName`, or its project.
   - It runs the IDE's Debug build, mounted into its Dockerfile's `base` stage through an override file the IDE writes. A code change rebuilds the project and restarts the service, with no image build.
   - Rerun restarts only the services whose build changed.
   - Services that aren't .NET run as the compose file says.
2. **Debug every service:**
   - Debug Compose starts all services and attaches the Codalus debugger to each .NET one, held at its start so start-up breakpoints hit. Each is a program of the one session (M14c).
   - Restart, Stop, Debug and Detach work on one service while the others run.
   - Paths in the container map back to the solution's files.
3. **Hot Reload in containers:** Apply Code Changes reaches every debugged service, through the debugger in its container (M55). A service run without the debugger gets it through the same agent or `dotnet watch` in the container, decided at the spike.
4. **Profiling in containers:**
   - CPU, allocations, counters and memory snapshots of a service in its container, from its start or attached;
   - through `codalus-diaghost` reaching the container's diagnostics port;
   - this closes M21a's deferred remote profiling for containers.
5. **Aspire:** every project resource runs under the debugger (the limit reviewed). The Aspire window restarts, debugs, Hot Reloads or profiles each resource alone.
6. **Blazor WebAssembly:** components debug in the browser (M16) when their server runs in a container or under Aspire.
7. **Engines:** Docker and Podman alike, through the user's CLI and its current context.

**Tests.** The container tests run on Linux runners (M17's CI note), with `mcr.microsoft.com/dotnet` images only, and remove what they create:
- a two-service compose fixture debugged whole, with a breakpoint in each, one service restarted while the other stays stopped, and an edit applied to one;
- Rerun restarting only the changed service;
- a profile of a service;
- an Aspire fixture with three projects debugged and one profiled;
- a smoke step.

Windows and macOS get the tests that need no engine.

**Exit criteria.** On Linux with Docker and with Podman, and on Windows and macOS with Docker Desktop (checked by hand, since their runners have no engine):
- every .NET service of a compose file or an AppHost runs under the debugger at once;
- each one is restarted, Hot Reloaded or profiled alone;
- a code change reaches a compose service without an image build.

---

## Phase 6: Diagnostics

### M18 — Profiling and diagnostics tools

**Goal.** Replace the classic IDE's Diagnostic Tools, the performance profiler and the memory analysis tools with open EventPipe-based equivalents. They work on all three OSes.

**Depends on.** M5, M14 (the dump view is shared). F3 helps for rich views.

**Scope.**
- **Performance Profiler hub:**
  - Like the classic IDE's Alt+F2 page: pick one or more tools, and a target (the startup project, a running process, or an executable with arguments).
  - Results are saved as session files under `.codalus/` that can be reopened and compared.
- **Diagnostic Tools window** during debugging or a normal run:
  - CPU usage, GC heap and working set over time
  - GC events and an exceptions timeline
  - a live view of `System.Runtime` counters
- **Counters monitor:**
  - attach to any .NET process by PID or name
  - custom EventCounters and `System.Diagnostics.Metrics` meters
  - export as CSV or JSON
- **CPU profiling:**
  - EventPipe sample profiler, started and stopped on a running process, or from launch to profile startup
  - **Views:** a top-down call tree, a bottom-up hot-path view, a **flame graph**, and caller/callee
  - **Filtering:** by time range and thread
  - **Source:** hot-line attribution in the editor gutter
- **Allocations:** allocation sampling events, shown as types and allocation stacks.
- **.NET Async:** task and async-method timelines from the TPL event provider (start, await, completion), with the longest-running tasks and their stacks. This is the classic IDE's ".NET Async" tool.
- **Threads and contention:** lock contention events with the contending stacks, thread pool starvation and injection events, and a per-thread state timeline.
- **Exceptions:** first-chance exceptions over time, grouped by type and throw site.
- **File I/O:** read and write activity where the runtime or OS emits it. Windows ETW gives the most detail. Expect partial data on Linux and macOS, and document what each OS gives.
- **Instrumentation** (exact call counts and times, which the classic IDE has as a separate tool): a candidate. It needs a CLR profiler (`ICorProfiler`) of our own, written as native code. Not in M18: it is reviewed with the other candidates after the last milestone (D30).
- **Memory:**
  - GC heap snapshots (gcdump), with type statistics and paths to roots
  - **diffs between two snapshots**, for leak hunting
  - full-dump object inspection through ClrMD (shared with M14)
- **Events viewer:**
  - open and save `.nettrace`, and view arbitrary EventSource and EventPipe events with filters
  - export to the Speedscope and Chromium trace formats
- **Activity views:**
  - HTTP requests (from `System.Net` events)
  - database commands, for providers that emit DiagnosticSource events
  - `Activity` spans in a timeline
- **BenchmarkDotNet integration:**
  - find `[Benchmark]` methods and run them with gutter glyphs
  - results table, and history across runs
- **Out of scope:** kernel-level native profiling (ETW kernel stacks, `perf_events`). It is a candidate.

**Architecture.**
- A new `codalus-diaghost` handles trace processing (TraceEvent is heavy and needs JIT). It is supervised and lazy.
- Large traces stay in the host. The shell asks for aggregated, paged views, so large trees and flame graphs never cross the wire in full.
- The flame graph is a custom Avalonia control.

**Dependencies.**
- Microsoft.Diagnostics.NETCore.Client (MIT).
- Microsoft.Diagnostics.Tracing.TraceEvent (MIT; also check the licences of the native binaries the package contains).
- ClrMD (MIT).
- BenchmarkDotNet (MIT).

**ADRs.** "Diagnostics host and trace processing". "Profiler views".

**Fixtures.** `samples/Diagnostics/`: a CPU-bound app, an allocation-heavy app, a leaking app, an async-heavy app, and a benchmark project.

**Split (rule 5).** **M18a** ([ADR 0044](adr/0044-diagnostics-host-and-trace-processing.md), [ADR 0045](adr/0045-profiler-views.md), [checkpoint](checkpoints/m18a.md)): `codalus-diaghost`, the Performance Profiler hub and saved sessions, the Diagnostic Tools window, the counters monitor, CPU profiling with its views and hot lines; fixtures `CpuBound`, `Allocations`, `Leaky` and `AsyncHeavy`. **M18b** ([ADR 0046](adr/0046-profiler-tools.md), [checkpoint](checkpoints/m18b.md)): allocations, memory snapshots (gcdump) and their diffs, full-dump inspection shared with M14, .NET Async, threads and contention, exceptions, file I/O, the events viewer with Speedscope and Chromium export, activity views, BenchmarkDotNet (and its fixture), comparing sessions; fixtures `Activities` and `Benchmarks`.

**Budgets to propose.**
- Sampling overhead in the CPU fixture: ≤ 10%.
- Opening a 1 GB `.nettrace` file: first view within a measured target. The UI is never blocked.
- Flame graph zoom and pan: no frame > 50 ms.

---

## Phase 7: UI frameworks

### M19 — Avalonia XAML editing and live previewer

**Goal.** First-class Avalonia development: rich `.axaml` editing and a live previewer. This is where ADR 0001's Avalonia choice pays off, because the previewer is .NET and Avalonia.

**Depends on.** M11 (XML infrastructure), M4 (builds), M12 (navigation).

**Scope.**
- **`.axaml` editing:**
  - **Completion:** elements, attributes, property values and enums, markup extensions, resources, style selectors, `x:Class` and `x:DataType`.
  - **Compiled bindings:** binding-path completion, which needs Roslyn type information.
  - **Diagnostics:** live parse errors, plus XAML compiler (XamlX) errors mapped back from builds.
  - **Navigation and editing:** go to definition (types, resources, styles), `x:Name` rename, hover, formatting.
- **Live previewer:**
  - Renders the edited file side by side with the editor, updated on edit (debounced).
  - Design-time data (`d:DataContext`, `d:DesignWidth`, `d:DesignHeight`), zoom, theme variant switching and scale.
  - Clicking in the preview selects the element in the XAML, and the reverse.
  - The preview needs a build of the project. Code-behind changes trigger an incremental rebuild.
- **Templates:** the Avalonia templates (MIT) through `dotnet new`.
- **Live Visual Tree and Live Property Explorer** for a running Avalonia app, as the classic IDE has for XAML apps:
  - the element tree, with selection in the app shown as highlighted adorners
  - property values with their sources (local, style, template, inherited), editable live
  - go from an element to its XAML source line
  - This needs a diagnostics agent injected into the app through a startup hook (the same technique as M15's Hot Reload agent). Reuse the open-source `Avalonia.Diagnostics` model where it fits, and check its licence.
- **Runtime XAML hot reload** for running apps: a candidate, which needs an open-source approach.

**Architecture.**
- **Previewer process:** the user's app runs out of process under Avalonia's designer host, with the remote protocol (`Avalonia.Remote.Protocol`, MIT): XAML updates go in, frames come out over a local transport. Out of process is required, because it runs user code and possibly a different Avalonia version from the shell.
- **Rendering:** the shell renders the frames in a tool window and forwards input.
- **XAML language service:** in the build host or a markup host, reusing the open-source Avalonia XAML completion engine from AvaloniaVS or the Avalonia VS Code extension (MIT; verify the licence and that it can be reused) where possible.

**ADRs.** "Avalonia previewer hosting". "XAML language service".

**Fixtures.** `samples/Avalonia/`: an MVVM app, a control library, styles and resources, compiled bindings, and design-time data.

**Budgets to propose.**
- Edit → preview updated: p95 ≤ 300 ms after the first render.
- Build → first preview frame: ≤ 3 s.

### M64 — XAML depth: Hot Reload, refactorings and XAML debugging

**Why.** The maintainer's request of 2026-11-13. The XAML engine (M19a, M40a) edits, completes and checks Avalonia and WPF XAML, and the live tools (M19b, M40b) show a running app's tree. But:
- a XAML change still needs a restart;
- a rename from XAML stops at `x:Name`;
- a binding that fails at run time is silent in the IDE.

**Depends on.**
- XAML: M19 and M40 (the engine in the C# host, the previewers, the live agent).
- Debugging: M58 (the Codalus debugger), M62 (inline values, for binding values after XAML lines).
- M12 (the refactoring UI).

**Decisions.** [D50](#decision-register): after M61, in any order with M62 and M63. Settled at plan time (skill `grill-me`):
- How does XAML Hot Reload replace live content? Proposed: Avalonia's runtime XAML loader in the live agent, loading again each live instance of the edited `x:Class`; WPF's `XamlReader`, as the WPF previewer uses it.
- What does it keep (the data context, named fields, event handlers, state), and what does it refuse, asking for a restart as rude edits do?
- Does it apply on save or as you type?
- MAUI and WinUI stay out: they have no open runtime loader (M20's and M44's gaps).

**Scope.**
1. **XAML Hot Reload for Avalonia and WPF.** A saved `.axaml` or `.xaml` file reaches the running app under Run or Debug through the live agent: each live window, user control, style or resource dictionary from that file is updated in place. A change that can't be applied is an Error List row saying why, with an offer to restart. This replaces the parity matrix's candidate.
2. **Rename across C# and XAML, both ways, through the rename preview:**
   - Renaming a C# property, command, type or resource updates compiled binding paths (under `x:DataType`), `{x:Static}`, `x:Class`, type references and resource keys.
   - Renaming a binding path, a resource key or an element type in XAML renames the C# symbol and its other uses.
3. **Extract Resource and Extract Style:**
   - Extract Resource moves an attribute's value to a resource, in the file, the nearest dictionary or `App.axaml`/`App.xaml`, with a key, and offers to replace every equal value.
   - Extract Style moves an element's attributes into a style: a class selector in Avalonia, a keyed or implicit `Style` in WPF.
4. **Generate from use:**
   - An unknown binding path on the `x:DataType` (or `d:DataContext`) offers to add the property to the view model.
   - An unknown command binding offers the command: an `ICommand` property, or a `[RelayCommand]` method when CommunityToolkit.Mvvm is referenced.
   - A missing converter resource offers a converter class and its resource.
5. **XAML debugging:**
   - Failed bindings in the running app (Avalonia's binding log, WPF's `PresentationTraceSources`) are Error List rows at their XAML line. A setting stops the debugger at one, as at a thrown exception.
   - XAML breakpoints: on an element (it stops when the element is created), on an attribute (when XAML sets the property), and Break When Value Changes on a property in the Live Property Explorer.
   - While stopped, each binding's current value is drawn after its XAML line, with M62's drawing.
   - The Live Property Explorer says why a style applies to the selected control or doesn't: its selector or trigger, and which part failed.

**Tests.**
- The C# host's refactorings on golden files, Avalonia and WPF.
- Hot Reload on the Avalonia fixture in headless shell tests, and on the WPF fixture by Windows CI.
- Binding failures and XAML breakpoints against the fixtures in the debugger suites.
- Smoke steps for XAML Hot Reload and a failed binding.

**Exit criteria.** On Windows, Linux and macOS (WPF on Windows only):
- a saved XAML change appears in the running app without a restart;
- a rename crosses C# and XAML both ways;
- Extract Resource, Extract Style and generate-from-use work;
- a failed binding is listed at its line, and XAML breakpoints stop.

MAUI (M20) moved to [phase 10](#phase-10-mobile) on 2026-10-10 (D6).

---

## Phase 8: Remote

### M21 — Remote development

**Goal.** Work on code that lives on another machine (SSH), in WSL or in a container, with local-feeling editing.

**Depends on.** F1 and F2 (required), M10 (terminals), M14 (remote attach), M17 (containers).

**Scope.**
- **Split architecture:**
  - **Local:** the shell keeps the UI and the editor buffers, so typing never crosses the network.
  - **Remote:** a version-locked **`codalus-server`** runs on the remote machine and hosts:
    - the language and build hosts
    - debug adapters and test runs
    - terminals (PTYs)
    - workspace plugin hosts and the file-system provider
  - **Transport:** multiplexed JSON-RPC channels over a single stdio stream.
- **Targets:**
  - **SSH** to Linux, macOS and Windows machines.
  - **WSL** on Windows (`wsl.exe` launch).
  - **Dev Containers:** the `devcontainer.json` subset (image, Dockerfile, compose, features, ports, `postCreateCommand`). Use the Dev Containers CLI (MIT, Node, under D3), or implement the subset in C#. The ADR decides.
  - Attaching to a running container.
- **Server installation:**
  - The client copies or downloads a self-contained server bundle for the remote RID, verifies its checksum, and caches it in `~/.codalus-server/<version>/`.
  - Updates happen with the client.
- **Port forwarding:** for web apps (M15) and debug sessions, with automatic detection of listening ports.
- **Remote test environments:** run and debug tests from a local solution in WSL, a container or an SSH target, without opening the whole workspace remotely (the classic IDE's `testenvironments.json`). This reuses the M8 controller with a remote test runner started by `codalus-server`.
- **Plugin placement:** the manifest gets a field (for example `"runsOn": "ui" | "workspace"`) that says where a plugin runs.
- **Resilience:** reconnect after a network drop, resynchronizing the open documents and sessions.
- **Security:**
  - Use the **system OpenSSH client**, which honours `~/.ssh/config`, agents, `known_hosts` and keys. The IDE never sees passwords.
  - The server listens on stdio only, never on a network port.
  - The threat model is written in the ADR.

**ADRs.** "Remote development architecture". "Transport and multiplexing". "Dev Containers support".

**Fixtures and tests.**
- CI: SSH into a container on the Linux runner, with a full open/edit/build/debug cycle.
- WSL: manual on Windows at the checkpoint.
- A Dev Containers sample.

**Budgets to propose.**
- Typing: unchanged from local.
- Completion: ≤ local + one RTT + 20 ms at 50 and 150 ms RTT (simulated).
- Opening Solution50 remotely: ≤ local + 2 s at 50 ms RTT.
- Reconnect: ≤ 5 s.

---

## Phase 9: Ecosystem

### M22 — Plugin platform 1.0 and marketplace

**Split.** M22a: API 1.0 and the contribution points ([checkpoint](checkpoints/m22a.md), ADR 0058). M22b: the developer experience ([checkpoint](checkpoints/m22b.md), ADR 0059). M22c: distribution and trust ([checkpoint](checkpoints/m22c.md), ADR 0060). M22d: the Components page with an offline layout, and plugin performance attribution ([checkpoint](checkpoints/m22d.md), ADR 0061).

**Goal.** Freeze plugin API 1.0, make plugin development pleasant, and give users a safe way to find and install plugins.

**Depends on.** F1, F3, and the proposed APIs proved by built-ins: test controllers (M8), language servers (M11), the visualizer API (M14), the SCM provider used by Git (M13), and placement (M21).

**Decisions.** D2 (declarative views first, webviews after 1.0), D5 (NuGet as the transport).

**Scope.**
- **Freeze API 1.0.** Promote the proved proposed APIs, and apply ADR 0003's post-1.0 policy (additive minor releases, the `CODALUS0001` deprecation diagnostics).
- **Contribution points to complete:**
  - **From earlier milestones:** languages, grammars and language servers (M11), test controllers (M8), visualizers (M14), SCM providers (M13).
  - **Debuggers:** DAP adapter contributions.
  - **Appearance:** themes and icon themes, snippets.
  - **UI:** quick picks and input boxes, progress, declarative views (D2: forms, lists, trees, tables and toolbars, rendered by the shell), and custom editors for file types. Webviews follow after 1.0 as a proposed API.
  - **Platform:** file-system providers, authentication providers.
- **Developer experience:**
  - a `dotnet new codalus-plugin` template
  - a `Codalus.Plugins.Testing` package for headless plugin tests
  - "Run plugin in a development instance", with a debugger attached to its plugin host
  - an API reference generated from XML docs, plus samples
- **Distribution (D5, decided):**
  - **NuGet is the transport.** Plugins use a dedicated package type, are discovered through nuget.org search filtered by that type, and reuse NuGet's author and repository signing. Private feeds work too.
  - **The UI:** a plugin browser in the IDE, auto-update (reusing M32's download and verification code), enable and disable per workspace, and a "bisect plugins" troubleshooting command.
- **IDE components** (the equivalent of the classic IDE's installer, its workloads and components):
  - One "Components" page lists everything Codalus downloads on demand: Node, FsAutoComplete, the web language servers, `vscode-js-debug`, the remote server bundles, grammars and schema caches.
  - For each component: version, size, licence, and update or remove.
  - **Offline layout:** an exported folder of components for air-gapped machines.
- **Plugin performance attribution,** like the classic IDE's "Manage Extension Performance":
  - activation time, slow calls and memory, per plugin and per host
  - a notification when a plugin keeps slowing a feature, offering to disable it
- **Trust:**
  - signature verification and a publisher identity
  - a **declared permissions** manifest (network, processes, file system outside the workspace), shown before install
  - **Be honest that .NET plugins can't be sandboxed in-process.** The permissions inform the user. They aren't enforced. WASM-based plugins with enforced capabilities are a candidate.
- **Non-.NET plugins:** the wire protocol is language-agnostic, but whether to ship an official non-.NET SDK (for example TypeScript) is a candidate decision.

### M23 — Personalization, settings sync and localization

**Split.** M23a: Fonts and Colors, keymap presets, the importers, import and export, window layouts and onboarding ([checkpoint](checkpoints/m23a.md)). M23b: profiles, settings sync, customizing menus and toolbars, and the localization foundation ([checkpoint](checkpoints/m23b.md)). M23c: the rest of the UI's strings into the catalogues (the views' baseline and the messages built in code), a translation call in the plugin API for plugins' runtime text ([checkpoint](checkpoints/m23c.md)). Translations come as pull requests (D11).

**Scope.**
- **Profiles:** named sets of settings, key bindings, layout and enabled plugins. Switch profiles, export and import them.
- **Keymap presets:** the classic IDE, VS Code, Rider/ReSharper, Emacs. **Importers:** VS Code `settings.json` and `keybindings.json`, and the relevant parts of the classic IDE's `.vssettings`.
- **Customization:**
  - **Fonts and Colors:** a UI for overriding the colours of individual syntax classifications, editor elements (selection, current line, find highlights) and UI elements, on top of the active theme
  - customize menus, toolbars and context menus: add, remove, reorder and create toolbars from any command
  - named window layouts (save, apply, switch per profile), full-screen mode, and a distraction-free editing mode
- **Import and export settings,** as a file, choosing categories (the classic IDE's Import and Export Settings wizard).
- **Managed settings for organizations:** an optional machine-wide policy file that locks settings, such as disabling network features or plugin installation (the classic IDE supports group policies). Not in M23: it is a candidate, reviewed after the last milestone (D30).
- **Settings sync** with a **user-chosen backend**: a Git repository, a gist, or a synced folder. There is no Codalus-hosted service, and nothing syncs until the user sets it up.
- **Localization:**
  - Move every UI string to resources (AOT-safe), with a pseudo-localization build and a test that catches hard-coded strings.
  - A community translation workflow (D11): translations are pull requests into the resource files, checked against the English (`TranslationCatalogTests`).
  - An RTL layout review.
  - Plugin manifest localization (`%key%` placeholders with per-locale files).
- **Onboarding:** a first-run experience (theme, keymap, import), and tips, using the Welcome plugin.

### M28 — AI assistance

**Status.** The maintainer decided yes on 2026-10-10 (D7), as the design below describes: off by default, with any provider. The classic IDE (2026) makes GitHub Copilot central:
- inline and next-edit suggestions, chat and agent mode
- MCP servers
- AI help in the debugger, the profiler, test generation, commit messages and pull request descriptions

Copilot's integration is proprietary, and so is IntelliCode (see the [traps](#known-proprietary-traps)). Parity therefore means an open design, or an explicit decision not to build this.

**Design.**
- **Principles:**
  - off by default, with no telemetry
  - the user picks a provider, and nothing is sent anywhere until then
  - a visible indicator and a per-workspace switch
  - secrets and files that `.gitignore` or a `.codalusignore` excludes are never sent
- **Provider API** (plugin API, proposed first):
  - chat and completion models from any vendor, behind one interface
  - local models (for example through an OpenAI-compatible local server)
  - bring your own key, stored in the OS credential store
  - Built-in providers are thin plugins. None of them is privileged.
- **Features, in order:**
  1. chat with solution context (selection, open files, symbols, diagnostics, build output), with code blocks applied through the M3 diff preview
  2. inline completions and next-edit suggestions, which must stay within budget 2 (never blocking typing; suggestions arrive asynchronously)
  3. AI actions on existing surfaces, each one opt-in: explain an exception or a failing test, propose a fix for a diagnostic, generate tests (M8's Create Unit Tests), draft commit messages and pull request descriptions (M13), and summarize a profile (M18)
  4. **agent mode:** multi-step edits and commands. Every file change goes through the preview, and every command through an approval prompt. It is bounded by workspace trust.
- **MCP client:** connect user-configured MCP servers, and expose Codalus' own context (solution model, diagnostics, tests, build) as an MCP server for external agents.

**ADRs.** "AI provider API and data boundaries". "Agent mode safety model".

### M48 — External agents over the Agent Client Protocol

**Why.** On 2026-10-18 the maintainer asked for AI Chat to run external coding agents (pi through pi-acp, Claude through its ACP adapter, Codex, Gemini CLI, GitHub Copilot, OpenCode, Goose) next to the built-in agent, over the Agent Client Protocol (ACP): the IDE serves their file, terminal and permission requests, and gives every agent the IDE's tools through `codalus mcp`.

**Depends on.** M28's AI Chat, agent mode's checks and MCP (ADR 0062, 0063), M10's process launching, M3's refactoring preview, workspace trust (ADR 0004).

**Decisions.** D34 (decided 2026-10-18 by the maintainer): external agents call their own provider, so CLAUDE.md's "`AiService` is the only code that may send workspace content to a model" can't fully hold for them; they are allowed as a recorded exception: off by default, configured in user settings only, trusted workspaces only, and labeled in the UI ("External agent: uses its own provider and data policy. Codalus checks what it asks the IDE for."). The built-in agent stays the default and keeps the full boundary. Recorded in [ADR 0079](adr/0079-external-agents-over-the-agent-client-protocol.md).

**Scope.**
- **The client:** in `Codalus.Workbench/Ai/Acp/`, on `Codalus.Rpc`'s JSON-RPC over stdio with source-generated `System.Text.Json`; types written from the official schema (version noted in the code); protocol version 1 and capabilities negotiated in `initialize`. No community .NET ACP package (unofficial; dotacp depends on reflection-based StreamJsonRpc).
- **Configuration:** `ai.agents` (user settings only), a name to `{ "command", "args", "env" }`; the user's CLIs, started by `SupervisedProcess`, one process per chat session, stopped on New Chat, Stop-and-close and exit. Pinned examples for pi, Claude, Codex and Gemini in the user guide; none shipped or installed.
- **AI Chat:** an agent picker (Built-in, then each agent), AI on and a trusted workspace required (the chat says why otherwise); `session/new` with `cwd` = the workspace root, no additional directories, and `codalus mcp` by the running executable's absolute path and the current `--user-data-dir`, its pipe enabled for the session; `session/update`s in the turn and step UI (message and thought chunks, plans, tool calls and their updates as steps with clickable locations, available commands as `/commands`, modes, compaction notices); Stop as `session/cancel`; the label whenever an external agent is chosen.
- **Serving the agent:** `fs/read_text_file` (the editor's buffer or the disk, confined to the workspace, excluded files refused, redacted, line and limit), `fs/write_text_file` (the preview, answered after Apply or Reject), `session/request_permission` (the approval dialog, Reject the default, no always-allow, `cancelled` on cancel), `terminal/*` (approved first, the command timeout, live and redacted output, killed on cancel, released on request), `authenticate` (the agent's methods; nothing stored but through `SecretStorage`), elicitation only if cheap.
- **Logging:** each request and tool call in the AI Output channel, without content.
- **Diffs** an agent applied itself shown read-only, an open editor reloaded; the user guide says only `fs/write_text_file` edits are reviewed.

**Tests.** A stand-in ACP agent in `tests/Shared` playing scripted sessions (initialize, `session/new`, a prompt turn with chunks, tool calls, file reads and writes, a permission, a terminal command, cancel, a crash mid-turn). Workbench: capability negotiation, confinement and exclusions on `fs/*`, redaction, a rejected write and permission, cancel mid-turn, `codalus mcp` with an absolute path, a workspace setting can't add an agent, an untrusted workspace refuses one. Shell headless: the picker, the label, the step rendering.

**Exit criteria.** On Windows, Linux and macOS, an ACP agent configured in user settings answers in AI Chat, its reads, writes, permissions and commands pass the IDE's checks, and Stop cancels it.

**Status.** Done (at checkpoint, [m48](checkpoints/m48.md), ADR 0079), 2026-10-18, validated on Linux; the Windows and macOS runs are open (CI). Elicitation isn't advertised (a form dialog wasn't cheap enough to do well here); HTTP MCP servers in `session/new`, terminal sign-in, `session/load` and agents in remote windows are `TODO(issue)`. Terminal sign-in was built in 0.6 (#79, D43, [ADR 0083](adr/0083-connecting-external-agents-from-templates.md)), with Connect to *agent* from templates.

### M60 — The IDE's tools for agents, round 2

**Why.** The maintainer's request of 2026-11-13, building on [ADR 0092](adr/0092-the-ides-tools-for-agents-and-a-compact-ai-chat.md). Through `codalus mcp`, agents already get:
- code intelligence;
- builds, tests and runs;
- the debugger;
- a web app's browser.

They still fall back on the CLI or plain text edits for the rest of the IDE: refactoring, Hot Reload, profiling, containers and Aspire, Git, NuGet and migrations. They can't see or drive a desktop app they build. An agent outside the IDE reaches it only while a window is open and `ai.mcpServer.enabled` is on.

**Depends on.**
- Agents: ADR 0063 and M28c (agent mode's checks), ADR 0079 and M48 (external agents' pipes), ADR 0092 (`IdeTools`, `ShellHost.IdeToolAsync`, `ai.agent.ideActions`), ADR 0095 (AI Console's agents).
- The live agent in Avalonia and WPF apps: M19b and M40b.
- The features the tools wrap: M17 (containers and Aspire), M18 (profiling), M27a (EF Core), M9 (NuGet), M13 (Git), M55 (Apply Code Changes).

**Decisions.** [D50](#decision-register): this milestone comes second. Settled at plan time (skill `grill-me`) and recorded as new entries:
- How do edits made by tools (rename, code actions, format, replace) get approved? Through the preview, as agent mode's file changes do, or as actions under `ai.agent.ideActions`?
- Which new tools are Read and which are Action?
- Does driving a desktop app need an approval of its own?
- Which Git operations are offered? Recommended: commit, but never push or a forced operation.
- The consent question for outside agents.
- Whether the headless mode (item 10) is built, and its trust gate.

**Scope.** Every new tool joins `IdeTools.BuiltIn` and passes the dispatcher's checks: paths confined to the workspace, excluded files left out, answers redacted and cut to size, and a line in the AI Output channel for each call.
1. **Code changes:**
   - `rename_symbol`;
   - `get_code_actions` and `apply_code_action` (fixes and refactorings at a place);
   - `format_document`;
   - `replace_in_files`, on Find and Replace in Files' engine.

   Each change is one undo step, approved as decided.
2. **Hot Reload and profiling:**
   - `apply_code_changes` to the program being debugged or run under Hot Reload;
   - `profile_start` and `profile_stop`, which return a CPU summary (hot paths, top functions);
   - `memory_snapshot`, which returns the largest types and their root paths.
3. **Services:**
   - compose services and Aspire resources, listed with their state;
   - start, stop, restart or debug one;
   - their logs, and an Aspire resource's traces and metrics where the resource service has them.
4. **Data and packages:**
   - EF Core migrations listed, added, applied and scripted, through M27a's flow and the user's `dotnet-ef`;
   - packages searched, added, updated and removed, through M9's one path, with its feeds and credentials.
5. **Git:**
   - status, diff, log, a file's history and blame;
   - stage, commit, stash, check out a branch;
   - conflicts and their resolution.
6. **The desktop app being built:** an Avalonia app, or a WPF app on Windows, under Run or Debug, reached through the live agent (M19b, M40b):
   - its windows, with a picture of each;
   - the control tree, with each control's type, name, text, state and bounds;
   - input sent to a control (click, text, keys, scroll) inside the app, never moving the user's pointer or taking their focus.

   A program the agent starts itself can run off-screen: under Xvfb on Linux where it is installed, and by a method chosen at the spike elsewhere.
7. **The IDE itself:**
   - run a command by its ID, under the command's own enablement, with a list of commands agents never get (exit, settings sync, plugin installs, sign-ins and the like);
   - read settings;
   - a picture of an IDE window;
   - type into the integrated terminal (an action).
8. **Long calls:** builds, tests, debug waits and profiles send MCP progress notifications every 10 seconds when the client sends a progress token. Each call's waits and their durations go in the AI Output channel, never its content.
9. **Outside agents:**
   - An agent connecting through `codalus mcp` to a window asks once per folder: Allow, Don't allow, or Always for this folder. This is on top of `ai.mcpServer.enabled`. A question unanswered for two minutes is refused.
   - Options → AI → MCP Server shows each known agent's setup (its command line and its JSON, with this install's path filled in), each with a Copy button.
   - The user guide gives a committed `.mcp.json` example.
10. **A headless IDE for unattended agents**, if the plan keeps it: `codalus mcp --folder <path>` starts an IDE with no window over a trusted folder. It has the same tools and checks, takes actions only when `ai.agent.ideActions` is `allow` (nobody is there to ask), and ends with the agent's pipe.

**Tests.**
- Each tool against the existing stand-ins: the scripted debugger, the fake hosts, `tests/Shared`'s Git and NuGet fixtures, recorded `dotnet-ef` output, the container engine stand-in.
- Exclusions and redaction on every new answer.
- The desktop-app tools on the Avalonia fixture in the headless shell tests, and on the WPF fixture by Windows CI.
- Progress notifications with a slow fake build.
- The consent question's three answers and its timeout.
- A smoke step that drives the fixture app through `codalus mcp`.

**Exit criteria.** On Windows, Linux and macOS, an external agent connected through `codalus mcp` can do each of these, with every call passing the IDE's checks and showing in the IDE's windows:
- rename a symbol and apply a fix;
- apply a change through Hot Reload;
- profile a run;
- restart a compose service;
- add a package;
- commit;
- click a button in the Avalonia fixture and read the result.

---

## Phase 10: Mobile

### M20 — .NET MAUI

**Status.** The maintainer decided go on 2026-10-10 (D6): Android, iOS and Mac Catalyst. M20 comes after M28 and before UI polish (M34), so it is the last feature milestone before Visual Basic and F#.

**Goal.** Create, build, deploy, debug and edit .NET MAUI apps for Android, iOS and Mac Catalyst.

**Depends on.** M19 (the XAML engine), M14 (debugger depth), M17 (publishing), M9 (workloads).

**Constraints.**
- MAUI has no Linux target, so on Linux only the Android target works.
- Its Windows target is WinUI, which the mission lists as a non-goal technology, so the Windows target is out of scope. M44 proposes it (D31).
- iOS and Mac Catalyst builds need macOS and Xcode. Android needs the Android SDK and a JDK.
- MAUI apps run on the **Mono runtime** on Android and iOS, and **netcoredbg doesn't debug Mono**. M20 needs a Mono soft-debugger DAP adapter. MonoDevelop's debugger libraries and `vscode-mono-debug` are MIT.
- Microsoft's MAUI XAML language service, XAML Hot Reload and Live Preview are proprietary. We build our own or accept gaps.

**Scope.**
- **Android** on all three OSes:
  - **Devices:** the device and emulator list, starting emulators, and SDK and JDK detection. When something is missing, offer to install it through the Android workload's own targets.
  - **Deploy and debug** through a Mono debugger adapter.
- **iOS and Mac Catalyst** on macOS hosts:
  - **Devices:** simulators and devices, and the signing identities and provisioning profiles that a build will use.
  - **Deploy and debug** through the same Mono debugger adapter.
- **MAUI XAML editing:** the M19 engine, with MAUI schemas taken from assemblies.
- **C# Hot Reload,** where the Mono runtime supports it.
- **Workloads:** the status and installation of the `maui`, `android`, `ios` and `maccatalyst` workloads (M9's workload status).
- **Templates:** `dotnet new maui` and the related templates in the New Project dialog.
- **Gaps:**
  - the WinUI target (non-goal; proposed for M44)
  - a XAML previewer (none exists in open source; candidate)
  - XAML Hot Reload (candidate)

**Process.** The Mono debugger adapter is a new supervised host, started only when a mobile debug session starts.

**ADRs.** "Mobile debugging through a Mono adapter". "Devices, emulators and simulators".

**Fixtures and tests.**
- `samples/Maui/`: an app with a page, a view model and a platform-specific file.
- **Android:** tested in an emulator on Windows and Linux.
- **iOS and Mac Catalyst:** tested on the Mac, in the simulator.

**Risks.**
- The Mono debugger adapter's maturity.
- The workloads' size and installation time.
- Keeping the Xcode version aligned with the workloads.
- Apple signing for physical devices.

---

## Proposed phase: Windows desktop

**Decision (D31, 2026-10-16).** The maintainer moved the whole phase into scope as Windows-only features, in the order M42, M40, M41, M44, M43 (with M43b). Below, "on Linux and macOS" and "the Windows target" describe a later step that is decided separately; until then those parts are gaps, and the Windows remote target isn't a prerequisite.

**Status.** Proposed on 2026-10-13, from the maintainer's question: how far could the Windows-specific technologies left out of scope be supported, on Windows and from the other OSes, through emulation, Mono or a Windows machine? Nothing here is scheduled. WinForms, WPF, WinUI, non-SDK-style projects and .NET Framework run and debug are non-goals ([Out of scope](#out-of-scope)), and moving them into scope is D31. M42 (WCF) uses nothing Windows-only, so it can be scheduled without D31. Sizes are in sub-milestones the size of M19a, estimated before any spike.

**Why.** A large share of the .NET code in companies is WinForms, WPF and .NET Framework. The people who maintain it are among the users most likely to want an IDE other than the classic IDE, including on a Mac or a Linux machine.

**Three facts shape the plan.**
1. **Building and editing don't need Windows.** WinForms and WPF projects on modern .NET (`net8.0-windows`) build on Linux and macOS with `EnableWindowsTargeting=true`, and SDK-style .NET Framework projects build there with `Microsoft.NETFramework.ReferenceAssemblies` (MIT). Roslyn doesn't care which OS it runs on. So the editor, IntelliSense, navigation, refactoring and builds work on every OS.
2. **Running, debugging and rendering do.** From macOS and Linux they go through a Windows machine as a remote target: a local VM (Parallels or UTM on the Mac, QEMU/KVM or VirtualBox on Linux) or a PC on the network. Designers and previewers stream frames back the way the Avalonia previewer does, so they don't need a remote desktop. The running app's own window stays on the Windows desktop, seen through the VM's window or the user's remote desktop client.
3. **Emulation is a fallback, not a base.** Mono (maintained by WineHQ since 2024) runs much of .NET Framework 4.x, never had WPF, and doesn't run `net*-windows` apps; debugging on it comes from M20's Mono adapter. Wine runs some WinForms apps and WPF poorly, and debugging under it isn't realistic: at most a "Run under Wine" launch profile, as an experiment.

**At a glance.**

| | Windows | Linux and macOS | Size | Hardest part |
|---|---|---|---|---|
| WinForms and WPF projects, run, debug (M40a) | CoreCLR apps: netcoredbg debugs them | Edit and build locally; run and debug on the Windows target | ~⅓ | Nothing hard |
| WPF XAML editing (M40a) | The M19a engine | The same, locally | ~1 | WPF's conventions |
| WPF previewer and Live Visual Tree (M40b) | M19's designs on WPF | Frames from the Windows target | ~1–1.5 | Loading the project's own controls |
| WinForms designer (M41) | dotnet/winforms' design-time code (MIT) | Frames from the Windows target | ~2–3 | Reading and writing `InitializeComponent` |
| WCF (M42, done) | Clients, CoreWCF, `dotnet-svcutil` | The same | ~½–1 | Nothing hard |
| .NET Framework (M43) | Build, run; a desktop-CLR debugger | Edit and build locally; run on Mono or the Windows target | ~3+ | The debugger |
| MAUI on Windows and WinUI 3 (M44) | CoreCLR: netcoredbg | Only through the Windows target | ~1 | MSIX launch and attach |

Together about 10–14 sub-milestones, plus the Windows target (below).

**Shared prerequisite: Windows as a remote target.** M21's scope already includes SSH to Windows machines, and the M21a checkpoint left it as a `TODO(issue)`: the path map is Unix-only. These milestones need it on the other OSes, with:
- Windows paths under the local root: drive letters, case-insensitive matching and `\` separators (`RemotePathMap`).
- A `win-x64` bundle in `$(CodalusServerRids)`, and terminals on ConPTY with pwsh or cmd (Windows ships its own OpenSSH server).
- The previewer and designer hosts placed on the server, with their frames on a channel, and the remote-aware previewer that M21a listed as missing.
- About 1–1.5. M21b closed without it (the `TODO(issue)` from M21a stands), so it becomes a milestone part of its own once D31 is decided.

**Order (recommended).** M42 at any time, since it is small and cross-platform. Then, once D31 is decided: the Windows remote target, M40, M41, M44 after M20, and M43 last, after a spike on its debugger. The phase should come before M34's last pass, so that polish covers the designers.

### M40 — WinForms and WPF projects, WPF XAML and previewer

**Status.** Done (at checkpoint, [m40a](checkpoints/m40a.md) and [m40b](checkpoints/m40b.md), [ADR 0071](adr/0071-wpf-xaml-language-service.md) and [ADR 0072](adr/0072-wpf-previewer-hosting.md)), 2026-10-16, as Windows-only features (D31); on the other OSes the previewer and the live tools say so.

**Goal.** WinForms and WPF apps on modern .NET open, build, run, debug and test on Windows, and open, edit and build on every OS. WPF XAML gets the M19 engine and a previewer.

**Depends on.** M19 (the XAML engine, the previewer and the live agent), M14 (debugger depth), M21b's Windows targets for the other OSes.

**Constraints.**
- WinForms and WPF run only on Windows. They are CoreCLR apps there, so netcoredbg debugs them, and startup hooks work.
- The classic IDE's XAML designer and XAML Hot Reload are proprietary ([known traps](#known-proprietary-traps)).

**Scope.**
- **Projects:**
  - `UseWPF` and `UseWindowsForms` projects. On Linux and macOS, design-time builds set `EnableWindowsTargeting`, so these projects load with IntelliSense instead of failing with NETSDK1100.
  - Validate run, debug, tests (`net*-windows` test projects) and Hot Reload through `dotnet watch` on Windows.
  - The `wpf`, `wpflib`, `wpfusercontrollib`, `winforms`, `winformslib` and `winformscontrollib` templates. Add New Item gets Window, Page, User Control and Resource Dictionary for WPF, and Form and User Control for WinForms. `.xaml.cs` and `.Designer.cs` nest under their files.
- **WPF XAML editing** (`.xaml`):
  - The M19a engine, with WPF's namespace from `XmlnsDefinitionAttribute`, dependency and attached properties by convention (`FooProperty`, `GetFoo`/`SetFoo`), and WPF's markup extensions (`StaticResource`, `DynamicResource`, `Binding`, `x:Static`, `RelativeSource`, `TemplateBinding`).
  - Styles, triggers and setters, and resource lookup through merged dictionaries and `App.xaml`.
  - Binding paths from `d:DataContext` and `d:DesignInstance`. WPF bindings aren't compiled, so a wrong path is a warning, not an error.
  - The markup compiler's `MC*` errors, mapped back from builds as M19a does with `AVLN`.
- **WPF previewer** (Windows, or the Windows target):
  - A designer host on the project's own build output and its WPF version: `XamlReader` on the edited text, frames from `RenderTargetBitmap`, input forwarded.
  - Design-time data, zoom, and selection both ways, reusing `XamlPreviewViewModel` and the previewer protocol's shape.
- **Live Visual Tree and Live Property Explorer for WPF:** M19b's agent model over `VisualTreeHelper`, `LogicalTreeHelper` and `DependencyPropertyHelper.GetValueSource`, added by a startup hook.
- **Gaps:**
  - XAML Hot Reload (a candidate, as for Avalonia).
  - WPF and WinForms on .NET Framework (M43).

**Split.** M40a: projects, run, debug and XAML editing (~1.5). M40b: the previewer and the live tree (~1–1.5).

**Process.** The WPF designer host is a new process per previewed project, like Avalonia's. It runs user code, so only for trusted folders. On the other OSes it runs on the Windows target.

**ADRs.** "WPF XAML language service" (or an amendment to ADR 0047). "WPF previewer hosting".

**Fixtures and tests.**
- `samples/WindowsDesktop/`: a WPF MVVM app with resources, styles and a user control; a WinForms app with a form, a user control and resources; a test project for each.
- XAML editing tests run on every OS (Roslyn only). Run, debug and previewer tests run on Windows and skip elsewhere.

**Risks.** Third-party control suites in previews; WPF's XAML conventions are looser than Avalonia's, so completion has more to guess.

### M41 — Windows Forms designer

**Status.** Done, as a Windows-only feature (D31): M41a at checkpoint ([m41a](checkpoints/m41a.md), [ADR 0073](adr/0073-windows-forms-designer.md)), 2026-10-16, a working designer for common forms; M41b at checkpoint ([m41b](checkpoints/m41b.md), ADR 0073 amended), 2026-10-17, the rest of the designer. M41 is one milestone with one stable (the maintainer's order). The optional WPF design surface was deferred (ADR 0073).

**Split.** M41a: loading and writing `InitializeComponent`, the designer host, the surface's selection, moving, resizing, nudging, deleting, copy and paste, undo, the Toolbox, the Properties window and the Events view, opening with View Code and View Designer. M41b: snap lines, tab order mode, docking and anchoring visuals, the component tray, smart tags (designer actions), menu and tool strip editing, localizable forms (a `.resx` per culture), images into resources, data binding gaps, and the optional WPF design surface (decided at plan time).

**Goal.** Design forms and user controls visually: a design surface, the Toolbox and the Properties window, with `InitializeComponent` written back as the classic IDE writes it.

**Depends on.** M40a, and M26a's Properties window.

**Constraints.**
- The classic IDE's Windows Forms designer is proprietary. The parts it is built from are open: `DesignSurface`, the control designers, `UndoEngine` and the CodeDOM serializers are in dotnet/winforms (MIT). SharpDevelop 5's Windows Forms designer (MIT) was a whole designer built on them, and is the reference.
- The designer renders real controls, so it runs on Windows, or on the Windows target.

**Scope.**
- **Loading:** a Roslyn-based reader from `InitializeComponent` (and the fields in `.Designer.cs`) into CodeDOM. Code it can't read opens as code, with the reason, as the classic IDE does.
- **Writing:** CodeDOM back to C# through our own generator, applied as text edits, so that undo, local history and source control see a normal diff. Everything outside `InitializeComponent` is kept.
- **Surface:** selection, moving, resizing, snap lines, tab order, docking and anchoring, the component tray, smart tags (designer actions), menus and tool strips.
- **Toolbox:** the framework's controls, plus the project's own and its references' controls (`ToolboxItem` attributes).
- **Properties and events:** the M26a Properties window over the selected components' property descriptors, and an Events view that generates handlers.
- **Resources:** localizable forms (a `.resx` per culture), images into resources.
- **Optional:** a WPF design surface (selection, dragging, the Properties window over dependency properties) on M40b's previewer, with SharpDevelop's WpfDesigner (MIT) as prior art. About 2 more; decided at plan time.
- **Gaps:** data sources and the data binding designer.

**Architecture.**
- The designer host is a Windows process on the project's target framework, loading its build output. `DesignSurface` renders to bitmaps for the shell, and input comes back, the same shape as the previewer.
- Reading and writing CodeDOM happen in the C# host (Roslyn), so the code and the designer's model can't drift apart.

**Size.** About 2–3, the largest milestone of the phase.

**Risks.**
- Round-tripping `InitializeComponent` that the classic IDE wrote, without noisy diffs.
- Commercial control suites that rely on design-time licensing (`licenses.licx`) or on the classic IDE's own services.

### M42 — WCF

**Status.** Done (at checkpoint, [m42](checkpoints/m42.md), [ADR 0069](adr/0069-wcf-references-and-test-client.md)), 2026-10-16.

**Goal.** Build WCF clients and CoreWCF services on every OS.

**Depends on.** M15c (service references and scaffolding).

**Constraints.**
- Nothing here is Windows-only: WCF's client libraries (`System.ServiceModel.*`, dotnet/wcf, MIT), `dotnet-svcutil` (MIT) and CoreWCF (MIT) run on .NET everywhere. So M42 doesn't wait for D31.
- The classic IDE's WCF Test Client and Service Configuration Editor are proprietary.

**Scope.**
- **Add Service Reference for WCF:** from a URL or a WSDL file, through `dotnet-svcutil` as a local or global tool (as M15c runs the code generator). Options: namespace, collection types, synchronous or asynchronous operations, reused types. Update and Remove; `ConnectedService.json` as the classic IDE writes it.
- **CoreWCF services:** templates, and the service's metadata at run time.
- **A test client of our own:** the service's operations from its metadata, requests built from the contract, responses shown. Duplex contracts and message security are gaps.
- **Configuration:** the `system.serviceModel` schema for `app.config` and `web.config` in the markup host (useful with M43).

**Size.** About ½–1.

**Fixtures.** `samples/Wcf/`: a CoreWCF service and a client generated from it.

### M43 — .NET Framework

**Status.** Done, Windows only (D31). M43a at checkpoint ([m43a](checkpoints/m43a.md), [ADR 0075](adr/0075-net-framework-projects-and-builds.md)), 2026-10-17: projects, builds, IntelliSense, Convert to SDK-style and running on Windows. M43b at checkpoint ([m43b](checkpoints/m43b.md), [ADR 0076](adr/0076-debugging-the-desktop-clr.md)), 2026-10-17: the desktop-CLR debugger, a managed DAP adapter of our own in the debug companion (the spike chose it over a netcoredbg port), and tests on VSTest's .NET Framework hosts. Running on Mono and the Build Tools are later decisions; 32-bit processes, Windows PDBs and CLR 2 debugging are gaps.

**Goal.** .NET Framework 4.x projects open, build, run, debug and test on Windows, and open, edit and build on every OS. They run on Mono where they can.

**Depends on.** M33 (older targets), M8 (tests), M20 (the Mono debugger adapter), M21b's Windows targets, M40 and M41 for desktop apps.

**Constraints.**
- **Debugging:** netcoredbg debugs only CoreCLR, and vsdbg is proprietary. The desktop CLR has the same ICorDebug API, but sessions start differently (`ICLRMetaHost`, `ICLRDebugging`), so the base is a desktop-CLR port of netcoredbg (MIT). A spike decides whether the port is viable before the milestone is committed.
- **The classic IDE's targets:** old-style projects that import the classic IDE's own targets (`Microsoft.WebApplication.targets` and others under `MSBuild\Microsoft\VisualStudio`) build only with the classic IDE's MSBuild. It is proprietary: we could use only the user's own Build Tools install, and only if its licence allows a third-party IDE to drive it. That needs a check.
- **Runtimes:** .NET Framework runs on Windows. Mono runs much of the 4.x API on Linux and macOS, without WPF and with WinForms through libgdiplus.
- **ASP.NET on System.Web** (Web Forms, MVC 5) needs IIS or IIS Express, and stays a non-goal.

**Scope.**
- **Projects:**
  - SDK-style `net4x` projects through the reference assemblies package, on every OS.
  - Non-SDK-style projects: evaluation and builds in the build host wherever the SDK's targets are enough; `packages.config` restore (`RestorePackagesConfig`); the Dependencies node from `<Reference>` and `HintPath`.
  - Convert to SDK-style: our own converter, in the spirit of `try-convert`, with a preview of the result.
  - Projects that need the classic IDE's targets: on Windows, a .NET Framework build host on the user's Build Tools MSBuild, if the licence check allows it. Otherwise they open and say why they can't build.
- **IntelliSense:** each framework's default C# version (7.3), its reference assemblies, and binding redirects in `app.config`.
- **Run:** on Windows directly; on Linux and macOS with the user's `mono` (a launch profile) or on the Windows target.
- **Debug:** the desktop-CLR adapter on Windows, and M20's Mono soft-debugger adapter for apps running on Mono.
- **Tests:** VSTest's .NET Framework test hosts (xUnit 2, NUnit 3, MSTest v2) on Windows, and on Mono where the adapters run.
- **WPF and WinForms on .NET Framework:** M40's XAML editing and M41's designer against the Framework's assemblies.
- **.NET Framework 2.0–3.5** (CLR 2): building and IntelliSense from the reference packages, and running where .NET 3.5 is installed. Debugging is a stretch, since it needs another version of ICorDebug.
- **Gaps:** COM references (`ResolveComReference`), ClickOnce, the EF6 designer, Web Forms, C++/CLI and VSTO.

**Split.** M43a: projects, builds, IntelliSense and run (~1). M43b: the debugger and tests (~2 or more), after the spike. The spike (ADR 0076) chose a managed DAP adapter in the debug companion over a netcoredbg port.

**Process.** A new mode of the debug companion host (`codalus-debughost --netfx-dap`, ADR 0076) rather than netcoredbg built for the desktop CLR in `debugger/netfx/`; a build host on .NET Framework only if Build Tools are used.

**ADRs.** ".NET Framework projects and builds". "Debugging the desktop CLR".

**Fixtures.** `samples/NetFramework/`: an SDK-style `net48` console app and library, an old-style project with `packages.config`, an xUnit test project, and a WinForms app on `net48`.

**Risks.**
- The netcoredbg port: expression evaluation and the runtime's internals differ from CoreCLR's.
- The Build Tools licence.
- Mono's maintenance status.

### M44 — MAUI on Windows and WinUI 3

**Status.** Done (at checkpoint, [m44](checkpoints/m44.md), [ADR 0074](adr/0074-maui-on-windows-and-winui.md)), 2026-10-16, as Windows-only features (D31): the other OSes edit WinUI XAML and say Windows only; running from them through a Windows machine is decided later.

**Goal.** MAUI's Windows target and WinUI 3 apps (Windows App SDK) build, deploy, run and debug on Windows, and from the other OSes through the Windows target.

**Depends on.** M20 (MAUI), M40a (WPF-style XAML conventions), M21b's Windows targets.

**Constraints.**
- WinUI 3 apps run on CoreCLR, so netcoredbg debugs them, unlike MAUI's Mono targets.
- As far as we know, the Windows App SDK's build tools (the WinUI XAML compiler, resource indexing, MSIX packaging) run only on Windows. Check at plan time. Until then, the other OSes go through the Windows target for everything but editing.
- UWP stays a non-goal (.NET Native is retired).

**Scope.**
- The `net*-windows10.0.x` target in MAUI projects and in the target picker, and the Windows App SDK's prerequisites in M37's environment check.
- **Unpackaged apps:** run and debug as programs.
- **Packaged apps (MSIX):** register the build's layout, launch through `IApplicationActivationManager`, attach netcoredbg. Developer mode is detected and explained.
- **WinUI XAML editing:** the M19 engine with WinUI's namespaces and `x:Bind`.
- **Gaps:** a previewer (Microsoft has none for WinUI either) and XAML Hot Reload.

**Size.** About 1.

**Fixtures.** The `samples/Maui/` app's Windows target, and a WinUI 3 app in `samples/WindowsDesktop/`.

---

## Phase 11: Polish

### M34 — UI polish

**Goal.** Go through every panel, window, dialog and feature, and bring each one to the same finished standard. The standard is a written checklist, and the maintainer approves the result from a screenshot gallery (D25). M34 comes last before Visual Basic and F#, so it covers the UI of every earlier milestone. Rounds M34a–e were pulled forward (2026-10-12 and 2026-10-13); the final pass stays last.

**Depends on.**
- M29 (the look and feel)
- every milestone before it, whose UI it polishes
- M22 (icon themes): our icon set becomes the default icon theme

**Decisions.**
- D24: the icons
- D25: the checklist and the gallery review

**Until then.** From 2026-10-10, every milestone's definition of done includes a screenshot review of its own panels against this checklist, so M34 finds less.

**M34a (pulled forward, 2026-10-12).** The command icons (Fluent, compiled at build time), the menus as trees, output that follows, the docked minimap and the completion keys per OS are done ([m34a](checkpoints/m34a.md)). The file-type icons (Material Icon Theme), the flat navigation bar and the themed outlining markers followed the same day. The rest of the scope below stays here: the inventory and the checklist on every surface, the gallery mode, the clipped-text and contrast tests, the UI guide and M29's open items.

**M34d (round 2, 2026-10-13).** The maintainer's 2026-10-12 focus on performance, UX and UI pulled the rest of the checklist forward: M29's and M34a's open items (High Contrast's black menus, readable tab titles in panes without the focus, Blue's inactive tabs, pinned tabs, tabs colored by project, the preview tab on the right, inactive captions, the Solution Explorer's root label, the Test Explorer's filter row, Light's muted text, the XAML Previewer's toolbar, a cross-thread refresh in the Test Explorer); spacing, size and type tokens next to the colors, applied through classes; toolbars that overflow instead of wrapping; the gallery mode in the smoke test; the clipped-text and contrast tests; and the UI guide, [`ui-guidelines.md`](ui-guidelines.md) ([m34d](checkpoints/m34d.md)). What stays for M34's final pass: the checklist on the dialogs and on MAUI's and later milestones' surfaces, the gallery's approval on three OSes, and display scales.

**Scope.**
- **An inventory of every surface:**
  - **Window chrome:** the title row, the menus, the toolbars, the status bar and the Start page.
  - **The Solution Explorer.**
  - **The editor's chrome:** tabs, the navigation bar, the gutter, sticky scroll, Peek, CodeLens, inlay hints and data tips.
  - **Finding things:** Find and Replace, Go To All, Search and the command palette.
  - **Options.**
  - **Tool windows:**
    - Error List, Output, Task List and Bookmarks
    - references, the hierarchies, Document Outline and Code Definition
    - Test Explorer and Coverage Results
    - NuGet and the project properties
    - the terminal and C# Interactive
    - Git Changes, the history and the merge editor
    - the debugger's windows
    - Endpoints Explorer and HTTP Response
    - the Syntax Visualizer and Code Metrics
  - **Dialogs:** New Project, Add New Item, the rename and code action previews, the refactoring options, Configuration Manager and Exception Settings.
  - **Notifications and plugin views.**
  - **Later additions:** everything the milestones after M29 added.
- **The checklist** (D25), applied to each surface:
  - **Layout:** spacing and alignment on a shared grid. Spacing and size tokens go in `Theming/Tokens.axaml`, next to the colors.
  - **Toolbars:** one height and one icon size, and tooltips that show the shortcut.
  - **Icons** (D24).
  - **Typography:** 9 pt UI text, consistent headings, sentence-case titles and consistent terms.
  - **States:** an empty state, a loading state and an error state, each with a next step.
  - **Keyboard:** the tab order, visible focus, and shortcuts shown in menus and tooltips. Context menus wherever users expect them.
  - **Narrow and wide sizes:** no text cut off without an ellipsis and a tooltip, and no wrapping toolbars.
  - **Themes:** Blue, Light, Dark and High Contrast, with WCAG AA contrast checked with a tool.
  - **Operating systems:** all three, including macOS conventions (Cmd shortcuts, the global menu), at display scales from 100 % to 200 %.
  - **Accessibility:** names and announcements, as the Accessibility track requires.
- **Icons** (D24):
  - Commands and tool windows: Fluent UI System Icons (MIT).
  - File types in the Solution Explorer, tabs, Go To and search: the SVGs from Material Icon Theme (MIT).
  - Both are compiled to Avalonia geometries at build time, so nothing parses SVG at runtime and the shell stays AOT-clean.
  - Check both licences again, and record them in `THIRD-PARTY-NOTICES.md`.
- **M29's open items:**
  - Blue's inactive tabs (Dock's tab template)
  - pinned tabs, tab colors by project, the preview tab on the right, and inactive caption colors
  - the Solution Explorer's root label, which is cut off
  - the Test Explorer's filter row, which wraps
  - Light's faint muted text
- **A UI guide,** `docs/ui-guidelines.md`: the checklist, the tokens and the icon rules, for later milestones and for plugin authors.

**Tests.**
- **The gallery:**
  - A smoke-test mode opens every surface in representative states (with data, empty, and with an error) and saves screenshots for each theme and OS.
  - The gallery is published for the maintainer to approve at the checkpoint (D25).
- **Clipped text:** a headless test walks each surface at its minimum width and flags text that is cut off without trimming.
- **Contrast:** checks for every token pair in every theme.

**Budgets.**
- Startup, typing and idle memory must not regress.
- Report how much the icon assets add to the size of the shell.

**Exit criteria.** Every surface in the inventory passes the checklist, and the maintainer has approved the gallery on three OSes.

#### M34b — Performance pass (pulled forward 2026-10-12)

**Why.** The maintainer's own 96-project web solution sat on "Loading C# projects…" for about two minutes, and its open files showed 78 errors on types that resolve.

**Scope.**
- Measure the cold and warm open phase by phase (solution file, evaluation, restore, design-time builds, the relay to the language host, the Roslyn workspace, first diagnostics) on that solution and on `Solution50`.
- Fix the largest costs: the language host's project loading, the relay, the background diagnostics pass, the design-time builds (parallel, and a persisted cache keyed by their inputs), the restore on open, repeated evaluations.
- No false errors while loading.
- Benchmarks and budgets for the cold and warm open of `Solution50`; tests for the cache and its invalidation.

**Status.** At checkpoint: [m34b](checkpoints/m34b.md).

#### M34c — Performance pass, round 2 (2026-10-13)

**Why.** After M34b, on the same 96-project solution, the open files' first real diagnostics came 35–38 s after a warm open (52 s cold) and the whole solution was ready after 53–58 s (76 s cold). What remained was Roslyn: compiling every project (about 16 s in parallel) and a serial chain of Razor projects (8–14 s each, mostly source generators) under the open files. And three CS4014 errors that the build doesn't report.

**Scope.**
- Open files first: semantic diagnostics, completion and Quick Info for an open document as soon as its own project can compile, without the chain of projects below it; requests served while the background pass runs.
- The source generator chain: measure each generator; don't compile again what hasn't changed since the last session; compile against reference assemblies where the dependency graph allows.
- Editor diagnostics consistent with the build (CS4014), with an ADR (ADR 0049).
- Completion and typing latency while the background pass runs, startup and idle memory with the large solution open: measure, keep within budgets, fix waste.
- Benchmarks and budgets with numbers before and after.

**Status.** At checkpoint: [m34c](checkpoints/m34c.md).

#### M34g — Polish pass over the Windows desktop UI (scheduled 2026-10-16)

**Why.** D31 brought the WPF previewer, the Live Visual Tree for WPF, the Windows Forms designer and its Toolbox, the WCF test client and the .NET Framework tooling after M34f's pass. The maintainer asked for one more pass over that new UI before the gallery goes to them for M34's approval.

**Scope.** M34d–f's checklist (`docs/ui-guidelines.md`) on every view added by M40–M44: tokens, states, overflow, minimum sizes, accessible names, contrast, icons in the palette, translations; the new views in the gallery and the smoke test; the gallery refreshed on three OSes for the maintainer.

**Status.** At checkpoint ([m34g](checkpoints/m34g.md)), 2026-10-17, after M47, so the pass also covered the theme families, the first-run setup and Code Search; M43, built on its own branches, was merged in and walked the same way. The views of M40–M47 in their states, at their minimum sizes, in all sixteen themes: 27 findings fixed in the views (among them error and warning text below AA in five themes, muted text on selected rows, tree selections and checked toggles in the families' High contrast, the WCF form's and the Live Property Explorer's squeezed columns, the Windows Forms designer's hard-coded adorner colors and its error state, and untranslated messages), and 12 in M43's (among them the can't-build reason trimmed without a tooltip, "(non-SDK-style)" and search matches unreadable on a selected row, Convert to SDK-Style's removed lines below AA and its notes running off sideways, the Call Stack ignoring the desktop-CLR adapter's label and subtle frames, the Modules window's columns past a narrow pane, and New Project's .NET Framework entries drawn over their right column), with new checks in `PolishTests` (contrast as rendered, runs included, icons in the palette, squeezed inputs, text drawn over text) and a Tab walk in `UxPassTests`. The gallery shows the new views; the Windows-only ones come from the Windows smoke run on CI. M34 still closes with the maintainer's review of the gallery on three OSes and the display scales (D25). Validated on Linux.

### M39 — Rename to Codalus IDE

**Why.** The maintainer decided on 2026-10-13 that the project will be renamed, and chose **Codalus IDE** the same day ("Treat the Codalus IDE as the final name", then "Do the rename as soon as possible"). The candidates were:
- **Codalus IDE**, from *Code* and *Daedalus*.
- **Akmon IDE**, from *ákmōn*, the anvil (Daedalus was a craftsman), stylized **Akmωn** with an omega. The omega would be in the wordmark and the display name only: identifiers, the CLI, package and file names stay ASCII (`Akmon`, `akmon`).
- **Akmonide**, Akmon and IDE in one word, also written **Akmon-ide** (`Akmonide`, `akmonide`).
- **Einion**, Welsh for anvil (`Einion`, `einion`).

Nothing was renamed until the name was final (Codalus, chosen 2026-10-13). There were no users yet, so the rename is a clean break: no compatibility with the old names, no migration of settings or data, no bridge release. It lands in the next minor release after the name is chosen.

The table and the steps below were written before the name was chosen; `<name>` stands for Codalus.

**Names.**

| What | Now | After |
|---|---|---|
| Product (UI, docs, site) | Daedalus Studio | Codalus IDE (Codalus where it's short: the About box, the window title's suffix) |
| CLI and executable | `daedalus` | `codalus` |
| Assemblies, namespaces, projects, solution | `DaedalusStudio.*`, `DaedalusStudio.slnx` | `Codalus.*`, `Codalus.slnx` (NuGet has no `Codalus` package; reserve the prefix) |
| Hosts | `daedalus-pluginhost`, `-buildhost`, `-lshost`, … | `codalus-pluginhost`, … |
| Environment variables | `DAEDALUS_*` | `CODALUS_*` |
| Protocol extensions | `daedalus/…` methods | `codalus/…` |
| Plugin manifest and ids | `daedalus-plugin.json`, `daedalus.welcome`, … | `codalus-plugin.json`, `codalus.welcome`, … (the plugin API's version moves to 0.3.0: a breaking change) |
| Per-solution folder | `.daedalus/` | `.codalus/` |
| User data folders | `Daedalus Studio`, `daedalus-studio` | `Codalus`, `codalus` |
| Container label, launch agents, bundle id | `dev.daedalus.*` | `dev.codalus.*` |
| Credential store service, single-instance pipe | Daedalus Studio | Codalus |
| Installers | Velopack `DaedalusStudio`, `daedalus-studio` packages, AUR `daedalus-studio-bin`, winget | Velopack `Codalus`, `codalus` deb/rpm/AppImage/tar.gz, AUR `codalus-bin`, winget `Codalus.Codalus` |
| Repository and site | `stavroskasidis/daedalus-studio`, `stavroskasidis.com/daedalus-studio/` | `stavroskasidis/codalus-ide`, `stavroskasidis.com/codalus-ide/` |
| Logo | the labyrinth mark, "Daedalus Studio" wordmark | a new mark and wordmark, chosen by the maintainer from proposals; the `.ico`/PNG sizes regenerated |

**Steps.**
1. **Freeze**: land or park the open branches, so that the rename is one change on `develop` with nothing in flight.
2. **Mechanical rename**, scripted and reviewed (`eng/rename.py`, kept for the record):
   - `git mv` of every path with the name: projects, folders, the solution, assets and fixtures;
   - ordered text replacements: `DaedalusStudio` → `Codalus`, `Daedalus Studio` → `Codalus IDE`, `daedalus-studio` → `codalus`, `DAEDALUS_` → `CODALUS_`, `daedalus/` → `codalus/`, `daedalus-` hosts and files, `.daedalus` → `.codalus`, `daedalus.` ids, then the remaining `daedalus` and `Daedalus`. Every replacement rule has a test of what it must not touch.
   - After the script, a search must find no `daedalus` anywhere except the ADRs and checkpoints (history) and the rename's own record.
3. **By hand**: UI strings in the catalogues (`Localization/en.json` regenerated), the About box, the window title, the installers' titles and descriptions, the desktop entry and file associations, `Info.plist`, the Windows `PATH` entry, the AUR PKGBUILD, the winget manifests, `THIRD-PARTY-NOTICES.md` headers, `README.md`, `CHANGELOG.md` (a 0.2.0 entry that explains the rename), the logo's wordmark.
4. **Docs**: every living document (user guide, plugins, protocols, CLAUDE.md, roadmap) says Codalus. ADRs and checkpoints keep their history as written, with a new ADR recording the rename and the names table.
5. **Website**: titles, the hero, the Download page's commands, every screenshot again from the smoke test, the new base path.
6. **Validation**: the full suite on Windows, Linux (WSL) and macOS, the smoke test on each, the packages built and installed (`eng/smoke-test.sh --packages`), the apt and dnf repositories tested (`eng/test-linux-repos.sh`), and the AUR package (`eng/test-aur.sh`).
7. **Outside the repository**, in order, after the rename is merged (the maintainer's, or with the maintainer's go-ahead):
   - rename the GitHub repository (GitHub redirects the old URLs, but not Pages);
   - the Pages site moves to `/codalus-ide/` (`pages.yml`, then `linux-repos.yml`, reads its address from `configure-pages`);
   - re-point the local clones and the Mac's (`git remote set-url`);
   - reserve the `Codalus` prefix on nuget.org;
   - register `codalus-bin` on the AUR when `AUR_SSH_PRIVATE_KEY` exists;
   - the 0.2.0 release publishes everything under the new names. The 0.1.0 release and the old apt/dnf address stay as they are (no users to move).
8. **Local environment**: the worktrees, the WSL mirror folder (`~/codalus`), the memory notes and the scripts that name the old folders.

**Decided** (2026-10-13), to apply to the final name: the repository is `<name>-ide`, the CLI is `<name>`, and the logo gets a new mark too. Mark proposals (SVG, light and dark, at 16 to 256 px) come first, and the maintainer picks one before step 2; the first set, made for Codalus, waits for the name.

**Status.** Done, released in 0.2.0: the mechanical rename (`eng/rename.py`), the plugin API 0.3.0 and the manual steps; the mark was chosen on 2026-10-13 (round 7's F4: the two-feather wings in violet and ember) and `eng/logo.py` writes its files; the GitHub repository is `stavroskasidis/codalus-ide` and Pages serves `/codalus-ide/`. Still open (step 7): the `Codalus.*` prefix on nuget.org, requested for the organization `codalus-dev` on 2026-11-30 and waiting for nuget.org's answer, and the first AUR push, the maintainer's.

### M37 — Environment setup

**Why.** Codalus IDE needs tools it doesn't ship: the .NET SDK (the one `global.json` pins, or any), git, and for some features Node.js, a container engine or WSL. Today a missing tool shows as a failed load or a log line. The maintainer asked (2026-10-13) for the IDE to notice what's missing and offer to install it, and to do the same later for MAUI's workloads.

**Scope.**
- **Detection**: when the IDE starts, when a solution opens, and when a feature first needs a tool.
  - **.NET SDK**: none at all; none matching a solution's `global.json`; or a solution's target framework newer than any installed SDK. Partly there already in `SdkSelection` and `GlobalJsonSdk`.
  - **git**, and Git LFS when a repository uses it.
  - **Optional tools**, only when a feature needs them: Node.js (already downloaded on demand, ADR 0024), Docker or Podman, WSL, a Chromium browser for browser debugging.
- **Help → Check Environment**: a page listing each tool with its version and path (the SDKs, git, the debugger, the language servers' runtimes), what's missing and what needs it, each with a fix.
- **Offering to install**: a notification or a first-run step names the tool, why it's needed, and exactly what will run. Nothing installs without the user's yes.
  - **Windows**: `winget` (`Microsoft.DotNet.SDK.<n>`, `Git.Git`). Without winget, the official installer is downloaded and its checksum checked.
  - **macOS**: the .NET SDK's `.pkg`, or `dotnet-install.sh` into the user's folder. git comes from the Xcode Command Line Tools (`xcode-select --install`), or Homebrew when it's there.
  - **Linux**: `dotnet-install.sh` into `~/.dotnet` needs no root. For system packages (git, an SDK from the distribution), the distribution's command (`apt`, `dnf`, `zypper`, `pacman`) is shown and runs in the integrated terminal, where `sudo` asks for its own password.
  - **A pinned SDK** (`global.json`, including older ones per ADR 0030) installs side by side with `dotnet-install` at that exact version.
- **After installing**: the tools are found again without a restart where possible (the build host, the language host and the terminal environment pick up the new `PATH`), and the solution reloads.
- **First run**: the onboarding's Get Started (M23a) gains a step when something essential is missing.
- **Later, the same framework for workloads**: MAUI's (`dotnet workload install maui`, the Android SDK and a JDK, Xcode on macOS) when M20 starts, and WebAssembly's tools for Blazor's AOT. Each milestone that needs a toolchain adds its own detector and installer.

**Tests.** Stand-in tool folders and a fake installer: detection without an SDK, with the wrong SDK, and without git; the offer and the exact command it would run on each OS; a refusal leaves everything as it was. Tests never install anything for real. A manual run on a clean virtual machine of each OS is part of the checkpoint.

**Status.** At checkpoint: [m37](checkpoints/m37.md).

### M38 — Start window

**Why.** Opening Codalus IDE should start with a window that asks what you want to do: your recent solutions, and the ways to start, as the classic IDE's start window does. The maintainer asked for it on 2026-10-13. Today the Start page is a tool window of the Welcome plugin.

**Scope.**
- **When it shows**: a start window ("What would you like to do?") when the IDE starts without a solution, and from File → Start Window. It closes when a choice opens something. **Continue without code** opens the empty IDE. A setting turns it off (then the IDE opens empty, or reopens the last solution, as chosen).
- **Recent list**: solutions, projects and folders.
  - **Search**: a search box (`Alt+S`) filters by name and path.
  - **Groups**: Pinned, Today, Yesterday, This week, This month, Older.
  - **Each entry**: its icon, name, folder and when it was last opened.
  - **Actions**: pin and unpin (the pin shows on hover, always on pinned entries), remove from the list, copy the path, and open in a new window. Entries whose files are gone are marked, and opening one offers to remove it.
  - **Keyboard**: the list works from the keyboard: arrows, `Enter` opens, `Delete` removes.
- **Actions on the right**: Create a new project (the New Project wizard, [ADR 0082](adr/0082-new-project-wizard.md); Back on its first page returns here), Open a project or solution, Open a folder, and Clone a repository (the clone dialog, with the hosting accounts of ADR 0031). Each has its icon and a one-line description.
- **Below**: the release's What's New (M32) and, until the user is done with it, the Get Started steps from M23a.
- **Shell**: its own window, dark or light with the theme, resizable, and remembered between sessions.
- **The Welcome plugin**: its Start page tool window stays available for those who want it docked. Its recent list and actions come from the same service.
- **Recent entries**: the recent list moves from the shell state to a store with pins and last-opened times, and is shared with File → Recent and the taskbar's or dock's jump list where the OS has one.

**Tests.** The window's model: grouping by date (with a fixed clock), search, pin, remove and missing entries. A headless shell test opens the IDE without a solution, sees the window, and opens a recent solution from it. Screenshots in light and dark for the static site.

**Status.** At checkpoint: [m38](checkpoints/m38.md).

### M45 — Theme families

**Why.** On 2026-10-16 the maintainer asked for a look "close to the classic IDE's style but original too". From the proposed directions they chose all four: Harbor, Graphite, Daylight and Ember. Each one is to become a real theme in Light, Dark and High contrast, and users choose between them. Today's themes (Blue, Light, Dark, High Contrast, M29) copy the classic IDE's palettes closely. The designs, with every color, are in [`design/shell-themes.md`](design/shell-themes.md). Its mockups (`design/shell-themes/*.dc.html`) open in a browser.

**Depends on.**
- M29: themes as tokens.
- M34d: the size tokens, the gallery and the contrast tests.
- M22a: contributed color themes.
- M23a: Fonts and Colors over the theme.

**Decisions.**
- D32 (decided 2026-10-16, as recommended):
  - the names are Harbor, Graphite, Daylight and Ember;
  - new installs default to Harbor with Follow System (since D36, 2026-10-19: Classic with Follow System, listed first);
  - today's four themes stay, as a Classic family;
  - `workbench.colorTheme` takes `<family>` (follows the system) or `<family>.<light|dark|highContrast>`, and today's values read as Classic.
- An ADR before code on how a family's shapes become tokens and style classes, so that views don't change.

**Scope.**
- **Twelve themes:** Harbor, Graphite, Daylight and Ember, each in Light, Dark and High contrast. Each is a theme variant in `Theming/Tokens.axaml` with every token from the design's tables. New tokens from the design:
  - `Shell.Selection.Foreground` and `Shell.Input`;
  - the editor's current line, breakpoint line, current-statement line and breakpoint glyph.
- **Shapes:** each family's shape tokens and classes in `ShellStyles.axaml` and Dock's templates (the design's [Shapes](design/shell-themes.md#shapes) table):
  - the gutter between docked windows, and panel corners;
  - document tab and tool window caption styles;
  - toolbar groups;
  - Ember's run controls in the title bar, Daylight's tool window rail;
  - the status bar's style.

  Views don't change. Each shape must work at every size `PolishTests` walks.
- **Editor colors:** for each family and variant, the C# classification colors, the terminal's palette and the inline markers (breakpoint, current statement, current line). Fonts and Colors (M23a) still overrides them.
- **Choosing a theme:**
  - The setting takes a family and a mode (Light, Dark, High contrast, Follow System), as D32 decided: `harbor` follows the system and picks the variant within the family, and `harbor.dark` doesn't follow it. Today's values (`blue`, `light`, `dark`, `highContrast`, `followSystem`) read as Classic, so a saved setting keeps its look.
  - Tools → Options → Environment gets a family picker with pictures and a mode.
  - Color Theme (the quick pick) lists all twelve.
  - Switching stays live and previews before it saves (`ThemeService.Preview`).
  - The resolved family becomes a `themeFamily` context key for plugins' `when` clauses (noted in `docs/plugins.md`).
- **Today's themes:** kept as the Classic family (D32): Blue, Light, Dark and High Contrast. A new install that skips the setup gets Harbor with Follow System (Classic since D36).
- **Plugins:** a contributed color theme still applies over its `uiTheme` base, on Classic's variant for that base, as it does today.
- **Docs and site:**
  - the user guide's settings page on appearance;
  - [`ui-guidelines.md`](ui-guidelines.md): the checklist's theme line covers every family;
  - the Features page with a screenshot of each family;
  - fresh smoke-test screenshots.

**Tests.**
- **Contrast:** `contrast-pairs.txt` gains every pair in the design's tables, and `PolishTests` checks them in all twelve themes: 4.5:1 for text in Light and Dark, 7:1 in High contrast, 3:1 for graphics.
- **Clipped text:** the walk runs in every family, because the shapes change sizes.
- **Headless:**
  - switching family and mode live;
  - Follow System within a family;
  - a saved setting from before M45 (D32's mapping);
  - a contributed theme over a family;
  - the `themeFamily` context key.
- **The gallery:** the smoke test's gallery (`shell.gallery`) photographs every surface in every family and variant. The maintainer approves it against the design's pictures.

**Budgets.** Startup and the theme switch must not regress. Report what the twelve variants add to the shell's size.

**Exit criteria.** All twelve themes match their designs in the gallery on Windows, Linux and macOS, every contrast pair passes, and the maintainer has approved the gallery.

**Status.** Done (at checkpoint, [m45](checkpoints/m45.md), [ADR 0077](adr/0077-theme-families.md)), 2026-10-17, validated on Linux; the gallery's review by the maintainer and the Windows and macOS runs are open. The structural shapes that need a template or a view of their own (Daylight's rail and toolbar groups, Ember's run controls in the title bar, Graphite's search box in the title row, tool window tabs in the header) are `TODO(issue)`.

### M46 — First-run setup

**Why.** On 2026-10-16 the maintainer asked for a theme chooser in a setup wizard the first time the IDE opens. No milestone recorded such a wizard:
- M23a's onboarding is the Get Started list at the top of the Start page (the Welcome plugin).
- M37 offers installs from notifications and Help → Check Environment.
- M38's start window left Get Started on the Start page (a `TODO(issue)` in [m38](checkpoints/m38.md)).

**Depends on.**
- M45: the theme families.
- M23a: Get Started, the importers and the keyboard schemes. M23b: settings sync.
- M37: the environment checks and consented installs.
- M38: the start window, which opens after the setup.

**Decisions.** D32 (decided 2026-10-16): Harbor with Match system is preselected; since D36 (2026-10-19), Classic, the first card, with Match system. Its own ADR only if the setup's state needs a new store.

**Scope.**
- **When it runs:** the first time the IDE starts for a user data folder, before the start window. A `workbench.setupCompleted` setting records that it ran.
- **When it doesn't run:**
  - command-line invocations that open something specific (a path, diff, merge, `--wait`);
  - the smoke test, benchmarks and screenshots;
  - a profile that arrived with settings sync.

  A command-line switch skips it for automation, and any new environment variable gets a row in [`environment-variables.md`](environment-variables.md). Help → Set Up Codalus IDE runs it again.
- **The window:** its own window, which repaints in the chosen theme as the user chooses. It works from the keyboard, has accessible names, and its text is in the catalogue.
- **Steps:**
  1. **Appearance** ([design](design/shell-themes.md#the-first-run-setup-appearance), `design/shell-themes/Setup.dc.html`):
     - the four families as cards with a picture of each;
     - a mode picker: Light, Dark, High contrast, or Match system (the default);
     - a live preview of the setup window and of the IDE behind it.
  2. **Keyboard:** the keyboard scheme: the classic IDE's (the default), VS Code's, ReSharper's or Emacs.
  3. **Your settings:** import from VS Code or a `.vssettings` file (M23a), or turn on settings sync from a folder or a Git repository (M23b).
  4. **Tools:** M37's environment check. The .NET SDK and git are found or offered, with exactly what would run, and nothing installs without the user's yes.

  Done opens the start window. Skip setup keeps the defaults (Harbor, Match system) and records that setup ran.
- **Get Started:** the Start page's Get Started list (M23a) folds into the setup. Help → Get Started opens the setup, which closes M38's Get Started gap. Tips stay on the Start page.
- **AI:** stays off, and the setup doesn't ask about it (ADR 0062).
- **Docs and site:**
  - `docs/user-guide/getting-started.md`;
  - the Features page;
  - a screenshot of the appearance step from the smoke test.

**Tests.**
- **Headless:**
  - a new user data folder shows the setup once;
  - Skip;
  - each step writes its setting;
  - the live theme preview;
  - Done opens the start window;
  - the setup doesn't show in the automation modes or after a sync.
- **The smoke test:** a step, `shell.setup`, runs it in the shipped app and saves the website's screenshot.
- **Translations:** the window's text is in the catalogue.

**Exit criteria.** On Windows, Linux and macOS, a new user data folder goes through the setup to the start window with the chosen theme, keyboard scheme and imported settings applied.

### M47 — Code Search

**Why.** On 2026-10-16 the maintainer compared our Go To All (`Ctrl+,`, a flat drop-down list under the title row's search: `QuickPickViewModel`, `ShellHost.Refactoring.cs`, the C# host's workspace symbols) with the classic IDE's Code Search and asked for the latter. The classic IDE's is a floating window with:
- two tabs, Code Search and Feature Search;
- filter chips under the box, `files (f:)`, `types (t:)`, `members (m:)` and `text (x:)`, which also work typed as prefixes;
- two-line results: the icon and the name with the match in bold, then where it is ("in `ControlTypeConstants` (project `App.Core`)", or a file's folder), with the file name on the right;
- a preview of the selected result below the list: a real editor on the file at that line, with the match highlighted, editable, with its line, column and selection in a status line;
- an "Incomplete results" notice while the index is still being built, and a setting for the scope (the whole solution, the current project, the current document);
- buttons to keep it open, to dock it as a tool window, and to hide the preview.

**Depends on.** M3's Go To All and workspace symbols, M12's Find in Files (text search) and navigation, M29's title row search (Feature Search: commands, settings and options pages), M34's spacing tokens and checklist.

**Scope.**
- **The window:** a floating, resizable window over the editor, centered under the title row, opened by `Ctrl+T` and `Ctrl+,` (Code Search) and `Ctrl+Q` (Feature Search); its size, position, pinned state and preview visibility are remembered; Esc closes it; it can be docked as a tool window and back.
- **Code Search:**
  - results from files (the solution's files, by name and path), types, members and symbols from every language service that offers workspace symbols (C#, VB, F#, XAML names, the LSP bridge), and text (Find in Files' engine, with a limit);
  - the chips and prefixes (`f:`, `t:`, `m:`, `x:`, plus `:` for a line in the current file) filter the kinds; camel-case and fuzzy matching with the matched characters in bold; results ranked by kind, match quality, recently opened files and the active project;
  - each result: icon, name, container ("in Type (project P)"), file name on the right; grouped or interleaved like the classic IDE;
  - the preview: an editor on the result's file (the same editor and language features as a document), scrolled to and highlighting the match, editable with undo and saved like the document; Enter or a double click opens the document there and closes the window, Ctrl+Enter keeps it open;
  - the scope picker (entire solution, current project, current document, and "include external items" for metadata and decompiled sources);
  - "Incomplete results" while projects load or the index builds, then results that refresh.
- **The index:** the persisted Go To All index from [deferred work](#deferred-work) (Roslyn's own persistent storage first, as M12 planned), so the first search after opening a large solution is fast and complete; file names come from the workspace without waiting for the language host.
- **Feature Search:** the title row search's commands, settings and options pages in the same window, with keyboard shortcuts shown, so one window serves both (the title row's box opens it).
- **Keyboard and accessibility:** everything from the keyboard (Tab between the box, chips, list and preview; Alt+the chip's letter), accessible names, high contrast, the text in the catalogue.
- **Plugins:** search providers already contribute to Go To All through the plugin API; they get the same place in Code Search (no API change unless one is needed, then a proposed API).
- **Docs and site:** the user guide's navigation page, the Features page and a screenshot from the smoke test.

**Tests.** Headless: the chips and prefixes filter; ranking; the preview opens the right file and line and edits it; Enter navigates; the scope picker; incomplete results turning complete; Feature Search runs a command. The index: a second open of a solution searches before the language host finishes loading. A smoke step `navigation.codeSearch` with a screenshot. A budget: results for a query on the 96-project benchmark solution within 100 ms of typing once indexed.

**Exit criteria.** On Windows, Linux and macOS, Code Search finds files, types, members and text in a large solution with a live preview, as in the maintainer's comparison.

**Status.** Done (at checkpoint, [m47](checkpoints/m47.md), [ADR 0078](adr/0078-code-search-and-its-persistent-index.md)), 2026-10-17, validated on Linux; the Windows and macOS runs are open. Roslyn's persistent storage was looked at first, as M12 planned: it is internal to Roslyn's workspaces (no public API) and lives in the host's process, so the index is our own, built from syntax by the C# host and kept by the shell. The scope's plugin line assumed search providers in the plugin API; there are none, and nothing in the scope needed one: plugins' languages reach Code Search through `workspace/symbol` and their commands through Feature Search. Members of external types, a harness scenario for the budget and a proposed search-provider API are `TODO(issue)`.

### M49 — The hosts' .NET runtime

**Why.** On 2026-10-18 the maintainer reported that the nightly `0.4.0-nightly.20261018.224` was unusable on their Mac.
- Its hosts ask for the .NET 11 RC2 runtime (`11.0.0-rc.2.26504.105`, `rollForward` Major).
- The Mac had .NET 8–10 in `/usr/local/share/dotnet` and 10.0.12 and 11.0.0-rc.1 in `~/.dotnet`.
- Every host exited at once, and the user saw only "[codalus.welcome] failed: The connection was lost."
- The self-updater had installed the nightly over a working 0.3.0 without checking its runtime.

They asked for:
- a runtime check before a host starts;
- one actionable notification that installs the runtime and restarts the hosts;
- a host's standard error instead of "The connection was lost", with no restart loop;
- updates that can't break this way, decided in an ADR.

**Depends on.** M37 (Check Environment and its installs), M32 (self-update and the signed feed), M30b (the hosts on .NET 11, ADR 0025).

**Decisions.** D35 ([ADR 0080](adr/0080-the-hosts-dotnet-runtime.md)): put the runtime requirement in the signed feed and compare it before download. Self-contained hosts and a bundled runtime are rejected (size gate, the build host's SDK runtime, Linux packages).

**Scope.**
- **The check before a host starts:** `HostRuntimeCheck` in `LocalProcessLauncher`, on hostfxr's rules (`FrameworkResolver`, `RuntimeConfig`, `DotnetRootResolver`), with `CODALUS_SKIP_RUNTIME_CHECK`. A missing runtime is `HostRuntimeMissingException`.
- **The IDE's runtime:**
  - the row ".NET runtime for Codalus IDE" in Check Environment, from the hosts' `runtimeconfig.json` files;
  - `FindSdkRoot` prefers a root that has it;
  - `DOTNET_ROOT` is set whenever the app hosts would use another root.
- **One notification, from whatever reports it** (startup, a solution, the plugin hosts once per group), with Install .NET (M37's plan: the channel's SDK into `~/.dotnet`, or winget). Then `RestartHostsAsync` starts again what failed.
- **A host that exits:** `HostExitedException` carries its exit code and its standard error's first lines, through `JsonRpcConnection.ExplainLoss`. An exit during startup isn't restarted (`SupervisionPolicy.RestartAfterStartupExit`).
- **Updates:**
  - `codalus-release feed-runtime` writes `CodalusFrameworks` into the feed before `eng/package.sh` signs it;
  - `UpdateRuntime` reads it, and the `NeedsRuntime` state stops the download;
  - a warning offers Install .NET and Update Anyway.
- **Docs and site:** the user guide's getting started, troubleshooting and updates; `environment-variables.md`; the Features and Download pages.

**Tests.**
- the resolver against hostfxr's documented cases, the Mac's two roots, and the precedence of the settings;
- a fake host whose `runtimeconfig.json` asks for a missing version, which reports the runtime instead of a lost connection;
- a stand-in host that writes to standard error and exits at startup, whose message reaches the error with no restart;
- the plugin hosts reported once, and retried;
- the update states and the feed;
- the shell's one notification, and the update warning.

**Exit criteria.**
- On the Mac with the rc.2 runtime missing, the installed IDE names the runtime in one notification, installs it from there, and works without a restart.
- A nightly that needs a runtime that isn't installed isn't downloaded silently.

**Status.** At checkpoint ([m49](checkpoints/m49.md)), 2026-10-18, validated on Linux; the Mac's steps are in the checkpoint.

---

### M50 — 0.7: fixes and polish from the 0.6 release

**Why.** The maintainer's list of 2026-10-24, made after the 0.6.0 release (published 2026-10-23, run 40020558654): what the 0.6.0 release run left open, the maintainer's own findings in daily use (with screenshots), and a report from another user. Each item below records the maintainer's decision from that day's questions and the facts checked in the code then.

**Depends on.** Nothing new. It touches M29 (look and feel), M34 (polish), M16 (Razor), M12 (navigation) and the website.

**Decisions.** The maintainer's answers of 2026-10-24, given with each item. Nothing here is open; a question that comes up while building goes to the [decision register](#decision-register) first.

**Scope.**

1. **What the 0.6 release left open.**
   - The Windows command sweep's UI stalls (`testing.*`, `interactive.initializeWithProject` at 1158 ms, `editor.action.findNext` at 3722 ms, `project.addNewItem` at 1.8–3.5 s; every sample says "no posted job": layout, render or input, not a dispatcher job).
   - The popup-overlap flake: #123's isolation fix is merged; the trigger is still to find from the line it prints.
   - `VariableWindowsTests.A_watch_that_doesnt_evaluate_shows_the_error_icon_and_values_are_edited_in_place`: its wait at line 140 (the watch edited to 7) timed out on Windows (#149's first run) and macOS (#150's re-run) against the scripted debugger, and didn't reproduce locally in 9 runs under load. #152 makes the wait report the edit box, the focus and the value; read it on the next failure.
   - The smoke test's `debug.compound` on linux-arm64: Debuggee's stop at its breakpoint was lost once (`develop`'s run 39927358842, attempt 1). Since #146 a failing step prints the end of the Debug output.
   - macOS idle memory: the same-runner A/B (run 40004421063, scratch branch `validate-memory-06`) measured 0.6.0 at 268.0 MB against 0.5.0's 258.0 MB (+10 MB, +3.9%, Mann-Whitney p = 4e-11). The maintainer accepted 267.4 MB for 0.6.0 (#153, `benchmarks/accepted.json`); find what 0.6.0 loads at startup and defer it.
   - macOS startup: the same A/B measured `startup_interactive_ms` at a median of 568 against 474 ms (+20%, p = 0.01), with 0.6.0 spread wider (348–1274 ms). Its gate passed (726.8 against a limit of 1132.8). Profile and fix.
   - CI: macOS `shell-1`'s test step takes 19–35 min of its 40 min limit, and timed out with no failure on a slow runner in the 0.6.0 release run (attempt 1). Rebalance the shell shards or raise the limit (a `.github/workflows` change: into `develop` while no release branch is open, or into both).
   - Delete the merged branches `release/0.5.0`, `release/0.6.0`, `claude/no-vs-ui-messages` and `validate-memory-06` (the maintainer; the session proxy refuses deletes).
2. **No name or abbreviation of the classic IDE in the repository's current files**, replaced by "the classic IDE" ("Classic IDE" where it starts a sentence or names the reference). Decided: **current files only**; git history, tags and releases stay as they are (a rewrite would change all 1477 commit hashes, re-point 53 tags with 7 stable releases, break every clone and 43 hashes the docs cite, and GitHub would still show the old commits through the pull requests). Kept, as the maintainer decided:
   - the `.sln` format's own text, "Microsoft Visual Studio Solution File, Format Version 12.00" and "# Visual Studio Version 17" (the samples' `.sln` files, `Codalus.Benchmarks.FixtureGen`);
   - NuGet package IDs `Microsoft.VisualStudio.*` (the test framework, `Microsoft.VisualStudio.SolutionPersistence`, scaffolding's code generation);
   - "VS Code", a different product (the benchmarks' reference app, the snippet format);
   - the legal notices (`THIRD-PARTY-NOTICES.md` names the reference IDEs measured).
   On 2026-10-24 the count was 649 lines in 230 files (`src` 101, `docs` 77, tests 24, samples 18, benchmarks 3, the website's Features page 3 lines, `README.md`, `CONTRIBUTING.md`, `CLAUDE.md`) and its two-letter abbreviation 146 times in `src`, the website and the user guide; none in UI strings (`en.json` has none since #50). Includes this roadmap's headings (M29's title, the parity matrix), the ADRs and checkpoints, the UI guidelines' name for the palette, and CLAUDE.md's rule, which then forbids the name anywhere outside the exceptions. A test in the style of `ProcessTreeTests`' source scan keeps it out, with the exceptions listed. This entry's own quotations of the name are rewritten then too.
3. **A tool window dragged to the other side lands with zero width** (the maintainer's screenshots 1–3: Solution Explorer dragged from the right edge to the left edge's dock target became an invisible column; Toolbox docked there afterwards). Decided: it lands at **the width it had before the drag, or a quarter of the window if it never had one, never under a minimum (about 200 px)**. A test drags a tool window across and checks the width. `LayoutManager` gives new tool docks a proportion (`CreateToolDock(id, alignment, proportion)`); the drop path through Dock's own drag doesn't.
4. **CPU use**, reported by another user on Linux and macOS, most likely during the first indexing and build of a solution. Profile a solution's first open on Linux and macOS (design-time builds, the symbol index, the language service's load, semantic tokens, file watching), fix what's hot, and add a CPU figure to `open-solution-50` in the benchmarks so it stays fixed.
5. **The pin and X in tool window headers are much larger than the tab buttons** (screenshot 4, the classic IDE: the document tab's pin and X against Solution Explorer's header). Decided: **the same size as the document tab buttons**, with the dropdown arrow scaled with them, in every theme.
6. **SEO for the website at `codalus.dev`.** Already there (2026-10-24): a description, Open Graph and Twitter tags and a canonical link on every page (`PageMeta.razor`, `App.razor`), `sitemap.xml` and `robots.txt` (`SiteHost.cs`). Decided to add:
   - structured data: JSON-LD `SoftwareApplication` (version, OS, price, download), `BreadcrumbList` on the docs, `FAQPage` where a page answers questions;
   - per-page social preview images, and `lastmod` in the sitemap;
   - speed and accessibility: Lighthouse 95+ on every page (image sizes, lazy loading, preloads), checked in CI alongside `tests/Codalus.Website.Tests`.
7. **Navigate Backward and Forward do nothing** (the toolbar's arrows, `workbench.navigateBack` and `workbench.navigateForward`, `ShellHost.NavigateBackAsync` over `_back` and `_forward`). Reproduce and fix them, then bind **the mouse's back and forward buttons** to them window-wide (Avalonia's `XButton1` and `XButton2`; nothing handles them today).
8. **Blazor component parameters look like HTML attributes** (screenshot 5, the classic IDE: `Sources` on `<SourcesDemo Sources="@sources">` in its own color). Decided: **as the classic IDE**, in its "Razor Component Attribute" color for each theme (bold in Classic), HTML attributes unchanged. The Razor classifier already has the token types `razorComponentElement` and `razorComponentAttribute` (`RazorMarkupScanner.cs`, `RazorClassifier.cs`); find why a component's parameter isn't classified as one, and give the token its color in every theme.
9. **Sync with Active Document automatically.** Decided: **a toggle, off by default**: a setting and a toggle button on Solution Explorer's toolbar, like the classic IDE's Track Active Item. Today only the command exists (`explorer.syncWithActiveDocument`, `SolutionExplorerViewModel.SyncWithActiveDocument`).
10. **Sync with Active Document's own bugs:** a document already selected in Solution Explorer but scrolled out of view isn't scrolled into view, and the scroll is sometimes slow instead of instant.
11. **The Output window's bold text and dark blue** are hard to read. Decided: **color only, no bold**: ANSI bold shows as the bright color at regular weight, and dark blue (and any other color under 4.5:1 on the theme's background) is lightened in dark themes. Today `OutputPresenter` draws bold as both a bold typeface and the bright color.
12. **Help → Get Started and Help → Set Up Codalus IDE open the same setup.** Decided: **keep Set Up Codalus IDE only**. Get Started is the Welcome plugin's `showOnboarding` (`WelcomePlugin.cs`, "Get Started is the shell's first-run setup since M46"); take it off the Help menu.

Every user-visible item updates the user guide and the website in the same change (CLAUDE.md), with fresh screenshots where a screenshot shows it.

**Tests.** Each fix with a test that fails without it (the dock drop's width, Back and Forward and the mouse buttons, the component parameter's token, the sync toggle and scrolling, Output's weight and contrast, the Help menu); the source scan for item 2; the benchmarks' CPU figure and Lighthouse in CI.

**Exit criteria.** Every item above built or, with the maintainer's agreement, moved to a later milestone with a `TODO(issue)`; CI green on all three OSes; the 0.7.0 release run green.

**Status.** Built 2026-10-25 for 0.7.0 ([m50](checkpoints/m50.md)), with the move to .NET 11 RC3 the maintainer added that day. Of item 1, the CI shards were rebalanced and the Connect to *agent* view that 0.6.0 built at startup is made when it first opens; the rest of item 1 (the Windows command sweep's stalls, the popup-overlap and Watch-edit flakes, linux-arm64's `debug.compound`, profiling macOS's idle memory and startup) and item 4's profiling on macOS need those machines, and moved to M51 item 5 by the maintainer's decision of 2026-10-25. Item 4's CPU figures are in `open-solution-50` (`cpu_open_s`, `cpu_idle_percent`); item 6's Lighthouse check is `eng/lighthouse.sh`, run on every change by `pages.yml`.

---

### M51 — 0.8: AI, feedback and OS integration

**Why.** The maintainer's list of 2026-10-24, the items marked for 0.8. Decisions and facts as in M50.

**Depends on.** M28 (AI assistance) and M48 (external agents), M46 (first-run setup), M31 (installers).

**Decisions.** The maintainer's answers of 2026-10-24, given with each item. AI stays off by default, and only `AiService` sends workspace content to a model (CLAUDE.md, ADR 0079 for external agents).

**Scope.**

1. **External agents: the connection and the model.**
   - After connecting an external agent, closing and reopening the IDE shows AI Chat's Connect buttons again, as if nothing were connected. Reproduce (connect, restart, read `ai.agents` in the user settings and AI Chat's state) and fix.
   - The user has no control over the agent's model, effort or mode. Today the Connect dialog reads the session's modes (`AcpAgentConnector`, "session/new → created (N mode(s))") but never offers them. Offer the agent's modes and, where the agent advertises them over ACP, its model and effort choices, in AI Chat.
2. **More AI in the IDE**, in this order of interest (all four chosen): inline completions (multi-line ghost text, accepted with Tab), debugging help (explain an exception or a value at a stop, suggest a fix), AI suggestions among code actions and in the Error List (fix, explain, write tests), and commit messages and pull request descriptions in Git Changes. Each through `AiService`, with exclusions, redaction, the preview and approvals.
3. **Report a Problem and Suggest a Feature** on the Help menu. Decided: **a prefilled GitHub issue**: a dialog shows exactly what would be attached (version, OS, recent logs, redacted) and asks first, then opens a new issue on `stavroskasidis/codalus-ide` in the browser for the user to submit; logs too long for the URL are saved to a file to attach. There is no feedback command today.
4. **OS integration, on all three OSes, opt-in.** Decided: offered in the first-run setup and in Options, **off until chosen**, and removable:
   - folders: "Open with Codalus IDE" on a folder's right-click (Windows Explorer; a macOS Finder Services entry; Linux file managers' actions);
   - file types: `.sln`, `.slnx`, `.slnf` and the project files (`.csproj`, `.vbproj`, `.fsproj`) open in Codalus IDE (the Windows registry under the user's classes, macOS document types and UTIs in the app bundle, Linux MIME types in the `.desktop` file).
   Today only `eng/packaging/linux/codalus.desktop` declares types (`text/x-csharp`, `application/x-csproj`); there is no folder action and nothing on Windows or macOS.
5. **Carried from M50** (the maintainer's decision of 2026-10-25: they need Windows and macOS machines, and no session on them was connected): M50 item 1's Windows command sweep stalls, the popup-overlap flake, the Watch-edit wait in `VariableWindowsTests`, linux-arm64's lost `debug.compound` stop, and macOS's idle memory and startup (profile against 0.5.0 on the same runner); M50 item 4's profiling of a solution's first open on macOS, with budgets for `cpu_open_s` and `cpu_idle_percent` once CI has measured them on each OS. TODO(issue) each, in [m50](checkpoints/m50.md#deferred). 0.7.0's validation (2026-10-26) found no stall over 118 ms in the Windows sweep, but about 1 s ones on macOS: `debug.*`, `editor.action.insertSnippet`, `git.showCommit`, `git.lineHistory`, `explorer.newFile` and `explorer.newFolder`, 6 to 10 a run, none with a posted job; and macOS's idle memory 295 MB, measured with the first-run setup open.
6. **From 0.7.0's platform validation** (2026-10-26, Windows, WSL and macOS; 0.7.1 fixed what it could from Linux, [m50](checkpoints/m50.md#071)):
   - `GitServiceTests.Update_branch_leaves_diverged_unpublished_and_elsewhere_checked_out_branches` fails on git 2.51 (Windows and macOS; 2.43 passes): after Update Branch on a diverged branch, `refs/remotes/origin/<branch>` isn't the remote's tip. `UpdateBranchAsync` fetches `remoteRef:refs/heads/<branch>`, which git refuses as not a fast-forward; older git likely still moved the remote-tracking branch and 2.51 doesn't, so ahead and behind would stay stale until the next fetch. Reproduce on git 2.51 (not done: no 2.51 on the Linux session) and, if so, fetch the remote-tracking branch on its own after a refusal.
   - IntelliSense's popups: the Windows smoke test's `editor.intelliSense` had no signature help ("the list is below the line and signature help above it"), and on WSL `IntelliSensePopupTests.With_the_csharp_service_the_popups_show_the_call_sites_types_and_quick_info_fixes` placed the list Above, not Below.
   - WSL's layout and font failures: `MenuEntryTests` (rows 25 px, not 24), `PackageVerifiedBadgeTests` (the badge left the name column), `DataTipLayoutTests` (the header's name at 42, the code's at 27), and `GitShellTests.Markers_changes_view_hunk_staging_commit_blame_and_branches` timing out. Likely WSL's fonts; find out which and make the tests hold with them.
   - `OlderSdkTests.Below_the_floor_the_newest_sdk_stands_in_and_the_solution_is_told_why` on Windows: the message names the 2.0 SDK the folder resolves to, not the SDK that stands in.
   - `eng/get-runtimes.sh` under Git Bash on Windows: dotnet-install.ps1's `tar` finds Git's GNU tar, which reads `C:` as a remote host. Put `System32` first on its `PATH`.
   - Harbor Light: Output's bold green is hardly brighter than its plain green.
   - Not reproduced, passed on a second run under load: `DataHostTests`' restart after a crash, `BuildDepthIntegrationTests`' batch build, `DotNetTestRunControlTests`' xUnit v3 breakpoint, `XamlPreviewerTests`' edit-to-preview time, and WSL's NuGet cache leaving out three Roslyn 5.9.0 packages in `PackageIntegrationTests`.
   TODO(issue) each.

**Tests.** Each with a test: the agent connection across a restart, model and mode choices against the recorded agents, the AI features through the mock model servers in `tests/Shared`, the feedback dialog's attachments and URL, and the OS registration against a temporary registry hive, bundle and `.desktop` file (nothing registered on the machine itself, CLAUDE.md).

**Exit criteria.** As M50's, for 0.8.0.

**Status.** Built 2026-10-26 for 0.8.0 ([m51](checkpoints/m51.md)). Items 1–4 are built (ADR 0079's and 0062's amendments, ADR 0084). Of item 5: the Windows command sweep's stalls are gone in the 0.7 release runs; the popup-overlap flake, the Watch-edit wait and linux-arm64's `debug.compound` stop didn't recur in the last 40–60 CI runs and keep their reports (the isolation line now names the test before it); macOS was profiled against 0.5.0 on the same machine (+8 MB, +19 ms, all in the shell), and Connect's objects and the tab strip edge's repaints were deferred; a solution's first open no longer runs every tool's version check, and `open-solution-50` notes each process's CPU (its CPU budgets wait for CI to run it: numbers from developers' machines don't set budgets, the maintainer's rule of 2026-10-27). Item 6: git 2.51's Update Branch, WSL's font and layout failures (the editor's monospace fallback, menu rows, and saves that dropped a file's Unix mode), the older-SDK message, `eng/get-runtimes.sh` under Git Bash and Output's bold colors are fixed, and SDK 2.1's design-time builds on MSBuild 15.9 with them; signature help in the Windows smoke test and the runs that passed on a second try didn't reproduce. Deferred, each a TODO(issue) in the checkpoint: OS integration on a real Mac and on real Linux desktops, Windows 11's top-level menu, and the Flatpak.

### M52 — 0.9: All Repositories, large solutions and UI fixes

**Why.** The maintainer's list of 2026-10-27 for 0.9, with All Repositories (ADR 0085, decided 2026-10-26) and the fixes merged into `develop` after the 0.8.0 release.

**Depends on.** M38 (git), M34b and M34c (opening faster), M45 (theme families).

**Scope.**

1. Tree tool windows (Solution Explorer, Test Explorer and the others) get a little more room per row, as the classic IDE (its 24 px rows against Codalus's 20–22).
2. Auto-hidden tool windows' tabs on the right read as if they were on the left (Dock turns vertical tabs 270°).
3. Links in the Output window are hard to read in dark themes.
4. `develop` builds and a nightly is published.
5. Opening a large solution (the maintainer's own 94-project solution) takes too long to analyze: find as many gains as possible.
6. Release 0.9.0.

**Exit criteria.** As M50's, for 0.9.0.

**Status.** Built 2026-10-27 for 0.9.0 ([m52](checkpoints/m52.md)).

### M53 — 0.10: M52's deferred work

**Why.** The maintainer asked on 2026-10-28 for what M52 deferred ([m52](checkpoints/m52.md#deferred)), with the private feeds of the 94-project solution reachable over the VPN.

**Depends on.** M52.

**Scope.**

1. Run the repair restore against the maintainer's solution.
2. The windowed `codalus --exit-on language` launch that never reported the solution's structure.
3. `NpmShellTests` failing on the maintainer's Windows machine.
4. The build host on the server garbage collector, measured.
5. The cold first analysis of a large solution: bound by the projects' dependency chain and the Razor generator.

**Exit criteria.** Each item fixed or decided with its measurements, validated on Windows, Linux (WSL) and macOS, merged into `develop`.

**Status.** Built 2026-10-28 for 0.10.0 ([m53](checkpoints/m53.md)).

### M65 — 1.0: hardening and the 1.0.0 release

**Why.** The maintainer asked on 2026-11-15 whether Codalus IDE could be released as 1.0. Every planned milestone was built (through M64, Visual Basic and F# included), and the plugin API had been 1.0 since M22a. The project's own rules said not yet:
- `develop`'s nightly of that day failed on macOS (run 43686325192: `WatchedServerSessionTests.The_probe_reaches_an_app_listening_on_only_one_of_localhosts_addresses`, and the smoke test ended between steps). Only 3 of `develop`'s 10 latest full runs had passed.
- About 44 entries in `docs/ci-flakes.md` were still open, many in the Codalus debugger (the default since M58b), Hot Reload under the debugger, the Windows Forms designer and the remote shell.
- 17 checkpoints recorded a platform that wasn't validated directly: M16c, M16d, M21b, M28, M34c, M34d, M34h, M43b, M46, M48, M49, M56, M57, M58a, M58b, M63, M63b and the connect-agents notes. CI aside, M49's Mac check was still the maintainer's to run.
- M34 closes only when the maintainer approves the gallery on three OSes and the display scales are checked (D25), and M34h listed open items.
- Four bugs were filed that day (#391–#394).

D57 records the maintainer's answers to that day's questions.

**Depends on.** The 0.14.0 release (what `develop` held on 2026-11-15). Right after `release/0.14.0` is cut, `develop`'s `VERSION` moves to 1.0.0 instead of 0.15.0, so the hardening's nightlies are `1.0.0-nightly` builds.

**Decisions.** D57. Nothing here is open; a question that comes up while hardening goes to the [decision register](#decision-register) first.

**Feature freeze.** From the `VERSION` move until `release/1.0.0` is cut, only these merge into `develop`: bug fixes, flake fixes and their diagnostics, tests, validation, documentation, the website, and patch updates of dependencies. New features wait on their branches for 1.1. After the cut, `develop`'s `VERSION` moves to 1.1.0.

**Scope.**

1. **Every open flake fixed.** Each open entry in `docs/ci-flakes.md` (about 44 on 2026-11-15) is fixed at its root cause, in the product when users can hit it (skill `ci-failure`). An entry whose diagnostic hasn't fired again isn't closed by waiting: it is reproduced or reasoned to its cause. Any new failure during the hardening joins the list and the gate.
2. **Every open bug fixed.** No open issue without the `enhancement` label when `release/1.0.0` is cut. On 2026-11-15 that was #391 (Rename in a `.razor` `@code` block), #392 (the WPF XAML Previewer runs `App.xaml`'s `StartupUri`), #393 (the Windows Forms designer's Properties selector after a drop) and #394 (a single click on a bottom tool window tab). Bugs filed during the hardening join the gate: on 2026-11-18, #454, the Windows Forms designer with a third-party control library delivered as NuGet packages (a DevExpress template's form, whose base type `DevExpress.XtraEditors.XtraForm` the designer reports as not found even after a build, and the library's controls missing from the Toolbox); the maintainer added it to 1.0; then #460, the Toolbox with that library as the classic IDE shows it (its controls hidden by DevExpress's own `[DXToolboxItem]`, its tabs, its pictures, the context menu with Choose Items, the classic headers). DevExpress's own designers (the Grid Designer, its smart tags), built for the classic IDE's proprietary designer server, are a known limit for 1.0, with a 1.x study, #461 (the maintainer, 2026-11-18). On 2026-11-19 the maintainer added a gap to 1.0: the toolbar's Start button had no launch profile drop-down (only Debug → Select Launch Profile); it now holds the startup project's profiles, the debugging browser, script debugging and the project's Debug properties, as in the classic IDE. Enhancements (#357 among them) go to 1.1 or later.
3. **M34 closed for 1.0.**
   - The maintainer approves the gallery on Windows, Linux and macOS. Done 2026-11-18, on the gallery of the publishing nightly `1.0.0-nightly.20261118.1364` (run 44289409107): every surface approved but the Error List on macOS, whose text sat above its icons (a `TextBlock` beside an icon stretched to a row taller than macOS's text). Text beside an icon is now centered on it in every view, and `IconTextAlignmentTests` keeps it so.
   - The display scales are checked (D25). Done by the maintainer, 2026-11-18.
   - Each M34h open item is fixed, or moved to 1.x with a `TODO(issue)` at that review. AI Chat's Native AOT publish is fixed in any case, because 1.0 ships as Native AOT.
4. **The 1.x promise written down.** An ADR and a user guide page say what 1.x keeps stable, alongside the plugin API that ADR 0058 already covers:
   - settings keys and their values;
   - the `codalus` command line;
   - user data: profiles, window layouts, settings sync folders and repositories.

   Within 1.x a change is additive or migrated on first start; a removal is deprecated first and made only in 2.0. The one named exception is `debug.adapter`'s `netcoredbg` value (item 5).
5. **netcoredbg in 1.0.** `debug.adapter: netcoredbg` stays a supported fallback in 1.0, superseding M58b's "for one release" (ADR 0094 amended). A 1.x minor may deprecate it, with a warning in Options and the release notes, and a later 1.x minor may remove it once the parity suites pass on every OS (D48).
6. **Small leftovers.**
   - Roslyn 5.12 from nuget.org, and `dotnet-tools` out of `NuGet.config`, if nuget.org has it by the cut (M30b's `TODO(issue)`). Otherwise the `TODO(issue)` stays.
   - Hosted Weblate (D11) isn't a gate.
7. **Signing.**
   - macOS: a nightly or the 0.14.0 release comes out signed and notarized. `spctl --assess -vv` reports `source=Notarized Developer ID` for the app and, with `--type install`, for the `.pkg` (`docs/release/releasing.md`, "macOS signing"; the secrets are already set).
   - Windows: signing (D19) isn't a 1.0 gate and follows in a 1.0.x patch. Until then the Download page and the user guide's install page show how to get past SmartScreen's warning.
8. **The 1.0 validation pass.** It runs on the release candidate, `develop`'s head that is about to be cut. Each result is reported separately in M65's checkpoint (`docs/checkpoints/m65.md`), and the pass supersedes the per-milestone gaps listed above.
   - Linux: `bash eng/validate.sh --smoke`.
   - Windows: `dotnet test` and the smoke test, with WSL through `eng/wsl-test.sh --smoke`.
   - macOS: the Mac session, at the pushed snapshot (`eng/push-snapshot.sh`).
   - By hand on the Mac: M49's runtime check, a missing .NET runtime named and installed without a restart.
   - By hand on each OS: M34's display-scale check.
9. **1.0's release text.** The 1.0.0 release notes, the website's Home and Download pages and the user guide's "What's new" for 1.0: the headline features since 0.1, the 1.x promise, the known limits (the user guide's, collected), and Windows signing to follow.

**Exit criteria.**
- Five nightlies of `develop` in a row pass every job on Linux, Windows and macOS, once the rest of M65 is done: dry runs dispatched on demand, each as soon as the one before has passed (`gh workflow run pipeline.yml --ref develop -f dry_run=true`: every test, smoke and package job, nothing published), not scheduled nightlies, which still run and still report flakes but don't count (the maintainer, 2026-11-18). `release/1.0.0` is cut from the head of one of them. A failure resets the count.
- No open entry in `docs/ci-flakes.md`, and no open bug.
- M34 closed as in item 3.
- The validation pass passes on every platform, each reported separately.
- The 1.x promise's ADR and user guide page are merged.
- The macOS build is verified notarized.

Then `release/1.0.0` is cut from `develop` and released through the usual pipeline (`docs/release/releasing.md`).

**Status.** Planned 2026-11-15. Everything but the release gate done 2026-11-20, the validation pass on every platform included ([checkpoint](../checkpoints/m65.md)); M49's check on the Mac by hand is the maintainer's. Next: the five dispatched dry-run nightlies, then `release/1.0.0`.

### M66 — 1.1: performance pass, round 4

**Why.** The maintainer's request of 2026-11-24: a performance pass for every project type: load time, code analysis time, code highlighting, and scaling with solution size and project size in files, finding gains in every part of the product.

**Scope.**
1. A survey of every area, with fixtures measured, each finding reviewed for whether its path is hot and whether its fix keeps behavior.
2. The units the review kept, maybes included (the maintainer's choice), each with tests.
3. A C# file's first colors from its syntax while its project compiles (the maintainer's choice), and analyzers' suppressors applied to compiler warnings in the editor, as in the build (the maintainer's choice).

**Status.** Built 2026-11-24 ([m66](checkpoints/m66.md)): 28 of 30 units, then a second round took the other two (the Start page as the shell's own, mapped package assemblies) and every deferred part. Sticky scroll keeping its runs and streamed Git history were closed with reasons. CI's same-runner A/B decides which measured changes stay.

---

## Phase 12: Visual Basic and F#

These two milestones are always last (see [Status](#status)).

### M35 — Visual Basic

**Status.** Done 2026-10-15 ([m35](checkpoints/m35.md), ADR 0066). Automatic line continuation and VB expressions in Watch are gaps; the debugging gap is documented in the user guide.

**Goal.** Rich editing for VB projects at the same level as C#. Since the MVP, VB projects only load, build and run.

**Depends on.** M3, M11 (language registry). Not much new infrastructure: Roslyn already contains VB.

**Scope.**
- Enable the VB language in `codalus-lshost`, in the same workspace as C#:
  - classification (append VB-specific token types to the legend; the legend is append-only)
  - completion, Quick Info, signature help, diagnostics, navigation, rename
  - code fixes and refactorings, formatting
- **VB editor behaviour** (the "pretty listing" experience):
  - keyword casing, `End` construct generation (`If` → `End If`), automatic line continuation handling, and XML literal editing
  - **Note:** Roslyn implements part of this in its `EditorFeatures` layers, specific to the classic IDE. Reimplement it on our editor through on-type formatting hooks, and document which parts are ours.
- VB snippets, project templates (console, classlib, tests) and property pages (M9 pages with VB-specific options: `Option Strict`, `Explicit`, `Infer`, `Compare`, imports).
- Test Explorer works for VB test projects (M8).
- Debugging is known to work through portable PDBs.
  - **Gap:** netcoredbg evaluates expressions with C# syntax, so VB expressions in Watch and Immediate may fail.
  - Document the gap. Investigate translating simple VB expressions, or contributing upstream.
- The `My` namespace: only basic support. The WinForms application framework is a non-goal.

**Fixtures.** `samples/VisualBasic/`: a VB console app, a VB library with XML literals, a mixed C#/VB solution with cross-language references, and VB tests.

**Budgets.** The same as C# (budget 2, plus the M3 language budgets).

### M36 — F#

**Status.** Done 2026-10-15: M36a ([m36a](checkpoints/m36a.md), ADR 0067), the language service, formatting and the compile order; M36b ([m36b](checkpoints/m36b.md), ADR 0068), F# Interactive, scripts, type providers, analyzers, Expecto and debugging.

**Goal.** First-class F# editing, scripting and project handling, on par with Ionide or Rider for everyday work.

**Depends on.** M11 (LSP bridge), M10 (REPL infrastructure for F# Interactive), M8 (tests).

**Decisions.** D10: FsAutoComplete through the LSP bridge.

**Scope.**
- **Language service** (D10):
  - Run **FsAutoComplete** (Apache-2.0, built on FSharp.Compiler.Service, MIT) as a built-in plugin, through the M11 LSP bridge. Pin its version, and update it together with the SDK's F# version.
  - Add `codalus/` extensions through a thin wrapper, or upstream them, where LSP isn't enough.
- **Features:**
  - semantic highlighting, completion (including unopened namespaces), tooltips with signatures and XML docs
  - signature help, diagnostics, go to definition and references, rename
  - code fixes (FsAutoComplete has many)
  - inlay hints (types and parameter names), signature CodeLens
  - formatting with **Fantomas** (Apache-2.0), honouring `.editorconfig`
  - F# analyzers (FSharp.Analyzers.SDK, MIT)
- **Project system:**
  - **compile order** in Solution Explorer: move up and down, add above or below, and drag and drop. Edits change the order of `Compile` items through the build host.
  - `.fsi` signature-file pairing (nesting).
- **Scripts:** `.fsx` editing with `#r "nuget:"` and `#load` resolution.
- **F# Interactive:** a `dotnet fsi` session in the M10 REPL infrastructure. Send line, selection or file. Reset. Shows bound values.
- **Testing:** Test Explorer for xUnit, NUnit and Expecto (through the YoloDev.Expecto.TestSdk VSTest adapter, MIT).
- **Debugging:** works through portable PDBs.
  - **Gap:** F# expression syntax in Watch. Mitigation: document it, and investigate simple translation.
  - **Gap:** cross-language navigation. C# → F# goes to metadata or decompiled source, and so does F# → C#. Document both.
- **Templates:** F# console, classlib and test projects.
- **Type providers:** design-time type providers run inside the F# host. Treat this as user code: workspace trust (F6) applies.

**Fixtures.**
- `samples/FSharp/`: console, library, a mixed C#/F# solution, scripts, a type-provider project (FSharp.Data, Apache-2.0), a Fantomas configuration and Expecto tests.

**Budgets.**
- Typing budget 2 holds (F# highlighting is async).
- Completion in a 2k-line F# file: compare with Rider.
- FsAutoComplete memory is counted in the "solution open" memory scenario, never in idle memory.

**Risks.**
- FsAutoComplete and FCS version alignment with the installed SDK.
- FsAutoComplete memory on large solutions.
- Type providers that load native or incompatible assemblies.

---

## Cross-cutting tracks

### Plugin API evolution

New APIs start in `Codalus.Plugins.Proposed` and are promoted in M22.

| Milestone | API additions |
|---|---|
| M8 | Test controller, `IBuild` (request builds), `IDebug` (start debug sessions), editor gutter decorations |
| M9 | Package and project-property queries (read only), the first rich-UI consumer (if F3 exists) |
| M10 | Terminals (create, send text, read output events), task-style "run command in terminal" |
| M11 | `contributes.languages`, `grammars`, `languageConfigurations`, `languageServers`; JSON schema associations |
| M12 | Snippet contributions, CodeLens providers (through LSP), code-action options dialogs (schema) |
| M13 | Hosting providers and secrets (`IHosting`, `ISecrets`, `contributes.hostingProviders`, M13b, ADR 0031). The SCM provider API and general authentication providers followed in M22a (`IPluginContext.SourceControl`, `.Authentication`) |
| M14 | Debugger visualizers, DAP adapter contributions |
| M15–M17 | Launch configuration providers, a port-forwarding API |
| M21 | `runsOn` placement, a file-system provider API |
| M22 | Freeze 1.0, declarative views (D2), permissions manifest, custom editors, themes and icon themes. Webviews come after 1.0. |
| M26 | Custom tool (single-file generator) contributions (M26b), Properties window property providers and external-tool macros (M26a; API 0.2.8) |
| M27 | Database connection providers (more engines as plugins): deferred to M22 (`TODO(issue)` in the M27b checkpoint), which closed without them ([deferred](#deferred-work)); the four engines are built in |
| M28 | AI model providers (proposed since M28a: `LanguageModels`, `contributes.languageModelProviders`); AI context providers and MCP server contributions remain candidates (M28c configures MCP servers in user settings) |

### Performance

- **Rider is no longer a reference** (D28, 2026-10-10).
  - The budgets proposed at M8–M16 are approved as gates, and ADR 0002's budget 4 (solution) is final as it stands.
  - Later budgets are absolute targets, and the maintainer approves them at each checkpoint.
- Each milestone adds harness scenarios for its surfaces (listed in the milestone) and proposes budgets at its checkpoint. They become gates once the maintainer approves them.
- **Scaling:**
  - Add a **500-project solution** fixture (`FixtureGen`) by M12, and propose a large-solution budget.
  - Lightweight solution loading (show the structure and defer evaluation) and project unloading (M9) are the main tools.
- **Hosts and memory:** every new host has a lazy-start test. The idle-memory scenario must not change when a milestone adds a host.

### Accessibility

Every new surface must:
- be fully keyboard-operable
- name every element for UIA, AX and AT-SPI
- announce state changes (test outcomes, build results, debugger stops)
- respect high contrast

The terminal (M10), merge editor (M13), profiler views (M18) and previewer (M19) each need an explicit screen-reader design in their ADR. Automation-peer unit tests cover the trees exposed by custom controls.

### Security

- **Workspace trust** (F6). Applies to MSBuild evaluation, analyzers, source generators, F# type providers, workspace plugins, Hot Reload agents and the previewer.
- **Credential store abstraction** in `Codalus.Platform` (M13 onward). Never store a secret in settings files.
- **Downloaded tools** (Node, FsAutoComplete, netcoredbg, the server bundle, grammars, schemas):
  - pinned versions, verified checksums (and signatures where they exist)
  - an offline path
  - a record in `THIRD-PARTY-NOTICES.md`
- **Network calls** are listed in the documentation and each can be turned off: NuGet, symbol servers, SchemaStore, update checks and hosting integrations.
- **Telemetry of the tools the IDE runs:** the SDK's, Avalonia's build task's, Microsoft.Testing.Platform's and `dotnet-svcutil`'s opt-outs set for each host and tool the IDE starts, through one helper (`ToolTelemetry`), and in CI ([M59](#m59--no-telemetry-from-the-tools-the-ide-runs), done; [ADR 0098](adr/0098-no-telemetry-from-the-tools-the-ide-runs.md)). The user guide's network list names them.
- **Plugins:** signature checks and declared permissions (M22).
- **Remote:** a threat model (M21).
- **Releases and updates** (M31, M32):
  - Every release asset has a SHA-256 checksum.
  - The update feed's manifest is signed with the project key, and the updater refuses anything that doesn't verify.
  - The apt and dnf repositories are signed with the project's repository key.
  - The installers stay unsigned until D19 is revisited.

### Platforms

- **Builds** (D27): Windows x64, macOS on Apple silicon, Linux x64 and Linux ARM64.
  - Windows ARM64 waits for a netcoredbg build. Intel Macs aren't supported.
  - Linux runs on X11, and on Wayland through XWayland. It moves to Avalonia's native Wayland backend once that is stable. Until then, a fractional scale is sharp where the desktop lets X11 apps scale themselves, and `workbench.uiScale` scales the window over what the desktop says ([ADR 0111](adr/0111-the-ui-s-text-font-and-scale.md)).
  - Each milestone lists any OS-specific behaviour.
- **OS versions** (D26): Windows 11 only. macOS and Linux versions follow what the .NET that Codalus runs on supports: macOS 15 or newer today, which the app bundle's `Info.plist` requires.
- **.NET versions** (D22, D23):
  - Codalus itself runs on the newest .NET. It moves to each new major version when it ships, following M30's checklist.
  - User projects are supported from `netcoreapp2.0` to the newest .NET, on every OS where their runtime installs. The support table is in the user guide ([Older .NET versions](user-guide/dotnet-versions.md), M33).
- **Windows:** ConPTY versions and dev-certificate trust.
- **macOS:** the Keychain, notarization of downloaded tools, and the login-shell environment.
- **Linux:** libsecret availability, distribution trust stores, and Flatpak sandbox restrictions on spawning processes. The Flatpak build would need `--talk-name` and host-spawn permissions for the SDK, Docker and the terminal. No Flatpak for now (D18).

### Release, updates and the command line

M7 delivers packages. Parity with the classic IDE also needs the following.
- **The release cycle and setup installers** are M31 (D17–D21):
  - nightly builds from `develop` and stable builds from `master`
  - the version comes from the `VERSION` file
  - GitHub releases with a Velopack installer for each OS, plus `.deb` and `.rpm` packages from our own apt and dnf repositories
- **Self-update** is M32 (D16):
  - stable and nightly channels
  - a background download with delta updates, applied at restart
  - a "Restart to update" status bar item that never interrupts work
  - Installs from the apt and dnf repositories update through the package manager instead. Homebrew is a candidate.
- **Offline installs:** the Velopack installers contain the full app. M22 adds the components layout for air-gapped machines.
- **The `codalus` command line,** for the integrations other tools expect:
  - `codalus <path>[:line[:col]]` opens a file, folder or solution in the running instance
  - `--new-window`
  - `--wait`, for `core.editor` and `$EDITOR`
  - `codalus diff <a> <b>` and `codalus merge <base> <ours> <theirs> <result>`, for git and for snapshot-testing libraries
  - `--list-plugins` and `--install-plugin`
  - shell integration installs the command on the `PATH` on each OS
- **Help and feedback:**
  - Help menu links to the user documentation
  - "Report a problem": opens a pre-filled GitHub issue with a diagnostics bundle the user reviews first (versions, OS, the logs they choose, no telemetry)
  - "What's new" after updates (M32)

### Documentation

Each milestone updates:
- the user documentation for its features
- `docs/protocol.md` and `docs/plugin-protocol.md`
- the plugin changelog
- the **known gaps** page, with one entry per known gap and an issue link
- this roadmap's status table

### Fixtures

The fixtures to add under `samples/` are named in each milestone. Rules:
- They stay standalone (see `CLAUDE.md`).
- Large fixtures are generated by `Codalus.Benchmarks.FixtureGen`.
- Network-dependent tests use local mock servers (NuGet, Git hosting, HTTP).

---

## Classic IDE parity matrix

This table lists the classic IDE's features (2026) by area, and says where each one is delivered. The classic IDE's own menus and tool windows were the checklist, so a feature missing here is a gap in this plan. Add it.

The "Codalus" column uses these terms:
- **M1–M7:** the MVP, per the original project brief.
- **M8 and later:** the milestones in this document.
- **Candidate:** unscheduled, see [candidates](#unscheduled-candidates).
- **Gap:** wanted, but blocked, for the reason given.
- **Trap:** the classic IDE's version is proprietary, see [traps](#known-proprietary-traps).
- **Non-goal:** excluded by the mission.

"Verify at M7" marks MVP items that the original project brief implied but didn't name. If one is missing at the M7 checkpoint, it moves to the milestone named after it.

### Environment and shell

| Classic IDE feature | Codalus |
|---|---|
| Start window, recent solutions, clone or open | M1 (Welcome plugin), M38 (done: the start window); clone M6/M13 |
| Docking, floating windows, layout persistence | M1; documents floating on other monitors M12; named layouts M23 |
| Commands, key bindings, keyboard mapping schemes | M1; keymap presets and importers M23 |
| Feature search (Ctrl+Q), command palette | M1 |
| Tools > Options with search | M1 |
| Themes (light, dark, high contrast) | M1; theme contributions M22; four theme families, each light, dark and high contrast, M45; Classic's editor colors and shapes matched to the classic IDE's (0.6, D47, D46: 4 px cards, tabs and controls on 6 px of window) |
| First launch: choose the color theme and development settings | M46 (the first-run setup: theme, keyboard scheme, settings import, tools check) and [ADR 0096](adr/0096-the-first-run-setup-asks-about-ai.md) (a welcome page that asks where you come from, the editor's font size, the AI experience, a summary); the UI's font, size, smoothing and Linux scale, [ADR 0111](adr/0111-the-ui-s-text-font-and-scale.md); no account sign-in |
| Fonts and Colors per element | M23; the Environment's font (the UI's family and size) beside the editor's, [ADR 0111](adr/0111-the-ui-s-text-font-and-scale.md) |
| Customize menus, toolbars and context menus | M23 |
| Import and Export Settings, settings sync | M23 |
| Notifications, Output window, status bar | M1 |
| Command Window (typed commands and aliases) | Not planned: the command palette covers it |
| External Tools | M26a |
| Full screen, distraction-free mode | M23 |
| Localized UI | M23 |
| Keyboard, screen reader and high-contrast accessibility | M1 onward, required in every milestone ([Accessibility](#accessibility)) |
| F1 help, Help menu, "What's new" | M12 (F1); "What's new" M32; the rest on the [release track](#release-updates-and-the-command-line) |
| Report a Problem, Suggest a Feature | Release track (no telemetry, user-reviewed bundle) |
| Installer, workloads and components, updates, offline layout | M7 (packages); M31 (setup installers, release channels); M32 (updates); M22 (components, offline layout) |
| Consistent, polished UI across every tool window and dialog | M29 (look and feel); M34 (polish) |
| Group policy and managed settings | Candidate (D30) |
| `devenv` command-line switches | Release track (`codalus` CLI) |

### Solutions and projects

| Classic IDE feature | Codalus |
|---|---|
| Open `.sln`, `.slnx` and SDK-style projects | M2 |
| Solution folders, nested projects, Dependencies node, file nesting | M2 |
| Solution Explorer search, sync with active document, "scope to this" | M2 (verify at M7, otherwise M26) |
| File members in Solution Explorer | M12: deferred at M12a ([deferred](#deferred-work)) |
| Show All Files, include and exclude from project | M26a |
| Add, rename, delete and move with project file updates; file watching | M2 |
| Drag and drop between projects, linked files | M26a |
| Properties window (Build Action, Copy to Output Directory, Custom Tool) | M26a; categories that collapse, Alphabetical, Reset, a resizable description and Property Pages (project properties, Configuration Manager) as the classic IDE's in 0.6 (#68) |
| Project property pages | M9 |
| Launch profiles (`launchSettings.json`) UI | M9 |
| New Project dialog (`dotnet new` templates) | M2; the classic IDE's three-page wizard (recent templates, search and filters, the templates' own options, the framework with its support) in 0.6.0 ([ADR 0082](adr/0082-new-project-wizard.md)) |
| Add New Item with item templates | M26a |
| Export Template, template management | M26a |
| Configurations and platforms, Configuration Manager | M2; Configuration Manager dialog M9 |
| Multi-targeting, project context switcher | M2/M3; navigation bar drop-down M12 |
| Project build dependencies and build order | M9 |
| Load and unload projects, solution filters (`.slnf`) | M9 |
| Shared projects (`.shproj`, `.projitems`) | M9 (low priority) |
| Project, assembly and analyzer references | M9 |
| COM references | Non-goal |
| WCF service references and a WCF test client | M42 (ADR 0069): `dotnet-svcutil` into `Connected Services` with `ConnectedService.json`; our own test client (BasicHttpBinding, WSHttpBinding without security); message security and duplex are gaps |
| Connected Services, OpenAPI and gRPC service references | M15c (ADR 0041): `OpenApiReference` with NSwag, `Protobuf` with `Grpc.Tools`; Kiota and other connected services (Azure, databases) are gaps |
| Custom tools (single-file generators), T4 text templates | M26b |
| User secrets | M15 |
| Open Folder (no solution) | M26a |
| Docker Compose projects (`.dcproj`) | M17a (done: loaded from their XML as a solution item, left out of builds; compose up, down and debug) |
| SQL database projects (`.sqlproj`) | M27b (done: SDK-style, Microsoft.Build.Sql) |
| Target frameworks from .NET Core 2.0 to the newest .NET, with the SDK chosen by `global.json` | M30 (.NET 11, then each new .NET; M30a: `global.json` honored, .NET 11 projects); M33 (.NET Core 2.0 to .NET 10, and SDKs down to 2.1.200 in `global.json`: at checkpoint, ADR 0030) |
| Non-SDK-style projects, .NET Framework-only scenarios | In scope since M43a (D31): they open and build on every OS and run on Windows; the classic IDE's own targets, ASP.NET on System.Web and the other gaps of [M43](#m43--net-framework) stay out |
| WinForms, WPF, UWP and WinUI project types and designers | Non-goal; WinForms and WPF proposed for M40 and M41, WinUI for M44 (D31); UWP stays a non-goal |
| C++, Python and Node.js workloads | Not first-party: plugins over the M11 LSP bridge (C++/CLI is a non-goal) |
| The classic IDE's Installer Projects | Non-goal (Windows-only). WiX SDK projects build through MSBuild like any project. |

### Build and run

| Classic IDE feature | Codalus |
|---|---|
| Build, Rebuild and Clean for the solution and for projects; cancel | M4 |
| Structured build output, Error List navigation | M4 |
| Startup project, Run without debugging, launch profiles | M4 |
| Multiple startup projects | M14c (done) |
| Batch Build | M26b |
| Build settings (verbosity, parallel builds, build before run) | M26b |
| Fast up-to-date check, build acceleration | M26b |
| Build timings, binary logs and log viewer | M26b |
| Pre-build and post-build events | M26b (in the M9 property pages) |
| Code analysis on build | M26b |
| Publish: folder, self-contained, single-file, trimmed, ReadyToRun, Native AOT, container | M17c (done: `.pubxml` profiles, the Publish page, the build host's `Publish` and `PublishContainer`; cloud targets are plugins) |
| Publish to Azure or other clouds | Candidate (plugins) |
| Pack NuGet packages | M9 |

### Editor

| Classic IDE feature | Codalus |
|---|---|
| Tabs, preview tab, split views, multi-caret, folding, minimap, find and replace | M3 |
| Pinned and vertical tabs, tab colouring, Ctrl+Tab window switcher | M34d (done: pinned tabs, tabs colored by project); vertical tabs and the Ctrl+Tab switcher deferred at M12b (`TODO(issue)`) |
| Semantic highlighting, completion, signature help, Quick Info | M3; the classic IDE's look and behavior (kind icons and filters, the description beside the selection, colorized signatures with the call site's types, Quick Info's fixes, commit characters, target type matches) in 0.5.0 ([ADR 0081](adr/0081-intellisense-popups.md)) |
| IntelliCode (AI-ranked completion, whole-line completion) | Trap; an open equivalent is M28 |
| Code snippets, Surround With, Code Snippets Manager | M12 (done); the Code Snippets Manager deferred at M12b ([deferred](#deferred-work)) |
| Code Cleanup profiles, format on save | M12 |
| Clipboard ring, Paste JSON/XML as classes, smart paste | M12; Paste XML as classes and paste with usings deferred at M12b ([deferred](#deferred-work)) |
| Expand and shrink selection, duplicate and move line, box selection | M12 (box selection M3 if done there) |
| Inheritance margin, CodeLens, inlay hints, sticky scroll, structure guides | M12 |
| Scroll bar map mode and annotations | M12 |
| Inline diagnostics, document health indicator | M12 |
| Regex, JSON and date-format support inside strings | M12 |
| Spell checker | M12 (deferred at M12b); en-US bundled, other languages on demand (D9) |
| AutoRecover | M12 (verify at M3) |
| Local history | M12 (beyond the classic IDE) |
| Large files | M3 (budget 3) |
| Encoding and line-ending control | M12 |
| Markdown editing and preview | M11 |
| JSON, XML, YAML and `.editorconfig` editing with schemas | M11 |
| MSBuild project file IntelliSense | M11 |
| `.resx` resource editor | M11: deferred at M11 ([deferred](#deferred-work)); the strongly typed class came with M26b's custom tools |
| Image viewer, hex viewer | M12 (image viewer done); the hex viewer deferred at M12b ([deferred](#deferred-work)) |
| Image editor (pixel editing of icons and bitmaps) | Candidate |
| File compare | M6 (diff viewer); arbitrary files M12 |

### Navigation and search

| Classic IDE feature | Codalus |
|---|---|
| Go To All, file, type, member, symbol and line | M3; the classic IDE's Code Search window (chips, preview, Feature Search, the persistent index) M47 |
| Go to Definition and Implementation, Find All References | M3; grouping, read/write and filters M12 |
| Peek Definition, Go to Base and Derived | M12 |
| Call Hierarchy, Type Hierarchy | M12 |
| Navigation bar, breadcrumbs, Document Outline | M12 |
| Code Definition window | M12 |
| Class View, Object Browser | M12: deferred at M12a ([deferred](#deferred-work)) |
| Navigate to decompiled sources, Source Link, symbol servers | M12 (decompiled sources and Source Link done); symbol servers are a gap (M12a, M14b) |
| Find in Files, Replace in Files | M3 |
| Bookmarks, Task List | M12 |
| Navigate backward and forward, last edit location | M3; last edit location M12 |

### Code analysis and refactoring

| Classic IDE feature | Codalus |
|---|---|
| Live diagnostics, Roslyn analyzers, source generators | M3 |
| Light bulb code fixes and refactorings with preview | M3 |
| Rename with preview | M3 |
| Refactorings with dialogs (Change Signature, Extract Interface, Pull Members Up, generate members) | M12 |
| Configure severity, EditorConfig UI, suppressions | M12; the EditorConfig settings page since 2026-10-15; a suppression file deferred at M12b ([deferred](#deferred-work)) |
| Full-solution analysis, Error List filters | M12; Error List grouping and the analysis-scope picker (open documents, current project, solution) since 2026-10-15 |
| Code Metrics | M12 |
| Syntax Visualizer, analyzer and generator authoring templates | M12 |
| Debugging analyzers and source generators | M14c (done: the `DebugRoslynComponent` profile) |
| Code maps, dependency validation, Class Designer | Candidate |

### Languages

| Classic IDE feature | Codalus |
|---|---|
| C# | M3 |
| Visual Basic | M35 (done; load, build and run since M2) |
| F# | M36 (done; load, build and run since M2) |
| Razor and Blazor | M16 |
| HTML, CSS, JavaScript and TypeScript | M16 |
| SQL (T-SQL and other dialects) | M27b (done: ScriptDom for T-SQL, schema completion for every dialect, ADR 0038) |
| XAML: Avalonia | M19 |
| XAML: .NET MAUI | M20 (M20a done: the M19 engine with MAUI's dialect, ADR 0064) |
| MSBuild, JSON, XML, YAML | M11 |
| T4 | M26b |
| C# Interactive | M10 |
| F# Interactive | M36 |
| Other languages | Plugins over M11 |

### Debugging

| Classic IDE feature | Codalus |
|---|---|
| Launch and attach; line, conditional and hit-count breakpoints; tracepoints | M5 |
| Stepping, Call Stack, Locals, Autos, Watch, debug console, data tips, threads | M5 |
| The data tip as the classic IDE's: the header over the expression, a tip per expanded level, compact rows without a type column, edge placement, Ctrl to see through | 0.6 (#82, D44) |
| Locals, Autos, Watch and QuickWatch as one row list: the indent inside the name cell, Name, Value and Type aligned, expansion kept across steps, editing in place | 0.6 (#82, D44) |
| Exception settings, break on throw | M5 |
| Function, temporary and dependent breakpoints; breakpoint filters, labels, import and export | M14 (done) |
| Data breakpoints | Gap (netcoredbg has none) |
| Immediate window, QuickWatch, PerfTips, Make Object ID, editing values | M14 (done; Make Object ID is a gap) |
| Parallel Stacks, Parallel Watch, Tasks, Modules, Processes, Debug Location toolbar | M14 (done; the task view is a gap) |
| Memory window | Gap (netcoredbg has no `readMemory`) |
| Disassembly, Registers, mixed-mode (managed and native) | Gap (netcoredbg). Native-only debugging through `lldb-dap` is a candidate. |
| Debugger visualizers, `DebuggerDisplay`, type proxies | M14 (done; type proxies are a gap: 0.6 shows List, Dictionary, HashSet, Queue and Stack through the shell's own views, D44) |
| Exception helper | M14 (done) |
| Run to Cursor, Run to Click, Set Next Statement | M14 (done; Set Next Statement is a gap) |
| Just My Code, step filters | M14 (done) |
| Source Link stepping, symbol settings | M12 (Source Link, done); symbol settings are a gap |
| Attach over SSH, into containers and into WSL; WSL launch profile | M14c (done; Linux and macOS targets) |
| The classic IDE's remote debugger (msvsmon) | Trap (SSH attach replaces it) |
| Dump files (open and create) | M14 (done) |
| Just-In-Time debugger | M14c (done, opt-in: crash dumps opened in the dump view; a live system debugger needs administrator rights and is a gap) |
| Hot Reload, Edit and Continue | Hot Reload M15; Hot Reload while debugging researched in M14c (ADR 0040): the runtime refuses updates under a debugger, and netcoredbg applies them only through its MI interpreter, so it is a gap for programs netcoredbg runs. While debugging, Hot Reload applies to Blazor WebAssembly components: standalone (0.5) and in a Blazor Web App (0.6, the server under `dotnet watch` with the debugger attached). M55 built Hot Reload while debugging under the Codalus debugger (D48's phase 2, a preview): every program it debugs, a Blazor Web App's server included. Full Edit and Continue (remapping active frames) is a gap. |
| IntelliTrace, time-travel debugging, Snapshot Debugger | Gap / Trap |
| Debugging tests | M8 (done) |
| Solution Explorer's Debug ▸ (Start New Instance, Step Into New Instance, Start Without Debugging); starting a project into the running session; Terminate Process and Detach Process | 1.1 (#547, [ADR 0109](adr/0109-start-new-instance-and-programs-joining-a-session.md): every kind of program joins, attaches too; a session whose web app runs under `dotnet watch` takes no other) |
| Blazor WebAssembly and JavaScript debugging | M16 |
| Android and iOS debugging | M20 (M20b done: the Mono debugger adapter, ADR 0065; CoreCLR apps in iOS simulators with the Codalus debugger, ADR 0115, on Android devices and emulators, ADR 0116, and on iPhones and iPads with the debugger in the app, ADR 0117; Mono apps on iPhones, and CoreCLR on Mac Catalyst, are gaps) |
| Graphics (DirectX) debugging, GPU usage | Non-goal |

### Testing

| Classic IDE feature | Codalus |
|---|---|
| Test Explorer: discover, run, debug, group, filter, playlists | M8 (done) |
| Code coverage | M8 (done: Coverlet, editor coloring, Coverage Results, Cobertura export; the HTML report is deferred) |
| Create Unit Tests | M8 (done) |
| TRX results | M8 (done: export and import) |
| Remote testing (`testenvironments.json`) | M21 |
| Live Unit Testing | Candidate |
| Microsoft Fakes, IntelliTest | Trap |
| Load tests, web performance tests, Coded UI tests | Non-goal (removed from the classic IDE) |
| Benchmarks (BenchmarkDotNet) | M18 |

### Profiling and diagnostics

| Classic IDE feature | Codalus |
|---|---|
| Diagnostic Tools window while debugging | M18 |
| Performance Profiler hub and sessions | M18 |
| CPU usage, .NET object allocations, memory snapshots and diffs | M18 |
| .NET Async, .NET counters, events viewer, exceptions, file I/O, threads and contention | M18 |
| Database and HTTP activity | M18 |
| Instrumentation profiling | Candidate (D30) |
| GPU usage, Application Timeline (WPF/UWP) | Non-goal |
| AI insights in the profiler | M28b: Summarize with AI on a CPU report |

### Packages and tools

| Classic IDE feature | Codalus |
|---|---|
| NuGet Package Manager (Browse, Installed, Updates, Consolidate), CPM, sources, credentials | M9; nuget.org's verified-owner badge, and search honoring package source mapping, in 0.6 (#78, D39) |
| Package Manager Console | Not planned: covered by M9, M27 and the M10 terminal |
| Local and global .NET tools | M9 |
| SDK and workload status | M9 |
| npm | M16 |
| Library Manager (`libman.json`) | Candidate |

### Web and cloud

| Classic IDE feature | Codalus |
|---|---|
| ASP.NET Core templates, run on Kestrel, launch browser, HTTPS dev certificates | M15 |
| IIS and IIS Express | Non-goal |
| `appsettings` completion, user secrets | M15 |
| Endpoints Explorer, `.http` files | M15 |
| Scaffolding (controllers, Razor Pages, Identity, Blazor CRUD) | M15c (ADR 0041): the user's `dotnet-aspnet-codegenerator`, SDK item templates for empty items |
| Hot Reload with browser refresh | M15 |
| Razor and Blazor editing, debugging and hot reload | M16 |
| Docker files, compose, container debugging, Containers window | M17a (done: fast mode, Docker and Podman; HTTPS in containers and Windows containers are gaps); every .NET service of a compose file under the debugger, Hot Reload and the profiler, run from the IDE's build: M63 (planned) |
| .NET Aspire orchestration and dashboard | M17b (done: run and debug through the IDE execution protocol, the resource tree, the dashboard); every project resource debugged, Hot Reloaded and profiled alone: M63 (planned) |
| Azure tooling (publish, Functions, Connected Services to Azure, Cloud Explorer) | Candidate (plugins) |
| Dev Tunnels | Trap |
| Kubernetes | Candidate |

### Data

| Classic IDE feature | Codalus |
|---|---|
| Server Explorer, SQL Server Object Explorer | M27b (done: the Database Explorer, ADR 0037) |
| SQL editor, results grid, execution plans | M27b (done: the query editor and Query Results; plans as trees, ADRs 0037 and 0038) |
| Table data viewer and editor | M27b (done: paged, explicit commit, CSV/JSON export and import) |
| EF Core migrations, reverse engineering, model view | M27a (done: the user's dotnet-ef through the build host, ADR 0036) |
| SQL database projects, schema compare, publish | M27b: SDK-style `.sqlproj` load and build (done); schema compare and publish are a gap: DacFx's license is proprietary (D15) |
| Entity Data Model designer (EF6, EDMX) | Non-goal (.NET Framework) |

### UI frameworks and designers

| Classic IDE feature | Codalus |
|---|---|
| WinForms, WPF, UWP and WinUI designers | WPF previewer done in M40b (Windows only, D31); WinForms designer done in M41 (Windows only), building while a form is open and the Toolbox's drag, double-click and Enter as in the classic IDE in 0.6, and its context menus, Lock Controls and Properties window (parts, type editors, Select Resource, collapsible categories; #67, #68) in 0.6; Visual Basic forms in 1.1 (ADR 0073); a WPF design surface deferred; UWP and WinUI designers stay non-goals |
| XAML editing, previewer, Live Visual Tree and Live Property Explorer (Avalonia) | M19 |
| WPF XAML editing, previewer, Live Visual Tree and Live Property Explorer | M40 (the previewer and live tools Windows only) |
| XAML Hot Reload (Avalonia, and WPF) | M64 (planned) |
| .NET MAUI XAML, Hot Reload, Live Preview, Android and iOS deployment | M20 (M20a done: XAML editing, devices, deployment and runs). The previewer and XAML Hot Reload are gaps. |
| Accessibility Checker for UI apps | Candidate |

### Version control

| Classic IDE feature | Codalus |
|---|---|
| Changes, per-file and per-hunk staging, commit and amend, branches, fetch, pull, push | M6 |
| Diff viewer, gutter change markers, blame | M6 (the diff document redesigned after the classic IDE's, D45, #86: 2026-10-22) |
| Clone, create and publish repositories | M6, otherwise M13 (publishing to a host: M13b) |
| Stash, cherry-pick, revert, reset, rebase, interactive rebase, tags, remotes | M13 |
| Git Repository window, history graph, file and line history | M13 |
| Merge conflict editor | M13 (its classic look, check boxes and the merge base in the result: 2026-10-19) |
| Line staging | M13 |
| Worktrees, submodules, LFS, commit signing | M13 (worktrees and LFS: M13b) |
| GitHub and Azure DevOps pull requests and work items | M13b: GitHub, Azure DevOps and GitLab (D8): pull requests, review comments, CI status, work items, publishing; other hosts as plugins on the proposed hosting API |
| AI commit messages and pull request descriptions | M28b |
| Team Foundation Version Control | Not planned (plugins through the SCM API) |

### Collaboration and AI

| Classic IDE feature | Codalus |
|---|---|
| GitHub Copilot: completions, next-edit suggestions, chat, agent mode, MCP | M28, with an open design (D7): chat with any provider (M28a); inline and next edit suggestions (M28b); agent mode, an MCP client and an MCP server (M28c); external agents over ACP (M48), connected from templates with their sign-in tested first (0.6, #79, D43); the IDE's tools for agents, round 2 (refactoring, Hot Reload, profiling, services, Git, packages, the desktop app being built): M60, M60b |
| Live Share | Trap; an open alternative is a candidate |

### Extensibility

| Classic IDE feature | Codalus |
|---|---|
| Out-of-process extensions (VisualStudio.Extensibility) | M1 (plugin host v0); 1.0 in M22 |
| Extension Manager, Marketplace | M22 |
| Experimental instance, extension templates and SDK | M22 |
| Extension performance manager | M22 |
| VSIX compatibility | Non-goal |

### Remote development

| Classic IDE feature | Codalus |
|---|---|
| WSL, SSH and container targets | M21 |
| Dev Containers | M21 |
| GitHub Codespaces, Microsoft Dev Box | Not planned (hosted services). A plugin could connect to them over SSH. |

## Deferred work

Items deferred with a `TODO(issue)` to a milestone that has since closed without them, or to no milestone. The repository has no issue tracker in use yet, so this list is where they live until they are scheduled, built or declared a gap. Each checkpoint's own deferred list stays the detailed record; this table only collects the ones with no live home (reviewed 2026-10-14).

| Item | Deferred at | Was meant for |
|---|---|---|
| The rest of #663: built-in plugins (the .NET test platform, 13 MB) as downloaded components or plugins with their own repositories and releases, and `benchmarks/accepted.json`'s lower `shell_mb` and `shell_zip_mb` with the new `component_*_mb` entries, from the first CI run that measures them | [ADR 0119](adr/0119-components-downloaded-on-first-use.md) | 1.3 |
| Hot Reload for a web app that joined a debug session, and a session whose web app runs under `dotnet watch` taking other programs (#547; `ShellHost.BrowserDebug.cs`, `ShellHost.NewInstance.cs`) | [ADR 0109](adr/0109-start-new-instance-and-programs-joining-a-session.md) | 1.1 |
| A suppression file, spell checking (the EditorConfig settings page was built on 2026-10-15) | [M12b](checkpoints/m12b.md) | M12 |
| Vertical tabs, persisted floating documents (`LayoutManager.cs`) | [M12b](checkpoints/m12b.md), [M3a](checkpoints/m3a.md) | M12 |
| SVG and animated GIFs in the image viewer | [M12b](checkpoints/m12b.md) | M12 |
| LSP features for other languages beyond M11's | [M11](checkpoints/m11.md) | M11 |
| Database connection providers as plugins | [M27b](checkpoints/m27b.md), ADR 0037 | M22 |
| Windows machines as SSH targets | [M21a](checkpoints/m21a.md), ADR 0050 | M21b; now the [Windows desktop](#proposed-phase-windows-desktop) prerequisite |
| What doesn't work in remote windows yet (M21a's list, including recent lists, workspace settings and Git in `ShellHost.Solutions.cs`, Hot Reload in `ShellHost.Build.cs`, remote profiling, the Live Visual Tree) | [M21a](checkpoints/m21a.md), [M18a](checkpoints/m18a.md), [M19b](checkpoints/m19b.md) | M21 |
| The integrated-terminal debug console on macOS (`ShellHost.DebugSessions.cs`) | [M14c](checkpoints/m14c.md), source | none |
| Reporting netcoredbg's 0xC0000354 exit upstream (`DebugService.cs`) | source only | none |
| Launch configuration providers and a port-forwarding API in the plugin API | [Plugin API evolution](#plugin-api-evolution) | M15–M17, then M22 |
| Attaching to an x64 process on Apple silicon: pick the debugger by the process's architecture | [M33](checkpoints/m33.md), the user guide | none |
| DCO sign-off: the maintainer's commits carry none and no check enforces it (`CONTRIBUTING.md`) | the 2026-10-14 review | none |
| Hard-linked copies of a large build output for the Windows Forms designer: files unchanged since the previous copy linked, not copied (`BuildOutputShadowCopy.cs`) | 0.6 (#66), ADR 0073 | none |
| The Avalonia previewer (`PreviewerSession.cs`) and the WPF previewer (`WpfDesigner.cs`) load the app's build output in place, so on Windows they lock it as the Windows Forms designer did; they could start on a `BuildOutputShadowCopy` | 0.6 (#66), ADR 0073 | none |
| The Windows Forms designer's Toolbox drag: the tool's outline and snap lines while an item is dragged over the form, as the classic IDE shows them (`WinFormsDesignerView.cs`) | 0.6 (#66), ADR 0073 | none |
| A control dropped from the Toolbox on a `FlowLayoutPanel` inserted at the point under the cursor, as the classic `FlowLayoutPanelDesigner` does (`DesignerSession.cs`) | 0.6 (#66), ADR 0073 | none |
| A tool strip item's own context menu as in the classic IDE (Convert To, Insert, Set Image…, Edit DropDownItems…); an item gets the surface's menu meanwhile (D40, question 9; `BuiltIns.WinForms.cs`) | 0.6 (#67), ADR 0073 | none |
| Icons for the Windows Forms designer's Format → Make Same Size, Horizontal and Vertical Spacing and Center in Form (Fluent has only 20 px candidates; D40, question 8; `CommandIcons.cs`) | 0.6 (#67), ADR 0073 | none |
| The Windows Forms designer's Dock text: drawn over a docked menu strip's first item, and under 4.5:1 on the form's light colors in the dark and High Contrast themes; leave it out on strips that take Type Here and draw it on a panel-colored tile (D40, question 12; `WinFormsDesignerView.cs`) | 0.6 (#67), ADR 0073 | none |
| A default `.resx` the designer creates (Lock Controls' metadata) or a culture's the C# host creates, added to a .NET Framework (non-SDK) project as an `EmbeddedResource` with `DependentUpon` (`WinFormsDesignerDocument.Commands.cs`) | 0.6 (#67), ADR 0073 | none |
| A new culture's `.resx` undone in the designer's step, as a precreated default one is (`WinFormsDesignerDocument.Commands.cs`) | 0.6 (#67), ADR 0073 | none |
| The Properties window for a split container's panel: the designer host's `Target` resolving part names, with the state difference seeing their properties (`DesignerSession.cs`) | 0.6 (#67, with #68), ADR 0073 | none |
| The Windows Forms designer's copy and paste through the OS clipboard, between instances of the IDE (`WinFormsDesignerViewModels.cs`) | 0.6 (#67), ADR 0073 | none |
| One undo step for two or more controls brought to the front or sent to the back (`WinFormsDesignerDocument.Depth.cs`) | 0.6 (#67), ADR 0073 | none |
| The Windows Forms designer's Properties window: Modifiers and GenerateMember (an edit of the field's declaration) and Locked (the `.resx` metadata Lock Controls writes) in Design, which shows (Name) only (D41, question 9; `WinFormsDesignerViewModels.cs`) | 0.6 (#68), ADR 0073 | none |
| The events of several selected components in the Properties window (the events they share, a handler hooked to each); Events is grayed with two components (D41, question 9; `WinFormsDesignerViewModels.cs`) | 0.6 (#68), ADR 0073 | none |
| An event's drop-down of the code's methods with a compatible signature, as the classic IDE's Events view lists them (`WinFormsDesignerViewModels.cs`) | 0.6 (#68), ADR 0073 | none |
| `(ApplicationSettings)` (`PropertyBinding`) and `(Advanced)` data bindings (format, update mode, null value) in the Properties window's Data (D41, question 6; `WinFormsDesignerViewModels.cs`) | 0.6 (#68), ADR 0073 | none |
| Component editors (a control's Property Pages) and a data grid view's cell style builder, which are Windows Forms dialogs the host can't show; their values are typed or set in the code meanwhile (D41, question 8; `WinFormsDesignerDocument.Depth.cs`) | 0.6 (#68), ADR 0073 | none |
| Parts deeper than two levels, fetched when a row is expanded (D41, question 1; `DesignerSession.Properties.cs`) | 0.6 (#68), ADR 0073 | none |
| A search box over the Properties window's grid, and its description height, name column split and sort mode kept between sessions (`PropertyGridViewModel.cs`) | 0.6 (#68), ADR 0073 | none |
| The real designer host's code for a part's edit (Font, Padding, Lines) confirmed on Windows: `WinFormsDesignerPropertiesHostTests` and the smoke step `winforms.properties` haven't run (`WinFormsPropertiesShellTests` asserts the fake host's) | 0.6 (#68), ADR 0073 | none |
| The Windows Forms designer's context menus and Lock Controls as in the classic IDE, with the host tests' Locked and split-panel checks (#67 part 2; its design waits for the maintainer's approval, `BuiltIns.WinForms.cs`) | 0.6 (#67), ADR 0073 | none |
| Reset and Cherry-Pick Tip on a branch's menu in the Git Changes window's branch drop-down, as the classic IDE's has them (D38, question 20; `BuiltIns.Git.cs`) | 0.6 (#23), D38 | none |
| Create Pull Request for any branch on its menu in the branch drop-down: `git.createPullRequest` opens the current branch's pull request and takes no branch (D38, question 20; `BuiltIns.Git.cs`) | 0.6 (#23), D38 | none |
| Take Current and Take Incoming for a whole folder of the Git Changes window's Merge Conflicts (D38's T12; `BuiltIns.Git.cs`) | 0.6 (#23), D38 | none |
| `Dialogs.ConfirmAsync(danger: true)`'s callers (Solution Explorer's Delete and Remove, Remove Connection, Uninstall Template Package and others) made to D38's rule: the action a plain button and Cancel the default, as Discard and Delete are now (`DialogViewModel.cs`) | 0.6 (#23), D38 question 1 | none |
| D38's spike on macOS and Windows: a branch's menu opened over the branch drop-down, clicked for real. Linux headless passes (`GitChangesMenuTests`, the `git.changesMenus` smoke step); if a real click fails on either OS, the fallback drawn in B8 (the drop-down's list swapped for the branch's commands, Back returning) ships everywhere (`GitBranchPickerView.axaml.cs`) | 0.6 (#23), D38 question 16 | 0.6 |
| `[DebuggerTypeProxy]` in general: netcoredbg can't construct a proxy (no `new` or `typeof`, exact-type argument matching), proposed upstream to Samsung/netcoredbg first (`CollectionViews.cs`) | [D44](design/controls.md#the-data-tip-06), section P | none |
| Results View in the data tip: enumerating any `IEnumerable` needs netcoredbg to bind `Enumerable.ToArray` (`CollectionViews.cs`) | [D44](design/controls.md#the-data-tip-06), decision 13 | none |
| A remote program's metadata for the data tip's icons, grouping and `[DebuggerDisplay]` (`VariableGrouping.cs`) | [D44](design/controls.md#the-data-tip-06), decision 15 | the remote server |
| Hot Reload while debugging a Blazor Web App (#75): the server's startup code (a supported way upstream to learn the app's process and add a startup hook beside dotnet watch's agent), `dotnet run`'s unbounded wait after SIGTERM, dotnet watch's "./.Client/…" paths, the WebAssembly debugging proxy for .NET 11 apps without `inspectUri`, SDK bands below 10.0.400, and Windows and macOS until CI proves them (`HotReloadDebugChoice.cs`) | [ADR 0040](adr/0040-hot-reload-while-debugging.md#update-2026-10-22-a-blazor-web-apps-webassembly-components-while-debugging-06) | 0.6 |
| New Project in a remote window: create through the server's build host (the commands are off there, `BuiltIns.Templates.cs`) | [ADR 0082](adr/0082-new-project-wizard.md) | none |
| New Project's container options: the classic IDE's Container OS and container build type | [ADR 0082](adr/0082-new-project-wizard.md) | none |
| Microsoft identity platform provisioning for a new project (it gets placeholder settings) | [ADR 0082](adr/0082-new-project-wizard.md) | none |
| Installing the MAUI workload from New Project, and the WinUI templates | [ADR 0082](adr/0082-new-project-wizard.md) | none |
| The Options → AI → External Agents editor, with Connect to an Agent… and Manage Agents… under its JSON (D43, phase 2, with its own mockup in `Options.dc.html`; `AiSettings.cs`) | 0.6 (#79), ADR 0083 | none |
| "Update available" for an agent connected from an older template (its `template` field; `AcpAgentTemplates.cs`) | 0.6 (#79), ADR 0083 | none |
| Agent templates as a plugin contribution point (`AcpAgentTemplates.cs`) | 0.6 (#79), ADR 0083 | none |
| Elicitation, for Codex's device-code sign-in (`AcpClient.cs`) | 0.6 (#79), ADR 0079, 0083 | none |
| External agents, Connect and terminal sign-in in remote windows (refused today: the agent would run on this machine; `AcpAgents.cs`, `AcpAgentConnector.cs`) | 0.6 (#79), ADR 0079, 0083 | none |
| Claude's signed-in identity (`_auth/status_update`) in AI Chat's header (`AiChatViewModel.cs`) | 0.6 (#79), ADR 0083 | none |
| The agents' recordings made from a run with `eng/record-acp-initialize.sh` (the committed `initialize` answers are read from the pinned packages' code), and signed-out `session/new` recordings for Copilot, pi, OpenCode and goose, so their sign-in check can be more than "not confirmed" (`tests/Shared/AcpRecordings`) | 0.6 (#79), ADR 0083 | none |
| Copilot's and Codex's Node.js minimums (their packages state none; `AcpAgentTemplates.cs`) | 0.6 (#79), ADR 0083 | none |
| The package manager's Refresh icon in Classic Blue: `Shell.Icon.Green` on the window is 2.96:1, inherited from Classic Light (`PackageManagerView.axaml`) | [D39](design/controls.md#nugets-verified-owner-06), the gaps its pictures show | none |
| The package manager's version badge on a selected row in Classic Dark (`Shell.Border` and `Shell.Selection` are both #3F3F46), and the version and installed badges' outlines on Harbor High contrast's selection (`PackageManagerView.axaml`) | [D39](design/controls.md#nugets-verified-owner-06), the gaps its pictures show | none |
| The package manager's status badges (deprecated, vulnerable, prerelease) keep their warning and error text on a selected row, under 4.5:1 (7:1 in High contrast) in several themes; give them the selection's text there, as muted text gets since M34g (`PackageManagerView.axaml`) | [D39](design/controls.md#nugets-verified-owner-06), the gaps its pictures show | none |
| `Button.link` trimming with an ellipsis, for a long Project URL in a narrow package details pane (`PackageManagerView.axaml`, `ShellStyles.axaml`) | [D39](design/controls.md#nugets-verified-owner-06), the gaps its pictures show | none |
| The startup and large-solution costs M56's surveys found and didn't take: saved tool windows' content and hidden overlays made before the first frame, the macOS menu built in full; Show All Files, Class View's search, the NuGet window and the Test Explorer redone per project; Code Search's `workspace/symbol` per query for C# (M66 took the Welcome plugin's host at every start and Code Search's whole-snapshot updates) | [M56](checkpoints/m56.md#deferred), [M66](checkpoints/m66.md) | none |
| What M57 left: a non-I/O write failure that doesn't restart its host; `didOpen` from the snapshot's chunks without one string; Code Search's snapshots made strings on the UI thread; a folder name search without the 20,000-entry limit; `bin` and `obj` listed again after builds outside the IDE; history pages without `git log --skip`; a row's level and place on Windows and macOS, and macOS's state in folder names | [M57](checkpoints/m57.md#deferred) | none |
| What M58a left: library sources in the debugger from embedded sources and Source Link (symbols found on a server show lines, not yet the files); `[DebuggerDisplay]` read by the adapter for every value (M58b's remote metadata); Edit and Continue for a calling frame whose next statement isn't straight after its call (it runs on in its old version until it reaches a statement Roslyn mapped); line changes of unedited methods below an edit; Edit and Continue for modules with Windows PDBs; a loose Windows PDB in a symbol path (only a symbol store's layout is taken); the Memory window's data-type views; registers beyond the general ones (vector, floating point); a Windows test of the session's new features on the desktop CLR (the .NET Framework adapter offers them, tested only through CoreCLR) | [m58a](checkpoints/m58a.md) | none |
| What M58b left: a session under the debugger's x64 and 32-bit builds on a user's machine, downloaded from a release (CI debugs a program under each, built from source); Hot Reload, Edit and Continue and the symbol settings in remote sessions; a bundle for macOS targets (they keep netcoredbg); a remote window on a real other machine under the Codalus debugger (tested with the server on this machine); removing netcoredbg, its scripts, its remote copies and its workarounds, one release after the default (the size gate's values for the packages with the two bundles are in `benchmarks/accepted.json` since 2026-11-12, from a dry run on CI) | [m58b](checkpoints/m58b.md) | none |
| Cancelling an elevated Android SDK install from the IDE; the license dialog with the licenses beside their text (`ShellHost.AndroidSdk.cs`, `ShellHost.AndroidTools.cs`) | [ADR 0104](adr/0104-maui-native-tools.md) | none |
| Xcode's Devices and Simulators window, a physical iPhone's log, changing an emulator's device profile, Pair to Mac | [ADR 0104](adr/0104-maui-native-tools.md) | none |

## Unscheduled candidates

These are the classic IDE or Rider features, or common requests, that aren't scheduled. The maintainer reviews them after the last milestone and picks which get milestones (D30).

| Candidate | Notes |
|---|---|
| Real-time collaboration | A Live Share alternative. Large. Would need its own protocol and relay design. |
| Live Unit Testing | Test impact from coverage maps (M8b) plus continuous runs. Expensive. Belongs after M8 and M18. |
| Code maps and dependency diagrams, architecture validation, Class Designer | Project, namespace and type graphs; layer rules as analyzers; class diagrams (`.cd`) that can be viewed and edited. |
| Native debugging | `lldb-dap` sessions for native dependencies, side by side with a managed session. True mixed mode needs netcoredbg changes. |
| Instrumentation profiler | Exact call counts through our own `ICorProfiler`. From M18. |
| Managed settings for organizations | A machine-wide policy file that locks settings (the classic IDE supports group policies). From M23. |
| Cloud tooling plugins | Azure, AWS and GCP: publish targets, Functions and Lambda projects, resource explorers. Their SDKs are MIT or Apache-2.0, but they are vendor services, so they are plugins, not core. |
| Image editor | Pixel editing of icons and bitmaps, as the classic IDE has. |
| Accessibility checker | Automated accessibility checks for running Avalonia apps, built on M19's diagnostics agent. |
| Native AOT tooling | A trim and AOT warnings view, and a binary size analyzer (sizoscope, MIT). |
| Kubernetes tooling | Manifests, cluster explorer, debugging in a pod. Builds on M17 and M21. |
| Notebooks | `.ipynb` and Polyglot Notebooks through .NET Interactive (MIT). |
| Unity, Godot and other game-engine C# | Mono soft-debugger reuse from M20. Community plugins. |
| Uno Platform tooling | Community plugin. Uno is Apache-2.0. |
| Kernel-level profiling | ETW and `perf_events` with native stacks. After M18. |
| WebAssembly-sandboxed plugins | Enforced capabilities. After M22. |
| Library Manager and npm deep integration | After M16. |

## Out of scope

Restated from the original project brief, plus what follows from it for the areas above. D31 proposes moving WinForms, WPF, MAUI's Windows target and .NET Framework into scope ([Windows desktop](#proposed-phase-windows-desktop)); until it is decided, they stay here.
- **Windows-only technologies:** WinForms, WPF, UWP and WinUI, including their designers, and therefore MAUI's Windows target (see M20). IIS and IIS Express. C++/CLI and COM. The classic IDE's Installer Projects. DirectX graphics debugging.
- **Retired classic IDE features:** load and web performance tests, Coded UI tests, and the EF6 Entity Data Model designer (.NET Framework).
- **Legacy projects:** non-SDK-style projects and .NET Framework-only run and debug scenarios.
- **The classic IDE's compatibility:** VSIX compatibility and the classic IDE's extension APIs.
- **Proprietary components:** everything in the [known traps](#known-proprietary-traps) list.
- **Telemetry:** none on by default, in any feature or plugin we ship.

## Decision register

These are the maintainer decisions this plan depends on. Update the status column at each checkpoint. As of 2026-10-28 every decision here is closed (D48 was decided that day). Last reviewed 2026-10-28. New questions get the next free number.

| ID | Question | Needed by | Recommendation | Status |
|---|---|---|---|---|
| D1 | Switch document identity to URIs and add a VFS (F1, F2)? | M7 checkpoint | Yes, before going public and before API 1.0 | decided 2026-10-10: the contracts already use URIs (`file:`, `codalus-generated:`, `codalus-metadata:`). The file-system provider (F2) comes with M21, and its plugin API with M22. Settled as recommended, without a separate question. Built: M21a's file-system provider, M22a's `IPluginContext.FileSystems`. |
| D2 | Rich plugin UI: webview, remote UI, or both (F3)? | M6 (ADR 0003) | Per the M6 ADR | decided 2026-10-10: declarative views first. Plugins describe forms, lists, trees, tables and toolbars as data, and the shell renders them with its own controls, so they are themed, accessible and AOT-clean. They are a proposed API before M22 and frozen in 1.0. Webviews follow as a proposed API after 1.0, for UI that needs full freedom. |
| D3 | Node.js policy (F4) | M16 (M11 if a Node LSP is wanted earlier) | Pinned, verified, on-demand download | decided (ADR 0024): Node.js 24.21.0 from nodejs.org, SHA-256 pinned; servers from a shipped lockfile with `npm ci`; the user's consent on first use |
| D4 | Workspace trust and restricted mode (F6) | M7 checkpoint | Yes, with the public release | decided (ADR 0004, built in M2): a trust prompt per folder, and restricted mode for untrusted folders, showing the structure only. Every later feature that runs workspace code checks trust (Security track). |
| D5 | Plugin distribution channel | M22 | NuGet package type, with a plugin browser in the IDE | decided 2026-10-10: as recommended. |
| D6 | MAUI go/no-go, and the scope without WinUI | Before M20 | Decide after M19 | decided 2026-10-10: go, for Android, iOS and Mac Catalyst. WinUI stays a non-goal. M20 moves to after M28 and before UI polish (M34). |
| D7 | AI assistance (M28): whether, and in what form | Before M28 (any time) | Yes, because it is now central to the classic IDE. Only as opt-in, provider-agnostic plugins, with no telemetry. | decided 2026-10-10: yes, as recommended (the M28 design). |
| D8 | Hosting integrations (GitHub, GitLab, Azure DevOps) built in? | M13 | A built-in plugin, inactive until sign-in | decided 2026-10-10: built-in plugins for GitHub, Azure DevOps and GitLab, inactive until sign-in. Other hosts, such as Bitbucket, come as third-party plugins through the SCM and authentication APIs. |
| D9 | Spell-check dictionaries and their licences | M12b | Only MIT/BSD-compatible dictionaries, or user-supplied ones | decided 2026-10-10: the en-US dictionary from SCOWL (permissive licence) is bundled. Other languages download on demand, each showing its licence first. |
| D10 | F# host: FsAutoComplete or our own FCS host | M36 | FsAutoComplete through the LSP bridge | decided 2026-10-10: FsAutoComplete through the LSP bridge. |
| D11 | Translation platform for localization | M23 | Decide at M23 | decided 2026-10-10: hosted Weblate, once the repository is public. Changed 2026-11-30 ([#620](https://github.com/codalus-dev/codalus-ide/issues/620)): translations are pull requests into this repository, checked by `TranslationCatalogTests` and offered once they name their language; hosted Weblate's free plan asks for an established project (three months of activity, regular contributions), and no separate translations repository. |
| D12 | Licence of Aspire's orchestrator (DCP), and the IDE's relationship to it | M17 | Integrate through the IDE execution protocol only, never redistribute | decided 2026-10-10: as recommended, without a separate question. Checked in M17b (ADR 0043): the orchestration package declares MIT with licence acceptance and carries Microsoft's EULA for the DCP binaries; we never ship, download or start it (the user's AppHost does). |
| D13 | Phase order | Each phase start | As listed in this document | decided 2026-10-10. Phase 4 (M30–M33) comes next. Then M16c, and the rest in the phase table's order. Amended the same day: M16c comes right after M30a, before M31–M33. The list ends with M28, then M20 (MAUI), M34 (polish), and VB and F# (M35, M36), which always stay last. |
| D14 | Product 1.0 criteria (as opposed to preview releases) | After Phase 2 | Phases 1–2 complete, and plugin API 1.0 frozen early (pulled ahead of the marketplace work) | decided 2026-10-10: there are no criteria. Releases stay 0.x, even after the repository goes public, until the maintainer says otherwise. Plugin API 1.0 (M22) is separate from the product's version. |
| D15 | Data tooling scope: which database engines first, the T-SQL language service (SQL Tools Service or our own on ScriptDom), and whether DacFx's licence allows schema compare and publish | M27 | SQL Server, PostgreSQL, SQLite and MySQL; SQL Tools Service through the LSP bridge; DacFx only if its licence is OSI-approved | decided 2026-10-10: as recommended. SQL Server, PostgreSQL, SQLite and MySQL/MariaDB come first. M27 checks DacFx's licence. Checked 2026-10-11 (M27b): DacFx is under Microsoft's proprietary terms, so schema compare and publish are a gap; T-SQL uses ScriptDom (MIT) in the data host instead of SQL Tools Service (ADR 0038). |
| D16 | Self-update mechanism and release channels | M32 | An updater for the direct-download builds, with stable, preview and nightly channels; package-manager builds update through their own channel | decided 2026-10-10: Velopack, with two channels, stable (`master`) and nightly (`develop`). Updates download silently in the background and are applied at the next restart, with a "Restart to update" status bar item and a setting to switch to notify-only or off. apt and dnf installs update through the package manager. |
| D17 | Installer technology | M31 | Velopack (MIT): installers, delta updates and channels from one tool | decided 2026-10-10: Velopack. A per-user `Setup.exe` on Windows, a `.pkg` on macOS and an AppImage on Linux. The Windows zip and the macOS `.app` zip stay. |
| D18 | Linux formats | M31 | An AppImage, plus `.deb` and `.rpm` from our own repositories | decided 2026-10-10: a self-updating AppImage; `.deb` and `.rpm` from apt and dnf repositories on GitHub Pages, which update with the system; and the `.tar.gz`. No Flatpak for now. |
| D19 | Code signing of the installers | M31 | Sign on both OSes (an Apple Developer ID, and SignPath Foundation or Azure Trusted Signing) | decided 2026-10-10: unsigned for now. Checksums and a signed update feed. Revisit when the repository goes public. |
| D20 | Releases while the repository is private | M31 | Build everything now, and switch it on when the repository goes public | decided 2026-10-10: as recommended. Manual dispatch while private; the nightly schedule and the release on push to `master` switch on automatically once public. Superseded 2026-10-14: there is no schedule; `pipeline.yml` publishes a nightly for every push to `develop` that passes (the maintainer's rule). |
| D21 | Branches and versioning | M31 | `develop` for daily work and nightlies, `master` for stable releases; the version in a file, bumped after each release | decided 2026-10-10: as recommended. The version is in the `VERSION` file; the next minor version is committed to `develop` automatically after each stable release; nightlies are `X.Y.Z-nightly.YYYYMMDD.N`. 2026-10-21: releases go through `release/X.Y.Z` branches, and `develop`'s `VERSION` moves by pull request right after the cut (ADR 0028). |
| D22 | Which .NET Codalus itself runs on | M30 | Support .NET 11 projects, and keep Codalus on .NET 10 LTS until .NET 12 | decided 2026-10-10: Codalus follows the newest .NET and moves to each major version when it ships, starting with .NET 11. |
| D23 | How far to validate older versions of .NET | M33 | Every target framework from 2.0 to 10.0 with the current SDK; older SDKs pinned by `global.json` only opened and built | decided 2026-10-10: as recommended. Built in M33 (ADR 0030): the floor is the .NET SDK 2.1.200. |
| D24 | Icon sets | M34 | Fluent UI System Icons (MIT) for commands, and Material Icon Theme (MIT) for file types | decided 2026-10-10: as recommended. Check both licences again at M34. |
| D25 | What "polished" means | M34 | A written checklist per surface, and a screenshot gallery that the maintainer approves | decided 2026-10-10: as recommended. Every milestone reviews its own panels against the checklist until M34. |
| D26 | Supported OS versions | M30 | Windows 10 22H2 and Windows 11; macOS and Linux as the .NET that Codalus runs on supports | decided 2026-10-10: Windows 11 only. That changed the same day from "Windows 10 22H2 and 11", because .NET 10 supports Windows 10 only in its LTSC and IoT editions. macOS and Linux follow what the .NET that Codalus runs on supports: macOS 15 or newer today, which `Info.plist` requires. |
| D27 | Which builds ship: architectures and Wayland | M31 | Add Linux ARM64. Windows ARM64 waits for a netcoredbg build | decided 2026-10-10: Windows x64, macOS on Apple silicon, Linux x64 and Linux ARM64. There are no Windows ARM64 or Intel Mac builds for now. Linux runs on X11 and on Wayland through XWayland, and moves to Avalonia's native Wayland backend once it is stable (the Wayland part settled without a separate question). |
| D28 | Approving the proposed budgets, and the Rider comparison of ADR 0002 | Now | Approve them, and the maintainer measures Rider once | decided 2026-10-10: the budgets proposed at M8–M16 are approved as gates, and budget 4 is final as it stands. Rider is no longer a reference. Where a milestone says "compare with Rider", it sets an absolute target instead. |
| D29 | When the repository goes public | M32 | After M32 | decided 2026-10-10: after M32's checkpoint, through the go-public checklist. Changing the visibility stays the maintainer's action. Done 2026-10-11. |
| D30 | The unscheduled candidates | After M36 | Review them after the last milestone | decided 2026-10-10: as recommended. Managed settings for organizations (from M23) and the instrumentation profiler (from M18) join the candidates. |
| D31 | Windows desktop: move WinForms, WPF, MAUI's Windows target and .NET Framework from the non-goals into scope ([proposed phase](#proposed-phase-windows-desktop))? | Before any of M40, M41, M43, M44 | Yes for M40, M41 and M44, with the other OSes served through a Windows machine as a remote target; M43 only after a spike shows a desktop-CLR port of netcoredbg works, and Build Tools only after a licence check. M42 (WCF) needs no decision. | decided 2026-10-16: all of M40–M44 move into scope as **Windows-only features**: they are built, run, debugged and validated on Windows only. Whether and how Linux and macOS get them (editing and building locally, or a Windows machine as a remote target) is decided later, so the Windows remote target isn't a prerequisite. M43 includes its debugger (M43b). Order: M30b, M42, M40, M41, M44, M43, then M45 and M46, then a polish pass over the new UI (M34g). |
| D32 | Theme families ([M45](#m45--theme-families), [design](design/shell-themes.md)): their names, the default for new installs, what happens to today's Blue, Light, Dark and High Contrast, and the setting's shape | M45 | Harbor, Graphite, Daylight and Ember as designed; Harbor with Follow System for new installs (offered by M46's setup); today's four themes kept as a Classic family, so a saved setting keeps its look; `workbench.colorTheme` takes `<family>` (follows the system) or `<family>.<light\|dark\|highContrast>`, with today's values read as Classic | decided 2026-10-16: as recommended |
| D33 | The control set ([design](design/controls.md)): dialog titles, where switches go, segmented controls instead of view-switching tabs, Classic's corners, Classic Dark's selection, Counters' process picker, Find Results' view switch, the Graphite, Daylight and Ember values | M34 | As proposed in the design: 14 px dialog titles with an icon tile and a close button; switches only for AI Chat's Agent mode (Options keeps check boxes); segmented controls replace `TabControl`s used as view switches and Options' User and Workspace toggle buttons, tabs stay for different content; Classic's corners 2 px, Harbor's 3 px; Classic Dark's selection stays gray `#3F3F46`; Counters' process box and list become one combo box; Find Results gets a Tree or List segmented control and colorized code; the other families' values derived by the same rules | decided 2026-10-18: as proposed |
| D34 | External agents over ACP ([M48](#m48--external-agents-over-the-agent-client-protocol)): may an external agent, which calls its own model provider, run in AI Chat although `AiService` is otherwise the only code whose data reaches a model? | M48 | (the maintainer's own choice) | decided 2026-10-18 by the maintainer: yes, as an exception recorded in ADR 0079: off by default, configured in user settings only (`ai.agents`), trusted workspaces only, and labeled "External agent: uses its own provider and data policy. Codalus checks what it asks the IDE for." The built-in agent stays the default with the full boundary. |
| D35 | Updates whose hosts need a .NET runtime that isn't installed ([M49](#m49--the-hosts-net-runtime), [ADR 0080](adr/0080-the-hosts-dotnet-runtime.md)): check before downloading, or make the hosts self-contained, or bundle the runtime in the app and installers? | M49 | The runtime requirement in the signed feed (`CodalusFrameworks`, written by `eng/package.sh` before signing), compared before download: a missing runtime is a warning with Install .NET and Update Anyway, and no download. Not self-contained hosts (about 70 MB each, no Native AOT for Roslyn and MSBuild, and the build host must run on its SDK's runtime anyway) and not a bundled runtime (+25–33% package size against the +5% gate on every OS, the SDK still needed, security fixes only with IDE releases, a duplicate of the Linux packages' runtime) | proposed 2026-10-18 and implemented on `claude/m49-host-runtime`; the maintainer accepts it by merging |
| D36 | The default theme and the families' order: the maintainer, reviewing a screenshot of the first-run setup and Options, asked for "the classic theme [to] be offered in the setup wizard, be first in the list and be the default" | M46's setup | (the maintainer's own choice) | decided 2026-10-19: Classic following the system is the default (it was Harbor under D32) and comes first wherever the families are listed (the setup's cards, Options' cards, the Color Theme quick pick, the setting's values and description); the setup offers it with Light, Dark, High contrast and Match system, and Blue stays in Options; a profile without the setting shows Classic, a saved setting is untouched. Recorded in [ADR 0077's amendment](adr/0077-theme-families.md#amendment-2026-10-19-classic-is-the-default-and-listed-first). (D34 and D35 are M48's.) |
| D38 | Git Changes' folder menu and branch drop-down (#23), drawn in [`GitChanges.dc.html`](design/controls/GitChanges.dc.html) with 21 questions in [controls.md](design/controls.md#git-changes-06) | 0.6 | as drawn, including Discard and Delete with Enter on Cancel on every OS ([Delete] [Cancel]) and `ui-guidelines.md`'s button rules changed to match | decided 2026-10-21: approved as drawn. The same day the maintainer asked for an Update entry in the branch menu, which fast-forwards a branch from its upstream without checking it out (`git fetch` into the branch, or `merge --ff-only` on the current one); it is question 21, drawn in B22–B26, and part of D38, approved as drawn the same day. Built in 0.6 (#23): the menus from `gitChanges/context` and `gitChanges/branch`, the drop-down with the menu over it (B7, pending the spike on macOS and Windows), the Compare document, and `ui-guidelines.md`'s button rules |
| D37 | New Project as the classic IDE's three-page wizard (task #69): extend the plugin API with a wizard, move New Project into the shell, or read templates with the Template Engine API in a host? | 0.6.0 | Move it into the shell beside Add New Item and retire the Templates plugin: an owned window that asks every question itself (trust on its second page), templates read from `dotnet new list`, the template engine's cache and each template's own files, `dotnet new` in a neutral folder with `--no-restore`, the same command ids, results and setting ([ADR 0082](adr/0082-new-project-wizard.md), [design](design/controls.md#new-project)) | proposed 2026-10-21 and implemented on `claude/new-project-wizard-06`; the maintainer accepts it by merging |
| D38 | Git Changes' folder menu and branch drop-down (#23), drawn in [`GitChanges.dc.html`](design/controls/GitChanges.dc.html) with 21 questions in [controls.md](design/controls.md#git-changes-06) | 0.6 | as drawn, including Discard and Delete with Enter on Cancel on every OS ([Delete] [Cancel]) and `ui-guidelines.md`'s button rules changed to match | decided 2026-10-21: approved as drawn. The same day the maintainer asked for an Update entry in the branch menu, which fast-forwards a branch from its upstream without checking it out (`git fetch` into the branch, or `merge --ff-only` on the current one); it is question 21, drawn in B22–B26, and part of D38, approved as drawn the same day |
| D39 | NuGet's verified-owner badge (#78 item 4), drawn in [`PackageManager.dc.html`](design/controls/PackageManager.dc.html) with 12 questions in [controls.md](design/controls.md#nugets-verified-owner-06) | 0.6 | as drawn: from nuget.org only, honoring package source mapping | decided 2026-10-21: approved as drawn; built 2026-10-22 |
| D40 | The Windows Forms designer's context menus and locked controls (#67 part 2), drawn in [`WinFormsDesignerMenus.dc.html`](design/controls/WinFormsDesignerMenus.dc.html) with 12 questions in [controls.md](design/controls.md#the-windows-forms-designers-menus-06) | 0.6 | as drawn | decided 2026-10-21: approved as drawn |
| D41 | The Windows Forms designer's Properties window (#68), drawn in [`PropertiesWindow.dc.html`](design/controls/PropertiesWindow.dc.html) with 20 questions in [controls.md](design/controls.md#the-properties-window-06) | 0.6 | as drawn, with Modifiers, GenerateMember and Locked deferred | decided 2026-10-21: approved as drawn |
| D42 | The Toolbox's armed item drawn as the selection (#66), drawn in `Toolbox.dc.html` on #66's branch | 0.6 | as drawn | decided 2026-10-21: approved as built |
| D43 | Connecting external agents from templates (#79), drawn in [`AgentConnect.dc.html`](design/controls/AgentConnect.dc.html), `AiChat.dc.html` and `Options.dc.html` with the plan's decisions in [controls.md](design/controls.md#connect-an-agent) | 0.6 | as drawn, with Claude subscription sign-in through Claude Code's own login | decided 2026-10-21: approved as drawn; Codalus's Node.js as an opt-in only where nothing else can install it; the other decisions as recommended. Asked to offer Claude subscription sign-in the way pi does, the maintainer was shown that pi runs its own OAuth posing as Claude Code, which Anthropic forbids and bills as extra usage; the drawn route, Claude Code's own login in the official adapter, offers the subscription and never gives Codalus a token. Built in 0.6 (#79, [ADR 0083](adr/0083-connecting-external-agents-from-templates.md)): the Connect dialog, AI Chat's offer and agent menu, the commands, terminal sign-in, `secretEnv`, the connection test and Disconnect; the Options editor is phase 2 (D-scope) |
| D44 | The data tip (#82), drawn in [`DataTip.dc.html`](design/controls/DataTip.dc.html) with 17 questions in [controls.md](design/controls.md#the-data-tip-06) | 0.6 | as drawn | decided 2026-10-22: approved as drawn, every question as recommended (the shell's own collection views for List, Dictionary, HashSet, Queue and Stack with Raw View, as netcoredbg can't build [DebuggerTypeProxy]) |
| D45 | The Git diff document (#86), drawn in [`DiffDocument.dc.html`](design/controls/DiffDocument.dc.html) with 16 questions in [controls.md](design/controls.md#the-git-diff-document-06) | 0.6 | as drawn | decided 2026-10-22: approved as drawn, every question as recommended |
| D46 | Rounded corners for the Classic family (#84), drawn in [`RoundedCorners.dc.html`](design/controls/RoundedCorners.dc.html) with 18 questions in [controls.md](design/controls.md#rounded-corners-06) | 0.6 | as drawn | decided 2026-10-22: approved as drawn, every question as recommended; supersedes D33's 2 px Classic radius |
| D47 | Classic's editor colors (#83): after the document view's 0.85 opacity (Dock's reveal fade) is fixed, should Classic match the classic IDE's measured palette? | 0.6 | match the classic IDE | decided 2026-10-22: match it (control keywords, comments, strings, gray line numbers with the current line's number, bracket colors off by default in Classic, the current line and CodeLens; Light and Blue from the classic IDE's Light scheme) |
| D48 | Replace netcoredbg with a managed CoreCLR adapter of our own (ADR 0076's, through dbgshim), for Hot Reload while debugging and netcoredbg's gaps? | before the work is scheduled | Yes, in phases: the adapter behind `debug.adapter` with netcoredbg the default, then Apply Code Changes while debugging, then the default and netcoredbg's removal once parity suites pass on every OS ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)) | decided 2026-10-28: accepted as recommended, after three spikes (Linux x64 and arm64, macOS arm64 and x64, Windows x64; the launch through a launcher process). Phase 1 built as [M54](#m54--a-managed-coreclr-debugger-phase-1), 2026-10-29; phase 2 built as [M55](#m55--a-managed-coreclr-debugger-phase-2-apply-code-changes-while-debugging), 2026-10-29; phase 3 as [M58](#m58--the-codalus-debugger-by-default), which D49 changes |
| D49 | Make the Codalus debugger the default now, and which of its gaps to close first? | before M58 | The default now, with netcoredbg an opt-in fallback for one release; the gaps closed on the managed side | decided 2026-11-11, the maintainer's answers to ten questions ([ADR 0094](adr/0094-the-codalus-debugger-by-default.md)): `debug.adapter` defaults to `codalus` and netcoredbg stays one release; Memory, Registers and Disassembly of managed code, with data breakpoints and mixed-mode debugging left as limits; a self-contained, trimmed adapter bundle for remote targets, and for x64 programs on Apple silicon as an on-demand component; our evaluator first, then expressions compiled by Roslyn and loaded into the program, Visual Basic's too; a stop pauses the other startup programs; 32-bit .NET Framework processes and Windows PDBs; remote sessions read metadata on the target; Edit and Continue remaps active frames; symbol servers off by default with the classic IDE's list; two pull requests, CI only at the end. Built as [M58](#m58--the-codalus-debugger-by-default): M58a 2026-11-11 |
| D50 | Which features from the maintainer's list of 2026-11-13 to schedule, and in what order? | before M59 | Inline values, services under the debugger, runtime-async debugging, XAML depth, more tools for agents, and no telemetry from the tools the IDE runs | decided 2026-11-13 by the maintainer: all six, as M59 (telemetry), M60 (the IDE's tools for agents, round 2), M61 (runtime-async debugging), M62 (inline values), M63 (compose and Aspire services under the debugger) and M64 (XAML depth); built in the order M59, M60, M61, then M62–M64 in any order. Each milestone's open questions are settled at its plan (skill `grill-me`) and recorded as new entries |
| D51 | M59's open questions: does a value in the user's environment win, does the terminal get the variables, and what happens on an Avalonia Accelerate tier that refuses the opt-out? | M59 | The user's value wins; the terminal is left alone; say so in the build output | decided 2026-11-13 at M59's plan, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask): the user's value wins; the terminal, the user's programs, tasks, external tools, agent mode's commands and external agents get nothing new; on Avalonia Accelerate's Community and Trial tiers the build output adds how to build ([ADR 0098](adr/0098-no-telemetry-from-the-tools-the-ide-runs.md)) |
| D52 | M60's open questions: how tools' edits are approved, Read or Action, the desktop app's approval, which Git operations, consent for agents outside the IDE, the headless mode | M60 | As actions; Read changes nothing and runs no workspace code; no separate approval (`desktop_app_input` is an Action under `ai.agent.ideActions`, `desktop_app_windows` and `desktop_app_controls` are Read); commit but never push; once per folder; the headless mode built in M60b: trusted folders only (any other exits with code 2), actions only under `allow`, plugin tools refused, dialogs cancelled, no per-folder question, and it ends with its standard input | decided 2026-11-13 at M60's plan, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask); confirmed 2026-11-14 by the maintainer, who also asked for the desktop app and the headless mode in 0.13, built in M60b ([ADR 0099](adr/0099-the-ides-tools-for-agents-round-2.md)) |
| D53 | How does the Codalus debugger support runtime-async code, and what is left to the runtime? | after M61's spike | Fix in the debugger what it can, with one mechanism for both kinds, and record the rest as limits reported upstream | decided 2026-11-13 after M61's spike, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask); on 2026-11-14 the maintainer asked for the async call stack for state machines before 0.13, built in M61b. Limits now: runtime async has no async call stack (upstream); a state machine's chain ends at `WhenAll`, `WhenAny` and `ContinueWith` (`TODO(issue)`) ([ADR 0100](adr/0100-debugging-runtime-async-code.md)) |
| D54 | M62's open questions: on by default, which values, how many lines, and following the selected frame? | M62 | On; locals, parameters and fields, auto-properties through their field, other properties on a click; the method up to the stop; yes | decided 2026-11-13 at M62's plan, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask): on by default with a per-language override; locals, parameters, fields and auto-properties, nothing that runs other code; the method's lines up to the stop, at most 100; the values follow the frame selected in the Call Stack ([ADR 0101](adr/0101-inline-values-while-debugging.md)) |
| D55 | M63's open questions: where the compose override lives, fast mode by default, how profiling reaches a container, Aspire's seven-project limit | M63 | `.codalus/state/<solution>/`, shown read-only; yes; the diagnostics port's socket through a mount; it goes | decided 2026-11-13 at M63's plan, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask) ([ADR 0102](adr/0102-services-under-the-debugger.md)); confirmed by the maintainer on 2026-11-14, who pulled profiling in containers into 0.13: built in M63b through the shared diagnostics socket (the runtime connects to the IDE's listener, `connect,nosuspend`; attached, not from a service's start; Docker Desktop can't share the socket) |
| D56 | M64's open questions: how XAML Hot Reload replaces live content, what it keeps and refuses, on save or as you type, MAUI and WinUI | M64 | The live agent's runtime loader into each live instance of the `x:Class` (WPF: System.Xaml); keep the data context and state, refuse what can't apply with a restart; on save; MAUI and WinUI out | decided 2026-11-13 at M64's plan, as recommended (the maintainer's goal of that day: M59–M64 built without stopping to ask) ([ADR 0103](adr/0103-xaml-depth.md)); confirmed by the maintainer on 2026-11-14, who also pulled XAML breakpoints, a setting to break at a failed binding and the Live Property Explorer's style explanation into 0.13 (M64b); binding values while stopped stay deferred; built in M64b (2026-11-14): the live agent breaks into the debugger, and the stop is shown at the XAML line |
| D57 | Is Codalus IDE ready for 1.0, and what gates the 1.0.0 release? | before 1.0 | Not yet; a hardening milestone (M65) with exit criteria | decided 2026-11-15, the maintainer's answers to that day's questions, as recommended unless noted: five nightlies in a row green on every OS, the cut from one of them (amended 2026-11-18: dry runs dispatched on demand, one after another once the rest of M65 is done, not scheduled nightlies); every open `docs/ci-flakes.md` entry fixed; every open bug at the cut fixed (enhancements excluded); one validation pass at the release candidate on Linux, Windows and the Mac, with M49's runtime check and M34's display scales by hand; the M34 gallery approved on three OSes and the display scales checked, M34h's items fixed or moved to 1.x (AI Chat's Native AOT publish fixed); macOS signing already set up, only verified; Windows signing (D19) not a gate, in 1.0.x (not the recommendation); 0.14.0 first, then `VERSION` 1.0.0 with a feature freeze (fixes, tests, docs); 1.x keeps settings, the command line and user data stable, a removal only in 2.0; netcoredbg kept in 1.0 and named the promise's one exception, removable in a 1.x minor after a deprecation (not the recommendation) |
| D58 | Editing in the Git diff (the maintainer's report: the comparison's current version should be editable, searchable and everything else the editor can do), the deferral left open by [D45](#decision-register) | 1.x | Any side whose text is a file of the working tree is a full editor on the file's own buffer | decided 2026-12-04, the maintainer's answers to ten questions (skill `grill-me`), as recommended unless noted: any side backed by a working-tree file is editable; the diff edits the file on its own (the tab's dot, Ctrl+S, the buffer and undo stack shared with any editor tab, as a split view); the rows re-align after a short pause; parity with the classic IDE's diff, which is a full editor on that side (the maintainer's own words), so completion, the lightbulb, refactorings, snippets, multi-caret, format on type/paste/save, go to definition and zoom, without the breakpoint, bookmark, test and coverage margins, the nested change peek, sticky scroll or a second minimap; Summary stays and a run opens by click or fold arrow; the inline view draws removed lines as non-text rows; one merged context menu; Find acts on the focused pane; closing asks to save only when no other view of the file is left. Built in 1.x ([ADR 0008](adr/0008-git.md#amendment-2026-12-04-editing-in-the-diff)) |

## Change log

- 2026-10-08: first draft, written during M1.
- 2026-10-08: M1 reached its checkpoint (shell, plugin host v0, Welcome plugin, budgets and regression gates).
- 2026-10-09: Visual Basic and F# moved after everything else, into a new Phase 9 (now M24 and M25). The former M14–M25 are renumbered M12–M23.
- 2026-10-09: checked against the classic IDE (2026) and added the [parity matrix](#classic-ide-parity-matrix).
  - **New milestones:** M26 (build and project-system depth), M27 (data and EF Core tooling) and M28 (AI assistance, gated by D7).
  - **New track:** release, updates and the command line.
  - **New decisions:** D15 and D16.
  - **Additions to existing milestones:** Create Unit Tests and TRX (M8), local tools (M9), resx code generation (M11), about thirty editor and navigation features (M12), clone, publish and difftool integration (M13), PerfTips, QuickWatch, Make Object ID, Parallel Watch, symbol settings and JIT debugging (M14), scaffolding (M15), `.dcproj` (M17), the profiler hub plus the async, contention, exceptions and file I/O tools (M18), Live Visual Tree (M19), remote test environments (M21), IDE components and plugin performance (M22), Fonts and Colors and menu customization (M23).
- 2026-10-09: M8 built and at its checkpoint, as M8a (Test Explorer, ADR 0010) and M8b (coverage, ADR 0011). The status table now also records M1–M7 as done. The proposed plugin API gained test controllers, `IWorkspace`, `IBuild` and `IDebug` (API 0.2.1). No decisions in the register changed.
- 2026-10-09: M9 built and at its checkpoint, as M9a (NuGet package management, ADR 0012) and M9b (project properties and solution management, ADR 0013). The NuGet manager is a built-in shell document because D2 (rich plugin UI) is still open. The proposed plugin API gained read-only package and property queries (API 0.2.2). Shared projects and workload management are deferred (`TODO(issue)` in the checkpoint).
- 2026-10-10: M10 built and at its checkpoint: the integrated terminal (our own VT engine, ConPTY and `posix_spawn` pseudo-terminals, shell integration, run in terminal; ADR 0014) and C# Interactive in a new supervised host, `codalus-replhost` (ADR 0015). The REPL host serves the input's completion itself instead of the language host. The proposed plugin API gained terminals (API 0.2.3). Deferred: screen-reader announcements, the debugger's console redirect, real-program VT recordings and a newer ConPTY on Windows (`TODO(issue)` in the checkpoint).
- 2026-10-10: M11 built and at its checkpoint (ADR 0016): the language registry, TextMate grammars for about forty languages, language configurations (comments, auto-closing, folding, word completion), a generic LSP bridge with result normalization, and a new supervised `codalus-markuphost` for JSON (schemas), XML/MSBuild (evaluated values on hover), YAML and `.editorconfig`, plus a Markdown preview. Plugins can contribute languages, grammars and language servers without code (API 0.2.4). New budget scenario `markup-100k`. The XSD, `.resx` and YAML-completion work, and the remaining LSP features, are deferred (`TODO(issue)` in the checkpoint).
- 2026-10-10: M12a built and at its checkpoint (ADR 0017): document symbols (Document Outline, navigation bar, sticky scroll), Peek Definition, Go to Base, call and type hierarchy, Find All References with read/write classification and kept result sets, a Code Definition window, F1 help, inlay hints, end-of-line CodeLens, an inheritance margin, indentation guides, bracket pair colors, an overview ruler, and library sources from embedded PDB sources or Source Link before decompiling. The standard LSP requests give plugin language servers the same UI. Deferred: Solution Explorer members, Class View and the Object Browser, symbol servers (`TODO(issue)` in the checkpoint).
- 2026-10-10: added M29 (Classic IDE look and feel: themes, title bar and search, the standard toolbar, document well, tool window captions, the classic IDE's keyboard scheme as the default, an Options tree), at the maintainer's request. It goes after M12b and before M13.
- 2026-10-10: M12b built and at its checkpoint (ADR 0018): snippets (VS Code's format, the classic IDE's imported, plugin contributions, API 0.2.5), editing commands (duplicate and move lines, Expand Selection over `textDocument/selectionRange`, doc comment templates, a clipboard ring, Paste JSON as Classes, per-editor zoom), Code Cleanup and format on save, refactorings with options through a generic `codalus/codeActionOptions` dialog, suppression and severity configuration, AutoRecover and local history, bookmarks, the Task List, Code Metrics, a Syntax Visualizer, Compare Files, Close All to the Right and an image viewer. Deferred: the Snippets Manager, the remaining dialog refactorings, the EditorConfig UI, Error List grouping, spell checking (D9), pinned and vertical tabs, the hex viewer and analyzer templates (`TODO(issue)` in the checkpoint).
- 2026-10-10: M29 built and at its checkpoint (ADR 0019): the menu, a search box (Ctrl+Q) and the solution's name in the title row (the window's title bar on Windows), a standard toolbar (configuration, platform, startup project, Start; the debug commands while debugging), Blue, Light and Dark themes with Dock's tabs and captions mapped onto them, a status bar colored by state, the classic keyboard scheme by default with VS Code's as an option, the Solution Explorer on the right with a toolbar and search, an Options tree, and 9 pt UI text. Deferred: Blue's dark inactive tabs, pinned and colored tabs, inactive caption colors, file-type icons, customizable toolbars (M23) (`TODO(issue)` in the checkpoint).
- 2026-10-10: M13a built and at its checkpoint (ADR 0020): a paged history graph with filters, file and line history, revision comparisons, a 3-way merge editor working from git's conflict markers, continue/skip/abort for merges, rebases, cherry-picks and reverts, interactive rebase without an editor, stash, cherry-pick, revert, reset, tags, remotes, per-line staging, clone, init, Add to .gitignore, commit templates, submodule updates, and `codalus merge`/`--wait` as git's merge tool and editor. M13b (hosting integration, askpass, worktrees, LFS) follows.
- 2026-10-10: M14a built and at its checkpoint (ADR 0021): exception settings per type (conditions on netcoredbg's `all` filter), an exception helper with the inner-exception chain, Run to Cursor, Force Run to Cursor and Run to Click, function, temporary and dependent breakpoints, breakpoint labels, search, import and export, QuickWatch, editing values in Watch, QuickWatch and data tips (`setExpression`), data tips as trees, Text, JSON, XML and HTML visualizers, PerfTips, the Threads and Modules windows, and Reattach to Process. M14 is split into M14a, M14b (companion host, dumps) and M14c (remote and special sessions).
- 2026-10-10: M15a built and at its checkpoint (ADR 0022): an Endpoints Explorer from Roslyn (minimal APIs with `MapGroup` prefixes, controller attribute and conventional routes) with Generate Request, `.http` files (grammar, send glyphs, file, environment and request variables, dynamic variables, `< file` bodies) run in the shell with an HTTP Response window and history, an ASP.NET Core environment selector for Run and Debug, the HTTPS development certificate (check, trust, an offer before the first https run), and user secrets. Hot Reload (M15b) will use `dotnet watch` instead of Roslyn's unpublished hot-reload API.
- 2026-10-10: M15b built and at its checkpoint (ADR 0022): Start with Hot Reload runs the startup project under `dotnet watch` with the plan Run would use, Apply Code Changes (`Alt+F10`), a status bar item that follows the watch's output, a notification on rude edits, and a setting for Hot Reload on `Ctrl+F5`. Not while debugging (netcoredbg can't apply updates).
- 2026-10-10: M16a built and at its checkpoint (ADR 0023): `.razor` and `.cshtml` files served by the C# host through the Razor source generator. C# features (completion, hover, signature help, definition, references, highlights, diagnostics) are mapped through the generator's `#line` mappings; markup gets component, parameter and directive completion, plus hover and definition on components. Locations in Razor-generated code move to the Razor file. A Blazor fixture, run and Hot Reload. M15c (scaffolding, service references) is deferred until after M16; it has no dependents among M16's parts.
- 2026-10-10: M16b built and at its checkpoint (ADR 0024, settling D3): a pinned Node.js 24.21.0 downloaded on demand from nodejs.org and verified by SHA-256, VS Code's HTML and CSS servers and `typescript-language-server` with TypeScript 5.9.3 installed with `npm ci` from a shipped lockfile, registered as LSP language services, offered on the first web file (setting `web.languageServers`). Also fixed: file URIs with an escaped drive colon from such servers now reach Windows files.
- 2026-10-10: at the maintainer's request:
  - **New phase 4, platform and release, placed next (after M16b, before M16c):**
    - M30: .NET 11, and Codalus following every new .NET release
    - M31: an automated release cycle, with `develop` publishing nightlies, `master` publishing stable releases, the version in a `VERSION` file, and setup installers on GitHub releases
    - M32: self-update
    - M33: proof that .NET Core 2.0 to .NET 10 projects work
  - **New phase 10:** UI polish (M34), the last milestone before Visual Basic and F#.
  - **Renumbering:**
    - Visual Basic and F# are renumbered from M24 and M25 to M35 and M36. They stay the last two milestones from now on, and M24 and M25 are retired.
    - The old phases 4–8 became phases 5–9, and phase 9 (Visual Basic and F#) became phase 11.
  - **Decisions:** D16 decided; D17–D25 added and decided.
  - **Definition of done:** it now includes a screenshot review of each milestone's own panels.
  - **Older documents:** ADR 0010 and the M9b checkpoint still say M25 and M24/M25 for F# and VB.
- 2026-10-10: every open decision closed, at the maintainer's request.
  - **Decided by the maintainer:**
    - D2: declarative plugin views first, webviews after 1.0
    - D5: plugins distributed as NuGet packages
    - D6: MAUI is a go, for Android, iOS and Mac Catalyst
    - D7: AI assistance, opt-in, with any provider
    - D8: GitHub, Azure DevOps and GitLab built in
    - D9: en-US spell-check dictionary bundled
    - D10: FsAutoComplete
    - D11: hosted Weblate
    - D13: the phase order
    - D14: 0.x until the maintainer says otherwise
    - D15: four database engines
  - **Closed as recommended, without a separate question:** D1 (URIs are done; the VFS comes with M21), D4 (as built, ADR 0004), D12, and native Wayland.
  - **New and decided:** D26 (Windows 10 22H2 and 11), D27 (Linux ARM64 added; no Windows ARM64 or Intel Mac builds), D28 (the proposed budgets approved; Rider dropped as a reference), D29 (go public after M32), D30 (candidates reviewed after the last milestone).
  - **MAUI (M20)** moves to a new phase 10 (Mobile), after M28 and before M34. Polish and VB/F# become phases 11 and 12.
  - **Elsewhere:** ADR 0002 is amended to match D28, and `benchmarks/budgets.json` labels the M8–M11 budgets as approved and budget 4 as final.
- 2026-10-10: M30a built and at its checkpoint, on the .NET 11 SDK's first release candidate (ADR 0025):
  - **Hosts:** they roll forward. The build host uses the SDK that `dotnet` resolves for the solution's folder, `global.json` included, and runs on the .NET 11 runtime for the .NET 11 SDK.
  - **.NET 11 projects:** they open, build, run, debug, test (VSTest and MTP, with coverage) and Hot Reload. Razor uses the .NET 10 SDK's generator until the language host's Roslyn catches up.
  - **The rest:** New Project's framework choice; `net11.0` and C# 15 in the lists; each SDK's support status in the .NET SDKs panel; `samples/Net11`; the checklist `docs/release/dotnet-upgrade.md`.
  - **M30b** (Codalus on .NET 11, Roslyn 5.11) waits for .NET 11 GA in November 2026.
- 2026-10-10: the maintainer moved M16c (Blazor WebAssembly, browser debugging) ahead of M31–M33, so it comes next.
- 2026-10-10: D26 changed to Windows 11 only. .NET 10 supports Windows 10 only in its LTSC and IoT editions. The macOS app bundle now requires macOS 15 (`Info.plist`), which matches .NET's supported macOS versions. The winget manifest requires Windows 11 (build 22000).
- 2026-10-10: M16c built and at its checkpoint (ADR 0026): Blazor WebAssembly debugging in Chrome, Edge or Chromium through vscode-js-debug 1.140.0 (on the M16b Node.js) and the dev server's debugging proxy, with JavaScript breakpoints in the same session; Hot Reload for WebAssembly with the page open; `samples/BlazorWasm`. M16d (compound sessions, scoped CSS, npm scripts, HTML and CSS inside Razor) is next. M31 follows.
- 2026-10-10: M16d built and at its checkpoint (ADR 0027), which completes M16:
  - **Debugging:** a Blazor Web App's server and page in one session (netcoredbg and vscode-js-debug behind one composite adapter), ASP.NET Core pages' scripts (`debug.javaScript`), and Debug a Web Page.
  - **Razor and CSS:** HTML and CSS inside Razor files from the HTML server, through the file's HTML; scoped CSS completion.
  - **npm:** the Task Runner Explorer (scripts in terminals, restore, `-vs-binding` bindings).
  - **Linting and formatting:** ESLint as a linter service with pull diagnostics; Prettier for Format Document.
  - **Fixtures:** `samples/BlazorHosted`, `samples/WebScripts` and `samples/WebLint`.
  - **Next:** M31 (the release cycle), which publishes, so the maintainer confirms it first.
- 2026-10-11: the maintainer's goal: complete every milestone, each validated in every environment (Windows here, WSL and the Mac), with one hosted 3-OS matrix at the end. They approved the GitHub-side steps of M31 (`develop` as the default branch, private releases, signing keys as secrets) and allowed parallel milestones on branches in worktrees; M33 and M13b are built that way, beside M31 and M32.
- 2026-10-11: M31 built and at its checkpoint (ADR 0028): `develop` is the default branch; `VERSION` and `eng/Codalus.Release`; Velopack installers (Setup.exe, .pkg, AppImage) with the zip, the `.app` zip, the tar.gz, a `.deb` and a new `.rpm`; installer smoke tests that install, test and uninstall; `packages.yml`, `nightly.yml`, `release.yml` and `linux-repos.yml` (signed apt and dnf repositories). The published releases, Linux ARM64 and Pages wait (D20 and the hosted batch at the end).
- 2026-10-11: M14b built and at its checkpoint (ADR 0032): the debug companion host (`codalus-debughost`: debugger attributes from metadata, dumps through ClrMD, Create Dump through the diagnostics IPC), `[DebuggerDisplay]` and `[DebuggerBrowsable(Never)]` applied through evaluation, grid and image visualizers, the proposed visualizer plugin API (0.2.7, `onDebug`) with a sample Dictionary visualizer, pinned data tips with comments, Parallel Stacks, Parallel Watch, the Processes window and the Debug Location toolbar, breakpoint filters, exception conditions by module, step over properties and operators. Gaps: type proxies, Make Object ID, return values, thread freezing, symbol servers, cross-OS dumps, and Detach All for launched programs.
- 2026-10-11: M32 built and at its checkpoint (ADR 0029): self-update through Velopack from GitHub releases, the feeds signed with ECDSA P-256 (.NET 10 has no Ed25519), the update policy in the workbench (`UpdateService`), `update.mode` and `update.channel`, Restart to update, What's New, and an end-to-end update test (`eng/test-update.sh`).
- 2026-10-11: M13b built and at its checkpoint (ADR 0031), which completes M13:
  - **Credential store:** `Codalus.Platform` stores secrets in Windows Credential Manager, the macOS Keychain or the Secret Service (libsecret); never in a file.
  - **Hosting:** built-in GitHub, Azure DevOps and GitLab plugins on a proposed hosting API (plugin API 0.2.6), inactive until sign-in (device flow or a personal access token): pull requests (list, details, check out, create), review comments in the editor, CI status, work items and `#` completion, publishing.
  - **Git:** an askpass prompt behind the user's credential helper, worktrees, Git LFS awareness (pointer files, locks), solutions spanning several repositories.
  - **Open:** the project's OAuth apps (client ids) are to be registered; until then device sign-in needs a client id in settings, and a personal access token works.
- 2026-10-11: M26 split into M26a (project system) and M26b (build depth). M26a built and at its checkpoint (ADR 0033): the Properties window (F4) with Build Action, Copy to Output Directory, Custom Tool and every item metadata, written as the classic IDE writes them under globbing (`items/*` in the build host, which evaluates each edit in memory); Show All Files with Include and Exclude From Project; Add Existing Item and links; moves between projects that carry a file's items; Add New Item (a built-in set and `dotnet new`'s item templates); Export Template and the template manager; folder mode (Open Folder, an in-memory solution of the loaded projects, `.codalus/tasks.json` and `launch.json`); External Tools with macros. Plugin API 0.2.8: `contributes.propertyProviders` and `contributes.externalToolMacros`.
- 2026-10-11: M26b built and at its checkpoint (ADR 0034, 0035): build options with every build (verbosity, a log file, parallel projects, binary logs, code analysis on build) from settings, and what F5 does before running; the fast up-to-date check, which records each project's inputs and outputs after a build and skips MSBuild when none changed (verified against real MSBuild runs); Batch Build; Build Timings with the critical path and the slowest targets and tasks; a binary log viewer on MSBuild.StructuredLogger in the build host; the Build Events page (PreBuild/PostBuild targets); custom tools: the ResX generators, T4 templates in a new supervised host (`codalus-t4host`, Mono.TextTemplating) and plugins' generators (`contributes.customTools`, plugin API 0.2.8), run on demand and on save; the `t4` language.
- 2026-10-11: M27a built and at its checkpoint (ADR 0036): EF Core through the user's own `dotnet ef`, run by the build host in trusted solutions (`ef/*`), and a model agent (`codalus-efagent`) on the app's runtime for the model view. The Entity Framework window lists the DbContexts (found by Roslyn with their provider and connection name, `codalus/ef/contexts`) and their migrations on a chosen connection (the app's configuration, `appsettings*.json` or user secrets); Update Database and reverts show their SQL before applying it; Add and Remove Migration, scripts (idempotent, without transactions), bundles, compiled models, reverse engineering (`dbcontext scaffold`) and installing dotnet-ef as a local tool. `samples/Data`. M27b (the database explorer, the query editor, the SQL language service, `.sqlproj`) follows.
- 2026-10-11: M15c built and at its checkpoint (ADR 0041), which completes M15: Add New Scaffolded Item (API, MVC, Razor Pages, Blazor, minimal API and Identity scaffolders; empty items from the SDK's item templates, the Entity Framework and Identity ones through the user's `dotnet-aspnet-codegenerator` in the build host, `scaffold/*`, trusted solutions only; a form generated from each scaffolder's parameters, models and contexts offered from DbContext discovery, Install for the tool and its packages), and service references (`serviceReferences/*`: `OpenApiReference` items with NSwag and `Protobuf` items with `Grpc.Tools`, from a file or a URL, with Refresh, Save and Remove; a `.proto` grammar). Fixture `samples/Scaffolding`; smoke step `web.scaffolding`.
- 2026-10-11: M33 built and at its checkpoint (ADR 0030, D23):
  - **Target frameworks:** `netcoreapp2.0` to `net10.0` and .NET Standard 2.0 and 2.1 open, build, run, debug, test (with coverage) and get each framework's default C# version in the editor, with the current SDK. Hot Reload from .NET 6, disabled with its reason before. The package manager marks the versions that don't support a project's frameworks.
  - **Older SDKs in `global.json`:** they open and build down to the .NET SDK 2.1.200; those before 6.0 build in the build host's own node, because their MSBuild can't start nodes for a host on .NET 10. Below the floor, or when the SDK isn't installed, the newest SDK stands in and the solution is told why.
  - **Operating systems:** programs start on the SDK's runtimes (`DOTNET_ROOT` for apphosts); on Apple silicon, .NET 5 and earlier run as x64 with the x64 netcoredbg (shipped in the macOS package); on Linux, .NET Core 2.x and 3.x get the system's ICU (`CLR_ICU_VERSION_OVERRIDE`), and the need of .NET Core 2.x to .NET 5 for OpenSSL 1.x is documented.
  - **Keeping it checked:** `samples/TargetFrameworks`, `eng/get-runtimes.sh`, the `Codalus.TargetFrameworks.Tests` suite (WSL and Mac validation, and the manual CI matrix), `eng/compat-containers.sh`, and the support table in the user guide.
- 2026-10-11: M14c built and at its checkpoint (ADR 0039 and 0040), which completes M14:
  - **Sessions:** multiple startup projects (a Startup Projects page, saved with the solution) debug as one compound session; console apps can be debugged in the integrated terminal, held by a startup hook until netcoredbg attaches, so they take input and Detach All leaves them running (the M14b gap).
  - **Remote:** attach over SSH, into Docker or Podman containers and into WSL through pipe transports, with netcoredbg copied to the target on first use and source paths mapped; the `WSL2` launch profile runs and debugs a project in a WSL distribution.
  - **Roslyn components:** the `DebugRoslynComponent` profile runs the SDK's compiler on the target project under the debugger.
  - **Just-In-Time:** opt-in crash dumps per user (no administrator rights), offered for opening in the dump view; a live system JIT debugger is a gap.
  - **Hot Reload while debugging:** researched; the runtime refuses `dotnet watch`'s updates under a debugger, and netcoredbg applies deltas only through its MI interpreter. A gap until a DAP request exists upstream.
  - **Found:** netcoredbg ended an apphost detached while stopped at a breakpoint (Windows); detaches are now prepared.
- 2026-10-11: M27b built and at its checkpoint (ADRs 0037 and 0038), which completes M27: a new supervised, lazy `codalus-datahost` with SQL Server (Microsoft.Data.SqlClient on managed networking: its native SNI is proprietary and excluded), PostgreSQL (Npgsql), MySQL/MariaDB (MySqlConnector) and SQLite (Microsoft.Data.Sqlite); the Database Explorer (your connections, passwords in the OS credential store, and the solution's from appsettings, user secrets and Aspire AppHosts), table data (paged, edited, committed in one transaction, CSV/JSON export and import), the query editor (Query Results with grids, messages, time, cancel, history, estimated and actual plans as trees), the SQL language server (`codalus-datahost --lsp`: schema completion and hover, T-SQL diagnostics and formatting through ScriptDom), and SDK-style `.sqlproj` load and build. D15: DacFx's licence is proprietary, so schema compare and publish are a gap; SQL Tools Service wasn't integrated (a 100 MB download per platform and its own connection protocol; `TODO(issue)`).
- 2026-10-11: M17 split into M17a (containers), M17b (Aspire) and M17c (publishing). M17a built and at its checkpoint (ADR 0042):
  - **Engine:** the user's `docker` or `podman` CLI (`containers.tool`), one process per operation, never the Engine API.
  - **Run and debug:** the "Container (Dockerfile)" launch profile; fast mode runs the build output on the Dockerfile's `base` stage, and F5 launches the app under netcoredbg copied into the container.
  - **Add Docker Support:** the .NET templates' Dockerfile, `.dockerignore` and profile.
  - **Compose:** up, down and debug a service; `.dcproj` loads from its XML and is left out of builds and restores; compose files get the Compose Specification's schema.
  - **The Containers window:** containers and images, logs, environment, ports, labels, files, a terminal in the container, attach.
- 2026-10-11: M17b built and at its checkpoint (ADR 0043): an Aspire AppHost (`IsAspireHost`) runs (Ctrl+F5) and debugs (F5) with Codalus IDE as its IDE: our IDE execution protocol server starts each project resource as a program of ours, in the AppHost's compound debug session when debugging; the Aspire window reads the AppHost's resource service with our own gRPC client (no Grpc.Net.Client in the Native AOT shell): resources, state, endpoints, console output, start, stop and restart; the dashboard opens signed in. D12 checked: DCP is the user's (Microsoft's EULA), never ours.
- 2026-10-11: M17c built and at its checkpoint (ADR 0042), which completes M17: publish profiles (`.pubxml`) and the Publish page (folder or container image; configuration, framework, runtime, self-contained, single-file, trimmed, ReadyToRun, Native AOT), published by the build host's `Publish` and `Publish;PublishContainer` targets with the profile, so trim and AOT warnings reach the Error List.
- 2026-10-11: M18 split into M18a and M18b. M18a built and at its checkpoint (ADRs 0044 and 0045): a new supervised, lazy `codalus-diaghost` (Microsoft.Diagnostics.NETCore.Client for EventPipe sessions, TraceEvent for reading them, its proprietary native Windows binaries excluded); the Performance Profiler (Alt+F2: CPU Usage and .NET Counters on the startup project, launched held before `Main`, or a running process; sessions in `.codalus/profiler/`); reports with a call tree, bottom-up, functions with caller/callee, a flame graph control, time-range and thread filters, and hot lines in the editor gutter, all computed in the host and sent a page at a time; the Diagnostic Tools window (CPU, GC heap, working set, GC and exception events, the runtime's counters) following runs and debug sessions; the .NET Counters window (EventCounters and meters, CSV and JSON export); fixtures in `samples/Diagnostics`.
- 2026-10-12: the maintainer pulled part of M34 forward as M34a (the UX pass), ahead of the remaining milestones, from their report on the Windows app. Built and at its checkpoint ([m34a](checkpoints/m34a.md)):
  - **Icons (D24):** Fluent UI System Icons 1.1.344 (MIT, checked again), 125 SVGs compiled into geometries at build time by an MSBuild inline task, so nothing parses SVG at runtime; menus, context menus and the standard toolbar show them, colored by command family (run, stop, save, open, build, Git, tests, navigation) from `Shell.Icon.*` tokens, monochrome in High Contrast. Material Icon Theme's file-type icons stay with M34.
  - **Menus:** every top-level menu and the big context menus are trees like a classic IDE's (Edit → Go To ▸, Find and Replace ▸, IntelliSense ▸, Refactor ▸, Advanced ▸, Outlining ▸, Multiple Carets ▸, Bookmarks ▸; Git, Project, Build, Debug, Test, Analyze and Tools likewise; the Solution Explorer's Add ▸, Git ▸, Entity Framework ▸), declared in one place (`BuiltIns.Menus.cs`); Edit gained Undo, Redo, Cut, Copy, Paste and Select All; compact rows; tooltips with the command's full name and shortcut; plugins may contribute to the submenus.
  - **Output:** Output, the Debug Console, C# Interactive and the container and Aspire logs follow new output while the user is at the end (`FollowTail`), and never scroll sideways.
  - **Editor:** the minimap stays docked at the editor's right edge; the editor's key bindings (Ctrl+Space, F12…) now match a focused editor (the window ignored the text area's handled focus event); completion keys and OS-reserved shortcuts per OS (`docs/user-guide/keyboard.md`).
  - **Follow-up (same day):** Material Icon Theme 5.39.0 (MIT) file, folder and project icons in the Solution Explorer, tabs, Go To and search; a flat navigation bar with colored symbol icons; themed outlining markers; the Mac's findings (⌥⎋ shown for completion on macOS, Edit's ⌘ key equivalents in the global menu, completion selecting the best match).
- 2026-10-12: M34b (performance pass) pulled forward by the maintainer, beside M34a, and at its checkpoint ([m34b](checkpoints/m34b.md)). A 96-project web solution took about two minutes on "Loading C# projects…", with 78 false errors from its open files compiled in Miscellaneous Files meanwhile. Now: design-time build results go to the language host in batches and an update costs about a second (it was quadratic), documents whose projects are still loading get syntax diagnostics only, the background pass waits for loading and then compiles in parallel, dependencies and open documents first, design-time builds use worker nodes and a cache in `obj/codalus.designtime.json` keyed by their inputs, and restore on open runs only when packages may have changed. On that solution the first real diagnostics of the open files came after 35–38 s instead of 89–109 s (warm), and on `Solution50` the language service is ready in 6.7 s warm and 9.0 s cold instead of 19 s. New budgets for the cold and warm open.
- 2026-10-13: M34c (performance pass, round 2) at its checkpoint ([m34c](checkpoints/m34c.md), ADR 0049). The language host keeps each project's diagnostics and reference assembly between sessions under a key of its inputs, so a warm open of the 96-project web solution compiles nothing and is ready in about 7 s (53–58 s before); the open documents compile against unchanged projects' assemblies (first diagnostics after about 12 s, 35–38 s before); the three CS4014 errors were the workspace's compilation references, not the compiler's version, and are left out where the build doesn't report them.
- 2026-10-13: M34d (UI polish, round 2) at its checkpoint ([m34d](checkpoints/m34d.md)). Spacing, size and type tokens next to the colors, applied through classes; document tabs and captions in every state (the selected tab of a pane without the focus readable in Light and High Contrast, Blue's dark inactive tabs, pinned tabs, the preview tab on the right, tabs colored by project, inactive captions); High Contrast's black menus, drop-downs, buttons and combo boxes; tool window toolbars that overflow into a menu instead of wrapping (`ToolbarPanel`), and tables that scroll sideways in narrow panes; the gallery in the smoke test (every tool window, the main documents and the window, empty, with data and in an error state, in four themes); `PolishTests` for WCAG AA contrast of every token pair and text cut off at 280 px; the UI guide, [`ui-guidelines.md`](ui-guidelines.md).
- 2026-10-13: a proposed phase, [Windows desktop](#proposed-phase-windows-desktop) (M40–M44), from the maintainer's question on supporting the Windows-specific technologies left out of scope: WinForms and WPF projects, WPF XAML and a previewer (M40), a Windows Forms designer (M41), WCF (M42), .NET Framework (M43), and MAUI's Windows target with WinUI 3 (M44). Editing and builds work on every OS; running, debugging and design surfaces need Windows, which the other OSes reach through a Windows machine as a remote target (M21b). Mono and Wine are fallbacks only. Unscheduled: D31 (open) decides the scope change, except for M42, which is cross-platform. The numbers are the next free ones, as for M37–M39.
- 2026-10-14: change-log catch-up from the repository review (entries not recorded at the time; the checkpoints are the detailed record):
  - **Going public:** the repository went public on 2026-10-11 (D29), which switched the releases on (D20).
  - **Built:** M18b (2026-10-12), M19a (2026-10-12), M19b (2026-10-13), M21a (2026-10-12), M21b (2026-10-13), M22a–M22d (2026-10-13), M23a–M23c (2026-10-13), M31b (2026-10-13), M34e (2026-10-13), M37 and M38 (added and built 2026-10-13), and M39, the rename to Codalus IDE (2026-10-13, ADR 0056). Each has its checkpoint in `docs/checkpoints/`, except M39.
  - **Releases:** 0.1.0 (2026-10-13), 0.2.0 (2026-10-14, the first under the new name) and the hotfix 0.2.1 (2026-10-14); `VERSION` is 0.3.0 on `develop`.
  - **Workflows:** `nightly.yml` was folded into `release.yml` (2026-10-13); on 2026-10-14 `ci.yml`, `release.yml`, `packages.yml` and `benchmarks.yml` became the one `pipeline.yml` (CI, then the branch's release, atomic) with the older-.NET matrix in `compat.yml`, and `linux-repos.yml` became `pages.yml`. Every push to `develop` that passed was a nightly, with no schedule (D20 superseded), until 2026-11-14: since then a schedule publishes one a night, and a push to `develop` starts no run.
  - **Review:** the status table uses one form ("done (… at checkpoint)"); a [Deferred work](#deferred-work) table collects the `TODO(issue)` items whose milestone closed without them.
- 2026-10-15: M28a (AI assistance, part one) at its checkpoint ([m28a](checkpoints/m28a.md), ADR 0062). M28 is split in three: M28a the provider API, the data boundary and chat; M28b inline completions, next-edit suggestions and the AI actions on existing surfaces; M28c agent mode and MCP, with its own ADR on the agent's safety model. Built: `LanguageModels` as a proposed plugin API with streamed replies and tool calls; the built-in `codalus.openai` (OpenAI-compatible endpoints and Ollama) and `codalus.anthropic` plugins, activated only when chosen, with keys in the OS credential store; `AiService`, the one gate every request goes through (off by default, a workspace's settings can only turn it off, `.gitignore`, `.codalusignore`, `ai.exclude` and secret file names exclude files, secrets in text are redacted, every request logged without its content); AI Chat with the context chips, streamed Markdown answers and Apply through the refactoring preview; the `ai.chat` smoke step. Validated on Linux; Windows and the Mac remain to be checked.
- 2026-10-15: M28b at its checkpoint ([m28b](checkpoints/m28b.md)): inline suggestions (ghost text at the caret, every line of it; Tab, Ctrl+Right, Esc; `ai.completions.enabled`) and next edit suggestions (`ai.nextEdit.enabled`), each off by default and through the same boundary; AI actions on existing surfaces, each on request: commit messages, pull request descriptions, Ask AI in the exception helper, Ask AI Why It Fails in the Test Explorer, Fix with AI and Generate Tests with AI in the editor, Summarize with AI on a CPU report. Validated on Linux.
- 2026-10-15: M28c at its checkpoint ([m28c](checkpoints/m28c.md), ADR 0063), so M28 is done: agent mode in AI Chat (reading tools confined to the workspace and the boundary, edits through the preview, commands and MCP tools after an approval with Reject as the default, trusted folders only, `ai.agent.maxSteps`), the MCP client (`ai.mcp.servers`, user settings only, stdio) and the MCP server (`codalus mcp`, relaying over a current-user pipe opened only with `ai.mcpServer.enabled`). Validated on Linux; Windows and the Mac remain to be checked for M28a–c. Next by D13: M20 (.NET MAUI).
- 2026-10-15: M20a at its checkpoint ([m20a](checkpoints/m20a.md), ADR 0064). It covers devices, emulators and simulators (adb, the emulator, `simctl`, `devicectl`; signing identities and provisioning profiles), the toolbar's device picker and the Devices window, and runs through `dotnet build -t:Run`. The workloads (`dotnet workload restore` in the terminal) and the Android SDK (the workload's `InstallAndroidDependencies`, after showing that it accepts the license) are installed with consent, and both show in Check Environment. MAUI XAML is served by the C# host (bindable and attached properties, `[ContentProperty]`, XAML 2009 `x:`, compiled bindings), `.xaml` is the `xaml` language, and the New Project dialog lists the MAUI templates. Validated on Linux, including a real Android build of `samples/Maui/TodoApp` with the workload and SDK installed. Emulators need KVM, which this machine lacks, so iOS, Mac Catalyst and running on an emulator remain to be checked on the Mac and on Windows. Research for M20b found that Mono stays the default runtime on mobile in .NET 10 but not in .NET 11 (CoreCLR, with no open debugger yet), so the Mono adapter covers .NET 8–10 and apps that opt back into Mono.
- 2026-10-15: M20b at its checkpoint ([m20b](checkpoints/m20b.md), ADR 0065), so M20 is done. It adds the Mono debugger adapter: `codalus-debughost --mono-dap` speaks DAP with our own contracts, and Mono's soft debugger protocol through Mono.Debugger.Soft, vendored from mono/debugger-libs (MIT) and built without Cecil. Its sessions offer breakpoints bound on type load, stepping with Just My Code, stacks, locals, fields and properties, member-path evaluation and exceptions. F5 on Android adds the SDK's own `AndroidAttachDebugger` properties, and the adapter connects through adb's forward. On iOS simulators and Mac Catalyst it listens. It is tested against .NET 8's desktop Mono runtime with no device. Next by D13: M34 (the final polish pass).
- 2026-10-15: M34f, M34's final pass, at its checkpoint ([m34f](checkpoints/m34f.md)). The checklist now covers the documents that work as dialogs (at 640 px) and the in-window dialog's forms (at 440 px). Accessible names are checked in every tool window, document and dialog. The Keyboard Shortcuts and Add New Item layouts cut text and are fixed, and the dialogs are in the gallery. M34 itself waits for the maintainer's approval of the gallery on three OSes and a check at display scales (D25). Next by D13: M35 (Visual Basic).
- 2026-10-15: M35 (Visual Basic) at its checkpoint ([m35](checkpoints/m35.md), ADR 0066). The C# host serves VB in the same workspace as C# with Roslyn's VB Workspaces and Features, so mixed solutions navigate, find references and rename across both. Pretty listing (Enter adds `End If`, `Next`, `End Sub`…, fixes keyword casing; `>` closes XML literals) is ours, as on-type formatting. VB snippets, item templates and property pages (`Option Strict`, `Explicit`, `Infer`, `Compare`); New Project lists every language's templates and asks the language. VB tests are found from source; debugging a VB program is tested on netcoredbg, whose expressions are C# (documented). Validated on Linux; Windows and the Mac remain to be checked. Next by D13: M36 (F#).
- 2026-10-15: M36a (F#, part one) at its checkpoint ([m36a](checkpoints/m36a.md), ADR 0067). FsAutoComplete 0.85.3 and Fantomas 7.0.3 are installed on demand with the user's `dotnet tool install --tool-path` into the cache folder. FsAutoComplete runs only in trusted folders (it loads projects with MSBuild itself) and starts again for each solution. Its settings go out as an `FSharp` section. Bridge changes for any server: hover `command:` links removed, F# token types aliased, lens arguments, per-language test candidate failures. The compile order: the build host's `items/move`, F# includes inserted in order, Solution Explorer in compile order with `.fsi` nested, Move Up/Down and Add Above/Below; F# item templates and property pages. M36 is split: M36b covers F# Interactive, scripts, Expecto, type providers and analyzers. Validated on Linux.
- 2026-10-15: M36b at its checkpoint ([m36b](checkpoints/m36b.md), ADR 0068), so M36 is done, and with it every milestone through M39 on the roadmap. F# Interactive is `dotnet fsi --readline-` in a terminal of the integrated terminal: Send to F# Interactive (`Ctrl+E, Ctrl+E` in F# files) with line directives, Send Line (`Alt+'`), Send File, Send References (builds, then `#r`), Reset, Run Script. Scripts, type providers and F# analyzers (`fsharp.analyzers`) come from FsAutoComplete, in trusted folders. Expecto runs through YoloDev.Expecto.TestSdk in the Test Explorer, and debugging F# is tested on netcoredbg (C# expressions, documented). Validated on Linux; Windows and the Mac remain to be checked for M28, M20, M34f, M35 and M36. What remains is maintainer decisions (D31 and the Windows desktop phase M40–M44, D25's gallery approval for M34, translations' hosting) and the [deferred work](#deferred-work).
- 2026-10-15: deferred work, the release track's command line: `codalus file[:line[:column]]` opens a file in the running window (solutions and folders still open a new one), `--new-window` opens it in a new window, `--list-plugins [--show-versions]` prints the installed plugins, and `--install-plugin <id[@version]|file.nupkg>` installs one without a window, with the Plugin Gallery's sources and signature rules (`PluginCommandLine`). Tested by `CommandLineTests` against the mock NuGet feed; documented in the getting started guide.
- 2026-10-15: deferred work, transitive packages: the build host reports each restored package's dependencies from `project.assets.json` (`ProjectInfo.Packages`), and the Dependencies node nests them under each package (cycles skipped, at most 2,000 nodes a project). Tested by `TransitivePackageTests` and on samples/FSharp's restored Expecto project.
- 2026-10-15: deferred work, renamed and deleted files in workspace edits: `WorkspaceEdit.ResourceOperations` (rename, delete) from the C# host's renamed and removed documents (Rename File to Match Type) and from other servers' LSP file operations (now declared in the client's capabilities; a created file becomes an empty new file's edit), applied after the text edits through the build host, an open file saved and reopened. Tested by `Rename_file_to_match_its_type_is_a_rename_of_the_file` and `WorkspaceEditTests`.
- 2026-10-15: deferred work, the Ctrl+Tab switcher: holding Ctrl, each Tab moves through the open documents in most-recently-used order and releasing Ctrl switches (`DocumentSwitcherViewModel`, Esc stays, arrows and a click work); Next/Previous Document keep the tab order on `Ctrl+Alt+PageDown`/`PageUp`. Tested by `DocumentSwitcherTests`.
- 2026-10-15: deferred work, Edit → Paste Special → Paste XML as Classes (`XmlClassGenerator`): classes for `XmlSerializer`, with attributes, repeated elements as lists, mixed text as `[XmlText]`, namespaces, and values typed from every occurrence.
- 2026-10-15: deferred work, the hex viewer (`HexDocument`, `HexViewerView`): binary files (NUL bytes and no byte order mark in their first 8 KB) open in it, any file through Open With Hex Viewer, Reopen With Text Editor goes back; read-only, reading only the visible rows; a selected byte's offset and value in its bar. Tested by `HexViewerTests`.
- 2026-10-15: deferred work, snippets: Tab visits fields by number (`$1`, `$2`…, then `$0`) rather than their place in the text (`SnippetSession`, ahead of AvaloniaEdit's handler), choice placeholders list their choices, and Tools → Code Snippets Manager (`Ctrl+K Ctrl+B`) lists every language's snippets with copy to yours, remove, open and import. Tested in `EditingDepthTests`.
- 2026-10-15: deferred work, Error List grouping and the analysis-scope picker: Group By (project, file, severity, code or source; headers collapse; `errorList.groupBy`) and Analysis Scope in the Error List's toolbar, with a new `currentProject` value of `languageServices.analysisScope` (the active document's project or the startup project, sent to the C# host as `analysisProject`; the background pass keeps each project's results by its own scope, so switching projects analyzes only the two involved again). Tested by `ErrorListGroupingTests` and `The_current_project_scope_runs_analyzers_in_that_projects_closed_files`.
- 2026-10-15: deferred work, per-language editor options: VS Code's `"[languageId]"` blocks (several ids as `"[csharp][vb]"`) in either settings file win over the general values for that language's documents (`SettingsService.ForLanguage`, `EditorOptions.For`), for the `editor.*` settings, Format on Save and Code Cleanup on Save; Configure Language-Specific Settings… adds a block and opens the file there; Import Settings from VS Code brings the blocks' settings over. Tested by `Language_blocks_win_over_general_values_for_their_languages`, `LanguageSettingsTests` and `VsCodeImportTests`.
- 2026-10-15: deferred work, paste with automatic usings: pasted C# and VB code gets the usings (Imports) it needs through Roslyn's Add Import fix in the new `codalus/pasteImports` request (`PasteImportsFeature`): a name with one candidate namespace, or one of the namespaces of the file it was copied from; one undoable edit, `editor.pasteAddsImports` to turn it off. Tested by `Pasted_code_gets_the_usings_it_needs` and `PasteImportsTests`.
- 2026-10-15: deferred work, CodeLens's Git history and test status (`LensDetails`, in `EditorInsights`): a member's last author and when, and its numbers of authors and changes, from `git blame` over its document symbol's lines (again on save, or every few seconds while edited); a test's last outcome and a test class's passing count; `editor.gitCodeLens` and `editor.testCodeLens`. Tested by `CodeLensDetailsTests` and in `TestExplorerTests`.
- 2026-10-15: deferred work, the toolbar's Hot Reload button: a split button that starts with Hot Reload or, while a program runs with it, applies code changes; its menu has Stop Running Programs, the `run.hotReload` switch (`run.toggleHotReloadOnStart`) and the settings (`run.hotReloadSettings`). The Devices window's duplicate entry in View → Other Windows is gone. Tested in `ChromeTests` and `WebTests`.
- 2026-10-15: deferred work, signing in to package sources: the build host's `packages/signIn` runs NuGet's credential providers interactively for one request, with a credential service of its own (NuGet sets its own only once), and keeps the repository that signed in; `packages/signInMessage` carries the providers' device codes to a notification with Copy Code and Open Browser. The package manager offers Sign In next to a feed that refused for want of one, and there is a command too. Tested by `PackageSignInTests`, against a feed that wants basic authentication and a fake credential-provider plugin (`tests/Codalus.NuGetCredentialProvider.Fake`), and by `PackageSignInShellTests`.
- 2026-10-15: deferred work, members under files in the Solution Explorer: C# and VB files expand into their types and members (`ExplorerNodeKind.Member`, from the language service's document symbols, namespaces left out), loaded on expand, read again after an edit; choosing one opens the file there; `solutionExplorer.showMembers`. Tested by `SolutionExplorerMembersTests`.
- 2026-10-15: deferred work, generated sources under each analyzer: Dependencies → Analyzers → an analyzer expands into the files its generators made in the project (`codalus/generatedDocuments`, `ExplorerNodeKind.GeneratedFile`), opened read-only like Go to Definition's. Tested in `SolutionExplorerMembersTests`.
- 2026-10-15: deferred work, Class View and the Object Browser: the C# host's `codalus/browse` (a project's namespaces, types and members a level at a time, or with references its assemblies down to theirs; search) and `codalus/browse/describe` (declaration, location, summary; `ObjectBrowserFeature`), shown by `SymbolBrowserViewModel` as the Class View tool window and the Object Browser document, with the selection's declaration and summary below and Enter going to it (library code read-only, from its PDB or decompiled). Tested by `Class_view_and_the_object_browser_walk_a_projects_symbols` and `SymbolBrowserTests`.
- 2026-10-15: deferred work, the `.resx` resource editor (`ResxEditorDocument`, on the workbench's `ResxFile`): a resource file's strings edited in a table (name, value, comment; add, remove, search), other resources read-only, saved by rewriting only what changed, then the custom tool; View Code and Open With Resource Editor switch between it and the XML. Documents that save outside the text editor share `ISavableDocument`. Tested by `ResxFileTests`, `ResxEditorTests` and the smoke test's custom tools step.
- 2026-10-15: deferred work, XSD validation in the markup host (`XsdValidation`): XML files are validated against the local schemas their root names (`xsi:schemaLocation`, `xsi:noNamespaceSchemaLocation`) and those the `xml.schemas` setting associates by glob; schemas and their includes resolve to local files only. The markup host's options now go out as its settings too, so a changed association applies at once. Tested in `MarkupHostTests`.
- 2026-10-15: deferred work, the EditorConfig settings page (`EditorConfigDocument`, on the workbench's `EditorConfigFile` and the markup host's key catalog, now shared as `EditorConfigCatalog`): an `.editorconfig` file's options for one section, in groups, with search; a choice edits the file's text in place and saving writes it. Also from this round's CI: the build host restores a solution's other projects on their own when one can't restore (a MAUI app without its workload), F# Interactive gets carriage returns (ConPTY), the MCP bridge listens before `Listen` returns, `ResxFile` keeps a file's line endings on Windows, F# tool installs get ten minutes, completion and Quick Info answer nothing for a project loaded without its framework (a design-time build before the restore brought the reference pack: Roslyn disabled its providers for the session after they threw; `FrameworkGuard`, tested by `RestoreRaceTests`), the design-time cache checks vbc's comma-separated reference lists file by file, the Windows test shard runs two test projects at a time, and an AppHost started by the IDE gives Aspire's orchestrator two minutes to check its container runtime (`ASPIRE_DEPENDENCY_CHECK_TIMEOUT`, unless set). Tested by `EditorConfigFileTests`, `EditorConfigSettingsTests` and `A_project_that_cant_restore_leaves_the_others_restored`.
- 2026-10-16: from the first nightly run of this round: FsAutoComplete starts again when F# projects it loaded before their restore are restored (its watcher can miss the `obj` folder a restore creates, which left a type provider without its package for the session); the settings test waits for the row's refresh, which is posted to the UI; the smoke test keeps vscode-js-debug's logs when it fails (`<results>/js-debug`), after the page breakpoint of `blazor.compoundDebug` didn't stop once on the Linux arm64 runner (not reproduced; passed on the run before). Markup options no longer use `JsonArray.Add<T>` (an AOT warning).
- 2026-10-16: the Linux smoke test's start-window crash, caught by the crash stacks: Avalonia makes a synthetic bold or italic typeface from the font's bytes, read with SkiaSharp's `SKStream.Read`, which doesn't keep its stream alive, and `SkiaTypeface.TryGetStream` never disposes it (Avalonia 12.1.4 and SkiaSharp 3.119.4 alike); a background collection, started by the large buffer the read allocates, finalized the stream mid-copy. The shell uses blocking collections on Linux (`GCLatencyMode.Batch`), where system fonts lack weights we ask for; to remove when Avalonia disposes the stream. The next edit suggestion test lets the edit's pause make the request instead of racing it with one of its own.
- 2026-10-16: the shell disposes the Test Explorer's service with the window: its coalesced change notification could fire after a window closed and reach an editor's test CodeLens, whose redraw then ran off the UI thread and ended the test process on Linux (`A_disposed_service_raises_no_more_changes`). The smoke test's `debug.depth` waits for the Threads window's current thread (the stop's own refresh supersedes the step's), and a failed step stops the debug session it leaves, so the next step starts its own.
- 2026-10-16: macOS validation of 58f9de1 on Apple silicon (macOS 27.0.1): 1416 of 1446 tests passed (29 skipped), and the smoke test passed 75 steps without `data.efMigrations`. Its findings: the smoke test's wait for a window's frames had no bound, and macOS stops drawing a window it considers hidden, so `data.efMigrations` (the Update Database screenshot) and a `CODALUS_SMOKE_ONLY` run (the start window) waited forever; it now goes on after 5 s. And the inline suggestion test ran in a C# file, where "ret" opens the completion list when the C# host answers in time, and inline suggestions wait while it's open; it uses a text file.
- 2026-10-16: a remote terminal's exit code: the server closed the output before sending the code, from a thread-pool task, and the client waited 2 s for it once its reading ended, so a busy machine reported -1 for a program that exited 0 (`A_terminal_runs_in_a_pseudo_terminal_on_the_server` on Windows CI). The server sends the code first, and the client waits up to 10 s for a server that doesn't.
- 2026-10-16: the smoke test's `ai.chat` step deletes the API key it stores, as the hosting step signs out: on a Mac, a key left in the Keychain made the next local run (another build, another code signature) wait on macOS's access prompt.
- 2026-10-16: every project file the build host writes goes through `ProjectXml.SaveFile`, which retries a Windows sharing violation for a few seconds (it was a second before, and service references, item edits and build events wrote without it): saving a service reference right after one added a package failed while the restore held `Client.csproj` (`Scaffolding_and_service_references` on Windows CI).
- 2026-10-16: a faster pipeline: the self-update test is its own job (`update`), beside `packages` instead of after it (it builds its own test installers), which takes the release's longest job from about 45 to about 30 minutes; the F# shell tests run in the second Shell shard, the lighter one (Windows' first shard took 17 minutes of tests against the second's 8).
- 2026-10-16: the build host's `dotnet` children (`dotnet ef`, restore, tools, templates, the scaffolder) get an empty input instead of inheriting the host's, which is the shell's JSON-RPC requests: one that read it would take them, one that waited on it would never end. `dotnet ef` builds without leaving MSBuild nodes, the MSBuild server or the compiler server behind, and its output is read for at most a few seconds after it exits (a leftover process holding the pipe can't hold the request). From the Mac validation, where `data.efMigrations` stopped after `dotnet ef migrations script` with nothing left running; the smoke step also trusts its own folder, so `CODALUS_SMOKE_ONLY=data.efMigrations` runs it alone.
- 2026-10-16: the smoke test makes its fixture folder (with the samples' build files) on first use, so steps kept by `CODALUS_SMOKE_ONLY` without `projects.open` no longer copy their fixtures into the current folder, where they inherited the repository's `Directory.Packages.props` (NU1008); its failure diagnostics list processes with BSD `ps` options on macOS.
- 2026-10-16: CPU traces fold the runtime's GC poll (`Thread.PollGC` and its worker) into the calling function: the sampler suspends every thread for each sample, and a loop stopped at its GC poll had its samples counted against the poll, which became the hottest function of a CPU-bound loop on the Windows runners (`DiagnosticsHostTests`, `Two_traces_compare_by_function`).
- 2026-10-16: the remote window test's run in a terminal checks the launch profile's lines on Windows, not the program's first line: the stand-in server's ConPTY repaints from the cursor's home, and on a busy runner its repaint landed one line up, over that line (the screen started at `args:`). TODO(issue): find whether a remote terminal's size change in flight (the view's resize reaches the server's ConPTY after its first frame) causes it, and size the server's terminal before it starts if so.
- 2026-10-16: the smoke step `blazor.wasmDebug` starts debugging again once when the first session's page never stops: on the linux-arm64 installed app the dev server's debugging proxy stalled before reporting the page's .NET runtime (js-debug's log: no `Mono.runtimeReady`, none of the app's sources, the page ran), and no breakpoint bound for 10 minutes; the second session must stop. A page reload in the same session doesn't recover it (tried: the proxy reported the runtime after the reload but not the sources). TODO(issue): find why the proxy stalls (BrowserDebugHost on a loaded runner) and recover in the session itself.
- 2026-10-16: CpuBound's batches count the primes below a million (0.1 to 0.2 s) instead of below 20,000 (0.7 ms on a Windows runner). On some Windows runners the sampler's interruption of a running thread comes late, and the thread stops at its next safe point, which in CpuBound was the GC poll after `Stopwatch`'s clock read at each batch's end: `Stopwatch.get_Elapsed` held 71% of the samples, `Primes.Count` 5%, and the profiler test and smoke step `profiler.cpu` failed (another runner of the same image showed nearly every sample in `Primes.IsPrime`). The poll was never in IsPrime's loop: folding `Thread.PollGC` into its caller (above) had moved those samples to `Stopwatch` rather than to the loop. With long batches a late stop still lands in the loop.
- 2026-10-16: four theme families designed at the maintainer's request ("close to the classic IDE's style but original too"): Harbor, Graphite, Daylight and Ember, each Light, Dark and High contrast, with the mockups, previews and every color in [`design/shell-themes.md`](design/shell-themes.md). The maintainer wants all four as real themes. New milestones in Phase 11: M45 (theme families) and M46 (a first-run setup with the theme chooser; no milestone recorded a setup wizard: M23a's onboarding is the Start page's Get Started list). New decision D32 (names, default, today's themes, the setting). The parity matrix gains the first-launch row.
- 2026-10-16: D32 decided as recommended: the families are Harbor, Graphite, Daylight and Ember; new installs default to Harbor with Follow System; Blue, Light, Dark and High Contrast stay as the Classic family; `workbench.colorTheme` takes `<family>` or `<family>.<light|dark|highContrast>`, with today's values read as Classic. M45 no longer waits on a decision.
- 2026-10-16: a tool window pane that the layout adds beside a container without a proportion (the default layout's center, before the dock panel first arranges it) keeps the documents' share: the left pane at 0.22 scaled the right pane to all of the rest (0.78) and gave the center 0.39 on top, and the panel normalized the 1.39 to a right pane twice the documents' width. On the macOS runner's 1024-pixel window the terminal under the documents was then 14 columns wide, and the smoke steps `fsharp.interactive` (`val squares: int list = [1; 4; 9]` wrapped) and `remote.session` (`Hello from Hel` / `lo`) failed in run 38916412546; whether the panel had arranged the center before the Start page opened varied between runs.
- 2026-10-16: language detection matches file-name patterns without a regular expression, and when-clause `=~` and folding-marker patterns treat a match over its time budget as no match: their RegexMatchTimeoutException is a TimeoutException, thrown out of opening a file or evaluating a clause when a loaded machine paused the thread mid-match (100 and 50 ms budgets). The smoke test reported any TimeoutException as its 12-minute step limit; it now reports one from the step's own code with its stack. The installed-app smoke step `testing.run` on linux-x64 failed after 10.7 s with "didn't finish within 12 minutes" (run 38916412546, the runner at full CPU from packaging), its stack hidden that way; the file-name pattern match on opening `CalculatorTests.cs` (which never opened) is the only TimeoutException source found on that path.
- 2026-10-16: the maintainer's decisions for the rest of the plan. D31 is decided: M40–M44 move into scope as Windows-only features (the other OSes later), M43 with its debugger. M30b moves forward onto the .NET 11 release candidate. The order is M30b, M42, M40, M41, M44, M43, then M34g, a polish pass over the new designers and previewers; each milestone ends with a nightly and a stable release. The unscheduled candidates (D30) stay for the maintainer's review after that.
- 2026-10-16: M45 and M46 join the order after M43 and before M34g (the maintainer's choice), so the last polish pass covers the theme families and the first-run setup too: M30b, M42, M40, M41, M44, M43, M45, M46, M34g.
- 2026-10-16: M30b at checkpoint ([m30b](checkpoints/m30b.md)), on the .NET 11 SDK's second release candidate: Codalus targets `net11.0` (the plugin API stays on `net10.0`), Roslyn 5.12.0-1.26504.105 (the RC2 SDK's compiler, from the public `dotnet-tools` feed until GA) brings C# 15 and the .NET 11 SDK's Razor generator, whose separate declaration documents the Razor mapping now covers. The hosts still roll forward (ADR 0025 amended), so the .NET 11 SDK is the prerequisite: Check Environment, the packages and the website say so. The SDK's optimized Native AOT publish dropped Avalonia's compiled XAML (`UseOptimizedPublish=false`). Validated on Linux; Windows and macOS by CI. Gaps: the GA swap, netcoredbg's missing frame modules on .NET 11 (exception module conditions), and the target framework matrix's run on 11.
- 2026-10-16: M42 at its checkpoint ([m42](checkpoints/m42.md), ADR 0069), the first milestone of the [Windows desktop](#proposed-phase-windows-desktop) phase, which D31 doesn't gate. Add Service Reference for WCF runs the user's `dotnet-svcutil` (a local or global tool, installed with consent, trusted folders only) and keeps the reference as the classic IDE does, `Connected Services/<name>/Reference.cs` with a `ConnectedService.json` that `dotnet-svcutil --update` also reads; Update and Remove. New Project offers the CoreWCF templates, and the metadata of running CoreWCF services is found from their endpoints and listening addresses. The WCF Test Client is our own, in the workbench (AOT-clean: WSDL and XSD with `System.Xml.Linq`, SOAP over `HttpClient`), for BasicHttpBinding and WSHttpBinding without security. The markup host knows `system.serviceModel` in `app.config` and `web.config`. Fixture `samples/Wcf`; validated on Linux, with Windows and macOS left to CI's runners.
- 2026-10-16: M47, Code Search, added at the maintainer's request after comparing Go To All with the classic IDE's Code Search window (filter chips, two-line results, an editable preview, Feature Search, an incomplete-results notice); it takes in Go To All's persistent index from the deferred work, and goes after M46 and before M34g. The order: M42, M40, M41, M44, M43, M45, M46, M47, M34g.
- 2026-10-16: two docking fixes from the maintainer's report on Windows. A tool window opened as a new group stacked above the bottom tool windows once the user had dragged them into a group of Dock's (to the window's edge, say): the layout found its bottom pane by id only, and Dock's groups have none (a floating window's group even copies the id of the group it came from). A tool window that isn't open now goes back to the group it was closed in, if that group is still there, or else joins the main window's group for its location: the pane with its id, or the group holding most of that location's tool windows. And a tool window dragged among the documents had its whole view in its tab: the document tabs' header template was typed to documents, so Avalonia looked further up for one and the view locator, which matches every dockable, built the view there too. The header templates and tab styles of both kinds of group are now typed to `IShellTab`, which documents and tool windows both are, in the main window and in floating ones (`ToolWindowDockingTests`).
- 2026-10-16: the toolbar's Hot Reload split button is flat like the run buttons beside it (the maintainer's report: it and its arrow were a gray block). Fluent styles a split button's two parts itself, with its gray `SplitButtonBackground` at rest; `SplitButton.toolbar` restates every state on their presenters with the toolbar's tokens (transparent, the hover color and border under the pointer, pressed or with the menu open, a separator on hover, transparent when disabled), in every theme. The button has no checked state: the gray was its resting one (`ChromeTests`).
- 2026-10-16: sticky scroll draws its pinned lines as the editor draws them (the maintainer's report: one plain text in the default color). Each pinned line takes the runs of its visual line, which the editor's own colorizers (the grammar, semantic tokens, bracket pairs) colored, with its indentation in the text column and its number in the line number margin, now that the sticky header is an adorner of the text area rather than the text view; hover highlights a line, and controls are rebuilt only when a line's runs change. A header far above the viewport is outside the ±60-line window of semantic tokens, so the controller asks for its tokens with a one-line range request and the colorizer keeps the pinned lines' tokens when the window moves (`LanguageTests`).
- 2026-10-16: F7 as built ([ADR 0070](adr/0070-per-solution-state.md)), at the maintainer's request after opening a solution and finding no `.codalus` folder and their Solution Explorer expansion gone. Per-user, per-solution state now sits next to the solution in `.codalus/state/<solution file name>/`, in a folder that ignores itself in Git. It holds the session that sat in the user's `sessions/<hash>.json`, plus the active configuration and platform, Solution Explorer's expansion, the Error List's filters and the Test Explorer's grouping. Bookmarks are per solution too (the global file keeps those outside any solution), and the unloaded projects moved there from `.codalus/solution.json`. The old files are moved in on open, and a folder that can't be written falls back to the user's state folder.
- 2026-10-16: M40a at checkpoint ([m40a](checkpoints/m40a.md), ADR 0071), alongside M42: WinForms and WPF projects load on every OS through `EnableWindowsTargeting` (the build host sets it off Windows), with WPF's `Page` and `ApplicationDefinition` items as additional files of the design-time build; run, debug, tests and Hot Reload are Windows only and say so elsewhere; the WPF and Windows Forms templates in New Project and Add New Item; WPF XAML on the M19a engine. Validated on Linux; Windows (run, debug, tests, the smoke step `windows.desktop`) and macOS by CI. M40b (the WPF previewer and the Live Visual Tree) follows.
- 2026-10-16: Razor files get semantic tokens from the C# host (the maintainer's report, comparing Routes.razor with the classic IDE: components were the grammar's orange-red invalid tags, like HTML, namespaces teal, comments gray). The host classifies the C# the generator copied with Roslyn in the generated documents and maps it back, and scans the markup between those spans with the Razor language server's token types (`razorComponentElement`, `razorTransition`, `markupElement`…, appended to the legend); components are the tags the generated code renders (`OpenComponent<T>`, child content parameters), tag helpers follow the generator's scopes in document order. Every theme colors them as the classic IDE's do, and the semantic colorizer now runs after the TextMate grammar, which AvaloniaEdit had put last (so semantic tokens never won over a grammar). Line numbers show in Razor files as in C# files; the screenshot's missing numbers aren't reproduced by a default setup (ADR 0023 amended).
- 2026-10-16: M40b at checkpoint ([m40b](checkpoints/m40b.md), ADR 0072), so M40 is done (Windows only, D31). The WPF previewer is a designer host of our own (`src/Codalus.Previewer.Wpf`, `net8.0-windows`, built on every OS with `EnableWindowsTargeting`, shipped only in the Windows package in `wpfpreviewer/`) that speaks Avalonia's remote protocol, so `PreviewerSession`, `XamlPreviewViewModel` and the selection by logical paths serve both; `PreviewService` routes a file by its dialect (`.axaml` and Avalonia projects to Avalonia's host, WPF projects' `.xaml` to WPF's, MAUI's to a message). The same assembly is the WPF live agent, a startup hook speaking the Avalonia agent's protocol. Off Windows both say Windows only, before any build. Validated on Linux; the designer host, the live agent, the shell end to end and the smoke step `wpf.preview` run on CI's Windows runner.
- 2026-10-16: M41a at checkpoint ([m41a](checkpoints/m41a.md), ADR 0073): the Windows Forms designer for common forms, Windows only (D31). The C# host reads `InitializeComponent` into a CodeDOM-like model (`codalus/winforms/read`; code the designer doesn't write opens as code with the reason and its line) and writes the designer's changes as the smallest edits, where and how the classic IDE's designer writes them, in the file's own style (`codalus/winforms/edit`; event handlers in the code file, renames through Roslyn); reading and writing again gives the classic IDE's files back byte for byte. A designer host of our own (`src/Codalus.WinForms.Designer`, `net8.0-windows`, Windows Forms' `DesignSurface`, JSON-RPC under `SupervisedProcess`, shipped only in the Windows package in `winformsdesigner/`) draws the form on the app's own Windows Forms and answers gestures with the code they change. Undo is the designer file's text undo (not `UndoEngine`). The Toolbox (`codalus/winforms/toolbox` for the project's own controls), the Properties window over the designer's selection with an Events view, View Code (`F7`) and View Designer (`Shift+F7`), a form icon in Solution Explorer. Off Windows, forms open as code. M41b next.
- 2026-10-16: M44 at checkpoint ([m44](checkpoints/m44.md), [ADR 0074](adr/0074-maui-on-windows-and-winui.md)), Windows only (D31), ahead of M41 at the maintainer's request. MAUI's Windows target runs on "Windows Machine" in the device picker and WinUI 3 apps build, run, debug and Hot Reload on Windows; packaged (MSIX) apps are registered from their build (`Add-AppxPackage -Register`, Developer Mode explained first), started through `IApplicationActivationManager` in the debug companion (`--activate-app`, keeping COM out of the AOT shell) and attached to with netcoredbg. WinUI projects load on every OS: off Windows the build host replaces WinUI's design-time XAML compiler pass (a Windows program) with an empty target through `CustomAfterDirectoryBuildTargets`, so WinUI XAML edits everywhere (`x:Bind` paths as errors, `x:Load`, `x:DefaultBindMode`, `ThemeResource`, `ms-appx:///` dictionaries, `WMC` errors). No WinUI template pack is offered (none reliable and MIT); WinUI's items are built into Add New Item. Validated on Linux; the Windows-only tests and the smoke step `maui.windows` run on CI's Windows runner.
- 2026-10-17: the benchmark regression gate is fixed after 0.3.0 failed it on every OS ([the investigation](benchmarks/net11-release-gate.md), [ADR 0002, amendment 2026-10-17](adr/0002-performance-budgets.md#amendment-2026-10-17-accepted-values-and-runner-aware-comparisons)). The maintainer accepted the 0.3.0 sizes of the language, markup and plugin hosts (Visual Basic's Roslyn assemblies from M35, and 1.4 MB from .NET 11), which are now in `benchmarks/accepted.json`, the reviewed file of accepted values. The baseline takes runs whose benchmarks job passed. Latency and memory compare only with runs on the same runner CPU and fail only against 3 of them; with fewer, latency is normalized by VS Code's startup in the same run, and an increase is a warning. VS Code's own numbers never fail. Size stays strict. Each result records the L3 cache next to the CPU.
- 2026-10-17: `file_highlight_ms`, which rose 25–60% from 0.2.1 to 0.3.0 on the same runner CPUs, is back ([the investigation](benchmarks/net11-release-gate.md#file_highlight_ms)). The editor restarted its first semantic tokens request at every redraw until tokens arrived, cancelling a classification the host needs about 1.5 s for in a 100k-line file; 0.3.0's CodeLens history lenses (`EditorInsights.UpdateGitLenses`) added full redraws when document symbols and CodeLens arrived, so the first colors waited for the language service's Ready status or later. A redraw now leaves a request whose window covers the visible lines alone, Ready lets the request in flight finish before asking again, a refresh asks for CodeLens, inlay hints and document symbols after the first tokens, and the history lenses redraw only when they changed. Locally (alternating builds, medians of 12–20 runs): develop 3328–3716 ms, fixed 2698–3063, 0.2.1 2600–3554. `EditorTests` counts the requests (one, against 19 before).
- 2026-10-17: M43a at checkpoint ([m43a](checkpoints/m43a.md), [ADR 0075](adr/0075-net-framework-projects-and-builds.md)), Windows only (D31). .NET Framework projects open, restore and build on every OS: SDK-style `net4x` through the reference assemblies package the SDK adds, non-SDK-style ones through the same packages (the build host imports a targets file of its own and restores them, and `packages.config` packages, with the SDK's NuGet libraries; the SDK's NuGet has no `packages.config` restore). Projects on the classic IDE's own targets open and say why they can't build; the Build Tools licence check stays a gap. Convert to SDK-style is our own converter with a preview; running is on Windows only (the `.exe` on the desktop CLR), Mono a later decision; M43b brings the debugger and tests.
- 2026-10-17: M43b at checkpoint ([m43b](checkpoints/m43b.md), [ADR 0076](adr/0076-debugging-the-desktop-clr.md)), so M43 is done (Windows only, D31). The spike chose a managed DAP adapter in the debug companion (`codalus-debughost --netfx-dap`) on the installed .NET Framework's ICorDebug, through ClrDebug (MIT), over a desktop-CLR port of netcoredbg: no native build or binary to ship, and everything above ICorDebug tested on every OS. F5, multiple startup projects, Attach to Process and Debug Test debug .NET Framework programs; tests run on VSTest's .NET Framework hosts, old-style test projects included. Gaps: 32-bit processes, Windows PDBs, CLR 2 (untested), coverage on .NET Framework, Mono.
- 2026-10-17: M41b at checkpoint ([m41b](checkpoints/m41b.md), ADR 0073 amended), and M41 done: the Windows Forms designer's snap lines and Format menu, tab order mode, Dock and Anchor pickers and adorners, the component tray, extender properties, smart tags (run in the designer host, dialogs mapped to the IDE's editors), menus and tool strips edited in place, collection editors, localizable forms per culture (the `.resx` files edited as text by the C# host, held, saved and undone with the designer file), images into the form's or the project's resources, simple data binding, paste with event hookups within the same form. The designer host now answers each operation with the difference of the surface's state, so designers' side effects are written in full. The optional WPF design surface is deferred (a gap, to be proposed on its own); the Data Sources window and the component designer stay gaps. Validated on Linux; the Windows-only host tests and the smoke step `winforms.designerDepth` run on CI's Windows runner.
- 2026-10-17: M45 at checkpoint ([m45](checkpoints/m45.md), [ADR 0077](adr/0077-theme-families.md)), taken up while M43 is in progress. The four theme families, each Light, Dark and High contrast, are Avalonia theme variants with every color of the design, inheriting Classic's variant of their kind so Fluent's controls follow; their shapes are tokens in the same dictionaries, applied by `ShellStyles.axaml`, so no view changed. `workbench.colorTheme` takes `<family>` or `<family>.<variant>`; Blue, Light, Dark, High Contrast and Follow System read as Classic and the file isn't rewritten; new installs get Harbor following the system. Options shows the families as cards with pictures and a mode, Color Theme lists every variant with a preview, and `themeFamily` joins the context keys. Twelve new tokens beyond the design's six (the status bar's states, the title bar's hover and chip, the search box's text, the Start button). Left for later: the design's structural differences (Daylight's rail and toolbar groups, Ember's title-bar run controls, Graphite's centered search box, tabs in tool window headers) and the gallery in all sixteen themes on CI (`CODALUS_GALLERY_THEMES=all` takes it locally).
- 2026-10-17: M46 at checkpoint ([m46](checkpoints/m46.md)), on M45's branch. The first-run setup is a window of its own (`SetupWindow`, `SetupViewModel`, `ShellHost.FirstRun.cs`) that opens instead of the start window the first time a user data folder starts, and goes on to it. Its state is the setting `workbench.setupCompleted`, so there's no new store and no ADR. Decided here: a user data folder that already has a setting or a saved window counts as set up (an upgrade isn't asked, and nothing is written for it), and a synced profile is one whose settings name a sync target; the test fixtures skip the setup (`ShellOptions.SkipSetup`) and only its own tests start on an empty folder. The appearance step previews through `ThemeService.Preview`, so the setup window and the IDE behind it repaint; leaving a step saves it, Skip setup and closing keep what's saved. The Start page's Get Started list is gone: Help → Get Started opens the setup, which closes M38's Get Started gap; `welcome.onboarded` stays registered, unused. Validated on Linux only.
- 2026-10-17: M47 at checkpoint ([m47](checkpoints/m47.md), [ADR 0078](adr/0078-code-search-and-its-persistent-index.md)), on top of M46: Code Search replaces Go To All's list and the search box's, in one window with Code Search and Feature Search tabs, chips and prefixes, two-line results, an editable preview on the document's own model, the scope, an incomplete-results notice and docking. Go To All's persistent index, deferred since M12, is built: Roslyn's persistent storage is internal to its workspaces, so the C# host indexes declarations from syntax (`codalus/symbolIndex`) and the shell keeps them next to the solution, where the next session reads them before the host loads; it leaves the deferred-work table. Validated on Linux.
- 2026-10-17: M34g at checkpoint ([m34g](checkpoints/m34g.md)), on top of M47: M34d–f's checklist on the views M40–M42 and M44–M47 added (M43, built on its own branches, followed once merged), each in its states at its minimum size in all sixteen themes, the Windows-only ones through fakes. 27 findings fixed in the views. Decided here: error and warning text gets its own tokens (`Shell.Error.Foreground`, `Shell.Warning.Foreground`) and classes, since `Shell.Error` and `Shell.Warning` are graphics held to 3:1, and every view that drew text in them moved over; a selected row's muted text and a selected tree header take the selection's text everywhere; checked toggle buttons take each theme's accent. `PolishTests` renders the new views and checks text contrast against what is under it, icons against the palette and inputs against a 48 px minimum; `UxPassTests` walks them with Tab. The gallery photographs the new views (Code Search, the WCF Test Client, the setup, the color theme cards, the WCF references page; on Windows the designer, the Toolbox, Properties and the WPF preview). Validated on Linux.
- 2026-10-17: M34g's pass on M43 ([m34g](checkpoints/m34g.md)): `claude/m43b` (M43a and M43b) merged into M34g's branch and its views walked with the same checklist: the .NET Framework project UI, Convert to SDK-Style's preview, the Error List's entries for a project that can't build, Check Environment's .NET Framework row, the desktop-CLR debugger's Call Stack and Modules, and New Project's and Attach to Process's pickers. 12 findings fixed. Decided here: diff text gets its own tokens (`Shell.Diff.Added.Foreground`, `Shell.Diff.Removed.Foreground`), as error and warning text did; a muted run is `Run.muted`, which takes the selection's text on a selected row like `TextBlock.muted`; the Call Stack follows DAP's `label` and `subtle` hints; the rendered contrast check reads runs in their own colors and a new check finds text drawn over text, and they found a first-pass issue too (search matches on a selected row). Validated on Linux.
- 2026-10-18: the 0.3.0 release run failed the size gate on every OS (`shell_mb`, `shell_zip_mb`, `buildhost_mb`, `markuphost_mb`), and the maintainer's 0.3.0 decision ("accept the sizes and fix the gate") is applied to the release's content ([the attribution](benchmarks/net11-release-gate.md#the-030-releases-content-2026-10-18)). One part was accidental: M43b's ClrDebug, 15–16 MB of ReadyToRun code for the desktop-CLR debugger, shipped in the Linux and macOS packages, where that debugger can't run; a publish for a non-Windows runtime identifier now leaves it out, and off Windows the adapter never loads its types. The rest is the milestones' features and is in `benchmarks/accepted.json`: the Native AOT shell (+4.4 MB, and its symbols, which `shell_mb` counts on Linux), the debug host's adapter and app activation (M43b, M44), the language protocol that four hosts carry (+0.4 MB each: M41's designer model, M47's symbol index), and the build host's Windows desktop, WCF and .NET Framework code (M40, M42, M43a). The gate's thresholds, confirmation run and latency and memory checks don't change.
- 2026-10-18: the next 0.3.0 release run failed only on the Mac's `editor-100k` `memory_file_ws_mb`: 1070 MB against a limit of 1024, the median of three .NET 10 runs on its CPU plus 10% ([the investigation](benchmarks/net11-release-gate.md#the-macs-memory_file_ws_mb-2026-10-18)). About half of the rise came with .NET 11 before the release's content, and Linux shows none from the content: alternating builds there, `f72b78e8` 1011 MB, `fc33b476` 908, with blocking or concurrent collections. What the shell kept after the open was mostly its leftovers: `didOpen`'s 64 MB escaping buffer, kept by the shared array pool; `LspNormalizer`'s round trip of every document symbols result (about 100 MB of copies for a 4.8 MB result already in the narrowed shape); the framing reader's buffer, grown to the largest message for good; and AvaloniaEdit's watermark binding, which built the whole text at every change. The normalizer checks symbols and inlay hints in place, the protocol writes a document's text in segments, the reader reads a large message into its own array, and the shell's text area template has no watermark: 785 MB on Linux (concurrent collections: 804), the shell 445 → 326. The gate and `benchmarks/accepted.json` don't change; the Mac is measured at the next run. Validated on Linux only.
- 2026-10-18: M34h ([m34h](checkpoints/m34h.md)): the maintainer reviewed M34's gallery and listed six findings (AI Chat, Add New Item, NuGet, Keyboard Shortcuts, the preview of changes, the Windows Forms designer's selection), fixed here. Decided by the maintainer: the gallery photographs Classic's four themes and Harbor's Light, Dark and High contrast (Harbor is the default family); the new control style for buttons and inputs, and Find Results, HTTP Response, the WCF Test Client, the checklist dialog, AI Chat's look and Options, wait for approved mockups. Validated on Linux.
- 2026-10-18: M34h's control set started: reviewing the gallery, the maintainer also asked for one look for every button and input ("Most buttons are generic/bland. Most buttons that can be icon buttons should be converted or have them as Icon + text if needed."). The control set was designed ([design/controls.md](design/controls.md)) and approved with every open question as proposed (D33). Its foundation: the tokens in all sixteen themes, control themes and classes in `Theming/Controls.axaml` and `ShellStyles.axaml` (a plain button gets the look without a class), `SegmentedControl`, `ButtonIcon`, the in-window dialog's header, footer and buttons in the OS's order, and the checklist dialog redesigned; the views follow on it.
- 2026-10-18: M48 at checkpoint ([m48](checkpoints/m48.md), ADR 0079): external agents in AI Chat over the Agent Client Protocol, with the maintainer's exception to the AI boundary recorded as D34 (off by default, user settings only, trusted workspaces only, labeled). The client on `Codalus.Rpc` (newline-delimited framing), `ai.agents`, the agent picker and label, the IDE's checks on the agent's file, terminal and permission requests, `codalus mcp` with a pipe per session, and a stand-in agent for the tests. Validated on Linux; Windows and macOS not yet.
- 2026-10-18: M49 added and at checkpoint ([m49](checkpoints/m49.md), [ADR 0080](adr/0080-the-hosts-dotnet-runtime.md)), after the maintainer's report that `0.4.0-nightly.20261018.224` was unusable on the Mac without the .NET 11 RC2 runtime: hosts are checked against their runtime by hostfxr's rules before they start, the missing runtime is one notification with Install .NET (M37) that starts the hosts again, a host that exits says why and isn't restarted when it exits during startup, and the signed feed names each release's runtime so an update that needs a missing one isn't downloaded (D35, proposed: not self-contained hosts or a bundled runtime). Validated on Linux; the Mac's steps are in the checkpoint.
- 2026-10-19: D36, the maintainer's choice: **Classic is the default theme and listed first** ([ADR 0077's amendment](adr/0077-theme-families.md#amendment-2026-10-19-classic-is-the-default-and-listed-first)). `workbench.colorTheme` defaults to `classic` (Classic following the system's light, dark and high contrast) instead of `harbor`; `ThemeService.Families` starts with Classic, so the setup's cards (Classic now among them, first and preselected), Options' cards, the Color Theme quick pick and the setting's values list it first. The setup's modes pick Classic's Light, Dark and High Contrast, and Blue stays in Options. Decided here: a profile without the setting moves to Classic (the file isn't rewritten, profiles from before 0.3.0 had Classic, and Harbor was the default only in 0.3.0), a saved setting is untouched, and the setup's Next now writes the theme when the settings have none, so a choice made there survives a later change of the default.
- 2026-10-19: the merge editor redesigned at the maintainer's request, after a classic IDE's ([ADR 0020's amendment](adr/0020-git-depth.md#amendment-2026-10-19-the-merge-editor-redesigned-after-a-classic-ides)): the tab is the file's name (`*` when changed); a compact toolbar with the previous and next conflict (`Shift+F8`, `F8`), the count ("1 Conflict (1 Remaining)"), Accept Merge and a gear menu (the layout, which side is on the left, take all incoming or current, reset); Incoming and Current side by side with their branch names and a header check box that takes every conflict from its side; a check box beside each conflict's block (one side, both with current first, or none); the result shows the merge base's text for each unresolved conflict instead of git's markers and stays editable; blocks in a muted red with a dashed outline (new `Shell.Merge.*` tokens in every theme); all three panes scroll together, sideways and by line with the conflicts level; a status bar with the zoom, Ln/Ch, indentation, line endings and encoding. Decided here: Incoming on the left by default, switchable in the gear menu (`git.mergeEditor.incomingOnLeft`), and Accept Merge keeps the file's encoding. Validated on Linux.
- 2026-10-19: two glitches the maintainer found in the nightly. Find and Replace's editable combo boxes: the text box inside an editable combo box took the text boxes' hover fill, which hid the combo's border along the text (a box around the arrow only), and their focus edge, which stopped at the arrow; and it filled the field with its text at the top. The control set's styles now leave the border to the combo box (hover and focus around text and arrow as one, as a text box) and center the text box's text and placeholder, for every editable combo box. Sticky scroll drew over the branch picker's first rows: it was an adorner in the window's adorner layer, above all of the window's content (the quick pick and command palette, Find and Replace, dialogs, the document switcher, Code Search, toasts) and above the editor's find widget. It's now a child of the editor's text area (`CodeTextEditor`, `CodeTextArea.Header`), over the margins and the text and under the find widget. Validated on Linux.
- 2026-10-21: the Windows Forms designer's Toolbox asked the C# host for the project's own controls once, when the designer opened (`WinFormsDesignerDocument.LoadToolboxAsync`), and the host answers from the project's compilation (`WinFormsFeature.ToolboxAsync`), keeping the types that derive from `Component`. A form opened before the restore's design-time build got a compilation without what the controls derive from (off Windows, the Windows Desktop reference pack comes with the restore, through `EnableWindowsTargeting`; on Windows, a vendor's base control from a package), and the C# service is ready between the first design-time build and the restore's (`LanguageService.IsLoading` doesn't wait for the restore), so the Toolbox kept an answer without `CounterControl`: `WinFormsDesignerShellTests` timed out waiting for it on macOS CI twice (PR #100 run 39543423361, PR #55 run 39183693280), the Entity Framework window's one-shot question of 1875c2dc again. The active designer now asks again when the C# service goes from loading to ready (not at every ready: one follows each pass over the diagnostics, so each change in the designer) and when it becomes the active document, since the Toolbox shows the active designer's project (only the active designer asks: one that finishes starting behind another doesn't replace its items); it asks with the build host's owner project when the C# host's read named none (a form opened, with its code open, before the C# host had the project is read from Miscellaneous Files, and the Toolbox never asked until the designer was reopened); only the Toolbox's newest request is shown, and the same items don't rebuild it (collapsed categories stay collapsed, the armed item stays one of its items). The test's wait now says the restore, whether the compiler inputs reference Windows Forms, the C# state, the Toolbox's categories and the designer's log. The Toolbox wait of the designer's main test has the restore's budget (300 s), since in that order the control comes only after the restore and the C# service's reload. A shell test that restores only after the form has opened (`projects.restoreOnOpen` off) timed out at the Toolbox before and passes now off Windows; on Windows it passes either way, since the SDK ships the Windows Desktop reference pack. Two shell tests don't depend on the pack: one holds the design-time build's inputs from the C# host until the form has opened (it timed out at the Toolbox before), and one has a designer finish starting behind the active one. The Windows case of a vendor's base control from a package has no test of its own; the same ask on loading, then ready, covers it. Marking the host's answer incomplete when the compilation has no `System.Windows.Forms.Control` was left out: asking again on the next load covers it. Validated on Linux.
- 2026-10-21: the linux-arm64 package's smoke test crashed in its first-run setup (develop run 39513048761), with a segmentation fault the core dump placed in Skia's `SkMemoryStream::read`, called from `SkiaTypeface.TryGetStream`, copying a font file that had been unmapped: the start-window crash of 2026-10-16 again, from a blocking collection on another thread (`GCLatencyMode.Batch` ruled out only background ones). The shell now installs its own system font collection (`ShellSystemFonts`, under Avalonia's `fonts:SystemFonts` key, mirroring its internal `SystemFontCollection`), which makes the same synthetic bold and italic faces as Avalonia's (the nearest face with Skia's simulations, created again from a copy of the font file) but copies the file with Skia's stream kept alive until the read is done; it reaches the font manager's and the Skia typeface's unstable members through `UnsafeAccessor`. A first attempt asked the font manager for the style instead of copying the file, and drew a SemiBold in the family's wider Bold face (the setup window's text cut off on #99's CI). It also files a face the platform slanted or emboldened under the style the platform reports, not its file's: an italic drawn first had become the family's regular face. The Batch setting is gone. `TODO(issue)`: drop the collection once Avalonia's `TryGetStream` keeps its stream alive.
- 2026-10-21: a Blazor WebAssembly page opens only after the debugging proxy's handshake ([ADR 0026's amendment](adr/0026-browser-debugging.md#amendment-2026-10-21-the-page-opens-after-the-proxys-handshake)). js-debug opened the page as soon as it had attached, and on a loaded machine the app's document came before the proxy had registered `globalThis.dotnetDebugger` for it. The runtime then started without pausing for the proxy, which never reported it, and no C# breakpoint bound: this is the stall in 2026-10-16's `blazor.wasmDebug` entry (its js-debug log shows the order), and by their symptoms the 10-minute `BlazorWasmTests` failures on Linux CI too. `JsDebugAdapter` now has js-debug leave the page blank and opens it itself once the page's session has started. `BrowserDebugTests` reproduces the race with a stand-in proxy whose handshake answers late. The smoke step's second start and that entry's TODO stay until the linux-arm64 smoke test has passed without the second start.
- 2026-10-21: `LiveTreeShellTests` failed on Linux (#101's run 39550972490): the app's live agent didn't connect (session waiting, the app running), and the app printed "Codalus previewer agent: Connection refused" once. Every plan of a run went through `RunService.ProgramPlan`, whose `AddLiveAgent` gives an Avalonia or WPF app a new `LiveSession` and ends the last one (the only place a session's listener stops). Start Without Debugging and Start Debugging also check the HTTPS development certificate beside the start (`OfferDevCertificateAsync`, not awaited), and the check made a plan only to read `ASPNETCORE_URLS`, on every start of a project without an https URL. The build host answers the two `project/runInfo` requests concurrently; when the check's plan came last, its session replaced the launched one and stopped its listener, so the agent's one attempt was refused and `Live` waited for an app that never came. `RunService.PlanAsync` (both overloads) now has no effects, and only `LaunchPlanAsync` runs the hook: `StartAsync` and every caller that starts the plan (debugging, multiple startup projects, the terminal, folder launch configurations, profiling, Aspire, one framework of a multi-targeted project). A plan made to read it (the certificate check, a `.http` request's host address, the smoke test) can't end a running app's session, and a new reader gets the plan without effects by its plain name; a start that used it would only lack the live agent, which the live tree tests catch. `AddLiveAgent` swaps `Live` with `Interlocked.Exchange`, so of two starts at once each ends the session it replaced and none stays open outside `Live` (a read and then a write ended the same old session twice and left one of the new sessions, and its listener, open); which session `Live` ends on is the last swap's either way, and only the split above keeps a plan nobody launched out of it. `LiveTreeShellTests` now orders the two plans as on CI (the first to reach the hook waits until a second has run, or until the certificate check is over; no sleeps), counts the hook's calls (one per start) and names `Live`'s port and each session's. With the old behavior it failed 4 runs of 4 with the CI's symptom (two calls, the app refused on the launched session's port, `Live` waiting on the other); with the fix it passes. `RunPlanTests` checks that only a start's plan goes through the hook.
- 2026-10-21: the Ctrl+hover link (`DefinitionLink`) didn't come back in develop's macOS run 39598020580 (`NavigationDepthTests`' second wait for it on `Scale`, after a move to `"Ada"` and back). Two things lose it, both reproduced on Linux by holding back or emptying the definition answer. The link asked the language service once per symbol under the pointer, and an answer without a definition, an error or no service yet left the symbol marked as asked: nothing asked again while the pointer stayed on it with Ctrl held, and the service can briefly not know a symbol while design-time builds load the projects again after the restore (the C# service is ready before it, as in the Toolbox entry above). Such an answer now lets the symbol be asked again on a pointer move a second or more later (`DefinitionLink.AskAgainAfter`: not a request per pixel), and at once when the language service reports ready or restarts (`CodeEditorController.RefreshAll` calls `DefinitionLink.Recheck`). Quick Info also took the link away: it opens 450 ms after the pointer stops, and its light dismiss (Avalonia 12's `LightDismissOverlayLayer`) covered the window with a layer that takes the pointer, so the text view got `PointerExited` (which cleared the link, or cancelled its request) and no more moves until a click, which only closed Quick Info. A definition answer slower than about 0.7 s lost the link, and for users Quick Info didn't close on moving away and swallowed the first click, a `Ctrl+Click` too (since 0.2.0). Quick Info now lets the pointer through over the text (`OverlayInputPassThroughElement`, the text view's presenter: the layer passes only to an element's descendants). With the moves now reaching the text, Quick Info stays open while the pointer is near where it opened, on the symbol it describes, or heading for it (its distance to Quick Info grows by no more than 4 px past the closest it came, as VS Code), so the way to a data tip's Pin to source at its far right, across the text above its top edge, keeps it; and it closes when the text scrolls or zooms under it, since the wheel reaches the text too. `DefinitionLink.Recheck` asks again only while the pointer is on the text and the keyboard focus in the editor (Ctrl's release is seen only there): otherwise it forgets the answer, and the next move asks. `DefinitionLinkTests` covers the answers deterministically (the link takes the definition query and a clock), and `IntelliSensePopupTests` Quick Info's pointer rules on a diagnostic. The shell test waits for the restore, the design-time builds after it and the C# service's load of them before it hovers, gives the link the Navigation test's kind of budget (moving within the symbol every 2 s, as a user would), waits for Quick Info with the pointer resting (a move asks for it again and cancels the answer on its way), checks that the link outlives Quick Info, that text in a string gets an answer and no link, and that the service's refresh asks again without a move. Validated on Linux.
- 2026-10-21: the Windows Forms designer locked the designed app's build output (#66): its host ran on the output's own runtimeconfig and deps file and loaded the project from `bin/`, so the app's assemblies (and a pdb a printed stack trace had read) stayed open and the next build failed with MSB3027 until the designer closed. The shell now copies the output before starting the host (`BuildOutputShadowCopy`: the files the host needs must copy, others another process holds are skipped; read-only copies made writable; copies of ended processes swept), starts the host on the copy and maps `designer/load`'s paths to it, and deletes the copy when the host ends ([ADR 0073's amendment](adr/0073-windows-forms-designer.md#06-a-copy-of-the-build-output-and-a-reload-after-builds)). After a build that replaced the app's own assemblies (those its deps file lists), the active designer loads the form on a new host once, under the document's gate (another designer when it becomes active); changes made meanwhile wait and apply on the new host, and the surface takes no gestures. A designer that starts while a build runs waits for it instead of failing with "A build is already running.". Tested on every OS (`BuildOutputShadowCopyTests`, `WinFormsDesignerServiceTests`, `WinFormsDesignerToolboxShellTests`) and on Windows with a real build while a form is loaded (`WinFormsDesignerBuildHostTests`, the smoke step `winforms.toolboxAndBuild`). Deferred, with a `TODO(issue)` and a row under [Deferred work](#deferred-work): hard-linked copies for large outputs, and the same copy for the Avalonia and WPF previewers, which lock the output the same way.
- 2026-10-21: the Windows Forms designer's Toolbox works as the classic IDE's (#66, [ADR 0073's amendment](adr/0073-windows-forms-designer.md#06-the-toolbox-as-in-the-classic-ide)). A drag from an item never started: the item's button handled the press, so the Toolbox's handler never saw it; the press, move and release are now watched as they tunnel through the view (with a `StartDrag` seam for headless tests). Arming an item showed a hint above the list that moved every item down, so a double-click's second press landed on another element and no double-tap was raised; the armed item is now drawn as the selection ([design](design/controls.md#the-design-files), `Toolbox.dc.html`) and the hint is the designer's status line. A double-click or Enter adds the item at once into the selected container at its default place and activates the designer; drops are refused in tab order mode and off the form, and the component tray takes components. In the host every gesture now creates through the type's Toolbox item and the container designer's `CreateToolCore` (a label's `AutoSize`, a tab control's selected page, a split container's AutoDock, the first menu strip as `MainMenuStrip`), with an `IUIService` and an `ITypeResolutionService` in the session; `designer/create` gained `atDefaultLocation` and `selected`. Tested on every OS by `WinFormsDesignerToolboxShellTests` (real pointer and key input) and on Windows by `WinFormsDesignerHostTests.Toolbox_items_are_created_as_the_classic_ide_creates_them` and the smoke step `winforms.toolboxAndBuild`. Deferred, with a `TODO(issue)` and a row under [Deferred work](#deferred-work): the drag outline and snap lines over the form, and insertion at the drop point in a `FlowLayoutPanel`.
- 2026-10-21: the Windows Forms designer showed a menu's Type Here box over a selected list box, combo box, domain up-down or list view (#67, part 1). `WinFormsDesignerDocument.StripOf` called any component with an `…:Items` collection (or a type name ending in "Strip") a tool strip, and a list's `Items` matched: the box took the control's clicks, and typing in it sent the list's (empty) item names plus the text as `designer/setCollection`, which replaced the list's items. A strip is now decided from the protocol's collection table: `DesignerCollections.IsStripItems` holds for an `Items` collection of tool strip items (`MenuStrip`, `ToolStrip`, `StatusStrip`, `ContextMenuStrip` and strips derived from them, which the host names by the declaring type), and a menu's Type Here types text when its first item type is `ToolStripMenuItem`. `AddItemAsync` refuses an owner that isn't a strip or a menu item, so a stale box can't write. The fake designer host now reports `ListView`'s and `DomainUpDown`'s collections as the real host does. Red first on today's code: `WinFormsDesignerMenuShellTests.Type_Here_shows_on_tool_strips_only_not_on_list_and_combo_boxes` failed with "historyListBox shows Type Here", and a stale box over the list box and combo box reached the host twice; with the fix it passes, as does `WinFormsDesignerServiceTests.Only_tool_strips_items_take_Type_Here` (both meant for every OS); `WinFormsDesignerDepthHostTests.Snap_data_the_tray_and_tool_strip_items_come_with_the_render` checks the rule against the real host's keys on Windows. Validated on Linux; Windows and macOS not run here. Part 2, the classic IDE's context menus and Lock Controls, is deferred, with a `TODO(issue)` and a row under [Deferred work](#deferred-work): its design comes first, and the maintainer hasn't approved one yet.
- 2026-10-21: a form opened in the Windows Forms designer before the C# host had its project, with the form's code closed, opened as code saying it "isn't a form" (#76; Windows, where the designer runs). The designer reads the form through the C# host as soon as it opens, and the host, without the project's design-time inputs yet, puts the designer file alone in Miscellaneous Files: the class's only part there, `partial class OrderForm`, names no base, so Roslyn gave it `object` (a real class, not an error type), and `WinFormsFeature.ContextAsync` handed it to `Designable` without the base type's name fallback, which reads `: Form` from the code file. With the code open both parts were in Miscellaneous Files and the name decided (#102's test). The read now adds the code file's text to its own copy of the solution in that state, as when the code is open, and keeps it in its context: `: Form` doesn't bind, so the name decides, and a rename made while the project loads goes through the same copy, so the code file's uses are renamed too (before, `placeOrderButton.Enabled` in OrderForm.cs would have been left behind, breaking the build). In Miscellaneous Files the Windows Forms implicit usings stay in the read's imports, so new code keeps short names (`FormClosingEventArgs`, not `System.Windows.Forms.FormClosingEventArgs`, also with the code open). `codalus/winforms/read` gained `isPartial`: true from Miscellaneous Files, a compilation without Windows Forms, or a type of the file named by its syntax. The designer reads a partial form again on every loading → ready of the C# service with projects, not only while the project is unknown, since the service is ready before the restore and again after it (a read in the project before the restore still lacks Windows Forms off Windows, or a package's controls on Windows). The read again holds the designer's gate, so it queues behind a host start in progress (#66's gated `LoadAsync`) and loads on that host; it never starts a host itself, so it can't leak a second one or build again a project whose build failed. Only a complete read skips it: a loading → ready that comes while the designer's first read is still on its way (made in Miscellaneous Files) waits for that read and reads again if it's partial. The read again is quiet (no "Reading…" in the status): a designer whose host didn't start keeps the reason, and one whose form is no longer designable says why and stays open. Tests that count a host's loads count from a complete read (`WinFormsDesignerShellTests.WhenReadCompleteAsync`), since off Windows a form opened before the restore loads again once restored. Red first on today's code: `WinFormsDesignerMiscellaneousFilesTests` (Roslyn only, every OS) failed 4 of 5 ("OrderForm isn't a form…", no edit of OrderForm.cs for the rename, `System.Windows.Forms.FormClosingEventArgs` in a new handler, and `isPartial` missing with the code open), and `WinFormsDesignerShellTests.A_form_opened_before_the_CSharp_service_has_its_project_with_its_code_closed_opens_in_the_designer_and_reads_again_once_loaded` (fake designer host) timed out with the designer closed and the same notification; with the fix both pass, with `WinFormsDesignerShellTests.A_form_read_again_starts_no_host_and_stays_open_when_no_longer_designable`, `WinFormsDesignerLanguageTests` (after the restore, `isPartial` false for OrderForm, AboutForm, CounterControl, InventoryForm and MainForm, and true for MainForm naming a control the project lacks), `WinFormsDesignerCodeTests` and the designer's shell test classes. The read-again test and the in-flight case of the #76 shell test failed on the first version of the fix (a "Reading…" status over the host's failure; a read again skipped while the first read was on its way). Validated on Linux; Windows (where the bug shows) and macOS not run here.
- 2026-10-21: the Windows Forms designer drew a control dropped on another behind it (#78, item 3; M34h's open "designer picture" TODO). The 2026-10-18 Windows smoke artifact showed the counter control's own "+1" inside the selection of a button dropped on it at (290, 300), although the host had put the button in front (`Controls.Add(button1)` before `counterControl`): the frame is `root.DrawToBitmap`, and `Control.DrawToBitmap` draws a container's controls in reverse order (its documented limitation), so the front control was painted first and covered, and Send to Back seemed to bring it to the front. After the first pass, `DesignerSession.Restack` now draws the visible siblings that overlap again, from the back (the last in `Controls`) to the front, each by its own `DrawToBitmap` copied with `CompositingMode.SourceCopy` inside its parent's client area, and looks into every child with controls right after it (redrawn or not), so overlaps inside a group box, a panel, a tab page or a split container's panel are fixed too; places use `Views()`' arithmetic (window origins against the root's). The frame reports the count (`DesignerFrame.Restacked`, 0 from an older host), so a form without overlaps is provably untouched. Which controls are drawn again and in what order is `Restacking.BackToFront`, geometry over the bounds; a control that can't be drawn alone (GDI+ refuses its bitmap, or runs out of memory) keeps the first pass's pixels and is logged, so the frame stays ([ADR 0073's amendment](adr/0073-windows-forms-designer.md#06-overlapping-controls-drawn-in-their-order)). Tests: `WinFormsDesignerRestackTests` and `PngPixelsTests` (every OS; the reader also matched Pillow on a website screenshot); on Windows only, `WinFormsDesignerHostTests.A_control_dropped_on_another_is_drawn_in_front_of_it_and_follows_its_order`, `…_inside_a_container_is_drawn_in_its_order` (committed first, without the fix, to be run red on Windows) and `Forms_without_overlapping_controls_are_drawn_once`, and the `winforms.designer` smoke step, which moves button1 onto the counter, checks the region and the count and saves `winforms-designer-overlap.png`. None of the Windows tests or the smoke step could run here (Linux): they compile, and need a Windows run, red on the tests' commit and green on the fix's, before the change is called validated; until then M34h's item stays open with its `TODO(issue)`.
- 2026-10-21: the Windows Forms designer's context menus, Edit's commands, Select All, Paste and Lock Controls are the classic IDE's (#67, part 2), as the maintainer approved the design (D40, `WinFormsDesignerMenus.dc.html`, twelve questions). The surface's menu (built from the menu registry, `winforms/surface`) has the component's verbs and Show Smart Tag in one group (a disabled verb grayed, none for a multi-selection), View Code, Bring to Front, Send to Back, Align to Grid, Lock Controls (a check entry, no icon: a rule's new `Checked` clause), Select '<parent>' (a split container's panel by its name), Cut, Copy, Paste, Delete and Properties; Align, Make Same Size and Tab Order left it for Format and View, as there; a tool strip item gets it meanwhile; a tray item's menu has View Code, the clipboard, Rename and Line Up Icons and Properties, the tray's background Paste then Line Up Icons. Its entries are designer-bound commands (`winforms.cut`, `copy`, `paste`, `delete`, `selectParent`, `lineUpIcons`, `lockControls`) on the selection, enabled by eleven context keys as the classic command set enables them (a selection with the form counts as empty; Format by the selection's shape). The verbs (`designer/actions`' new `verbs`, in `MenuCommandService.EnsureVerbs`' order) are fetched as the selection settles and on a right press, and given 300 ms when the menu opens. Edit → Undo, Redo, Cut, Copy, Paste and Select All act on a focused designer; Select All takes every component but the form; Paste goes into the nearest container, a split container's panel included. Lock Controls is the control designers' design-time `Locked` (the protocol's new nullable `locked`; the host skips a component without one, so a form with a context menu strip locks), checked while the form or one of its controls is locked and toggled to the opposite for every lockable component in one host change; the host writes it as the default `.resx`'s `name.Locked` metadata and reads it back at load; a form without a `.resx` gets the empty one written and held first, so the lock undoes in one step. A locked control isn't moved, nudged or resized (no grab handles; a 12 px lock tile on its corner), Align and Make Same Size keep a locked primary as the reference, and Format moves only unlocked controls ([ADR 0073's amendment](adr/0073-windows-forms-designer.md#06-the-context-menus-and-locked-controls)). Red first on today's code: `WinFormsDesignerMenuShellTests.Edit_menu_commands_act_on_a_focused_designer_and_paste_goes_into_the_nearest_container` timed out at its first Edit → Paste (Edit's commands did nothing in the designer); with the change it passes, with the class's five new facts (the menus' entries, labels, icons and enablement; the entries acting on the designer; Lock Controls' toggle, metadata and undo; a locked primary as Format's reference; a form without a `.resx`), `WinFormsDesignerServiceTests`, `MenuRegistryTests`, `CommandSweepTests`, `WinFormsDesignerCodeTests` and the designer's other shell test classes, on Linux. Windows only and not run here: `WinFormsDesignerDepthHostTests.Locked_is_the_resx_metadata_both_ways`, `Context_menu_verbs_are_the_classic_ides` and Locked in the snap-data test, and the smoke step `winforms.designerMenus`. Validated on Linux; Windows and macOS not run here. Deferred, with a `TODO(issue)` and rows under [Deferred work](#deferred-work): a tool strip item's classic menu, icons for the rest of Format, the Dock text's overlap and contrast, a new `.resx`'s project item in a non-SDK project, a new culture's `.resx` in the undo step, a split container panel's properties, the OS clipboard, and one undo step for a multi-selection's z-order.
- 2026-10-22: the Windows Forms designer's Properties window works as the classic IDE's (#68), as the maintainer approved the design (D41, `PropertiesWindow.dc.html`, twenty questions). The designer host describes each property's parts eagerly, two levels deep, from its `TypeConverter.GetProperties` with a real type descriptor context, its editor kind from its `UITypeEditor` (after bool, Anchor and Dock, before flags and enums), its standard values read with that context (a component reference lists `(none)` and the form's components), `CanResetValue` and whether a value outside the choices can be typed; a dotted path (`Font.Bold`) is set through the parents' `CreateInstance` (or on a reference-type parent), so the code gets one assignment of the whole value, and a converter's refusal is the request's error with its message (the protocol's additive `subProperties`, `canReset`, `choicesEditable` and six editor kinds; `DesignerPropertyMerge` for a multi-selection; `AutoCompleteCustomSource` as a string collection). The shell's `PropertyGridViewModel` and `PropertyGridView`, one virtualized grid refreshed in place by each row's path, are the Properties window's for every source and the collection editor's: collapsible categories that stay so, expandable rows, Categorized and Alphabetical sorted as the classic IDE sorts, the toolbar in its order, Property Pages for projects and the solution, the component selector, 22 px rows with the chevron gutter, set values bold in the value cell, the arrow and "…" on the selected row, a 45 % split and a 76 px description that both drag, Reset and Description on the row menu, double-click to cycle, the keys (Up, Down, Left, Right, Enter, Esc, F4 and Alt+Down inside the grid), the invalid-value dialog (OK back to the text, Cancel the old value), drop-downs for choices (cursors drawn), flags, Dock and Anchor, colors (Custom, Web, System, Define Color), alignment, multi-line text, shortcut keys and dates, and the font editor, String Collection Editor and Select Resource as panels in the in-window dialog's frame; `(DataBindings)` nests in Data and Locked is left out; the grid reads the values again after a reload of the code ([ADR 0073's amendment](adr/0073-windows-forms-designer.md#06-the-properties-window-as-the-classic-ides)). Tests on Linux: `PropertyGridTests`, `PropertyGridViewTests`, `WinFormsPropertiesShellTests` (eleven facts on the fake host with the real host's shapes, through the real build and C# hosts), `WinFormsDesignerPropertiesProtocolTests`, the service round trip, `WinFormsDesignerCodeTests`, the designer's other shell test classes, `LocalizationCatalogTests`, `IconColorTests` and the theme inspection in `PolishTests` pass. Windows only and not run here: `WinFormsDesignerPropertiesHostTests` (compiled) and the smoke step `winforms.properties`. Validated on Linux; Windows and macOS not run here. Deferred, with a `TODO(issue)` and rows under [Deferred work](#deferred-work): Modifiers, GenerateMember and Locked in the grid, a multi-selection's events, an event's drop-down of methods, `(ApplicationSettings)` and `(Advanced)` bindings, component editors and the cell style builder, deeper parts, a search box and the grid's sizes and sort mode kept, and the real host's code strings confirmed on Windows.
- 2026-10-22: #82, the data tip as the classic IDE's (D44), built in steps on `claude/data-tip-06`. The layout: the hover's data tip is a header over the expression (`DataTipHeader`: chevron, the kind's icon from the editor's semantic token, the name over the code's, the View drop-down, the value in a box) in the editor's hover popup, and each expanded level a tip of its own (`DataTipPanel`), a popup inside the header's so a click in it doesn't light-dismiss the header, placed against the text view by `DataTipCascade`: 24 px in, its top on the expanded row's bottom edge, all of them upwards once the first doesn't fit under the header, moved left near the right edge with values trimmed sooner. Rows are 20 px with a shared name column and a separator, values trimmed at 400 px with the whole value in the tooltip, 15 rows before a tip scrolls, the type in the name's tooltip. A child tip opens on the pointer resting 400 ms on a chevron, a click or `Right`; moving to another row closes it. The header passes a double-click (select the word), `Ctrl+Click` (Go to Definition) and the wheel (scroll, close) on to the text view at the same point, and `Ctrl` held fades the tips and passes the pointer through (`KeepsQuickInfo` now keeps them while the pointer heads for any of them). `TextEditor.ScrollToVerticalOffset` doesn't move AvaloniaEdit 12's scroll viewer, so the wheel scrolls the `PART_ScrollViewer` itself. Headless tests run on the scripted adapter's new `inspect` script (`ScriptedInspection`: a paused program's variables, evaluations, edits and steps); the smoke test's `debug.dataTip` step hovers `args` and opens its elements. Grouping and icons: netcoredbg sends no kind or visibility, so the companion's `typeDisplay` result gained a member list (`TypeMember`: kind, access, static, declaring type and module, can-write, declared type; base types walked through generic definitions; explicit interface implementations by their metadata names, as netcoredbg names them; indexers, whose rows netcoredbg fills with a `TargetParameterCountException`, dropped), and `VariableGrouping` (Workbench) turns netcoredbg's flat list into rows: public members and the non-public members of modules `DebugService.IsUserCode` says are the solution's (the adapter's `isUserCode`, else a module named as one of its projects or built under one's folder) inline in name order with a lock badge (`Icon.Badge`), a library's under Non-Public members, netcoredbg's Static members last, "name (Owner)" duplicates matched by their owner; without a list (a remote program) nothing moves and kinds are guessed from names. A getter that threw (an exception value where the declared type isn't one) reads "threw Type: message"; `<error>` reads "Couldn't evaluate" with Re-evaluate. New icon kinds `symbol-raw-view` (eng/icons/symbol-icons.py) and `visualizer` (a stroke drawing: Fluent 1.1.344 has no 16 px table search), both Blue. Recorded netcoredbg output for the tests comes from the Debuggee's new `--datatip` scenario (`DataTipDebuggerTests.Record_the_data_tips_fixtures`). Collections: `CollectionViews` (Workbench) reads List, Dictionary, HashSet, Queue and Stack from their fields by a field table per runtime (.NET Core's `_items`/`_size`, `_entries`/`_count` with a free slot's `next` below -1, HashSet's `Value`/`Next`, `_array`/`_head`/`_size`; .NET Core 2-3's HashSet `_slots`/`_lastIndex`; the reference source's `entries`/`count` with a free slot's hash code -1 and HashSet's `m_slots`/`m_lastIndex`, for .NET Framework and Mono), giving up on unknown fields (the raw members show); elements are set in their array when the slot's name is the index (a List's), else by evaluate name (netcoredbg's setExpression takes `stack._array[2]` and `properties._entries[1].value`). Raw View holds the grouped raw members. Grid reads Dictionary and HashSet through the views (no instance `ToArray()`), and an element past the first 60 gets its `[DebuggerDisplay]` when it scrolls into view. Recorded netcoredbg answers on .NET 6, 7, 8, 9, 10 and 11 (a net6.0 copy of the scenario run on each runtime); the .NET Framework and Mono fixtures are written from the reference source's fields (the .NET Framework engine runs only on Windows, and no Mono was at hand). Deferred, with a `TODO(issue)` and a row in [Deferred work](#deferred-work): type proxies in general, Results View, and a remote program's metadata. Editing and changes: values are edited in place (`ValueEditor`: a box swapped in on a click, `F2` or `Enter`; `Enter` sets through `VariableEditing.SetAsync`, `Escape` cancels, the engine's error keeps the box open with its message in a popup under it); `VariableEditing.ReadOnlyReason` opens no box for a property without a setter, a constant or a read-only field (the member list's `canWrite`) or an adapter without `supportsSetVariable` (the Mono engine), and the value's tooltip says why. `StopValues` (Workbench) keeps each evaluate name's value at the last stop it was seen at, so a row, a header or a pinned tip whose value differs is red. Any row with an evaluate name pins (groups and "name (Owner)" duplicates don't); pinned tips are `DataTipHeader`s with an unpin strip in the pinned layer, expanding into a `DataTipCascade` whose child tips follow the header as the layer moves it, muted and closed while the program runs, stacked per line; the store keeps each tip's type and reference from its last evaluation. The diagnostics strip: the hover's diagnostics (Quick Info's own view: the code's link, the message, Fix, Other Fixes) in a popup of the cascade's, at most 470 px wide, 2 px above the header, under it once the child tips open upwards; placed again once laid out in its window, and part of the bounds that keep the hover open. The variable windows: Locals, Autos, Watch and QuickWatch are a `VariableRowList` (a Name | Value | Type header with splitters over a `ListBox` of the expanded tree flattened depth first, each row's indent inside its name cell, so the Value and Type columns stay put); rows reuse the data tip's icons, View button, Re-evaluate and `ValueEditor` through a small `IDataTipHost` (`VariableRowActions`), so the modal "Set" dialog (`VariableActions.AskValue`) and the `TreeView` editing support are gone. `ExpansionMemory` keeps what's expanded by evaluate name (a group or Raw View by its parent's key and name), so Locals' new rows at a stop, a watch's reloaded members and QuickWatch's re-evaluation open again what was open. A watch that doesn't evaluate is an error row (the error icon, the error color, never red as changed); the windows' roots are tracked by `StopValues` too. The smoke step `debug.dataTip` also expands `args` in Locals and checks the Value column's alignment (`smoke-test-locals.png`). In the real window the hover's header and child tips are windows of their own, whose content inherits Avalonia's 14 px from its `PopupRoot`, not the main window's 12 px: `Border.dataTip` and `Border.dataTipHeader` set `Shell.FontSize.Body` themselves (the header was placed at its 12 px width, then moved a frame later at its 14 px one). The smoke step checks the text size, the header on its line and in the text view after a rendered frame, its name over the code's where there's room (line 9's `args`), and at the text view's right edge where there isn't (line 4's, in the 1280 px window).
- 2026-10-22: Hot Reload while debugging a Blazor Web App (#75, the maintainer's 0.6 request, [ADR 0040's update](adr/0040-hot-reload-while-debugging.md#update-2026-10-22-a-blazor-web-apps-webassembly-components-while-debugging-06)): F5 with `debug.hotReload` on had applied no edits to a Blazor Web App, because netcoredbg launched the server with no `dotnet watch`. The server now runs through Start with Hot Reload's plan, netcoredbg attaches to the app `dotnet watch` starts (an owned attach: Stop ends it, a failed start only detaches), the page joins under js-debug, and `WatchedServerSession` follows `dotnet watch`'s restarts: it detaches on "Restart is needed" (a server held at a breakpoint otherwise outlived the restart on Linux and macOS and kept the port, reproduced in the spike), attaches to the next server, and ends any orphan. Files `dotnet watch` reports updated leave the server's breakpoints with a reason; the refusal is said once with Restart. Gates: SDK 10.0.400 or later, no breakpoint in the server's `Program.cs`/`Startup.cs`; fallbacks keep the launched session or debug the page alone. With it, task #90: a Blazor Web App's server is the default startup project (not its `.Client`), a missing URL opener no longer ends the IDE from Run's output thread, Hot Reload no longer says "applied" when the browser refused the update, and `debug.hotReload`'s description says what happens. Validated on Linux (spike on SDK 11 RC2 and 10.0.401, shell tests, the maintainer's app through the shell); Windows and macOS by CI's shell tests and smoke step. Deferred (`TODO(issue)`, the Deferred work table): the server's startup code in this mode, three upstream dotnet/sdk items, .NET 11's debugging proxy, older SDK bands.
- 2026-10-21: D37 proposed and implemented for 0.6.0: **New Project is the classic IDE's three-page wizard** ([ADR 0082](adr/0082-new-project-wizard.md), [design](design/controls.md#new-project)). Create a new project (recent templates, search, language, platform and project type filters, rows with icons, descriptions and tags, a missing template pack installed in place), Configure your new project (name, location with recent locations and Browse, the solution, same directory, trust) and Additional information (the framework labeled with its support, the chosen framework's template options, authentication, HTTPS, container support, Aspire), in a window owned by the main window that asks everything itself; `dotnet new` runs in a neutral folder with `--no-restore` and the trusted solution restores through the build host. The built-in Templates plugin is retired; its command ids, results and setting are the shell's. The smoke test's `projects.newProject` (0.6.0) proves it in the shipped app. Deferred: remote windows, container OS and build type, Microsoft identity platform provisioning, the MAUI workload and WinUI templates (the Deferred work table).
- 2026-10-22: #86, the Git diff document (D45), built in steps on `claude/diff-document-06`. First its colors, the user's main complaint: the diff panes were bare `TextEditor`s with no colorizer. `GrammarTokenizer` tokenizes each file's real text off the UI thread with a registry of its own (C# and Visual Basic into the editor's token types, other languages in their TextMate theme's colors), `SourceLineColorizer` colors each pane line from its file line (`DiffPane.SourceOf`), and the side whose text is the open document's takes the C# host's semantic tokens (`ShellHost.SemanticTokensForAsync`). The merge editor's panes use the same tokenizer. `keyword.operator.expression` (`new`, `typeof`…) now maps to the keyword color. Then the tokens and the changed words: `Shell.Diff.Added.Line`, `.Removed.Line`, `.Added.Word`, `.Removed.Word`, `.Added.WordBorder`, `.Removed.WordBorder` and `Shell.Diff.Filler` in every theme (Classic and Harbor as drawn; Graphite, Daylight and Ember made the same way from Harbor's offsets; High contrast's fills are the background, borders only), gated by `contrast-pairs.txt` (`Shell.Editor.Foreground` at 4.5:1) and `PolishTests.The_diff_fills_keep_the_syntax_colors_readable` (the design's syntax colors at 3:1); `DiffRenderer` replaces the hard-coded alpha brushes and hatches filler rows; `WordDiff` widens a character diff of each paired row to whole words. Then the layout: a toolbar after the merge editor's (Next and Previous Change, `F8`/`Shift+F8` as `git.diff.*` commands while `focusedView == diff`, the count of changes, which are runs of changed rows (`DiffRows.Changes`), and the removed and added lines), the gear menu (Side by Side and Inline in `git.diff.layout`, Refresh, Open the file), a `DiffPaneView` per side (header, navigation bar row on the open document's side through `NavigationBar`'s new `INavigationSource`, status bar with the zoom box on the left), `DiffLineNumberMargin` counting each file's own lines (two columns inline), the splitter's ratio and each pane's caret and scroll kept in the view model across tab switches, and `GitService.ShowBytesAsync` so a side's encoding and BOM are its blob's. Then staging: `DiffPatch.Build` makes a change's (or the selected lines') patch from the rows over the index's and the saved file's bytes (forward to the index, or in reverse to unstage and discard), applied by `GitService.ApplyPatchAsync`, so two changes in one git hunk stage separately (the old `ApplyToLinesAsync`, which matched rows to git's hunk and stopped after the first, is gone); the registered `git.diff.*` staging commands (no default keys) on the context menu and the palette, Stage All, Discard All… and Unstage All on the toolbar, `DiffStagingMargin` behind Show Staging Controls (`git.diff.showStagingControls`, off) with the new `staging-controls` icon (Fluent `add_subtract_circle_16_regular`, Blue); the working-tree side is the open buffer and every action saves first, then checks the saved text against the drawn one; Discard Change… and Discard Selected Lines… ask first; the diff refreshes itself on edits, saves, `IndexChanged` and `StatusChanged`. Last, Summary (`DiffRows.Folds`: unchanged runs that would hide four rows or more after three of context, one fold line per side in step, opened by a click or Enter), the size limit (over 10 MB or 100,000 lines: Compare Anyway), binary files (each side's size) and the states instead of "No changes" (E1, E5, E6). Deferred, each with a TODO(issue): CodeLens and diagnostics on the working-tree side, editing inside the diff, Ignore Trim Whitespace, image previews of binary files, and the classic IDE's project drop-down.
- 2026-10-22: Classic's editor colors follow the classic IDE (#83, D47, [ADR 0077's amendment](adr/0077-theme-families.md#amendment-2026-10-22-classics-editor-colors-follow-the-classic-ide), [the values](design/shell-themes.md#classic-06)). With the document view's 0.85 opacity gone (#121), the measured differences remained: Classic Dark's control keywords `#D8A0DF`, comments `#57A64A` (XML doc text, Razor's and markup's comments too), strings `#D69D85`, line numbers `#8A8A8A` with the caret line's number `#CCCCCC` (a new token, `Shell.Editor.LineNumbers.Current`, drawn by `CurrentLineNumberMargin`), CodeLens `#A1A1A1` (a new token, `Shell.Editor.CodeLens.Foreground`, which it shared with inlay hints) and the current line `#272727`; Classic Light and Blue's control keywords `#8F08C4`, with gray line numbers, the caret line's number and CodeLens assumed from the Dark values' contrast (no Light screenshot was measured). Grammar-colored text follows in Classic. Bracket pair colors default to off in Classic and on in the families: the setting's descriptor is registered again with the active family's default. The families keep their colors, their control keywords pinned to the values they had. `ClassicPaletteTests`; `EditorTextColorTests`, `RazorColorTests` and `NavigationDepthTests` updated. Validated on Linux only (headless tests).
- 2026-10-22: Classic's rounded corners (#84, D46, [the design](design/controls/RoundedCorners.dc.html), [ADR 0077's amendment](adr/0077-theme-families.md#amendment-2026-10-22-classics-rounded-corners)), on D47's palette: one 4 px radius on cards, tabs and controls (D33's 2 px superseded), 6 px gaps on the window's color and around the dock area; the document well one card holding its tabs (a `DocumentDockControl` control theme), the selected tab outlined and open into the active document's frame (`TabStripEdge`, square joins: the curved feet are `TODO(issue)`), the selected tab of other groups outlined at 3:1, the focused tool window framed in the accent with its caption on the card, the toolbar a card as wide as its buttons, rows inset 3 px with Solution Explorer's pill, the selected tool tab hanging from its window, a 3 px bar on auto-hidden tool windows' tabs (the open one's accent, the hover radius and the panel's shadow are `TODO(issue)`); menus 6, dialogs and Code Search 8 and tooltips the control radius in every family; popup windows fall back to the window's color where corners can't be transparent (X11 without a compositor, the new smoke step `shell.roundedCorners`, which failed on Xvfb before the fix). Harbor, Graphite, Daylight and Ember keep their shapes (their visual trees compared before and after). `RoundedCornersTests`; `ThemeFamilyTests` updated. Validated on Linux only (headless tests, and the smoke step on Xvfb from the Debug build).

- 2026-10-22: a narrow window, the maintainer's report against 0.6 on Windows ("the top bar is not collapsed and the window buttons overlap", with the classic IDE's narrow window as the reference). The title row's grid gave its Auto columns their full width whatever the window's, so the drag area went to nothing and the menu ran under the caption buttons; the standard toolbar's `WrapPanel` took a second line. The title row is now a `TitleBarPanel` that always keeps the caption buttons' room and 40 px of drag area at the first row's right end; as the window narrows the solution's name trims, the search box shrinks to its icon, then the menu's `TitleMenuPanel` wraps onto a second row with the search box at its end (Left and Right still walk the menus across the wrap). The extended title bar stays 32 px, the caption buttons' height, and the second row's empty parts drag the window too. The toolbar is a `ToolbarGroupsPanel`: one row whose items fold from the right into a "…" drop-down per group (`ToolbarPanel`'s overflow entries). `NarrowWindowTests` check 1400, 1000, 800 and 650 px with and without the caption buttons' room, and the smoke test's `shell.narrowWindow` resizes the real window. Validated on Linux: the headless tests, and the smoke step in a real window on Xvfb (without a solution); not yet on Windows or macOS. The first fold counts its "…": a hidden control measures as nothing, so when the row first folded (650 px after 800 px, where nothing had), it made room for the items but not the "…", which the row clipped (CI's smoke: More commands at 627 in a row ending at 646); the panel now measures the drop-downs it shows and folds again with their width, and the check (`TitleAndToolbarProblems`, `NarrowWindowTests`) holds items to the row's end, which clips, not the window's.
- 2026-10-22: NuGet's verified-owner badge (#78 item 4), as the maintainer approved the design (D39, `PackageManager.dc.html`, twelve questions). The build host passes nuget.org's search `verified` (NuGet's `PrefixReserved`) on as `PackageSummary.Verified` only for a result from an https source on exactly `api.nuget.org` that is the one source package source mapping lets serve the id among those searched (`VerifiedOwner`: nuget.org searched by itself, or the id mapped to it alone), so a mirror's or an upstream feed's flag never counts, and All sources with several sources and no mapping shows none. `PackageDetails.Verified` follows the version shown: the details' source is that nuget.org and nuget.org says verified, from the Browse row's flag (`PackageDetailsParams.Verified`) or, from Installed, Updates and Consolidate, one `packageid:` search beside the metadata (false, silently, offline or when it fails). Question 10's fix is in: search and the details leave out copies from sources the mapping doesn't send an id to (the global packages folder stays offline), so the Version box of a badged package lists only nuget.org's versions; the details of an id no enabled source may serve say so. The shell draws Fluent's `checkmark_starburst_16_filled` (kind `verified`, Blue) at 14 px, 4 px after the row's ID in a panel docked left (a long ID trims and keeps it) and after the details' heading (`LineHeight` 24, 5 px down), with the tooltip and "verified owner" as drawn; the row's name ends ", verified owner". Tests: `VerifiedOwnerTests` and `PackageVerifiedOwnerTests` (a mock feed as nuget.org through `CODALUS_NUGET_ORG_INDEX`, another as a mirror), `PackageVerifiedBadgeTests` (layout, tooltip, names, and the badge's color and 3:1 in every theme, selected and not). The design's four gaps of today's view are deferred (TODO(issue), [Deferred work](#deferred-work)).
- 2026-10-21: two of M34h's open control-set items built for 0.6 (task #78; [m34h](checkpoints/m34h.md#the-control-set), [design/controls.md](design/controls.md#classes)). A combo box's list draws the design's check beside the chosen row in a 16 px column kept on every row (`ComboBoxItem` gets a control theme of its own, since Fluent's template is one presenter); the editor's navigation bar and history boxes (`ComboBox.history`: Find and Replace's Find what and Replace with, whose lists are what was typed before) opt out on purpose, recorded in the design's differences, and the other editable ones (Look in, File types, Counters' process box) keep the check. Every tab strip gets the design's line under it, in a new token, `Shell.ViewTabs.Rule`, in all sixteen themes (the mockups' soft border, which wasn't a token: Classic's and Harbor's values from the mockups, the derived families' from their `Shell.Grid.Rule` and Harbor's High contrast), covered by the selected tab's underline: `TabControl` gets a control theme (Fluent 12.1.3's template with the strip in a border that draws the line, on top for a bottom strip), and the four `TabStrip`s used as tabs (Find Results' pages, HTTP Response, Find and Replace, Code Search) take a new `TabStrip.viewTabs` class in place of their own item styles, so Find and Replace's and Code Search's tabs now have the set's look (Body size, 28 px, the accent underline). The gallery shows an open list, a history, a `TabStrip.viewTabs` and a bottom strip, in a window tall enough for the whole page (1280 × 1650, which `ControlSetTests` checks). The website's Find in Files, Code Search, HTTP, profiler and EF Core pictures, which show these strips (EF Core's is the model document's Diagram and Debug View tabs), are refreshed from a Linux smoke run of the change (Classic Dark, 1280 × 800) with the steps before them that the earlier pictures had (the Error List's counts, the Test Explorer's run, the Blazor app's output), so only the strips changed.
- 2026-10-22: Connect to *agent* (#79, D43, [ADR 0083](adr/0083-connecting-external-agents-from-templates.md), [checkpoint](checkpoints/connect-agents.md)). AI Chat's off and no-provider states offer Claude, Codex, Gemini CLI and GitHub Copilot, and More agents… lists pi, OpenCode and goose too; the dialog checks what the agent needs, installs it with the user's own package manager (Codalus's Node.js only where none can, D-node), signs it in (terminal sign-in is advertised now; Claude's subscription through Claude Code's own login), tests the connection on the dialog's unsaved consent and writes the entry (and `ai.enabled`) only when it passes. `secretEnv` keys live in SecretStorage under the shell's own id, which plugin hosts can no longer name; Disconnect undoes it all. The Options editor and "Update available" are deferred (phase 2).
- 2026-10-24: M50 (0.7) and M51 (0.8) added from the maintainer's list after the 0.6.0 release, with the maintainer's decisions of that day and the facts checked in the code. They take the next free numbers: Visual Basic and F# (M35, M36) are done, and M37–M49 already came after them.
- 2026-10-25: M50 built ([m50](checkpoints/m50.md)), with .NET 11 RC3 added by the maintainer. The 0.6 release's items that need Windows and macOS machines moved to M51 item 5, by the maintainer's decision of that day.
- 2026-10-26: M51 built ([m51](checkpoints/m51.md)) for 0.8.0: external agents across a restart with their model, mode and effort; AI in quick actions, the Error List and the debugger's values; Report a Problem and Suggest a Feature; opt-in OS integration on the three OSes (ADR 0084); M50's platform items profiled and closed or kept with their reports, with the codalus-mac session.
- 2026-10-26: All Repositories for 0.9 ([ADR 0085](adr/0085-all-repositories.md)), from the maintainer's request and decisions of that day. A solution in several repositories shows all of them in Git Changes by default: a tree per repository, Commit All Repos, fetch, pull, push, sync and stash in each with the failures listed, Common branches and each repository's in the branch drop-down, and repositories added or left out with the solution. Deferred, each a TODO(issue) in the ADR: ahead/behind chips on the per-repository branch rows, and LFS badges, hosting and the commit template for the other repositories.
- 2026-10-27: M52 built ([m52](checkpoints/m52.md)) for 0.9.0: tree rows of 24 px (`Shell.Size.TreeRow`), auto-hidden tabs that read top to bottom on both sides, Output's links in `Shell.Link`; a large solution's C# host on the server garbage collector (20 projects or more) and its references loaded in parallel; a restore when design-time builds can't read the packages (projects of another repository restored with another SDK); the pipeline tags again when only failed jobs are re-run.
- 2026-10-28: D48 proposed: **a managed CoreCLR debugger adapter of our own** ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)). Two spikes on ClrDebug and dbgshim: launch, attach and a launch held at runtime startup debug .NET 9, 10 and 11 (breakpoints, locals, func-eval, stepping) on Linux x64 and macOS arm64 and x64; Roslyn deltas apply through `ICorDebugModule2::ApplyChanges`, also to a program attached to later when it started with `DOTNET_MODIFIABLE_ASSEMBLIES=debug`, as `dotnet watch` starts apps. Nothing is built; Windows and Linux arm64 are still to run.
- 2026-10-28: M53 built ([m53](checkpoints/m53.md)): M52's repair restore didn't repair, as the IDE restored a project of another repository in its own folder (with that repository's SDK) whenever one project failed the solution's restore; restores run in the solution's folder now, and leave out the projects that fail them. A missing assets file restores on open; dialogs write `dialog_shown` to the bench events; the build host stays on the workstation collector and the first pass at `ProcessorCount / 2`, measured.
- 2026-10-28: D48's prerequisites ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)): both spikes pass on Windows x64 (.NET 9, 10 and 11), where the launch keeps the exit code too; Linux arm64 skipped. A launch spike picks **a launcher process** (it starts the program through dbgshim, suspended, and reports its exit code) over the held launch with a startup hook clearing the variable: both kept exit codes, stopped on `Main`'s first line and left the program's .NET children alone in 25 runs per runtime on Linux, Windows and macOS, but the hook has to clear libc's environment as well as .NET's, and the runtime's "configured to pause" notice comes after 5 s held.
- 2026-10-28: D48 decided: [ADR 0086](adr/0086-a-managed-coreclr-debugger.md) accepted as proposed, a managed CoreCLR adapter of our own in three phases (the adapter behind `debug.adapter` with netcoredbg the default, launching through a launcher process; Apply Code Changes while debugging; then the default and netcoredbg's removal). Nothing is scheduled yet; the spikes run on Linux arm64 before phase 1 starts.
- 2026-10-28: D48's last prerequisite ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)): the spikes on Linux arm64, on GitHub's hosted `ubuntu-24.04-arm` runner (no arm64 machine for a Remote Control session), pass every check on .NET 9, 10 and 11 RC3, as on Linux x64: debugging in each mode, both launch candidates 75/75, attach 150/150 and Hot Reload through the debugger. Phase 1 can be scheduled.
- 2026-10-28: M54 planned, D48's phase 1 ([ADR 0086](adr/0086-a-managed-coreclr-debugger.md)): the managed CoreCLR adapter behind `debug.adapter`, netcoredbg the default. The maintainer's decisions: the integrated terminal and Windows' console window go through the launcher under the new adapter (a stop on `Main`'s first line, the terminal on macOS); a `debug-codalus` test shard on every pull request runs the debugger classes under it on Windows, Linux x64, macOS and, alone of the shards, Linux arm64; the smoke test runs every debug step but `debug.remote` again under it; the setting is a visible preview; every debugger test passes under it before phase 1 closes, with no skips; M54a (the adapter, two pull requests) and M54b (parity, three).
- 2026-10-29: M54a at checkpoint ([m54a](checkpoints/m54a.md)): `codalus-debughost --clr-dap` on dbgshim with its launcher (merged), then `debug.adapter` (`codalus` a preview, `CODALUS_DEBUG_ADAPTER` over it), DebugService's routing (x64 on Apple silicon and the terminal stay on netcoredbg, saying why) and the `debug-codalus` shard on Linux x64, Windows, macOS and Linux arm64. The parity set's 79 tests found what the shared session lacked on CoreCLR, and the .NET Framework debugger gets it too: thread names, `decimal` and `DateTime`, `setExpression`, a generic base's members with its type arguments, static members, a getter's exception, and the .NET 9+ exception dispatcher's frames above a throw.
- 2026-10-29: M54 done, D48's phase 1 ([m54b](checkpoints/m54b.md)): under the Codalus debugger a program in the integrated terminal or a console window starts there through the adapter's launcher (DAP's `runInTerminal`), stopping on `Main`'s first line and on macOS too; the `debug-codalus` shard runs the Shell's debugger tests and test debugging as well; the smoke test runs its debug steps a second time under the Codalus debugger. The plan's PRs 3 to 5 went in as one. netcoredbg stays the default (phase 3).
- 2026-10-29: M54's last two exit criteria on CI ([run 40819398319](https://github.com/stavroskasidis/codalus-ide/actions/runs/40819398319), a benchmarks dry run on develop): the packages' smoke tests pass with the `.codalus` steps on each package platform, Linux arm64 included, and its sizes are `ok` under the size gate's comparison on every OS (`shell_mb` about 2% over the baseline's median on Linux and macOS, under 5%), run over the run's artifacts; the gate's own verdict, on `master`, is the next stable release's.
- 2026-10-29: M55 planned, D48's phase 2 (Apply Code Changes while debugging under the Codalus debugger), after the maintainer's decisions: Hot Reload's semantics (no remap of active frames); Apply Code Changes, Continue and a save with `debug.hotReload` as the triggers; every program the Codalus debugger runs, a Blazor Web App's server in place included; rude edits ask to restart; a one-time offer under netcoredbg; C#, Visual Basic and Razor; a spike, then M55a and M55b. Roslyn's deltas from `Microsoft.CodeAnalysis.ExternalAccess.HotReload` (MIT, the `dotnet-tools` feed, at the language host's Roslyn version).
- 2026-10-29: Manage Branches ([ADR 0089](adr/0089-manage-branches.md)), from the maintainer's request and decisions of that day: the Git Repository document, as the classic IDE's window. Each repository's branches in folders, remotes, tags, open pull requests and submodules in a tree with a filter, the selected branch's history beside it with its incoming commits, Fetch, Pull or Update, Push and Sync; a double-click checks out, a branch has the drop-down's menu. Git → Manage Branches (`Ctrl+0 Ctrl+R`), Git → Branches, Git Changes' ⋯ and the branch drop-down open it. Deferred, each a TODO(issue) in the ADR: the website's screenshot, a menu location for plugins, and the pull request filters.
- 2026-10-29: Manage Branches after the maintainer's review ([ADR 0089](adr/0089-manage-branches.md#the-history-consolidated-2026-10-29-the-maintainers-review-of-the-first-build)): the repository's and branches' history live in the Git Repository document (View History, View all commits); the history has the classic IDE's columns, Incoming and Local History as rows with the graph, one Filter History box (message, author or commit ID), Show All Branches and the remote branches' and tags' toggles; a commit opens in a tab of its own (its diff, Revert, Reset, Explain with AI); file and line history keep their tab.
- 2026-10-29: M55 done, D48's phase 2 ([m55a](checkpoints/m55a.md), [m55b](checkpoints/m55b.md)): under the Codalus debugger, edits apply to the program being debugged (Apply Code Changes, Continue, a save) wherever it runs, a library it loads later and a Blazor Web App's server under `dotnet watch` included; rude edits ask to restart, with their diagnostics in the Error List; netcoredbg offers the Codalus debugger once. Found on the way: Roslyn's Hot Reload service is internal (the language host publicizes Features' Edit and Continue service instead), mscordbi crashed applying an edit to a program that hadn't stopped yet, a file saved with an edit before the first apply was taken as out of sync, and `Breakpoints.Clear()` didn't reach a running session. netcoredbg stays the default (phase 3).
- 2026-10-30: M56 built ([m56](checkpoints/m56.md)), from the maintainer's request of that day: a C# file keeps its CodeLens rows, empty, from its first frame, estimated from the text by `CSharpLensScanner`, which agrees with the C# host on every lens of the repository's C# files (ADR 0017's amendment). A generated 300-project solution, opened in the headless shell with its UI thread profiled, showed reactions to each project's evaluation that walked every project (Database Explorer's connection discovery, the Solution Explorer's tree, the toolbar, the project contexts): they wait for a burst to settle, run off the UI thread or reuse what didn't change, and the open's stalls went from 15–17 s to about 5 s. After each edit's background pass, the shell no longer indexes the whole solution for Code Search (ADR 0078's amendment), refreshes hidden editors or runs git for writes under `obj/`. Startup has no single-instance wait, checks only the required tools, reads the login shell in parallel and makes restored tabs' editors when they're shown. The costs not taken are the checkpoint's deferred list.
- 2026-10-30: a Blazor Web App's edits under the Codalus debugger ([ADR 0090](adr/0090-blazor-web-app-edits-under-the-codalus-debugger.md)), from the maintainer's report that an edit to their app's Counter page said "applied" while the page didn't change: the debugger had applied it to the WebAssembly client's copy in the server only. `F5` now launches the server under the Codalus debugger, without `dotnet watch`, and the IDE is the browser refresh server the SDK's middleware points the page at, so edits apply to both (.NET 10 apps on SDK 10). The program's `[MetadataUpdateHandler]`s run after each edit through the startup hook, so components the server renders show them. Deferred, each a TODO(issue) in the ADR: SDK 11's browser tools provider (a protocol of its own, found by the test), .NET 8 and 9 WebAssembly apps, CSS and static files, a standalone WebAssembly app's dev server.
- 2026-10-31: the Markdown preview in the editor (ADR 0016's amendment), from the maintainer's request and decisions of that day: a Markdown file's tab shows its text and live preview half and half; the divider resizes them and its chevron collapses the preview to a strip (Markdown: Toggle Preview, `Ctrl+K Ctrl+V`); the two sides scroll each other by proportion; collapsed or not and the width are one state for every Markdown editor, kept in `state.json`. Open Preview to the Side stays. Smoke step `languages.markdownPreview`.
- 2026-10-31: M57 built ([m57](checkpoints/m57.md)), the three suggestions left after M56, from the maintainer's request and decisions of that day. Each JSON-RPC connection writes its messages on its own loop in call order, and the editor hands language services a snapshot, so opening a large file or typing under a whole-text server no longer builds and encodes the text on the UI thread (ADR 0005's amendment). Open Folder lists each folder when it's expanded and lists again only the expanded folders a change touched; `node_modules`, `.vs` and `.idea` show dimmed in the folder view and Show All Files (ADR 0033's amendment). The Git Repository, Commit Details and Compare trees are virtualized rows with Git Changes' keys, and the Git Repository document reads nothing while hidden (ADR 0089's amendment). Screen readers read the eight trees shown as rows as trees.
- 2026-11-01: the Markdown preview renders GitHub's tables (ADR 0016's amendment), from the maintainer's report that a table rendered as one paragraph, with task lists, strikethrough, setext headings, quotes of several lines, hard line breaks, autolinks and images as links; every view that renders Markdown gets them.
- 2026-11-02: default tool window locations ([ADR 0091](adr/0091-default-tool-window-locations.md)), from the maintainer's review of every window's default place and decisions of that day: pages open among the documents (the Plugins page, now with the Plugin Gallery as its Browse tab and Uninstall on the Installed tab's rows; Components; Aspire; Benchmarks), the HTTP Response beside its file, and Notifications, Worktrees, the Task Runner Explorer and .NET Counters on the right; saved layouts (version 2) keep everything else and open the moved windows in their new places.
- 2026-11-02: the HTTP Response fits beside its file ([ADR 0091](adr/0091-default-tool-window-locations.md#the-http-response-beside-its-file-narrow-2026-11-02-the-maintainers-review-of-the-first-ci-pictures)), from the maintainer's review of the first CI pictures: narrower than 720 px its history goes under the response, and a narrow response puts its version, time and size under the status chip instead of under the toolbar; the website's Aspire and HTTP pictures show the new places.
- 2026-11-04: the IDE's tools for agents and a compact AI Chat ([ADR 0092](adr/0092-the-ides-tools-for-agents-and-a-compact-ai-chat.md)), from the maintainer's report that AI Chat was verbose, that agents didn't use the IDE and that the context chips helped little, and the grilling of that day: one catalog of IDE tools for every agent (code intelligence from Roslyn and Code Search's index, builds, tests, running, the debugger and a browser for the web app), approved by `ai.agent.ideActions` (ask once per chat by default), plugins' AI tools (proposed), compact chat by default (`ai.chat.density`), @-mentions instead of chips, queued questions, pasted images for agents that take them, each answer's changed files with Diff and Revert, and redacted tool titles. Validated on Linux; Windows and macOS not yet.
- 2026-11-05: an agent debugging a web app, and actions allowed by default ([ADR 0092's amendment](adr/0092-the-ides-tools-for-agents-and-a-compact-ai-chat.md#amendment-2026-11-05-an-agent-debugging-a-web-app-and-actions-allowed-by-default)), from the maintainer's report on debugging a Blazor Web App's WebAssembly counter through an agent, and the decisions of that day. `ai.agent.ideActions` defaults to `allow` (trusted folders only), and asking adds Always Allow in This Workspace, kept in the user's state. `debug_start`, `run_project` and the browser tools wait for the launch and for a web app to listen, and say the state they left: the address, and which breakpoints are bound. Under the debugger the browser tools drive the debugged page, its browser opened with a DevTools port in a profile of its own, so its breakpoints stop. `codalus mcp` tells agents to check their own changes. Validated on Linux; Windows and macOS not yet.
- 2026-11-10: hosting sessions that end say why, and sign-ins don't churn tokens ([ADR 0093](adr/0093-hosting-sessions-that-end-say-why.md)), from the maintainer's report that the GitHub sign-in kept expiring: a 401 signs out only when GitHub also refuses the token at `/user`, the notification and the Git output give the host's reason and the session's age, and **Sign In** keeps a stored token GitHub still accepts instead of making another (GitHub revokes the oldest beyond ten per user and app). GitLab and Azure DevOps opt in later (`TODO(issue)`). Validated on Linux; Windows and macOS not yet.
- 2026-11-11: M58a built ([m58a](checkpoints/m58a.md)), the Codalus debugger's gaps closed with the adapter still opt-in, from the maintainer's request to make it the default and the ten decisions of that day (D49, [ADR 0094](adr/0094-the-codalus-debugger-by-default.md)). The debugger applies hit counts, logpoints, filters and dependent breakpoints itself; Set Next Statement, Step Into Specific, returned values and frozen threads; `new`, generic methods, object IDs, `[DebuggerTypeProxy]` and Results View in its evaluator, and lambdas, LINQ and Visual Basic through expressions the C# language host compiles against the stopped frame and the program runs; the Disassembly, Registers and Memory windows (Iced on x64, an arm64 decoder of our own); Options › Debugging › Symbols with symbol paths and servers, off until one is listed; Edit and Continue, where an edit made while stopped moves the stopped frames into the new code (ADR 0040's and 0086's amendment); a stop in one of several startup programs pauses the others (ADR 0039's amendment); Windows PDBs through Mono.Cecil's managed reader (ADR 0076's amendment). 32-bit .NET Framework processes move to M58b, with the adapter bundle they need.
- 2026-11-11: M58b built ([m58b](checkpoints/m58b.md)): the Codalus debugger is the default (`debug.adapter` is `codalus`; `netcoredbg` is the fallback for one release), from the maintainer's request of that day. Linux targets over SSH, in containers and in WSL get its self-contained bundle (in the packages beside `codalus-server`, copied with consent) and read display attributes there; x64 programs on Apple silicon and 32-bit .NET Framework programs get builds downloaded as components; remote windows get the same bundle. CI's second debugger shard runs the parity classes under netcoredbg now. Not validated on real hardware: the two downloaded builds.
- 2026-11-11: AI Console, an agent's own CLI in the terminal ([ADR 0095](adr/0095-ai-console-an-agents-own-cli-in-the-terminal.md)), from the maintainer's request for a console like the agents' own beside the Output and the Terminal, and the grilling of that day: a tool window in the bottom group that runs a connected agent's CLI from the PATH under the external agents' gate, with a label that says Codalus doesn't preview its edits, the IDE's tools on a pipe per console where the CLI takes an MCP server for one run (Claude, Codex, GitHub Copilot, goose), tabs kept per workspace that come back with their conversations, Add Selection and Add File that type references, never content, and the AI key, Connect and the menus leading to it. The IDE's tools and resuming for pi and OpenCode, find in a console and remote windows are deferred (`TODO(issue)`). Validated on Linux; Windows and macOS not yet.
- 2026-11-12: CI runs a session under each of the debugger's two downloaded builds (`DebuggerBundleTests`, `NetFxDebuggerTests`), from the maintainer's choice of that day, after M58b left both without one. `win-x86` debugs a 32-bit .NET Framework program on the Windows runner. `osx-x64` crashed on the macOS runner for every x64 runtime, inside dbgshim's search for the runtime; as x64 under Rosetta 2 the debugger now starts programs held in the startup hook and finds the runtime's library itself ([ADR 0094's amendment](adr/0094-the-codalus-debugger-by-default.md)), and with that all six x64 sessions pass there (run 43219397954). The Linux and macOS shards also run a session under their own platform's bundle, and the old-.NET matrix debugs under both debuggers.
- 2026-11-12: the sizes the next stable run's gate would refuse, measured by a manual dry run of the pipeline with benchmarks (run 43271886735), from the maintainer's choice of that day: `shell_mb` and `shell_zip_mb` with the debugger's two Linux bundles (about 38 and 32 MB over 0.12.0), and `markuphost_mb`, 0.12 MB over. They are entries in `benchmarks/accepted.json`. The first dry run reported nothing: a test in its own test job failed (a font lookup, in the ledger with a diagnostic) and stopped it, and it ran beside a pull request's run, which lengthened the macOS queue a nightly then fell out of: a manual run goes when nothing else is running.
- 2026-11-12, and again 2026-11-13: programs of .NET Core 2.0 and 2.1 on Apple silicon. Those runtimes run no startup hooks, which is how the Codalus debugger's x64 build holds a program at its start, and the old-.NET matrix's programs of the two ended before it attached when run through that start. On the 12th they went to netcoredbg's x64 build (the maintainer's choice of that day); on the 13th the matrix ran on macOS (`compat.yml`, run 43337656697) and netcoredbg's x64 build ended with a segmentation fault on every x64 program, while the Codalus debugger's debugged .NET Core 2.2 to .NET 5. So the two are the x64 build's again, which attaches once the program runs and says so before the start ([ADR 0094's amendment](adr/0094-the-codalus-debugger-by-default.md)): a limit of the platform. The matrix's debug rows use the x64 bundle on Apple silicon and say which debugger ran.
- 2026-11-12: the first-run setup asks about AI, welcomes and sums up ([ADR 0096](adr/0096-the-first-run-setup-asks-about-ai.md)), from the maintainer's request to improve the first-time experience and the grilling of that day. It reverses M46's "AI isn't asked about": the setup gains a fifth step, AI, with three ways as cards that carry the same four facts (who answers, what it does, what leaves this machine, what it needs): no AI, which is preselected, a coding agent (the one-click templates, More agents…, why to run one from the IDE and not from a terminal, and its two windows) and the built-in assistant (the declared providers and the two as-you-type switches, unticked). The step writes nothing: only the summary's button applies it, in the main window, where Connect or the provider's key and model prompts open before the start window (`ShellHost.ApplySetupAiAsync`); Skip setup, Esc and closing apply nothing. Also: a welcome page at a first start whose "I'm coming from" (the classic IDE, VS Code, Rider or ReSharper, somewhere else) preselects the keyboard scheme and marks an importer, the editor's font size on a sample on Appearance, and a summary page with four keys of the chosen scheme. People who upgrade aren't asked (What's New, and Help → Set Up Codalus IDE). Deferred, `TODO(issue)`: a sample project and What's New with tips in the start window, a getting-started checklist, a zoom for the whole UI, an agent and a provider chosen together, an importer for Rider's settings. Validated on Linux (`FirstRunSetupTests`, the smoke step `shell.setup` under Xvfb); Windows and macOS not yet.
- 2026-11-13: the IDE's AI features through an external agent ([ADR 0097](adr/0097-the-ides-ai-features-through-an-external-agent.md)), from the maintainer's request that every AI feature, suggestions while typing included, work under the external agents, and the grilling of 2026-11-12: the agent picked in AI Chat answers inline completions, next edit, the commit message, the pull request's text and Fix with AI in text sessions of their own on its connection (no tools, every request refused, context through `AiService`'s boundary), and the actions that open in AI Chat as questions in its chat; no provider needed. Suggestions keep their switches, wait 1 s, and use a small model (picked with Suggestions: in AI Chat, or guessed by its name). Plugins' model requests through an agent, the Options editor for the pick and closing text sessions with ACP's `session/close` are deferred (`TODO(issue)`). Validated on Linux; Windows and macOS not yet.
- 2026-11-13: M59–M64 planned, from the maintainer's list of that day (D50): no telemetry from the tools the IDE runs (M59, first; Avalonia's build task and the .NET SDK's opt-outs are missing from the build host and CI), the IDE's tools for agents, round 2 (M60, second), debugging runtime-async code on .NET 11 (M61, third), then inline values (M62), compose and Aspire services under the debugger (M63) and XAML depth (M64) in any order. The parity matrix's XAML Hot Reload candidate moves to M64, and the candidates table's "Runtime XAML hot reload" row is removed.
- 2026-11-13: M59 built ([m59](checkpoints/m59.md), [ADR 0098](adr/0098-no-telemetry-from-the-tools-the-ide-runs.md)): one helper, `ToolTelemetry`, sets the tools' telemetry opt-outs for every host and tool the IDE starts, the repository's scripts and CI set them, and a source scan keeps it so. D51 records the plan's three answers.
- 2026-11-13: M60 built ([m60](checkpoints/m60.md), [ADR 0099](adr/0099-the-ides-tools-for-agents-round-2.md)): round 2 of the IDE's tools for agents, per-folder consent, progress and setups to copy; the desktop-app tools and the headless mode deferred. D52 records the plan's answers.
- 2026-11-14: M60b built ([m60b](checkpoints/m60b.md), ADR 0099's "What M60b built"): the desktop app driven through the live agent, and `codalus mcp --folder`. D52 updated.
- 2026-11-13: M61 built ([m61](checkpoints/m61.md), [ADR 0100](adr/0100-debugging-runtime-async-code.md)): stepping across `await` in state-machine and runtime-async code under the Codalus debugger; runtime async's limits recorded. D53 records the decision after the spike.
- 2026-11-14: M61b built ([m61b](checkpoints/m61b.md), ADR 0100's "What M61b built"): the async call stack for state machines; two races in M61's async stepping fixed on the way (docs/ci-flakes.md). D53 updated.
- 2026-11-13: M62 built ([m62](checkpoints/m62.md), [ADR 0101](adr/0101-inline-values-while-debugging.md)): inline values while debugging, from the language host's `textDocument/inlineValue`. D54 records the plan's four answers.
- 2026-11-13: M63 built ([m63](checkpoints/m63.md), [ADR 0102](adr/0102-services-under-the-debugger.md)): compose fast mode, every compose service and Aspire project under the debugger, one restarted or debugged alone; profiling in containers deferred. D55 records the plan's answers.
- 2026-11-14: M63b built ([m63b](checkpoints/m63b.md)): compose services profiled in their containers through a diagnostics socket in a mounted folder (D55, the maintainer's decision of that day); M21a's deferred remote profiling closed for compose services in fast mode on a Linux engine.
- 2026-11-13: M64 built ([m64](checkpoints/m64.md), [ADR 0103](adr/0103-xaml-depth.md)): XAML Hot Reload, rename across C# and XAML, Extract Resource and Style, generate from use, failed bindings in the Error List; XAML breakpoints deferred. D56 records the plan's answers.
- 2026-11-14: M64b built ([m64b](checkpoints/m64b.md), [ADR 0103](adr/0103-xaml-depth.md#what-m64b-built-2026-11-14)): XAML breakpoints through the live agent (`Debugger.Break()` from the agent, shown at the XAML line by `DebugService.StopExplainer`), Break When Value Changes, break at a failed binding, the style explanation (Avalonia; WPF on Windows); fixed the live agent loading into the Codalus debugger's launcher under F5. Binding values while stopped stay deferred.
- 2026-11-15: .NET MAUI's native tools ([ADR 0104](adr/0104-maui-native-tools.md), the maintainer's request): the Android Device Manager, the Android SDK Manager (licenses shown before installing), the adb Command Prompt and the Device Log, in Tools → Android and as a toolbar group; Open Simulator and Open Xcode on a Mac; an Android SDK only an administrator can change (the classic IDE's, under Program Files) is changed elevated on Windows and with sudo elsewhere.
- 2026-11-15: M65 planned (D57), from the maintainer's question of that day, whether Codalus IDE can be released as 1.0: not yet. After 0.14.0, `develop` moves to 1.0.0 under a feature freeze until five nightlies in a row pass on every OS, every open flake and bug is fixed, M34 is closed for 1.0, the 1.x promise is written down, and one validation pass has run on every platform. netcoredbg stays in 1.0 as a fallback; Windows signing follows in 1.0.x.
- 2026-11-19: the branch drop-down's tabs and tree, from the maintainer's request and decisions of that day: Git Changes' branch drop-down has **Local** and **Remote** tabs, each with the count of its branches the search shows, every open on Local; its branches in folders by their names' `/` parts (the tree view, the default) or a list (a toggle beside the search box, kept in `git.branchPicker.view`); folders collapsed but for the current branch's path, what is expanded kept while the IDE runs for each repository and tab, a search expanding the paths to its matches and its end putting them back; a remote's group only with several remotes; with all repositories shown, Local has Common branches and each repository's local branches, Remote each repository's remote branches (`GitBranchPickerViewModel`, `GitBranchPickerView`). Built on `develop` during the 1.0 freeze at the maintainer's request.
- 2026-11-24: Visual Basic forms in the Windows Forms designer ([ADR 0073](adr/0073-windows-forms-designer.md#11-visual-basic-forms)), from a user's report that they didn't open in it, and the maintainer's answers of that day: full parity with the C# designer, events as `Handles` clauses (a form's `AddHandler` read and kept), for 1.1. One model for both languages, a Visual Basic reader and code generator behind the writer C# uses, the classic IDE's .NET and .NET Framework styles written back byte for byte, names that ignore case and are given as Visual Basic gives them (`Button1`), `Friend WithEvents` fields, the project's `My Project\Resources.resx`, Visual Basic's Form and User Control templates, the VB form icon; `samples/WindowsDesktop/WinFormsVbApp`, the smoke step `winforms.visualBasic`.
- 2026-11-24: a Visual Basic form's member written in another case than its declaration's (`Button1.text`) is read as declared, through the compilation, and so is a `Handles` clause's event ([ADR 0073](adr/0073-windows-forms-designer.md#11-visual-basic-forms)): the deferred row of the day's Visual Basic forms, closed.
- 2026-11-25: Solution Explorer's Debug ▸ submenu and programs joining a running debug session ([ADR 0109](adr/0109-start-new-instance-and-programs-joining-a-session.md), #547, the maintainer's answers of that day: full parity with the classic IDE, in steps). On a project that starts (`explorerItemStartable`: Exe or WinExe, or a library with a Roslyn component profile), **Start New Instance** builds it and starts it under the debugger, as F5 would with nothing debugged and, while debugging, as one more program of the running session; **Step Into New Instance** stops it at its entry point (`stopAtEntry`, netcoredbg's and now the Codalus debugger's: the PDB's entry point, an async `Main`'s state machine, once even with a breakpoint on that line); **Start Without Debugging** runs that project. Every one-project F5 session is a session of independent programs of one (`DebugService.LaunchAsync`'s `joinable`), named as before until a second program joins (`CompoundDebugAdapter.NamesSoleProgram`). Restart brings back every program, F5's and each one added; the Processes window's **Terminate Process** and **Detach Process** end one program alone (`DebugService.EndProcessAsync`). Programs on this machine and in WSL join a session of such programs; the other kinds say why and wait for the next steps (Deferred work). Tested by `SessionsTests` and `StopAtEntryTests` (netcoredbg and the Codalus debugger, a state machine's and runtime async's `Main`) and `NewInstanceShellTests` (the submenu, the context key, a join, Restart, Terminate Process). Validated on Linux.
- 2026-11-25: web apps join a running debug session (#547's second step, [ADR 0109](adr/0109-start-new-instance-and-programs-joining-a-session.md#step-2-web-apps-2026-11-25)): `DebugService.StartOrJoinAsync` starts any adapter in the running session of independent programs as one more, or in a joinable session of its own; a Blazor WebAssembly app's page joins as a program (its dev server beside it), and a web app debugged with its page joins as one program, its server and page nested as the compound session ADR 0027 made them (`CompoundDebugAdapter.GroupSlots`, so the nested ids fit an int). F5's web sessions take other programs too. Each program knows whether it was attached to, so Stop ends the launched ones and detaches from the attached ones. Tested by `CompoundDebugAdapterTests` (nested ids at Linux's largest thread id, Stop on a mixed session) and `NewInstanceWebShellTests` (a WebAssembly app and a hosted Blazor app joining an F5 session, in headless Chromium). Validated on Linux.
- 2026-11-25: every kind of program joins a running debug session (#547's last step, [ADR 0109](adr/0109-start-new-instance-and-programs-joining-a-session.md#step-3-every-other-kind-2026-11-25)): attaches (local, remote, in containers, .NET Framework), plugin and folder debug adapters and the Mono debugger start or join through `DebugService.StartOrJoinAsync`, and remote, container and AppHost launches through `LaunchOrJoinAsync`. Start New Instance on a device's, a packaged, a remote window's, an AppHost's or a container profile's project goes through F5's own start for it; Attach to Process and its kin are enabled while debugging and add to the session (`debugCanAddProgram`). Step Into New Instance for a program netcoredbg attaches to in the terminal stops at a temporary breakpoint at its entry point's first line (`EntryPoints`, from the PDB). Tested by `SessionsTests` (an attach joining a launched session; Stop ending one and detaching from the other), `StopAtEntryTests` (the PDB's entry line) and `TerminalLaunchTests` (Step Into in the terminal). Validated on Linux.
- 2026-11-25: sets of startup projects in the toolbar ([ADR 0110](adr/0110-sets-of-startup-projects-in-the-toolbar.md)), from a user's request (#543) and the maintainer's answers of that day: the startup project box lists `<Multiple Startup Projects>` (the unnamed set, kept in the session) and the named sets of the solution's launch files after the projects; the Startup Projects page names, shares and deletes sets in the classic IDE's `.slnLaunch`, `.slnxLaunch` and `.user` files, keeping what it doesn't know; each entry has its own launch profile. M14c's deferred "the toolbar's startup project box shows one project", closed.
- 2026-11-26: the UI's text ([ADR 0111](adr/0111-the-ui-s-text-font-and-scale.md)), from a user's report (#556) and the maintainer's answers of that day: variable fonts (Fedora's Noto Sans) are laid out at the weight they're drawn at, which made bold text look smeared on Linux; text is smoothed the system's way (`workbench.textRendering`: fontconfig, ClearType, grayscale on macOS); the UI's own font family and size (`workbench.fontFamily`, `workbench.fontSize`, also from Fonts and Colors → UI Font…), the size tokens and rows following it; and on Linux a UI scale applied at the start (`workbench.uiScale`); the first-run setup's Appearance step offers them, extending ADR 0096. Native Wayland stays D27's.
- 2026-11-26: Connect finds a version manager's Node.js and the distributions' npm ([ADR 0112](adr/0112-version-managers-node-and-the-distributions-npm.md)), from the maintainer's report of that day (nvm loaded by `~/.bashrc` with fish as the login shell; Arch's Node.js without npx) and their answers: nvm's, fnm's, Volta's, asdf's and mise's Node.js is offered first, preselected, and the entry names the manager (`"node": "nvm"`), resolved at each start; pacman, zypper and apk join apt and dnf, and a distribution's Node.js without npx gets its npm package.
- 2026-11-26: the .NET SDK manager ([ADR 0113](adr/0113-the-dotnet-sdk-manager.md)), from the maintainer's request and answers of that day: **Tools → .NET SDKs…** (and **Manage…** on Check Environment's .NET SDK row, **Manage SDKs…** on Project → .NET SDKs…) lists the machine's .NET folders with their SDKs and runtimes, read from the folders; Microsoft's release metadata, fetched when the window opens or on Refresh and cached for a day (`CODALUS_DOTNET_RELEASES` for a mirror or a folder), gives each SDK's newest patch of its feature band (and whether a release since fixes security issues), each runtime's, and what's available (another channel's SDK, a newer band, runtimes alone; previews and out-of-support channels when asked). Install, Update, Remove and Remove Old Patches change the user's folders directly (`dotnet-install`, deleting the folders) and hand the others to their tool in the terminal (the distribution's package, asked with `dpkg -S`, `rpm -qf` or `pacman -Qoq`; the snap; the `.pkg`'s folders with `sudo rm -rf`; winget), each shown before it runs. Removal takes the runtimes only that SDK brought, with their packs and templates, and keeps a runtime another SDK brought, the newest of its channel in the folder, or the one the IDE's hosts run on; the open solution's SDK and the last SDK of the IDE's folder are refused. A new band's SDK is offered the workloads of an older band. The .NET prompts (a `global.json`'s SDK, no SDK, the IDE's runtime) open the manager with what's needed selected (the maintainer's choice), falling back on Check Environment's install without release metadata. Tests: `DotnetReleasesTests`, `DotnetInstallationsTests`, `DotnetSdkPlannerTests`, `DotnetSdkManagerShellTests`, and the smoke step `setup.dotnetSdks` on `samples/DotnetReleases`. Validated on Linux. `TODO(issue)`: the .NET in WSL and on remote machines (the second pull request, on `IDotnetMachine`); the website's `dotnet-sdks.png` from the smoke step's first CI run.
- 2026-11-27: the .NET SDK manager's layout ([ADR 0113](adr/0113-the-dotnet-sdk-manager.md#the-layout-amended-2026-11-27)), from the maintainer's report that the window was hard to read and the designs in `docs/design/controls/DotnetSdks.dc.html`: layout B, Installed, Updates and Available over one list grouped by folder, with the selection's details and the exact command its button runs; Install and Update run from the details without another question, Remove still confirms; several ways to install are radio choices; no Update All.
- 2026-11-28: .NET MAUI's publish ([ADR 0114](adr/0114-maui-archives-and-distribution.md)), from the maintainer's request and answers of that day: Publish on a MAUI app opens the **Archive Manager** (also Build → Archive Manager) instead of the folder publish page. **Archive** builds the platform SDK's Release publish in the build host: Android's `.aab` and `.apk` with the debug key, iOS's and Mac Catalyst's Xcode archives (`ArchiveOnBuild`, listed with Xcode's own), Windows' unsigned MSIX or self-contained unpackaged app. It shows the app's version and build number, and raises the build number in the project file when that version was archived already. **Distribute** signs a copy for a channel and hands it off (its folder, the store's upload page; nothing is uploaded): Google Play (`jarsigner` on the bundle without the debug signature) and Ad Hoc (`apksigner`) with the user's keystores (created with `keytool` or imported; paths in `<data>/signing.json`, passwords in the OS credential store and passed through the tools' environment); App Store Connect, Ad Hoc, Enterprise, Development and Developer ID through `xcodebuild -exportArchive` with the keychain's certificates and the installed profiles that fit; Windows sideloading (`signtool` with a store certificate, a `.pfx`, or a test certificate made for the manifest's publisher) and the Microsoft Store's `.msixupload`. Tests: `ArchiveTests` (stand-in build and tools on every platform's path), `ArchiveShellTests`, and the smoke step `maui.devices`, which now opens the Archive Manager (`maui-archives.png`). Validated on macOS (the tests and the smoke test); Linux and Windows by CI only. `eng/get-dotnet-x64.sh` now prefers a released runtime over a release candidate installed beside it (a Mac with both got the candidate, and the x64 debugger tests' net11.0 programs didn't start). `TODO(issue)`: uploading to the stores, notarization, app extensions' profiles, timestamped Windows signatures, a CI recipe for archives, and the website's `maui-archives.png` from the smoke step's first CI run.
- 2026-11-30: D11 changed ([#620](https://github.com/codalus-dev/codalus-ide/issues/620)): translations are pull requests into this repository instead of hosted Weblate. A translation passes `TranslationCatalogTests` (keys, placeholders, tokens, access keys) and is offered once it names its language (`language.name`); the display language is English unless the user chooses one, in the first-run setup or Options.
- 2026-11-30: the change peek ([ADR 0008](adr/0008-git.md#amendment-2026-11-30-the-change-peek-staging-and-undoing-from-the-editor)), from the maintainer's request and answers of that day: a click on an editor's change marker, or **Peek Change** (right-click → Git, the palette; no default key), opens the file's working-tree diff inline between the lines under the change, the lines below moving down; the whole file's diff, at that change, with **Stage Lines** and **Undo Lines** (the change at its caret, or the selected lines) in place of Stage All and Discard All. Stage saves first, as the diff's does; Undo puts the index's lines back in the editor as one edit that Undo takes back, without saving or asking (`DiffRevert`, the same result as discarding); either closes the peek, as do `Esc`, × and another click on the marker (`ChangePeek`, `EditorInsights.KeepRoomBelow`, the smoke step `git.changes`).
- 2026-12-01: checkout with uncommitted changes, from the maintainer's request (the classic IDE's **Checkout 'x'** question) and answers of that day: every interactive checkout (the branch drop-down and a branch's menu, Switch Branch, the Git Repository document, a notification's Checkout, and a Common branch with all repositories shown, one question for them all) asks to **bring** the changes (a plain `git switch`; `--merge` when the branch changes a file changed here, said under it as "Conflicts expected" with the files, else "No conflicts expected in checkout"), **stash** them (`--include-untracked`, named "Before checking out x") or **discard** them (`--discard-changes`, new files kept). New files count; a new file the branch has too picks Stash, as nothing else moves it. `git.switchWithChanges` (`ask`, `bring`, `stash`) answers without the question, except when a new file is in the way; discard is only picked in it. During a merge or rebase there's no question (git refuses the switch). AI Chat's switch tool keeps git's own behavior (`GitService.PreviewSwitchAsync`, `ShellHost.GitSwitch.cs`).
