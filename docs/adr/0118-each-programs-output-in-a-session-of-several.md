# 0118. Each program's output in a session of several, and the terminal by default off Windows

- **Status:** accepted (2026-12-02; the maintainer's answers of 2026-12-02)
- **Date:** 2026-12-02
- **Deciders:** maintainer
- **Builds on:** [ADR 0039](0039-debugger-sessions.md) (multiple startup projects, the integrated terminal and console windows), [ADR 0109](0109-start-new-instance-and-programs-joining-a-session.md) (programs joining a session), [ADR 0110](0110-sets-of-startup-projects-in-the-toolbar.md) (sets of startup projects)

## Context

A user's request (#648): debugging a client and a server together on Linux, every program's output ends up in the one Debug Console, interleaved, while on Windows each program has a console window of its own. The request offered two ways out: a tab or filter per program in the Debug Console, or an external terminal emulator per program on Linux.

The code showed:

- On Linux and macOS `debug.console` defaulted to `internalConsole`. `integratedTerminal` already gave each debugged console or web app a terminal of its own, named after it, under both debuggers (ADR 0039, M54b), but users had to find the setting.
- `CompoundDebugAdapter` passed each program's `output` events on as they came, without its name. Only a later program's exit line carried a `[Program]` prefix, written into its text. A desktop app (`WinExe`) never gets a terminal, so its output stays in the Debug Console whatever the setting.
- The shell kept one buffer of the debugged program's partial stdout line, so two programs' halves of lines could make one, and a web app's "Now listening on" could be missed.

An external terminal emulator per program on Linux would need a launcher per emulator (their command lines differ, and `x-terminal-emulator` is Debian's), a launcher's process that exits at once (gnome-terminal) breaks `HeldLaunch`'s "ended before the debugger attached" check, Stop can't close such a window by its process, and the Flatpak build would go through `flatpak-spawn --host`. The integrated terminal gives the same separation without any of that.

## Decision

- **Each program's output carries its name.** Once a session names its programs (as it names their threads: several startup projects, an AppHost's or compose's session, a one-project session once a second program joins), `CompoundDebugAdapter` sets `OutputEvent.Program` (`codalusProgram`, never on the wire) to the program's name, and `DebugOutput.Program` carries it. A web app's group is one program: its server's and its page's output are both its. A name an adapter sent itself isn't taken. The exit lines carry the name the same way instead of in their text; the session's log writes it as before (`DebugOutput.Labeled`).
- **The Debug Console prefixes and picks.** `DebugConsoleChannels` writes each program's output to the console with `[Program] ` at the start of each of its lines (a line another program left open is ended first), and to a channel of the program's own, without the prefix. A line of the debugger's own about one program (its adapter's log, a pause or continue that failed for it: `CompoundDebugAdapter.ProgramLog`) is that program's, as its output is. Everything else written to the console (the debugger's other lines, evaluations) is shared and goes to every program's channel too. A picker at the top of the Debug Console, shown once the session has two programs or more, chooses **All programs** or one program. It stays on the user's choice (a stop doesn't switch it) until the console is cleared, by a new session or Clear All, which forgets the programs. A session of one program looks as before: no picker, no prefixes.
- **The stdout line buffer is per program**, for the markers the shell reads in whole lines.
- **`debug.console` defaults to `integratedTerminal` on Linux and macOS** (Windows keeps `externalConsole`). A user who set it keeps their value. Under netcoredbg on macOS the program still falls back to the Debug Console (ADR 0039). `run.console` is unchanged: Run Without Debugging already gives each project its own Output channel. Desktop apps (`WinExe`) stay in the Debug Console, where the picker separates them.
- **No external terminal emulators on Linux** for now: the integrated terminal and the picker cover the request. It can come back as a `debug.console` value if users ask for windows outside the IDE.

## Consequences

- With several startup projects on Linux and macOS, each console or web app has a terminal tab of its own, with input, and the Debug Console holds the debugger's lines, what desktop apps write and what `Debug.WriteLine` sends the debugger, prefixed by program.
- Every OS gets the picker and the prefixes, for netcoredbg's sessions too, and for compose and Aspire sessions.
- A program's channel starts at its first output: the session's shared lines from before it are only in All programs.
- Each program's channel keeps up to `OutputChannel.MaxLength` characters, as the console does.
