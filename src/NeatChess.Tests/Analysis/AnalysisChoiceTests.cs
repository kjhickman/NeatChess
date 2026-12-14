namespace NeatChess.Tests;

public class AnalysisChoiceTests
{
    static EngineList Engines(TestFolder folder, params string[] names) =>
        TestEngines.List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

    [Test]
    public async Task NothingRemembered_IsTheFirstEngineAndThreeLines()
    {
        using var folder = new TestFolder();

        var choice = AnalysisChoice.Remembered(Engines(folder, "First", "Second"), AppSettings.Load(folder.SettingsFile));

        await Assert.That((choice?.Engine.Name, choice?.Lines)).IsEqualTo(("First", 3));
    }

    [Test]
    public async Task RememberedEngineAndLines_AreTheChoice()
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "First", "Second");
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(engines.Entries[1].Id, 5);

        await Assert.That(AnalysisChoice.Remembered(engines, settings)).IsEqualTo(new AnalysisChoice(engines.Entries[1], 5));
    }

    [Test]
    public async Task RememberedEngineNoLongerSaved_IsTheFirst_WithTheRememberedLines()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(Guid.NewGuid(), 2);

        var choice = AnalysisChoice.Remembered(Engines(folder, "First", "Second"), settings);

        await Assert.That((choice?.Engine.Name, choice?.Lines)).IsEqualTo(("First", 2));
    }

    [Test]
    [Arguments(0, 1)]
    [Arguments(-4, 1)]
    [Arguments(9, 5)]
    public async Task RememberedLinesOutOfRange_AreTheNearestOffered(int remembered, int lines)
    {
        using var folder = new TestFolder();
        var engines = Engines(folder, "First");
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(engines.Entries[0].Id, remembered);

        await Assert.That(AnalysisChoice.Remembered(engines, settings)?.Lines).IsEqualTo(lines);
    }

    [Test]
    public async Task NoEngineSaved_IsNoChoice()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(Guid.NewGuid(), 2);

        await Assert.That(AnalysisChoice.Remembered(Engines(folder), settings)).IsNull();
    }
}
