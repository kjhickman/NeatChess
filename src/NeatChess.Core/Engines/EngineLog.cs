enum LineDirection : byte
{
    ToEngine,
    FromEngine,
    ErrorFromEngine,
}

/// <summary>One line exchanged with an engine, exactly as it was written, without its line ending.</summary>
readonly record struct EngineLine(LineDirection Direction, string Text)
{
    /// <summary>
    /// The line as a log shows it: <c>&gt; </c> before a line NeatChess sent, <c>&lt; </c> before a line the engine wrote to
    /// standard output, and <c>! </c> before a line it wrote to standard error.
    /// </summary>
    public string Marked => Direction switch
    {
        LineDirection.ToEngine => "> ",
        LineDirection.FromEngine => "< ",
        _ => "! ",
    } + Text;
}

/// <summary>
/// The lines exchanged with one engine, oldest first: every line NeatChess wrote to it and every line it wrote back to standard
/// output or standard error, in the order NeatChess sent and received them. That is not always the order the engine saw. Each
/// stream is a separate pipe, so a line the engine wrote before it read one of NeatChess's can be logged after it, and a line it
/// wrote to standard error can be logged before one it wrote earlier to standard output. It holds the last <see cref="Capacity"/> lines,
/// so a long game can't grow it without end.
/// </summary>
/// <remarks>
/// Every member is safe to call from any thread. A line is appended on the thread that wrote or read it, and
/// <see cref="AppendedOnAnyThread"/> is raised there, after the line is in. A handler runs between two lines of the engine's
/// conversation, so it must return at once and must not touch state another thread owns. To show the lines, a handler only notes
/// that there are more, and the thread that shows them calls <see cref="ReadFrom"/>.
/// </remarks>
sealed class EngineLog
{
    public const int Capacity = 10_000;

    readonly Lock _gate = new();
    readonly EngineLine[] _lines = new EngineLine[Capacity];
    long _appended;

    public event Action? AppendedOnAnyThread;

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
    /// number to pass next time, which is how many lines were ever appended. Lines are numbered from 0 in the order they were
    /// appended. <paramref name="first"/> is the number of the first line added. It is above <paramref name="next"/> when the log
    /// has dropped lines the caller never read.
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
