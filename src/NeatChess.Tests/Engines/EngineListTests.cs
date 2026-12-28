using ChessLite.Uci;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EngineListTests
{
    static readonly (string Option, string Value)[] OneOfEachKind =
    [
        ("Hash", "64"),
        ("Ponder", "true"),
        ("Style", "Risky"),
        ("Book", "/books/main.bin"),
    ];

    [Test]
    public async Task Load_SavedList_KeepsEveryOptionKindAndChangedValue()
    {
        using var folder = new TestFolder();
        var launch = FakeEngine.Launch();
        var identity = await Engine.ProbeAsync(launch, FakeEngine.Timeouts);
        var entry = EngineEntry.Create(launch, identity);
        foreach (var (option, value) in OneOfEachKind)
        {
            entry = entry.WithValue(Declared(identity.Options, option), value);
        }

        EngineList.Load(folder.EnginesFile).Put(entry);
        var loaded = EngineList.Load(folder.EnginesFile).Entries.Single();

        using (Assert.Multiple())
        {
            await Assert.That(loaded.Id).IsEqualTo(entry.Id);
            await Assert.That(loaded.Name).IsEqualTo("Fake");
            await Assert.That(loaded.Launch).IsEqualTo(launch);
            await Assert.That(loaded.Options).IsEquivalentTo(identity.Options);
            await Assert.That(loaded.Options.Select(option => option.GetType().Name).Distinct()).Count().IsEqualTo(5);
            await Assert.That(OneOfEachKind.Select(change => loaded.ValueOf(Declared(loaded.Options, change.Option))))
                .IsEquivalentTo(OneOfEachKind.Select(change => change.Value));
        }
    }

    [Test]
    public async Task Load_MissingFile_IsEmptyWithoutProblem()
    {
        using var folder = new TestFolder();

        var list = EngineList.Load(folder.EnginesFile);

        using (Assert.Multiple())
        {
            await Assert.That(list.Entries).IsEmpty();
            await Assert.That(list.Problem).IsEqualTo(SavedFileProblem.None);
            await Assert.That(File.Exists(folder.EnginesFile)).IsFalse();
        }
    }

    [Test]
    public async Task Load_UnreadableFile_StartsEmptyAndKeepsTheFileAside()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.EnginesFile, "{ not json");

        var list = EngineList.Load(folder.EnginesFile);

        using (Assert.Multiple())
        {
            await Assert.That(list.Entries).IsEmpty();
            await Assert.That(list.Problem).IsEqualTo(SavedFileProblem.Unreadable);
            await Assert.That(File.Exists(folder.EnginesFile)).IsFalse();
            await Assert.That(File.ReadAllText(SavedFile.UnreadableCopy(folder.EnginesFile))).IsEqualTo("{ not json");
        }
    }

    [Test]
    public async Task Put_FileCannotBeWritten_KeepsTheChangeAndSaysSo()
    {
        using var folder = new TestFolder();
        var blocked = Path.Combine(folder.Path, "blocked");
        File.WriteAllText(blocked, "");
        var list = EngineList.Load(Path.Combine(blocked, "engines.json"));
        var entry = Entry("Fake");

        list.Put(entry);

        using (Assert.Multiple())
        {
            await Assert.That(list.Entries).IsEquivalentTo([entry]);
            await Assert.That(list.Problem).IsEqualTo(SavedFileProblem.NotSaved);
        }
    }

    [Test]
    public async Task Insert_AfterASavedEntry_SavesItRightAfterThatEntry()
    {
        using var folder = new TestFolder();
        var list = EngineList.Load(folder.EnginesFile);
        var first = Entry("First");
        list.Put(first);
        list.Put(Entry("Last"));

        list.Insert(Entry("Copy"), first.Id);

        await Assert.That(EngineList.Load(folder.EnginesFile).Entries.Select(entry => entry.Name))
            .IsEquivalentTo(["First", "Copy", "Last"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Insert_AfterNoSavedEntry_SavesItLast()
    {
        using var folder = new TestFolder();
        var list = EngineList.Load(folder.EnginesFile);
        list.Put(Entry("First"));
        list.Put(Entry("Last"));

        list.Insert(Entry("Copy"), Guid.NewGuid());

        await Assert.That(EngineList.Load(folder.EnginesFile).Entries.Select(entry => entry.Name))
            .IsEquivalentTo(["First", "Last", "Copy"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Relaunched_NewOptions_KeepsNameAndValuesTheyStillAccept()
    {
        var entry = Entry("My Fake")
            .WithValue(new UciOption.Spin("Hash", 16, 1, 1024), "512")
            .WithValue(new UciOption.Check("Ponder", false), "true");
        var upgraded = new EngineIdentity("Fake 2", [new UciOption.Spin("Hash", 16, 1, 256), new UciOption.Check("Ponder", false)]);

        var relaunched = entry.Relaunched(entry.Launch with { Arguments = "--new" }, upgraded);

        using (Assert.Multiple())
        {
            await Assert.That(relaunched.Id).IsEqualTo(entry.Id);
            await Assert.That(relaunched.Name).IsEqualTo("My Fake");
            await Assert.That(relaunched.Launch.Arguments).IsEqualTo("--new");
            await Assert.That(relaunched.Overrides).IsEquivalentTo(new Dictionary<string, string> { ["Ponder"] = "true" });
        }
    }

    static EngineEntry Entry(string name) =>
        EngineEntry.Create(new EngineLaunch("fake", "", ""), new EngineIdentity(name, []));

    static UciOption Declared(IReadOnlyList<UciOption> options, string name) => options.Single(option => option.Name == name);
}
