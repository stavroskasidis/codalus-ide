using System.Text;
using Codalus.Workbench.Output;

namespace Codalus.Workbench.Debugging;

/// <summary>
/// The Debug Console's views of a session of several programs (#648): <see cref="All"/>, the console itself, where each
/// line a program writes starts with <c>[Program]</c>, and a channel per program (<see cref="Channel"/>) with only its
/// output, no prefix, and the session's shared lines (the debugger's own, the expressions evaluated) as they come.
/// Output that names no program (<see cref="DebugOutput.Program"/>), and anything else written to <see cref="All"/>,
/// is shared. Clearing <see cref="All"/> (a new session, Clear All) forgets the programs. Thread-safe: output arrives on
/// any thread.
/// </summary>
public sealed class DebugConsoleChannels
{
    /// <summary>Set while this writes to <see cref="All"/>, whose append then isn't a shared line to copy.</summary>
    [ThreadStatic]
    private static bool t_writing;

    private readonly Lock _gate = new();
    private readonly List<OutputChannel> _programs = [];

    // Where All ends: inside a line (not after a line break), and whose line it is (null: a shared one).
    private bool _lineOpen;
    private string? _lineProgram;

    public DebugConsoleChannels(OutputChannel all)
    {
        All = all;
        all.TextAppended += OnAllAppended;
    }

    /// <summary>The Debug Console's channel: every program's output, each line of one prefixed with its name.</summary>
    public OutputChannel All { get; }

    /// <summary>The programs that wrote output since <see cref="All"/> was last cleared, in the order they first did.</summary>
    public IReadOnlyList<string> Programs
    {
        get
        {
            lock (_gate)
            {
                return [.. _programs.Select(p => p.Name)];
            }
        }
    }

    /// <summary><see cref="Programs"/> changed: a program wrote its first output, or <see cref="All"/> was cleared. Raised on the writer's thread.</summary>
    public event EventHandler? ProgramsChanged;

    /// <summary>The channel of <paramref name="program"/>'s own output, or null when it wrote none since the last clear.</summary>
    public OutputChannel? Channel(string program)
    {
        lock (_gate)
        {
            return Find(program);
        }
    }

    /// <summary>Writes <paramref name="output"/>: to its program's channel and, prefixed, to <see cref="All"/>; shared when it names no program.</summary>
    public void Write(DebugOutput output)
    {
        var error = output.Category == "stderr";
        if (output.Program is not { } program)
        {
            Append(All, output.Text, error);
            return;
        }

        var added = false;
        lock (_gate)
        {
            if (Find(program) is not { } channel)
            {
                channel = new OutputChannel("codalus.debug." + program, program);
                _programs.Add(channel);
                added = true;
            }

            Append(channel, output.Text, error);
            var text = Prefixed(program, output.Text);
            if (text.Length > 0)
            {
                t_writing = true;
                try
                {
                    Append(All, text, error);
                }
                finally
                {
                    t_writing = false;
                }
            }
        }

        if (added)
        {
            ProgramsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// <paramref name="text"/> for <see cref="All"/>: <c>[program] </c> at the start of each of its lines. A line another
    /// program (or a shared line) left open is ended first, so a program's line never runs on in another's.
    /// </summary>
    private string Prefixed(string program, string text)
    {
        var builder = new StringBuilder(text.Length + program.Length + 4);
        var open = _lineOpen;
        if (open && text.Length > 0 && !string.Equals(_lineProgram, program, StringComparison.Ordinal))
        {
            builder.Append('\n');
            open = false;
        }

        var start = 0;
        while (start < text.Length)
        {
            if (!open)
            {
                builder.Append('[').Append(program).Append("] ");
            }

            var lineBreak = text.IndexOf('\n', start);
            var end = lineBreak < 0 ? text.Length : lineBreak + 1;
            builder.Append(text, start, end - start);
            open = lineBreak < 0;
            start = end;
        }

        if (text.Length > 0)
        {
            _lineOpen = open;
            _lineProgram = program;
        }

        return builder.ToString();
    }

    private void OnAllAppended(object? sender, OutputAppendedEventArgs e)
    {
        if (t_writing)
        {
            return;
        }

        if (e.Text is not { } text)
        {
            // Cleared (a trim comes with its text): the next session's programs start afresh.
            bool had;
            lock (_gate)
            {
                had = _programs.Count > 0;
                _programs.Clear();
                _lineOpen = false;
                _lineProgram = null;
            }

            if (had)
            {
                ProgramsChanged?.Invoke(this, EventArgs.Empty);
            }

            return;
        }

        // A shared line: in every program's view too.
        lock (_gate)
        {
            if (text.Length > 0)
            {
                _lineOpen = text[^1] != '\n';
                _lineProgram = null;
            }

            foreach (var channel in _programs)
            {
                Append(channel, text, e.IsError);
            }
        }
    }

    private OutputChannel? Find(string program) => _programs.Find(p => string.Equals(p.Name, program, StringComparison.Ordinal));

    private static void Append(OutputChannel channel, string text, bool error)
    {
        if (error)
        {
            channel.AppendError(text);
        }
        else
        {
            channel.Append(text);
        }
    }
}
