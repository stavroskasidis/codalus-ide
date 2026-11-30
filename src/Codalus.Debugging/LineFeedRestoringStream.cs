namespace Codalus.Debugging;

/// <summary>
/// Reads a stream whose writer turned each line feed into a carriage return and a line feed, as the program wrote it:
/// each <c>\r\n</c> read is <c>\n</c>. That is the exact inverse: the program's own <c>\r\n</c> arrives as
/// <c>\r\r\n</c> and reads as <c>\r\n</c> again, and a lone <c>\r</c> stays as it is. adb's <c>shell</c> on Windows
/// writes its standard output so (every mode: <c>-T</c>, <c>-x</c>), which turned DAP's header end into
/// <c>\r\r\n\r\r\n</c>: the client never found it and waited forever for the debugger on an Android device (ADR 0116,
/// 2026-11-29). Read-only.
/// </summary>
public sealed class LineFeedRestoringStream(Stream inner) : Stream
{
    private readonly byte[] _read = new byte[16 * 1024];

    /// <summary>What was read, restored, and not handed out yet: <c>_restored[_start.._end]</c>.</summary>
    private readonly byte[] _restored = new byte[16 * 1024 + 1];
    private int _start;
    private int _end;

    /// <summary>A carriage return that ended the last read, held until the next byte shows whether a line feed follows.</summary>
    private bool _heldReturn;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0)
        {
            return 0;
        }

        while (_start == _end)
        {
            _start = _end = 0;
            var read = await inner.ReadAsync(_read, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                if (!_heldReturn)
                {
                    return 0;
                }

                _heldReturn = false;
                _restored[_end++] = (byte)'\r';
                break;
            }

            Restore(_read.AsSpan(0, read)); // nothing yet when the read was a lone carriage return, now held
        }

        var count = Math.Min(buffer.Length, _end - _start);
        _restored.AsSpan(_start, count).CopyTo(buffer.Span);
        _start += count;
        return count;
    }

    /// <summary>Appends <paramref name="source"/> to the restored bytes, each <c>\r\n</c> as <c>\n</c>.</summary>
    private void Restore(ReadOnlySpan<byte> source)
    {
        var i = 0;
        if (_heldReturn)
        {
            _heldReturn = false;
            if (source[0] == (byte)'\n')
            {
                _restored[_end++] = (byte)'\n';
                i = 1;
            }
            else
            {
                _restored[_end++] = (byte)'\r';
            }
        }

        for (; i < source.Length; i++)
        {
            var b = source[i];
            if (b == (byte)'\r')
            {
                if (i + 1 == source.Length)
                {
                    _heldReturn = true;
                    break;
                }

                if (source[i + 1] == (byte)'\n')
                {
                    continue; // the line feed that follows is written alone
                }
            }

            _restored[_end++] = b;
        }
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
