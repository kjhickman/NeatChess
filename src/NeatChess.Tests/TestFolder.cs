namespace NeatChess.Tests;

sealed class TestFolder : IDisposable
{
    public TestFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NeatChess.Tests", Guid.NewGuid().ToString("N"));

    public string EnginesFile => System.IO.Path.Combine(Path, "engines.json");

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
