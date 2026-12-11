namespace NeatChess.Tests;

public class AppSettingsTests
{
    [Test]
    public async Task Load_NoFile_AppendsFinishedGamesNowhere()
    {
        using var folder = new TestFolder();

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(settings.AppendFinishedGamesTo).IsNull();
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
            await Assert.That(File.Exists(folder.SettingsFile)).IsFalse();
        }
    }

    [Test]
    public async Task SetAppendFinishedGamesTo_SavesAtOnce()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        var settings = AppSettings.Load(folder.SettingsFile);

        settings.SetAppendFinishedGamesTo(archive);
        var turnedOn = AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo;
        settings.SetAppendFinishedGamesTo(null);

        using (Assert.Multiple())
        {
            await Assert.That(turnedOn).IsEqualTo(archive);
            await Assert.That(AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo).IsNull();
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
        }
    }

    [Test]
    public async Task Load_UnreadableFile_StartsFreshAndSetsTheFileAside()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, "{ not json");

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.Unreadable);
            await Assert.That(settings.AppendFinishedGamesTo).IsNull();
            await Assert.That(File.ReadAllText(AppSettings.UnreadableCopy(folder.SettingsFile))).IsEqualTo("{ not json");
            await Assert.That(File.Exists(folder.SettingsFile)).IsFalse();
        }
    }

    [Test]
    public async Task SetAppendFinishedGamesTo_FolderCantBeMade_IsNotSavedButKeptInMemory()
    {
        using var folder = new TestFolder();
        var blocked = Path.Combine(folder.Write("blocker", "a file, not a folder"), "settings.json");
        var settings = AppSettings.Load(blocked);

        settings.SetAppendFinishedGamesTo("finished.pgn");

        using (Assert.Multiple())
        {
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.NotSaved);
            await Assert.That(settings.AppendFinishedGamesTo).IsEqualTo("finished.pgn");
        }
    }
}
