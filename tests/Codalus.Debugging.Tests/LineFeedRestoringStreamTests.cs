using System.IO.Pipelines;
using System.Text;

namespace Codalus.Debugging.Tests;

/// <summary>
/// adb's <c>shell</c> on Windows writes each line feed of the program's output as <c>\r\n</c>: DAP's header end arrived
/// as <c>\r\r\n\r\r\n</c> and the IDE waited forever for the debugger on an Android emulator (ADR 0116, 2026-11-29).
/// </summary>
public sealed class LineFeedRestoringStreamTests
{
    /// <summary>What adb on Windows does to the bytes.</summary>
    private static byte[] Translate(byte[] bytes) =>
        [.. bytes.SelectMany(b => b == (byte)'\n' ? new[] { (byte)'\r', (byte)'\n' } : [b])];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(4096)]
    public async Task Each_crlf_reads_as_the_line_feed_it_was_whatever_the_reads_and_writes_split(int chunk)
    {
        // The program's own \r\n, a lone \n, a lone \r (also at the very end), and a \r just before a \n split by a write.
        var original = Encoding.ASCII.GetBytes("Content-Length: 12\r\n\r\n{\"a\":\"b\\r\"}x\ny\rz\r\n\r\r\n\r");
        var pipe = new Pipe();
        var translated = Translate(original);
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < translated.Length; i += chunk)
        {
            await pipe.Writer.WriteAsync(translated.AsMemory(i, Math.Min(chunk, translated.Length - i)), ct);
        }

        await pipe.Writer.CompleteAsync();
        using var restoring = new LineFeedRestoringStream(pipe.Reader.AsStream());
        var read = new List<byte>();
        var buffer = new byte[chunk];
        int count;
        while ((count = await restoring.ReadAsync(buffer, ct)) > 0)
        {
            read.AddRange(buffer.AsSpan(0, count).ToArray());
        }

        Assert.Equal(Encoding.ASCII.GetString(original), Encoding.ASCII.GetString([.. read]));
    }

    [Fact]
    public async Task A_dap_message_through_the_translation_reaches_the_client()
    {
        var toClient = new Pipe();
        var toAdapter = new Pipe();
        await using var connection = new DapConnection(new LineFeedRestoringStream(toClient.Reader.AsStream()), toAdapter.Writer.AsStream());
        connection.Start();
        var ct = TestContext.Current.CancellationToken;
        var threads = connection.RequestAsync("threads", new EmptyArguments(), DapJsonContext.Default.EmptyArguments, ct);

        var body = Encoding.UTF8.GetBytes("""{"seq":1,"type":"response","request_seq":1,"command":"threads","success":true,"body":{"threads":[]}}""");
        await toClient.Writer.WriteAsync(Translate([.. Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"), .. body]), ct);
        await threads.WaitAsync(TimeSpan.FromSeconds(30), ct);
    }

    [Fact]
    public void The_android_debugger_is_read_through_it_on_windows_only()
    {
        Assert.True(Codalus.Workbench.Mobile.AndroidDebugging.Adapter("adb", "emulator-5554", "com.contoso.app", "1", windows: true).TranslatesLineFeeds);
        Assert.False(Codalus.Workbench.Mobile.AndroidDebugging.Adapter("adb", "emulator-5554", "com.contoso.app", "1", windows: false).TranslatesLineFeeds);
    }
}
