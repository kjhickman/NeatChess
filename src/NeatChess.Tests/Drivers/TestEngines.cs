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

    public static EngineList Named(TestFolder folder, params string[] names) =>
        List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

    /// <summary>
    /// A list of engines named <paramref name="names"/>, each running the fake with <paramref name="script"/> and declaring the
    /// options a probe of the fake returns: Hash, Ponder, Style, Clear Hash, Book, and UCI_Chess960.
    /// </summary>
    public static async Task<EngineList> Probed(TestFolder folder, string[] names, params string[] script)
    {
        var options = (await Engine.ProbeAsync(FakeEngine.Launch(), FakeEngine.Timeouts)).Options;
        var list = EngineList.Load(folder.EnginesFile);
        foreach (var name in names)
        {
            list.Put(Entry(name, FakeEngine.Launch(script)) with { Options = options });
        }

        return list;
    }

    public static EngineList Scripted(TestFolder folder, params (string Name, string[] Script)[] engines) =>
        List(folder, [.. engines.Select(engine => (engine.Name, FakeEngine.Launch(engine.Script)))]);

    public static EngineEntry Entry(string name, EngineLaunch launch) =>
        new(Guid.NewGuid(), name, launch, [], new Dictionary<string, string>());

    public static Task Settle(this EngineSeats seats) => seats.Settled.WaitAsync(FakeEngine.Patience);

    public static EnginePlayer Player(string name, EngineLaunch launch) => new(Entry(name, launch), Ponders: false, Pace);

    /// <summary>A player named "Fake" that runs <see cref="ScriptedEngine"/> with <paramref name="script"/>.</summary>
    public static EnginePlayer Fake(params string[] script) => Player("Fake", FakeEngine.Launch(script));

    /// <summary>A saved engine named "Fake" that runs <see cref="ScriptedEngine"/> with <paramref name="script"/>.</summary>
    public static EngineEntry FakeEntry(params string[] script) => Entry("Fake", FakeEngine.Launch(script));
}
