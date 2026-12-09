namespace NeatChess.Tests;

static class TestEngines
{
    public static EngineEntry Entry(string name, EngineLaunch launch) =>
        new(Guid.NewGuid(), name, launch, [], new Dictionary<string, string>());

    public static EnginePlayer Player(string name, EngineLaunch launch) => new(Entry(name, launch), Ponders: false);
}
