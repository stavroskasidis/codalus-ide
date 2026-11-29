namespace Debuggee;

/// <summary>
/// Methods the debugger's tests evaluate, called from no scenario: a method whose exception unwinds slowly, so a func-eval
/// is still in the exception's second pass when the debugger's 300 ms class-constructor check comes.
/// </summary>
public static class EvalProbes
{
    public static int ThrowsThroughASlowFinally()
    {
        try
        {
            throw new InvalidOperationException("Thrown through a slow finally.");
        }
        finally
        {
            Thread.Sleep(600); // the second pass runs this: the eval is unwinding for 600 ms
        }
    }
}
