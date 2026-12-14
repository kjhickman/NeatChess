using System.Diagnostics;
using ChessLite.Parsing;

namespace NeatChess.Tests;

sealed class TestFolder : IDisposable
{
    public TestFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NeatChess.Tests", Guid.NewGuid().ToString("N"));

    public string EnginesFile => System.IO.Path.Combine(Path, "engines.json");

    public string SettingsFile => System.IO.Path.Combine(Path, "settings.json");

    public string PgnFile => System.IO.Path.Combine(Path, "cup.pgn");

    public string Write(string name, string text)
    {
        var path = System.IO.Path.Combine(Path, name);
        File.WriteAllText(path, text);
        return path;
    }

    public string MakePipe(string name)
    {
        var path = System.IO.Path.Combine(Path, name);
        using (var mkfifo = Process.Start("mkfifo", path))
        {
            mkfifo.WaitForExit();
        }

        return path;
    }

    /// <summary>The games of the PGN file at <paramref name="path"/>, or none while there is no file.</summary>
    public static PgnRecord[] ReadBack(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using var reader = new StreamReader(path);
        return [.. Pgn.ReadGames(reader).Select(entry => entry.Parse())];
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
