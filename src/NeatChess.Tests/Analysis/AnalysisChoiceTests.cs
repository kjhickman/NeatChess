namespace NeatChess.Tests;

public class AnalysisChoiceTests
{
    static EngineList Engines(TestFolder folder, params string[] names) =>
        TestEngines.List(folder, [.. names.Select(name => (name, FakeEngine.Launch()))]);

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
}
