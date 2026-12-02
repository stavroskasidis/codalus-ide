using Codalus.Workbench.Debugging;
using Codalus.Workbench.Output;

namespace Codalus.Workbench.Tests;

/// <summary>
/// The Debug Console's views of a session of several programs (#648, <see cref="DebugConsoleChannels"/>): all of them,
/// each line prefixed with its program, and one per program with its own output and the session's shared lines.
/// </summary>
public sealed class DebugConsoleChannelsTests
{
    private static DebugOutput Out(string program, string text, string category = "stdout") => new(category, text) { Program = program };

    [Fact]
    public void Output_that_names_no_program_is_written_as_it_comes()
    {
        var channels = new DebugConsoleChannels(new OutputChannel("codalus.debug", "Debug"));

        channels.Write(new DebugOutput("stdout", "Hello\nWor"));
        channels.Write(new DebugOutput("stdout", "ld\n"));

        Assert.Equal("Hello\nWorld\n", channels.All.GetText());
        Assert.Empty(channels.Programs);
    }

    [Fact]
    public void Each_line_of_a_program_starts_with_its_name_however_its_output_is_cut()
    {
        var channels = new DebugConsoleChannels(new OutputChannel("codalus.debug", "Debug"));

        channels.Write(Out("Server", "Now listening on: http://localhost:5000\nApplication sta"));
        channels.Write(Out("Server", "rted.\n"));
        channels.Write(Out("Client", "Connected\n\nDone\n"));

        Assert.Equal(
            "[Server] Now listening on: http://localhost:5000\n[Server] Application started.\n[Client] Connected\n[Client] \n[Client] Done\n",
            channels.All.GetText());
        Assert.Equal("Now listening on: http://localhost:5000\nApplication started.\n", channels.Channel("Server")!.GetText());
        Assert.Equal("Connected\n\nDone\n", channels.Channel("Client")!.GetText());
        Assert.Equal(["Server", "Client"], channels.Programs);
    }

    [Fact]
    public void Windows_line_endings_end_a_programs_lines_too()
    {
        // Console.WriteLine writes \r\n on Windows (CI, run 46795577392): the \r stays with its line.
        var channels = new DebugConsoleChannels(new OutputChannel("codalus.debug", "Debug"));

        channels.Write(Out("Server", "up\r\nlisten"));
        channels.Write(Out("Server", "ing\r\n"));

        Assert.Equal("[Server] up\r\n[Server] listening\r\n", channels.All.GetText());
    }

    [Fact]
    public void A_line_another_program_left_open_is_ended_before_the_next_programs_line()
    {
        var channels = new DebugConsoleChannels(new OutputChannel("codalus.debug", "Debug"));

        channels.Write(Out("Server", "Processing"));
        channels.Write(Out("Client", "Request sent\n"));
        channels.Write(Out("Server", "... done\n"));

        Assert.Equal("[Server] Processing\n[Client] Request sent\n[Server] ... done\n", channels.All.GetText());
        Assert.Equal("Processing... done\n", channels.Channel("Server")!.GetText());
    }

    [Fact]
    public void Shared_lines_are_in_every_programs_view_and_standard_error_keeps_its_color()
    {
        var all = new OutputChannel("codalus.debug", "Debug");
        var channels = new DebugConsoleChannels(all);
        channels.Write(Out("Server", "up\n"));
        channels.Write(Out("Client", "failed\n", "stderr"));

        // The debugger's own lines, and what the console writes itself (an evaluation), are the session's.
        channels.Write(DebugOutput.Diagnostic("Hot Reload applied the edits.\n"));
        all.AppendLine("> 1 + 1");

        Assert.Equal("up\nHot Reload applied the edits.\n> 1 + 1\n", channels.Channel("Server")!.GetText());
        var client = channels.Channel("Client")!.GetSnapshot();
        Assert.Equal("failed\nHot Reload applied the edits.\n> 1 + 1\n", client.Text);
        Assert.Equal([(0, "failed\n".Length)], client.ErrorRanges);
        Assert.Contains(all.GetSnapshot().ErrorRanges, r => all.GetText().Substring(r.Start, r.Length) == "[Client] failed\n");
    }

    [Fact]
    public void Clearing_the_console_forgets_the_programs()
    {
        var channels = new DebugConsoleChannels(new OutputChannel("codalus.debug", "Debug"));
        var changes = 0;
        channels.ProgramsChanged += (_, _) => changes++;
        channels.Write(Out("Server", "up\n"));
        channels.Write(Out("Client", "up\n"));
        channels.Write(Out("Client", "still up\n"));
        Assert.Equal(2, changes);

        channels.All.Clear();

        Assert.Empty(channels.Programs);
        Assert.Null(channels.Channel("Server"));
        Assert.Equal(3, changes);

        // The next session's first line starts its own line, with its program.
        channels.Write(Out("Server", "again\n"));
        Assert.Equal("[Server] again\n", channels.All.GetText());
    }
}
