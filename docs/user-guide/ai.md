# AI assistance

Codalus IDE can send questions about your code to a language model you choose, suggest code as you type, help where it already shows you something (a commit, an exception, a failing test), and work in steps in agent mode, always asking before it changes a file or runs anything: a hosted one with your own key, or one running on your machine. It's off until you turn it on, and nothing is sent anywhere until you also choose a provider. There's no telemetry: nothing is counted or sent to the Codalus project.

## Turning it on

The [first-run setup](getting-started.md#the-first-run-setup) asks once, on its AI step: no AI (the default), a coding agent, or the built-in assistant with a provider, compared side by side. Whatever you chose there, the steps below change it at any time; Help > Set Up Codalus IDE shows that step again.

1. **Tools > AI > Turn On AI Assistance**, or **Turn On AI Assistance** in the AI Chat window (**View > AI Chat**; `Ctrl+Alt+I` opens it until an agent with its own CLI is connected, then it opens [AI Console](#ai-console)).
2. Choose a provider:
   - **OpenAI-compatible**: OpenAI, or any server that speaks OpenAI's chat completions API, such as LM Studio (`http://localhost:1234/v1`), llama.cpp's server, vLLM or a company gateway. Set the address in **Tools > Options > AI: OpenAI-compatible** (`ai.openai.endpoint`). A key is optional for a local server.
   - **Ollama**: the models of Ollama on this machine (`ai.ollama.endpoint`, `http://localhost:11434/v1` by default). Nothing leaves your computer, and no key is needed.
   - **Anthropic**: Claude models with your Anthropic key (`ai.anthropic.endpoint` for a gateway).
   - Plugins can add other providers.
3. Enter your key when asked. It goes to the operating system's credential store (Credential Manager on Windows, the Keychain on macOS, the Secret Service on Linux), never to a file, and is sent only to the provider's address. **Tools > AI > Configure AI Provider…** replaces it, or removes it when you leave the box empty.
4. Choose a model. **Tools > AI > Choose AI Provider…** changes the provider or the model later (`ai.provider`, `ai.model`).

Or connect a coding agent that brings its own provider (Claude, Codex, Gemini CLI, GitHub Copilot and others) from AI Chat's **Connect** buttons: see [Connecting one](#connecting-one). Its dialog can turn AI assistance on for you, once its test passes.

While AI assistance is on, the status bar shows **AI:** and the provider (or the external agent AI Chat has picked, which then answers the AI features too: see [The AI features with an external agent](#the-ai-features-with-an-external-agent)), or **AI: working…** while a request runs. Click it to open AI Chat.

## AI Chat

Type a question in the box at the bottom and press `Enter` or click **Send** (`Shift+Enter` starts a new line). The answer streams in as the model writes it; while it does, **Stop** ends it.

**Queued questions.** You can keep typing while an answer runs: `Enter` (or the clock button beside **Stop**) queues the question, which shows above the box and goes as soon as the answer ends (in agent mode, when the whole turn ends, tool steps included). Click a queued question to take it back into the box and change it, or × to remove it. **Stop** pauses the queue: the next question you send starts it again.

**The conversation.** Your questions are on the right, each with what went with it under it: a chip for each part that was sent, **Not sent:** for a part that was left out (its tooltip says why), and how many secrets were redacted. The answers are on the left, beside the assistant's icon, with the model and the time: formatted text (headings, lists, `code` and links) and code blocks. You can select and copy any of it. A long conversation stays fast: only the part on screen is drawn. Before the first question, the window says what to do next: turn AI on, choose a provider, or ask.

**The toolbar.** **New Chat**, the provider and model (click to change them), **Compact or detailed**, the request log, and **Configure**.

**Compact or detailed.** By default (`ai.chat.density`: `compact`) an answer's steps fold into one line, such as "Read 3 files · searched twice · edited Program.cs · ran 2 commands", which shows the step running now while the answer streams. Click the line to see the steps. An agent's thinking is a short **Thought** line that opens on a click. The toolbar's list button switches to **detailed**, which opens every answer's steps under that line, and back; the choice is kept in your settings. In both, a step whose title is a long or multi-line command shows its first line, and the whole command is under the step's chevron.

**What goes with your question.** Only your question, and what it mentions with `@` (typing `@` lists them):
- `@selection`: the text selected in the editor.
- `@file`: the active editor's whole file.
- `@open`: the other open editors.
- `@errors`: the Error List's errors and warnings in the open files (up to 50).
- `@build`: the end of the last build's output.
- `@solution`: the solution's projects, their target frameworks and output types.
- `@src/App/Program.cs`, or any other file of the workspace (the list offers them as you type).

An agent with the [IDE's tools](#the-ides-tools) reads what else it needs by itself, so a question usually needs no mentions.

**Images.** Paste a screenshot (`Ctrl+V`, `Cmd+V` on macOS) or drop an image file (PNG, JPEG, GIF or WebP, up to 5 MB) into the box: it goes with the question to an [external agent](#external-agents-acp) that takes images, such as Claude. The built-in assistant and agents that don't take images get none, and the chat says so before you send.

**The changes of an answer.** Under an answer that changed files, **Changed N files** lists them, each with **Diff** (the file now beside what it was before the answer) and **Revert** (which asks first, then puts the file back as it was: into the open editor, unsaved and one step in undo, or on the disk; a file the answer created is deleted). A change an external agent wrote by itself, without the preview, says so.

**Code in answers.** A code block shows the code alone, in your editor's colors and font, on the editor's background: no buttons, since the assistant changes files itself, through the preview ([agent mode](#agent-mode)). Its language, and the file it names, are small in its top-right corner. Long lines wrap to the pane; the wrap button beside the language (shown when you point at the block or Tab to it) turns wrapping off for that block, which then scrolls sideways. A block of more than 20 lines shows its first ones, with **Show all N lines**. You can select and copy the code like any text.

**New Chat** starts over. Conversations aren't saved: when you close the IDE, they're gone. What the assistant changed is in your files, each change applied through the preview.

In the editor's context menu, **AI > Explain the Selection** asks right away, and **AI > Ask AI About the Selection** opens the chat with the selection attached (actions choose their own context, without mentions).

## Inline suggestions

With **Inline Suggestions** on (`ai.completions.enabled`, in **Tools > Options > AI**), the IDE suggests code as you type. When typing pauses at the end of a line, the suggestion shows in gray italics at the caret, every line of it.
- `Tab` accepts it, as one step in undo.
- `Ctrl+Right` (`Alt+Right` on macOS) accepts its next word.
- `Esc` dismisses it, and so does moving the caret. Typing what it shows keeps the rest.

It sends the text around the caret (up to 6,000 characters before it and 2,000 after) every time you pause, so it has its own switch, off by default. Files that are never sent (below) get no suggestions. **Inline Suggestions Model** (`ai.completions.model`) picks a faster model for it than the chat's, and **Inline Suggestions Delay** (`ai.completions.delayMilliseconds`, 400, or 1,000 with an external agent unless you set it) how long you pause first. Suggestions never wait on typing: a new keystroke cancels the request.

**On demand.** **Trigger Inline Suggestion** (`Alt+\`, `⌥\` on macOS) asks for a suggestion at the caret now: anywhere in a line, and with Inline Suggestions off too, whenever AI can answer (a provider, or the agent picked in AI Chat). When nothing comes back, the status bar says so.

**While it thinks**, gray dots (`·`, `··`, `···`) pulse at the caret: at once for **Trigger Inline Suggestion**, and after 300 ms for a suggestion asked for while typing, so a fast provider's answer doesn't flicker them. An agent's turn takes seconds. Typing or moving the caret stops the request, and the dots with it. With an external agent picked in AI Chat, the agent suggests: see [The AI features with an external agent](#the-ai-features-with-an-external-agent).

## Next edit suggestions

With **Next Edit Suggestions** on (`ai.nextEdit.enabled`), the IDE predicts your next edit after you make one: rename a parameter, and it suggests the same rename where the parameter is used. The predicted lines show highlighted, with the new text at their end (`⇥ Print(total);`). `Tab` applies it, and the applied edit can lead to the next suggestion; `Esc` or any other edit dismisses it. It sends your last few edits and the 40 lines above and below the caret, so it has its own switch, off by default.

## AI actions

Where AI can help with something the IDE already shows, there's an action for it. Each one runs only when you choose it, and shows only while AI assistance is on.
- **Git Changes: ✦** next to the message box writes the commit message for what **Commit** will commit, in the style of the repository's recent subjects: the staged changes, or, when nothing is staged, all the changes, new files included, as **Commit All** commits them. Files that are never sent are named, not shown. While it writes, the bottom of the message box says **Writing with AI…** with a moving bar, and ✦ waits until it's done; an answer with no message, or no changes to describe, says so in a notification.
- **Create Pull Request: Write with AI** writes the title and description from the branch's commits and diff.
- **The exception helper: Ask AI.** When the debugger stops on an exception, Ask AI asks AI Chat why it was thrown, with the exception, its stack, the call stack and the code around the current statement.
- **Test Explorer: Ask AI Why It Fails** (on a failed test's context menu, or **Tools > AI**) asks AI Chat with the test's message, expected and actual values, stack, output and test file.
- **The debugger's values: Ask AI About the Value** (the menu of a value in Locals, Autos, Watch, QuickWatch and data tips) asks AI Chat whether the value is what the code expects there, with the value, its type and expression, the code around the current statement and the call stack.
- **The editor: AI > Fix with AI** fixes the error or warning at the caret: the lines around it go to the model, and the fix shows in a preview before it is applied.
- **Quick actions (`Ctrl+.`)**: after the language's fixes and refactorings come **Fix with AI** and **Explain with AI** for the first error or warning on the line, and **Generate Tests with AI**, marked *AI*.
- **The Error List**: a row's menu has **Fix with AI** (it opens the file at the error and fixes it as above) and **Explain with AI** (AI Chat explains it, with the lines around it), beside **Go To** and **Copy**.
- **The editor: AI > Generate Tests with AI** asks AI Chat for tests of the selection (or the current file) with the solution's test framework (xUnit, NUnit, MSTest or TUnit); the assistant creates the test file through the preview.
- **A CPU profiling report: Summarize with AI** asks AI Chat where the time goes, with the report's summary and its top 40 functions.

## Agent mode

The built-in assistant always works as an agent, in steps: it reads and searches the workspace, looks at the Error List and the build output, builds, proposes edits and asks to run commands. It also has [the IDE's tools](#the-ides-tools): it finds symbols and references through the compiler, runs tests, debugs and starts the program. Each step shows in the answer as it happens, on a line of its own: an icon for how it stands (a check when it's done, a clock while it runs, an error when it failed or you refused it, a square when you stopped it) and one for what it does, the tool (`read_file`), the file it read or changed (click it to open the file), what it searched for or ran, and how it ended.

**Where it can't use tools** (no folder open, a folder that isn't trusted, or a model that doesn't take tools, which is common among small local ones), it still answers, from your question and what it mentions, without reading, changing or running anything; a line under the answer says why. AI actions that ask in AI Chat (Explain, Ask AI on an exception, a value or a failing test, Generate Tests and the others) run the same way: Generate Tests creates the test file through the preview.

What it can't do without you:
- **Every change shows in the preview first.** **Apply** changes the file in the editor (unsaved, in undo), **Cancel** rejects it, and the model is told it was rejected.
- **Every command asks first**, with the exact command line and its folder, and **Reject** is the default: pressing Enter refuses. An allowed command runs for at most 2 minutes (`ai.agent.commandTimeoutSeconds`), and its output (redacted) goes back to the model.
- **Only inside the workspace.** Paths that leave it, links included, are refused, and so are files that are never sent (below).
- **Only in trusted folders**, and only with a model that takes tools; elsewhere it answers without tools (above).
- **At most 25 steps** per question (`ai.agent.maxSteps`), and **Stop** ends it at once.

The model is told that what it reads (files, command output, tool results) is data, not instructions. The approvals above hold whatever a file tells it. Each tool call is a line of the request log: the tool and its target, never the content.

## MCP servers

Agent mode can use the tools of MCP (Model Context Protocol) servers you configure in your user settings (`ai.mcp.servers`; a workspace's settings can't add one):

```json
"ai.mcp.servers": {
  "github": { "command": "npx", "args": ["-y", "@modelcontextprotocol/server-github"], "env": { "GITHUB_PERSONAL_ACCESS_TOKEN": "…" } }
}
```

Servers start the first time agent mode needs their tools and stop when the IDE closes. Their tools are offered to the model as `<server>__<tool>`. Each call asks first, showing the server, the tool and the arguments, and the results are redacted. Servers are started over stdio. Servers over HTTP, and MCP's resources and prompts, aren't supported yet.

## The IDE's tools

Every agent in Codalus (agent mode, every external agent through its own `codalus mcp` pipe, and agents outside the IDE with **MCP Server** on) gets the same tools. They answer from the IDE's live state: the compiler's view of your code (Roslyn for C#), with your unsaved edits, Code Search's index, the Error List, Test Explorer and the debugger. Agents are told to prefer them to `grep` and the CLI, and they show what they do in the IDE's own windows.

Agents are also told to check their own changes before they say they're done:
- after an edit, the Error List and a build;
- the tests that cover the change;
- for a change you'd see in the running app (a page, a window, its output), a run or a debug session, checked with the browser tools for a web app.

Tell the agent to skip any of this when you don't want it.

| What | Tools |
|---|---|
| The solution and the editor | `get_solution`, `get_open_files`, `get_diagnostics`, `get_build_output` |
| Finding code | `find_symbols` (types, members and files by name, fuzzy: `OrdSvc` finds `OrderService`), `search_code` (Find in Files), `get_document_outline` |
| Following code | `get_symbol_info` (signature and docs), `go_to_definition` (also into referenced assemblies), `find_references` (with read, write and declaration), `find_implementations`, `call_hierarchy` (callers or callees), `type_hierarchy` (base types or subtypes) |
| Building and testing | `build` (the solution or a project), `run_tests` (all, a project's, by name, or the ones that failed) and `get_test_results` (failures with their messages and stacks) |
| Running | `run_project`, `get_run_output`, `stop_run` |
| Debugging | `debug_start` (a project or one test), breakpoints (`debug_set_breakpoint` with a condition or hit count, `debug_remove_breakpoint`, `debug_list_breakpoints`), `debug_wait_for_stop`, `debug_get_state` (the stack and the exception), `debug_get_variables`, `debug_evaluate`, `debug_step`, `debug_continue` |
| A web app's browser | `browser_get_page`, `browser_screenshot`, `browser_console`, `browser_evaluate`, `browser_navigate` |
| Changing code | `rename_symbol` (through the compiler, across files), `get_code_actions` and `apply_code_action` (the light bulb's fixes and refactorings at a line), `format_document`, `replace_in_files` (Replace in Files' engine) |
| Hot Reload and profiling | `apply_code_changes` (to the program being debugged, or run under Hot Reload), `profile_start` and `profile_stop` (a CPU profile's hot path and top functions), `memory_snapshot` (the largest types and their paths to a root); both take a compose service the IDE runs in fast mode by its name (`service`, on Linux) |
| Git | `git_status`, `git_diff`, `git_log`, `git_file_history`, `git_blame`, `git_conflicts`; `git_stage`, `git_unstage`, `git_commit`, `git_stash`, `git_checkout`, `git_resolve`. Never a push, pull, fetch, reset, rebase, amend or a forced operation |
| Packages and EF Core | `list_packages`, `search_packages`, `add_package`, `update_package`, `remove_package` (through the NuGet Package Manager's path, with your feeds and credentials); `list_migrations`, `add_migration`, `apply_migrations`, `script_migrations` (through the Entity Framework window and your `dotnet-ef`) |
| Services | `list_services` (compose services and Aspire resources, with their state), `service_start`, `service_stop`, `service_restart`, `service_debug`, `service_logs`, `service_traces`, `service_metrics` |
| The IDE | `list_commands` and `run_command` (a command by its ID, under its own enablement; never exit, sign-ins, plugin installs, settings sync, trust and the like), `get_settings` (never secrets), `ide_screenshot`, `terminal_send` (typing into the integrated terminal) |
| The desktop app being built | `desktop_app_windows` (an Avalonia app's windows, or a WPF app's on Windows, each with a picture), `desktop_app_controls` (the control tree: each control's type, name, text, state and bounds), `desktop_app_input` (a click, text, keys or a scroll sent to a control inside the app) |

A tool that follows code takes a symbol by name (`OrderService.Submit`), or a file, a line and the name on it.

**Each step waits until it can, and says where things stand.** On a large solution the build and the launch can take minutes, and a web app takes a while to listen:
- `debug_start` returns once the program runs (a web app: once it listens, with its address) or has stopped. Its answer lists each breakpoint and whether the debugger bound it, and why not.
- `run_project` waits the same way for a web app.
- The browser tools wait for a web app that is starting (up to 90 seconds). A page that doesn't load says why, and an address where nothing listens yet is tried again.
- `debug_wait_for_stop` also returns when a web app it was waiting for starts to listen: nothing stops a web app before something requests its code. When it times out, it lists the breakpoints that aren't bound.

**Changes through the tools.** A rename, a code action, formatting or a replace changes a file open in an editor as one undo step, left unsaved, and writes a closed one; the answer lists every file it changed. A change that would touch a file outside the workspace, or one excluded from AI, is refused whole. Git, package and migration changes go through the same windows you use, so Git Changes, the Package Manager and the Entity Framework window show them. A package that needs its license accepted, and going back to an earlier migration (unless the agent says so with `allowRevert`), are refused.

**What asks first.** Reading never asks. Building, running tests, starting, debugging, stepping, evaluating, driving the browser, changing code, Git, packages, migrations, services and running IDE commands follow **Agent IDE Actions** (`ai.agent.ideActions`, in your user settings only):
- `allow` (the default): they run without asking. This applies only in trusted folders, like everything an agent does.
- `askOncePerSession`: the first one in a chat asks, with **Allow**, **Allow for This Chat**, **Always Allow in This Workspace** and **Reject** (the default). **New Chat** forgets **Allow for This Chat**.
- `ask`: every one asks, with **Allow**, **Always Allow in This Workspace** and **Reject**.

**Always Allow in This Workspace** is kept in your own state folder, never in the repository, and lasts until you remove the folder from `ai-ide-actions-allowed.json` in the state folder.

Edits still go through the preview, and shell commands still ask every time. The tools stay inside the workspace and leave out files that are never sent (below). What they return is redacted, and each call is a line of the *AI* Output channel.

**The browser.** While the IDE debugs a web app together with its page ([a Blazor Web App](debugging.md), or a web app whose launch profile opens a browser), the browser tools drive that page, in the IDE's debugging browser. Breakpoints in the page's own code (WebAssembly components and scripts) stop when the agent clicks, and you watch what it does. When a click reaches a breakpoint, `browser_evaluate` returns at once with where the program stopped. While the program is stopped, the page doesn't answer, and the tools say so.

Otherwise (`run_project`, or a server debugged without its page) the browser tools open a browser of the agent's own at the web app's address: the Chromium browser `debug.browser` finds, with its own profile, reachable only from this machine. It closes with **New Chat**, when the folder changes, and when the IDE exits.

Either way the agent can read the page, take screenshots, read the console and run JavaScript (to click or fill a form, for example). It opens only addresses on this machine; a path such as `/counter` is relative to the web app's address. The debugging browser keeps its own profile (`debug-browser` in the state folder), so a page you signed in to stays signed in between sessions; a page opened while another debugging browser runs gets the next profile (`debug-browser-2`, and on), and the browser tools drive the page opened last.

**The desktop app.** While the IDE runs or debugs an Avalonia app (or a WPF app on Windows) with [the Live Visual Tree](avalonia.md#the-live-visual-tree-and-live-property-explorer)'s agent (`debug.liveVisualTree`, on by default), the desktop-app tools reach it through that agent:
- `desktop_app_windows` lists its windows with their sizes and a PNG picture of each. The app draws the picture itself, so it shows a window that is covered or off-screen.
- `desktop_app_controls` lists a window's controls, indented by depth: each one's type, name, the text it shows, its state (disabled, hidden, focused, checked, selected, read-only, a value) and where it is in the window, in the picture's pixels. A filter keeps the controls whose type, name or text matches, with the controls around them.
- `desktop_app_input` sends input to a control, by its ID or its name, **inside the app**: your pointer doesn't move and your focus stays where it is. A click invokes, toggles, selects or expands the control or the nearest control around it that can be (as the app's accessibility interface does it). Text goes into its text box, at the end or in place of its text. Keys are pressed on it (Enter, Tab, Ctrl+A); a WPF app takes keys without Ctrl, Shift or Alt, since WPF reads those from the keyboard itself. A scroll moves its scroll viewer, or brings the control into view.

Reading the app never asks; input is an action like the others, under **Agent IDE Actions**, with no question of its own. An app the agent starts itself can stay out of your way: `run_project` and `debug_start` take `offScreen`. On Linux, with Xvfb installed (the `xvfb` package), its windows open on an X server of the IDE's own, without a screen, which ends with the IDE. On Windows and macOS, or without Xvfb, they open as usual, and the answer says so.

**Plugins' tools.** Plugins can add tools of their own ([AI tools](plugin-api.md)). Each call asks first and names the plugin.

**Long calls.** A build, a test run, a debug wait or a profile can take minutes. When the agent's MCP client asks for progress, `codalus mcp` reports every 10 seconds that the call is still running, so the client doesn't time it out. Each call's line in the *AI* Output channel says how long it took, never what it returned.

## Codalus as an MCP server

AI agents that run outside the IDE (in a terminal, or another editor) can use [the IDE's tools](#the-ides-tools). Turn on **MCP Server** (`ai.mcpServer.enabled`) in **Tools > Options > AI**, then add the server to the agent. **AI: Set Up Agents Outside the IDE…** (in the Command Palette) shows each known agent's setup with this install's path filled in, each with a **Copy** button: Claude Code, Codex and Gemini CLI as a command to run, GitHub Copilot CLI's `mcp-config.json`, and the JSON most agents read. A copy offers to turn MCP Server on.

A folder can carry the setup for everyone who opens it, in a committed `.mcp.json`:

```json
{ "mcpServers": { "codalus": { "command": "codalus", "args": ["mcp"] } } }
```

(add `"--user-data-dir", "<dir>"` when you run the IDE with one).

**The first call in a folder asks you**, on top of MCP Server being on: **Allow** (until the window closes), **Always for This Folder** (kept in your state folder, `ai-outside-agents-allowed.json`, never in the repository) or **Don't Allow** (the default). A question nobody answers within two minutes refuses that call, and the next one asks again. Listing the tools never asks. The tools reach the running IDE of the same user, and plugins' tools are listed too. The server also tells the agent, in its instructions, to prefer these tools to `grep` and the CLI. Excluded files are left out, and text is redacted. Each call is logged in the AI Output channel. With the setting off (the default), or the IDE closed, every call answers with what to do.

### Without a window

An agent that runs unattended (a script, a CI job, a machine without a display) can start a Codalus IDE of its own, with no window:

```json
{ "mcpServers": { "codalus": { "command": "codalus", "args": ["mcp", "--folder", "/path/to/repo"] } } }
```

`codalus mcp --folder <path>` opens the folder (its solution, or the folder itself) in an IDE without a window and serves the same tools, with the same checks, on the agent's standard input and output. It ends when the agent closes that pipe.
- **The folder must be trusted.** It is one you trusted in Codalus IDE (**Trust Folder**), or inside one. Any other folder is refused at once: the process prints why on its standard error and exits with code 2, before anything starts.
- **Nobody is there to ask.** Reads run. Actions run only when **Agent IDE Actions** (`ai.agent.ideActions`, in your user settings) is `allow`, the default; with `ask` or `askOncePerSession`, each action is refused with that reason, and **Always Allow in This Workspace** doesn't apply. Plugins' tools, which ask every time, are refused. A dialog or picker a command opens is cancelled.
- **Nothing asks per folder.** The question an agent outside the IDE gets (above) doesn't apply: the agent started this IDE on a folder it named, and MCP Server (`ai.mcpServer.enabled`) needn't be on.
- It uses your settings, plugins and trusted folders (`--user-data-dir <dir>` for another set). It takes no requests from other `codalus` commands and opens no pipe of its own, so a window you have open keeps them. It doesn't check for updates or sync settings.
- It runs on the platform the UI tests use: layout and rendering happen without a display, so `ide_screenshot` still works. A desktop app it runs needs a display of its own: `offScreen` gives it one on Linux with Xvfb.

## External agents (ACP)

AI Chat can also run a coding agent that is a program of its own (to use the agent's own command-line interface instead, see [AI Console](#ai-console)), such as pi, Claude, Codex, Gemini CLI, GitHub Copilot, OpenCode or Goose, next to the built-in assistant. Codalus talks to it over the [Agent Client Protocol](https://agentclientprotocol.com) (ACP, version 1): it starts the agent, shows its answers, plans and steps in the chat, and serves what the agent asks of the IDE (reading and writing files, running commands, asking your permission) with the same checks as agent mode.

> **External agent: uses its own provider and data policy. Codalus checks what it asks the IDE for.** An external agent calls its own model provider with its own account. What it reads (through the IDE or by itself) goes there, under that provider's terms, not through Codalus's AI boundary. The built-in assistant stays the default and keeps the full boundary. AI Chat shows this label whenever an external agent is chosen.

### Connecting one

**Where.** While AI assistance is off, or on without a provider, AI Chat offers a row under its next step: **Or connect a coding agent that brings its own provider**, with **Claude**, **Codex**, **Gemini CLI** and **GitHub Copilot** as buttons and **More agents…** for every agent Codalus knows. While AI is on, the agent picker (after the provider in the toolbar) lists Built-in and your agents, then **Connect to** each one-click agent you haven't connected, **More agents…** and **Manage Agents…**. The commands are in the Command Palette and in **Tools > AI** too: **AI: Connect to Claude…**, **AI: Connect to an Agent…** and the others.

**The Connect dialog** checks, signs in and tests before anything is saved:

1. **Requirements.** Each program the agent needs (Node.js and npx, or the agent's own CLI) is looked for on your PATH, with its version and the version the agent needs. **Check Again** looks again.
2. **Installing what's missing**, with your own package manager, each option with its exact command: **winget** on Windows (it runs in the dialog, and Codalus reads the new PATH when it ends), **Homebrew** on macOS, **snap** on Ubuntu (in the Terminal, where it asks for your password), **apt**, **dnf**, **pacman**, **zypper** or **apk** only when the Node.js they would install is new enough (with npm, which those distributions package apart), and nodejs.org's page everywhere. When your distribution's Node.js is there but npx isn't (Arch's `nodejs` comes without npm), its npm package is offered instead: `sudo pacman -S --noconfirm npm`, `sudo apt-get install -y npm`, `npm22` on openSUSE. A Terminal install keeps the dialog open, and shows over it, where it asks for your password: it checks again when the command ends. **Check again** reads your login shell's `PATH` again first (the registry's on Windows), so a Node.js or CLI you installed yourself meanwhile (from nodejs.org, with nvm) is found without a restart. Where none of your package managers can install a new enough Node.js, **Codalus's Node.js** (the checksum-verified 26.13.1 it already uses for npm scripts) is offered as an opt-in; the agent's entry then says `"node": "builtIn"`, and the agent runs with that Node.js first on its PATH. On macOS and Linux, a Node.js from **nvm**, **fnm**, **Volta**, **asdf** or **mise** that your login shell doesn't put on the PATH (nvm loaded by `~/.bashrc` while your login shell is fish or zsh) is found in that manager's folder and offered first, as *nvm's Node.js 26.13.1*: nothing installs, and your shell stays as it is. The manager's default version is taken when it's new enough, else its newest that is. The entry then says `"node": "nvm"` (or the other manager's name), and each time the agent starts it runs on that manager's Node.js as it is then, so installing a newer one with nvm needs no reconnect. An agent's own CLI installs from npm, pinned (`npm install -g @earendil-works/pi-coding-agent@1.7.0` for pi, `npm install -g opencode-ai@1.19.6` for OpenCode; with `sudo` in the Terminal when npm's global folder isn't yours), or goose's from Homebrew.
3. **Sign in**, in one of the ways the agent offers (below).
4. **What runs**: the exact command lines, the sign-in's command, and a variable's name, never its value.
5. **Turn on AI assistance**: a check box, shown only while AI is off. Its text says what else comes back on (a provider you chose earlier, inline suggestions). **Connect** stays disabled until it's checked. Nothing is written yet.
6. **Connect** runs the test: the requirements, the download (npm's own progress), the agent's start, the sign-in, and a check that it's signed in. The test runs in an empty folder of the IDE's (`<state>/external-agents/connect-test`), with no workspace, no MCP servers and no prompt, and Codalus refuses anything the agent asks the IDE for meanwhile. Its session may stay in the agent's own history. Cancel stops it and writes nothing.

**Only when the test passes** does Codalus write the agent's entry (`ai.agents.<agent>`) to your user settings, and `ai.enabled` when the check box turned AI on; **Start a Chat** opens the agent's own CLI in [AI Console](#ai-console) (AI Chat for an agent without one), and AI Chat answers with it too. When the agent didn't say whether you're signed in, **Save Anyway** writes it (your first question then asks you to sign in if you aren't), **Sign In…** goes back, and **Cancel** writes nothing. A failed test says why in plain words, with its fixes as buttons (**Sign In with Claude subscription…**, **Use an API Key…**, npm's proxy settings) and **Try Again**; nothing is written. Connect keeps the comments and the other entries in your `ai.agents`.

| Agent | What runs | Version | Sign-in | How the test checks it |
|---|---|---|---|---|
| Claude | `npx -y @agentclientprotocol/claude-agent-acp@0.113.0` | 0.113.0 | Claude subscription or Anthropic Console account (Claude Code's own login, in the Terminal), an API key (`ANTHROPIC_API_KEY`), or signed in already | Claude reports who is signed in |
| Codex | `npx -y @agentclientprotocol/codex-acp@2.12.1` | 2.12.1 | ChatGPT (your browser), an API key (kept by Codex), or signed in already | the session is refused while signed out |
| Gemini CLI | `npx -y @google/gemini-cli@0.71.1 --acp` | 0.71.1 | Google account (your browser), a Gemini API key (`GEMINI_API_KEY`), or signed in already | the session is refused while signed out |
| GitHub Copilot | `npx -y @github/copilot@1.0.117 --acp` | 1.0.117 | a GitHub token (`GH_TOKEN`), or signed in already | not confirmed |
| pi | `npx -y pi-acp@0.0.35` (and pi's own CLI, 0.81 or later) | 0.0.35 | pi's setup in the Terminal, or signed in already | not confirmed |
| OpenCode | `opencode acp` (install OpenCode first) | tested with 1.19.6 | `opencode auth login` in the Terminal, or signed in already | not confirmed |
| goose | `goose acp` (install goose first) | tested with 1.61.1 | `goose configure` in the Terminal, or signed in already | not confirmed |

The versions are the [ACP registry](https://agentclientprotocol.com/get-started/registry)'s, checked on 2026-11-28 and committed with Codalus: it doesn't fetch the list. The npx packages are pinned to those exact versions; `npx` downloads the package from npm the first time and runs it as you, with your account's access to your files, not only the folder's. An agent's process starts in an empty folder of the IDE's, not in your workspace, so a repository's `.npmrc` or `node_modules` can't change what `npx` runs; the workspace reaches the agent as its session's folder. On Windows, `npx` is `npx.cmd`: Codalus runs npm's own script with Node.js directly, so nothing in its arguments is read by `cmd.exe`.

Where Codalus can set an agent up without opening a page:

| Agent | Windows | macOS | Linux |
|---|---|---|---|
| Claude | winget | Homebrew, or Codalus's Node.js | snap (Ubuntu), apt, dnf, pacman, zypper or apk with Node.js 22, or Codalus's Node.js |
| Codex | winget | Homebrew, or Codalus's Node.js | snap (Ubuntu), apt, dnf, pacman, zypper or apk, or Codalus's Node.js |
| Gemini CLI | winget | Homebrew, or Codalus's Node.js | snap (Ubuntu), apt, dnf, pacman, zypper or apk with Node.js 20, or Codalus's Node.js |
| GitHub Copilot | winget | Homebrew, or Codalus's Node.js | snap (Ubuntu), apt, dnf, pacman, zypper or apk, or Codalus's Node.js |
| pi | winget, then npm | Homebrew or Codalus's Node.js, then npm | Node.js as for Claude, then npm |
| OpenCode | winget, then npm | Homebrew or Codalus's Node.js, then npm | Node.js as for Codex, then npm |
| goose | manual (its install page) | Homebrew | manual (its install page) |

Without Codalus's Node.js (you can always pick nodejs.org's page instead), Claude needs a page on Debian or Ubuntu without snap and on macOS without Homebrew: their own Node.js is older than the 22 it needs.

**Ways to sign in.**
- **In the Terminal**: the agent's own login (Claude's subscription and Console account, pi's setup, OpenCode's and goose's own commands) runs in a Terminal tab of its own, shown over the dialog until it ends, with its exact command shown first; the dialog continues when it ends, and the agent starts again to read the new sign-in. For Claude, Codalus doesn't take the command's exit code as the answer: Claude reports who is signed in, and the test waits for that report.
- **Claude subscription** uses Claude Code's own login in the official adapter, so the sign-in stays with Claude Code: Codalus never asks for, reads or keeps Claude's tokens. With it, Claude starts without `ANTHROPIC_API_KEY`, `ANTHROPIC_AUTH_TOKEN` and `ANTHROPIC_BASE_URL` from your environment, which would outrank the login (its entry lists them in `unsetEnv`). In an SSH session Claude offers its own **Log in with Claude** in the Terminal; if that doesn't work, run `claude` in a terminal, type `/login`, and choose **I'm signed in already**.
- **In your browser**: Codex's ChatGPT and Gemini CLI's Google account; the agent opens it itself.
- **An API key**: typed in the dialog's password box. Codalus keeps it in the OS credential store (Windows Credential Manager, macOS Keychain, Secret Service), never in a file, and the agent gets it as its variable (`ANTHROPIC_API_KEY`, `GEMINI_API_KEY`, `GH_TOKEN`) each time it starts. Commands the agent runs by itself inherit that variable; the commands Codalus runs for it don't. When the credential store can't be used, the dialog warns that the key lasts until Codalus closes. **Codex** is different: its key is sent once, in its sign-in request, and Codex keeps it in its own sign-in store (`~/.codex`); Disconnect can sign it out.
- **Gemini CLI** warns that signing in a different way resets its saved Google sign-in and changes its own settings file (`~/.gemini/settings.json`).
- **I'm signed in already**: nothing to do; the test checks it.

**Manage Agents…** lists your agents (the template, where the key is, which one is chatting; an entry you wrote by hand says so); choosing one offers **Check Connection** (the test again, in the empty folder, without a prompt), **Change API Key…**, **Sign In Again…**, **Edit in settings.json** and **Disconnect…**. **Disconnect** says what it removes (the entry, the key, the running chat) and what stays (AI assistance on, npm's cache), with an unchecked **Also sign out of** *agent* **on this computer** for agents that can sign out (Claude, Codex), which runs the agent's own sign-out.

Connecting isn't possible from a remote window (WSL, SSH, containers): the agent would run on this computer while the folder and its terminal are on the remote one. AI Chat's buttons are disabled there, with the reason.

**By hand.** Add an entry to your user settings (**Tools > Options > AI: External Agents**, or `settings.json`); a workspace's settings can't add one. Each entry is the command that starts the agent in ACP mode, with its arguments and environment:

```json
"ai.agents": {
  "claude": { "command": "npx", "args": ["-y", "@agentclientprotocol/claude-agent-acp@0.113.0"], "secretEnv": ["ANTHROPIC_API_KEY"], "template": "claude@0.113.0" },
  "pi": { "command": "npx", "args": ["-y", "pi-acp@0.0.35"] },
  "my-agent": { "command": "/opt/my-agent/bin/my-agent", "args": ["--acp"] }
}
```

Pin the version you've checked. `env` passes variables, but a value there is in a file: put a key's name in `secretEnv` instead (Connect stores the value in the credential store; a name that isn't a variable's, that changes what runs such as `PATH`, or that is also in `env` skips the entry, and AI Chat says why). `unsetEnv` lists variables the agent starts without. `template` records the template Connect used.

**Then**, open a trusted solution or folder, and choose the agent in the picker (**Built-in** is the built-in assistant). Choosing another agent starts a new chat.

While an external agent is chosen, the label shows above the question box, and the empty chat reads "Ask *agent* about your solution. It answers with its own provider; Codalus asks you before it changes a file or runs a command." If AI assistance is off, no folder is open, or the folder isn't trusted, the chat says why under the label, and the agent doesn't start.

### What you see

- **The answer** is under the agent's name, with an **External agent** chip, and streams in as Markdown. The agent's **thinking** is a short **Thought** line that opens on a click, and its **plan** is a checklist above the steps.
- **Steps** are the agent's tool calls, folded into one line in compact mode (above) and shown like the built-in agent's when opened: an icon for how it stands and one for its kind, its title, and the files it works on as links that open the file at the line (only files in the workspace open). A step's details (the changes it reports, read-only, and a command's output, open while it runs) are under its chevron.
- **Model, mode and effort**: when the agent offers choices for its session over ACP (its model, its modes such as Ask and Code, its effort or thinking level, or others of its own), each one has a picker in the toolbar after the agent picker, showing its current value. They show as soon as AI Chat shows the agent in a trusted folder: Codalus starts the agent then, so you can pick before you ask anything (it doesn't sign in on its own: an agent that needs you to sign in first shows them after your first question, which asks). A pick goes to the agent at once and is kept in its entry (`ai.agents.<agent>.choices`), so its next sessions start with it; a value the agent refuses, or no longer offers, is left as the agent has it. Agents that offer none show no pickers.
- **Across a restart**: AI Chat opens with the agent you chose last (`ai.chat.agent`), not the built-in assistant.
- **Commands**: typing `/` offers the agent's slash commands; `Tab` or a click puts one in the box.
- **Stop** asks the agent to stop (`session/cancel`), answers its open questions as cancelled, closes an open approval and stops its commands. **New Chat** stops the agent's process; each chat runs one process, which also stops when the folder closes and when the IDE exits.
- If the agent crashes, the turn shows its last lines of output, and your next question starts it again.
- If the agent needs you to sign in (when the chat starts, or when a question is refused, as Claude does), Codalus shows the ways it offers and runs the one you choose; a sign-in in the Terminal shows its exact command first, and the agent starts again afterwards. The question is then sent again, once; when the agent had to start a new session, the turn says the earlier conversation is gone. The agent manages its own sign-in: Codalus doesn't see or keep its credentials (an API key you gave Connect is the exception, kept in the credential store).

### The safety model, and its limits

What the agent asks of the IDE goes through the IDE's checks:
- **Reading** (`fs/read_text_file`): the editor's text when the file is open (unsaved changes included), else the disk's. Only inside the folder: paths that leave it, links included, are refused, and so are files that are never sent (below). What it gets is redacted.
- **Writing** (`fs/write_text_file`): every change shows in the preview first. **Apply** puts it in the editor (unsaved, one step in undo; the file opens if it isn't open), and **Reject** tells the agent you rejected it. The same paths are refused.
- **Permissions**: when the agent asks before acting, the approval dialog shows the action, its kind, its input and its changes, with **Allow Once**, **Reject** and **Always Reject**. **Reject** is the default (Enter and Esc reject). There's no "always allow".
- **Commands**: each one asks first with the exact command line, its folder and every environment variable the agent sets for it (secrets redacted), as agent mode's do, and runs for at most `ai.agent.commandTimeoutSeconds`. Variables that change what a command runs (`PATH`, `LD_*` and `DYLD_*`, `NODE_OPTIONS`, `GIT_*`, `NPM_CONFIG_*`, `DOTNET_*` and similar) are refused before you're asked. Its output is redacted before the agent reads it, and Stop kills it.
- **The IDE's tools**: every agent gets `codalus mcp` ([the IDE's tools](#the-ides-tools): code intelligence, builds, tests, running, debugging and the web app's browser, with actions approved as `ai.agent.ideActions` says) through a pipe of its own that lives as long as the chat, for your user only, even when **MCP Server** is off.
- **Secrets in what it shows**: a tool call's title (often the command it runs) and its input are redacted before they show in the chat, an approval or the log.
- **Only while it may run**: if AI assistance is turned off (by you, or for the workspace) or the folder stops being trusted, a running agent stops, and any request it sends meanwhile is refused. The same holds for its `codalus mcp` pipe, which also only shows files under the workspace.
- **The log**: each prompt, request and tool call is a line of the *AI* Output channel (the agent, the method, the path or command, never the content).

What Codalus can't check:
- The agent can read and write files by itself, without asking the IDE. **Only changes it makes through `fs/write_text_file` are reviewed before they land**, and whether it uses it depends on the agent. A change it made itself shows read-only in its step, and an open editor reloads the file (asking first if you have unsaved changes).
- Whatever the agent has, it can send to its provider. Keep files out of reach with `.codalusignore` and `ai.exclude` for what goes through the IDE, and with the agent's own settings for what it reads by itself.
- Its commands run with your permissions once you allow them, like agent mode's.

### The AI features with an external agent

When AI Chat has an external agent picked, that agent also answers the IDE's other AI features: [inline suggestions](#inline-suggestions), [next edit suggestions](#next-edit-suggestions) and every [AI action](#ai-actions). No provider is needed. Pick **Built-in** in AI Chat to go back to your provider for all of them.

- **Actions that open in AI Chat** (Explain, Ask AI, Ask AI Why It Fails, Generate Tests, Summarize with AI) are questions in the agent's chat, with everything above: its steps, the preview, the approvals.
- **Everything else** (suggestions while typing, the commit message, the pull request's text, Fix with AI) goes to a session of its own on the same agent process, never shown in the chat. It gets the same context a provider would (the same exclusions, redaction and size limits), and nothing else from the IDE: it has no `codalus mcp` tools, and Codalus refuses every file, command and permission request it makes, without asking you (the *AI* Output channel lists each one). As with any external agent, it can still read files by itself and sends what it has to its provider.
- **Suggestions while typing** keep their own switches, off by default. Each pause in typing is a turn of the agent, which takes longer than a provider's completion and counts against your agent's plan or key, so it waits for a longer pause (1 second unless you set **Inline Suggestions Delay**) and uses a small model: the one you pick with **Suggestions:** in AI Chat's toolbar (shown while suggestions are on and the agent offers models; kept as `ai.agents.<agent>.suggestions.model`), or, on **Automatic**, one Codalus guesses by its name (*haiku*, *mini*, *flash*, *nano*, *lite*), else the chat's model. The *AI* Output channel says which it used. Actions use the chat's model.
- The agent starts when a feature needs it, if AI Chat hasn't started it. While you type it never signs in; an action you choose asks, as a question in AI Chat does. In a folder where the agent may not run (not trusted, AI off, a remote window), suggestions don't show and an action says why.

Plugins' requests to a language model still need a provider.

Not supported yet: MCP servers over HTTP for agents, the agent's forms (elicitation), resuming an earlier session, and an Options page for External Agents (edit the JSON, or use Manage Agents…). External agents don't run in remote windows (WSL, SSH, containers): the agent and its commands would run on this machine, not where the folder is, so the chat says why and nothing starts.

## AI Console

AI Console runs a connected agent's own command-line interface (Claude's, Codex's, Gemini CLI, GitHub Copilot's, pi, OpenCode, goose) in the IDE's terminal: its prompt, its slash commands, its history and its own approvals, as you know them from a terminal. It opens at the bottom, beside the Output and the Terminal (**View > AI Console**, or `Ctrl+Alt+I` once an agent with a CLI is connected), and it's the recommended way to work with an agent; AI Chat stays for the built-in assistant, for agents without a CLI, and for the editor's AI actions.

> **External agent's own CLI: it uses its own provider and data policy, and changes files and runs commands itself, asking you with its own prompts. Codalus doesn't preview its edits.** Every console shows this label. In AI Chat, an agent's edits go through Codalus's preview and its commands through Codalus's approval; in AI Console, the CLI's own permission prompts are what asks you.

**Starting one.** Connect an agent first ([Connecting one](#connecting-one)); **Start a Chat** then opens its console. The console starts the agent's CLI from your `PATH`, in the solution's folder, with the keys you gave Connect. If the CLI isn't installed, the window says so and **Install Its CLI** shows the exact command before running it, or opens the CLI's own install page (Claude, Codex). A program of that name inside the folder you have open is never started.

**Tabs.** **+** starts another console, and the picker beside it starts one for another connected agent; with two or more, a list on the right switches between them. **Restart** starts a new conversation in the tab, and **Close** ends its CLI. When a CLI exits by itself, its tab stays with what it printed.

**Across a restart.** The consoles you had open come back when the window is shown again, with their conversations where the CLI can resume one: Claude resumes each console's own conversation; Codex, Gemini CLI, GitHub Copilot and goose continue their last conversation in the folder (one console of each); pi and OpenCode start fresh. A console nothing was said in starts a new conversation.

**The IDE's tools.** A console gives its CLI [the IDE's tools](#the-ides-tools) through `codalus mcp` on a pipe of its own, for that run only, where the CLI takes an MCP server on its command line: Claude, Codex, GitHub Copilot and goose. Nothing is written to the CLI's own configuration. The label says whether they're connected; for Gemini CLI, pi and OpenCode they aren't (turn on **MCP Server** and add `codalus mcp` to the CLI yourself, as [Codalus as an MCP server](#codalus-as-an-mcp-server) describes). Actions follow `ai.agent.ideActions`.

**Pointing it at code.** **Add Selection to AI Console** and **Add File to AI Console** (the editor's **AI** menu, Solution Explorer's context menu, or a file dragged onto the console) type a reference into the prompt, such as `@src/App/Program.cs#L10-24`, without sending it. The agent reads the file itself, from the disk: save first if you have unsaved changes. Files that are [never sent](#what-is-never-sent) aren't named.

**Where it runs.** Only where an external agent may: AI assistance on, the agent in your user settings, a trusted folder, and not a remote window. When that changes, the consoles end and the window says why; they come back when it may run them again.

**Your own CLI.** An entry of `ai.agents` you wrote by hand names its CLI with `console`: `"console": "mycli"`, or `"console": { "command": "mycli", "args": ["chat"] }`. It runs as written, without the IDE's tools.

Not supported yet: find in a console, the IDE's tools and resuming for pi and OpenCode, and AI Console in remote windows.

## What is never sent

AI assistance has one gate that every request goes through:
- **Files your repository ignores**: whatever `.gitignore` (the repository's, nested ones, and `.git/info/exclude`) excludes.
- **Files a `.codalusignore` excludes**: same syntax as `.gitignore`, at the workspace's root or in any folder below. Use it for files that are in the repository but shouldn't reach a model.
- **Files named in the `ai.exclude` setting**: `.gitignore` patterns relative to the workspace, for example `secrets/` or `**/*.local.json`.
- **Files that hold secrets by their name**: `.env` and `.env.*`, `*.pfx`, `*.p12`, `*.key`, `*.pem`, SSH keys (`id_rsa`…), `secrets.json`, `*.snk`, `*.publishsettings`, `.npmrc`, `.netrc`, `.git-credentials`, `*.keystore`, `*.jks`.
- **Secrets inside what is sent**: private key blocks, token shapes (GitHub, GitLab, OpenAI, Anthropic, AWS, Slack, Google, JSON web tokens), and the values of password, secret, token and key settings and connection-string parts are replaced with `[redacted]`. This is pattern matching, so it can miss a secret in an unusual shape: keep such files out with `.codalusignore` or `ai.exclude`.
- **Files of a folder you haven't trusted** (restricted mode): chat works with what you type, the Error List and the build output only.

**Size.** Up to 120,000 characters of context go with a question (`ai.chat.maxContextCharacters`). A longer file is cut, and the chat says so.

**The request log.** **Tools > AI > Show AI Request Log** (or **Request Log** in AI Chat) opens the *AI* Output channel: each request's time, provider, model and size, which context went with it and which didn't, the redactions, and the tokens the provider reported. It lists names, never the content, and it stays on your machine.

## Turning it off

- **Everywhere:** turn off **Enable AI Assistance** (`ai.enabled`) in **Tools > Options > AI**.
- **For one workspace:** **Tools > AI > Turn AI Off or On for This Workspace** writes `"ai.enabled": false` to the workspace's `.codalus/settings.json`. Commit it to keep AI off for everyone who opens the repository. A workspace's settings can turn AI off, never on: a repository you clone can't turn it on for you.

## Settings

| Setting | Default | What it does |
|---|---|---|
| `ai.enabled` | `false` | AI assistance on or off (a workspace can only turn it off) |
| `ai.provider` | empty | The provider: `openai`, `ollama`, `anthropic`, or a plugin's |
| `ai.model` | empty | The model; empty is the provider's first |
| `ai.exclude` | `[]` | `.gitignore` patterns of files never sent |
| `ai.chat.maxContextCharacters` | `120000` | The most context sent with a question |
| `ai.completions.enabled` | `false` | Inline suggestions |
| `ai.completions.model` | empty | Their model; empty is the chat's |
| `ai.completions.delayMilliseconds` | `400` | The pause before a suggestion is asked for (1,000 with an external agent, unless set) |
| `ai.nextEdit.enabled` | `false` | Next edit suggestions |
| `ai.agent.maxSteps` | `25` | The most tool calls agent mode makes for one question |
| `ai.agent.commandTimeoutSeconds` | `120` | How long an allowed command may run |
| `ai.agent.ideActions` | `allow` | How the agents' IDE actions are approved: `allow`, `askOncePerSession` or `ask` (user settings only) |
| `ai.chat.density` | `compact` | `compact` folds each answer's steps into a line; `detailed` shows every step |
| `ai.mcp.servers` | `{}` | MCP servers whose tools agent mode may use (user settings only) |
| `ai.mcpServer.enabled` | `false` | Let `codalus mcp` reach the IDE's tools (external agents' own pipes don't need it) |
| `ai.agents` | `{}` | External ACP agents AI Chat can run: `{ "name": { "command", "args", "env", "secretEnv", "unsetEnv", "choices", "suggestions", "console" } }` (user settings only; **AI: Connect to an Agent…** writes it, AI Chat's pickers write `choices` and `suggestions.model`, and `console` names the agent's own CLI for AI Console) |
| `ai.chat.agent` | `""` | Who answers in AI Chat, and in the AI features: empty for the built-in assistant (your provider), or an agent of `ai.agents` (the picker writes it) |
| `ai.console.agent` | `""` | The agent whose CLI a new AI Console starts (AI Console writes it) |
| `ai.openai.endpoint` | `https://api.openai.com/v1` | The OpenAI-compatible server |
| `ai.ollama.endpoint` | `http://localhost:11434/v1` | Ollama's address |
| `ai.anthropic.endpoint` | `https://api.anthropic.com` | Anthropic's API, or a gateway |
| `ai.anthropic.maxOutputTokens` | `16000` | The longest answer from Anthropic |
