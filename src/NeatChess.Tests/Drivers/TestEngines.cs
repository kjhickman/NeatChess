namespace NeatChess.Tests;

static class TestEngines
{
    static readonly TimeControl.PerMove Pace = new(TimeSpan.FromSeconds(1));

    public static EngineList List(TestFolder folder, params (string Name, EngineLaunch Launch)[] engines)
    {
        var list = EngineList.Load(folder.EnginesFile);
        foreach (var (name, launch) in engines)
        {
            list.Put(Entry(name, launch));
        }

        return list;
    }

    public static EngineEntry Entry(string name, EngineLaunch launch) =>
        new(Guid.NewGuid(), name, launch, [], new Dictionary<string, string>());

    public static EnginePlayer Player(string name, EngineLaunch launch) => new(Entry(name, launch), Ponders: false, Pace);
}
