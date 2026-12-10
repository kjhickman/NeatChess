enum LineDirection : byte
{
    ToEngine,
    FromEngine,
}

/// <summary>One line exchanged with an engine, exactly as it was written, without its line ending.</summary>
readonly record struct EngineLine(LineDirection Direction, string Text);

/// <summary>
/// The lines exchanged with one engine, oldest first: every line NeatChess wrote to it and every line it wrote back, in the order
/// NeatChess sent and received them. That is not always the order the engine saw. The two directions are separate pipes, so a
/// line the engine wrote before it read one of NeatChess's can be logged after it. It holds the last <see cref="Capacity"/> lines,
/// so a long game can't grow it without end.
/// </summary>
/// <remarks>
/// Every member is safe to call from any thread. A line is appended on the thread that wrote or read it, and
/// <see cref="AppendedOnAnyThread"/> is raised there, after the line is in. A handler runs between two lines of the engine's
/// conversation, so it must return at once and must not touch state another thread owns. To show the lines, a handler only notes
/// that there are more, and the thread that shows them calls <see cref="ReadFrom"/>.
/// </remarks>
sealed class EngineLog(int capacity = EngineLog.DefaultCapacity)
{
    public const int DefaultCapacity = 10_000;

    readonly Lock _gate = new();
    readonly EngineLine[] _lines = new EngineLine[capacity];
    long _appended;

    public event Action? AppendedOnAnyThread;

    public int Capacity => _lines.Length;

    /// <summary>How many lines were ever appended, held or not. Each line's number is the total before it, so the first is line 0.</summary>
    public long TotalAppended
    {
        get
        {
            lock (_gate)
            {
                return _appended;
            }
        }
    }

    public void Append(LineDirection direction, string text)
    {
        lock (_gate)
        {
            _lines[_appended++ % _lines.Length] = new EngineLine(direction, text);
        }

        AppendedOnAnyThread?.Invoke();
    }

    /// <summary>
    /// Adds every held line numbered <paramref name="next"/> or later to <paramref name="into"/>, oldest first, and returns the
    /// number to pass next time. <paramref name="first"/> is the number of the first line added. It is above
    /// <paramref name="next"/> when the log has dropped lines the caller never read.
    /// </summary>
    public long ReadFrom(long next, ICollection<EngineLine> into, out long first)
    {
        lock (_gate)
        {
            first = Math.Max(next, _appended - _lines.Length);
            for (var number = first; number < _appended; number++)
            {
                into.Add(_lines[number % _lines.Length]);
            }

            return _appended;
        }
    }
}
