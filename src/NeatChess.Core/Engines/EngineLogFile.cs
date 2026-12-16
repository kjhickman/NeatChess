using System.Text;

/// <summary>One engine's log under the title a log file heads it with, such as "Black · Komodo".</summary>
readonly record struct TitledLog(string Title, EngineLog Log);

/// <summary>Writes engine logs to a file, for the user to read after the engines are gone. Nothing here throws for I/O.</summary>
static class EngineLogFile
{
    /// <summary>
    /// Writes each of <paramref name="logs"/> to <paramref name="path"/>, in place of what it held, in the order given: its title on
    /// a line of its own, then every line its log holds, oldest first, each as <see cref="EngineLine.Marked"/> shows it, then an
    /// empty line before the next title. False when it couldn't.
    /// </summary>
    public static bool TryWrite(string path, IEnumerable<TitledLog> logs)
    {
        var text = new StringBuilder();
        var lines = new List<EngineLine>();
        foreach (var (title, log) in logs)
        {
            if (text.Length > 0)
            {
                text.Append('\n');
            }

            text.Append(title).Append('\n');
            lines.Clear();
            log.ReadFrom(0, lines, out _);
            foreach (var line in lines)
            {
                text.Append(line.Marked).Append('\n');
            }
        }

        try
        {
            File.WriteAllText(path, text.ToString());
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
