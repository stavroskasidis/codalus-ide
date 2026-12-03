namespace Debuggee;

/// <summary>
/// A stop while another thread holds a lock that no frame shows (<c>--locked</c>): a func-eval that takes it waits for
/// that thread, which never lets it go while it's suspended, unless the debugger lets the thread run. The runtime's own
/// locks are the case users meet (the string-literal lock, held by a thread suspended in a method's prestub); a lock of
/// the program's makes it certain.
/// </summary>
public static class Locked
{
    private static readonly Lock s_gate = new();
    private static readonly ManualResetEventSlim s_held = new();
    private static int s_value;

    public static int Run()
    {
        var holder = new Thread(Hold) { Name = "Holder", IsBackground = true };
        holder.Start();
        s_held.Wait();
        Console.WriteLine("held"); // [locked-stop]
        holder.Join();
        return Read() - 42;
    }

    /// <summary>Takes the lock and keeps it for two seconds.</summary>
    private static void Hold()
    {
        lock (s_gate)
        {
            s_held.Set();
            Thread.Sleep(2000); // [locked-hold]
            s_value = 42;
        }
    }

    /// <summary>The value, read under the lock.</summary>
    public static int Read()
    {
        lock (s_gate)
        {
            return s_value;
        }
    }
}
