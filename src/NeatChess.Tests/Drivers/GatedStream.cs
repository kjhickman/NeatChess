namespace NeatChess.Tests;

/// <summary>A read-only file stream that pauses once its position reaches a threshold and waits for a test to resume it.</summary>
sealed class GatedStream(string path, long pauseAfter, ManualResetEventSlim paused, ManualResetEventSlim resume) : Stream
{
    readonly FileStream _inner = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    bool _paused;

    public long MaxPosition { get; private set; }

    public override bool CanRead => _inner.CanRead;

    public override bool CanSeek => _inner.CanSeek;

    public override bool CanWrite => false;

    public override long Length => _inner.Length;

    public override long Position
    {
        get => _inner.Position;
        set => _inner.Position = value;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (!_paused && _inner.Position >= pauseAfter)
        {
            _paused = true;
            paused.Set();
            resume.Wait();
        }

        var read = _inner.Read(buffer);
        MaxPosition = Math.Max(MaxPosition, _inner.Position);
        return read;
    }

    public override void Flush() => _inner.Flush();

    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
