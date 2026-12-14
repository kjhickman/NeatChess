namespace NeatChess.Tests;

public class AnalysisChoiceTests
{
    [Test]
    [Arguments(0, 1)]
    [Arguments(-4, 1)]
    [Arguments(9, 5)]
    public async Task RememberedLinesOutOfRange_AreTheNearestOffered(int remembered, int lines)
    {
        using var folder = new TestFolder();
        var engines = TestEngines.Named(folder, "First");
        var settings = AppSettings.Load(folder.SettingsFile);
        settings.SetAnalysis(engines.Entries[0].Id, remembered);

        await Assert.That(AnalysisChoice.Remembered(engines, settings)?.Lines).IsEqualTo(lines);
    }
}
