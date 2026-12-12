using ChessLite.Syzygy;

namespace NeatChess.Tests;

static class TestTablebases
{
    /// <summary>The folder that holds ChessLite's test table for a king and queen against a lone king, <c>KQvK.rtbw</c>.</summary>
    public static string Folder { get; } = Path.Combine(AppContext.BaseDirectory, "TestData", "Syzygy");

    public static TablebaseAdjudication Read(string folder) => new(folder, SyzygyTablebases.Load(folder));

    /// <summary>
    /// Writes a <c>KQvK.rtbw</c> of the right size and nothing but garbage into <paramref name="folder"/>, and gives the folder's path.
    /// </summary>
    public static string WriteCorrupt(TestFolder folder)
    {
        var bytes = new byte[new FileInfo(Path.Combine(Folder, "KQvK.rtbw")).Length];
        Array.Fill(bytes, (byte)0xA5);
        File.WriteAllBytes(Path.Combine(folder.Path, "KQvK.rtbw"), bytes);
        return folder.Path;
    }
}
