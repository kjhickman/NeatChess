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
    public async Task Load_NoFile_ShowsTheDefaultThemeInSystemMode()
    {
        using var folder = new TestFolder();

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(settings.Theme).IsNull();
            await Assert.That(settings.ThemeMode).IsEqualTo(ThemeMode.System);
        }
    }

    [Test]
    public async Task SetThemeAndMode_SaveAtOnce_AndRaiseChanged()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        var changes = 0;
        settings.Changed += () => changes++;

        settings.SetTheme("gruvbox");
        settings.SetThemeMode(ThemeMode.Dark);
        var saved = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(changes).IsEqualTo(2);
            await Assert.That(saved.Theme).IsEqualTo("gruvbox");
            await Assert.That(saved.ThemeMode).IsEqualTo(ThemeMode.Dark);
            await Assert.That(File.ReadAllText(folder.SettingsFile)).Contains("\"themeMode\": \"dark\"");
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
        }
    }

    [Test]
    public async Task Load_UnknownThemeAndMode_KeepsTheRestOfTheFile_AndTheUnknownTheme()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, """{ "appendFinishedGamesTo": "x.pgn", "theme": "vaporwave", "themeMode": "sepia" }""");

        var settings = AppSettings.Load(folder.SettingsFile);
        var read = (settings.AppendFinishedGamesTo, settings.Theme, settings.ThemeMode, settings.Problem);
        settings.SetThemeMode(ThemeMode.Light);

        using (Assert.Multiple())
        {
            await Assert.That(read).IsEqualTo(("x.pgn", "vaporwave", ThemeMode.System, AppSettingsProblem.None));
            await Assert.That(File.Exists(AppSettings.UnreadableCopy(folder.SettingsFile))).IsFalse();
            await Assert.That(AppSettings.Load(folder.SettingsFile).Theme).IsEqualTo("vaporwave");
        }
    }

    [Test]
    [Arguments("7")]
    [Arguments("true")]
    [Arguments("null")]
    [Arguments("""{ "a": [1, 2] }""")]
    [Arguments("""[1, "dark"]""")]
    public async Task Load_ThemeOfTheWrongType_ReadsTheDefault_AndKeepsTheRestOfTheFile(string value)
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, $$"""{ "theme": {{value}}, "themeMode": {{value}}, "appendFinishedGamesTo": "x.pgn" }""");

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(settings.Theme).IsNull();
            await Assert.That(settings.ThemeMode).IsEqualTo(ThemeMode.System);
            await Assert.That(settings.AppendFinishedGamesTo).IsEqualTo("x.pgn");
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
            await Assert.That(File.Exists(AppSettings.UnreadableCopy(folder.SettingsFile))).IsFalse();
        }
    }

    [Test]
    public async Task Load_FileFromBeforeThemes_ShowsTheDefaultTheme_AndKeepsTheFile()
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, """{ "appendFinishedGamesTo": "x.pgn" }""");

        var settings = AppSettings.Load(folder.SettingsFile);

        await Assert.That((settings.AppendFinishedGamesTo, settings.Theme, settings.ThemeMode, settings.Problem))
            .IsEqualTo(("x.pgn", (string?)null, ThemeMode.System, AppSettingsProblem.None));
    }

    [Test]
    [Arguments("dark", "Dark")]
    [Arguments("DARK", "Dark")]
    [Arguments("Light", "Light")]
    [Arguments("system", "System")]
    [Arguments("1", "System")]
    public async Task Load_ModeByNameInAnyCase(string saved, string expected)
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, $$"""{ "themeMode": "{{saved}}" }""");

        await Assert.That(AppSettings.Load(folder.SettingsFile).ThemeMode.ToString()).IsEqualTo(expected);
    }

    [Test]
    public async Task SetAnalysis_SavesTheEngineAndTheLinesInOneChange()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        var engine = Guid.NewGuid();
        var unset = (settings.AnalysisEngine, settings.AnalysisLines);
        var changes = 0;
        settings.Changed += () => changes++;

        settings.SetAnalysis(engine, 4);
        var saved = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That(unset).IsEqualTo((null, null));
            await Assert.That(changes).IsEqualTo(1);
            await Assert.That((saved.AnalysisEngine, saved.AnalysisLines)).IsEqualTo((engine, 4));
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
        }
    }

    [Test]
    [Arguments("7", "\"three\"")]
    [Arguments("true", "2.5")]
    [Arguments("\"not an id\"", "null")]
    [Arguments("""{ "a": [1, 2] }""", "[3]")]
    [Arguments("null", "99999999999")]
    public async Task Load_AnalysisOfTheWrongType_ReadsAsUnset_AndKeepsTheRestOfTheFile(string engine, string lines)
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, $$"""{ "analysisEngine": {{engine}}, "analysisLines": {{lines}}, "theme": "gruvbox" }""");

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That((settings.AnalysisEngine, settings.AnalysisLines)).IsEqualTo((null, null));
            await Assert.That((settings.Theme, settings.Problem)).IsEqualTo(("gruvbox", AppSettingsProblem.None));
            await Assert.That(File.Exists(AppSettings.UnreadableCopy(folder.SettingsFile))).IsFalse();
        }
    }

    [Test]
    public async Task SetAnalysisOn_IsOffUntilSet_AndKeepsTheLastChoice()
    {
        using var folder = new TestFolder();
        var settings = AppSettings.Load(folder.SettingsFile);
        var unset = settings.AnalysisOn;

        settings.SetAnalysisOn(true);
        var on = AppSettings.Load(folder.SettingsFile).AnalysisOn;
        settings.SetAnalysisOn(false);

        using (Assert.Multiple())
        {
            await Assert.That((unset, on)).IsEqualTo((false, true));
            await Assert.That(AppSettings.Load(folder.SettingsFile).AnalysisOn).IsFalse();
            await Assert.That(settings.Problem).IsEqualTo(AppSettingsProblem.None);
        }
    }

    [Test]
    [Arguments("\"true\"")]
    [Arguments("1")]
    [Arguments("[true]")]
    [Arguments("null")]
    public async Task Load_AnalysisOnOfTheWrongType_ReadsAsOff_AndKeepsTheRestOfTheFile(string on)
    {
        using var folder = new TestFolder();
        File.WriteAllText(folder.SettingsFile, $$"""{ "analysisOn": {{on}}, "analysisLines": 4, "theme": "gruvbox" }""");

        var settings = AppSettings.Load(folder.SettingsFile);

        using (Assert.Multiple())
        {
            await Assert.That((settings.AnalysisOn, settings.AnalysisLines)).IsEqualTo((false, 4));
            await Assert.That((settings.Theme, settings.Problem)).IsEqualTo(("gruvbox", AppSettingsProblem.None));
            await Assert.That(File.Exists(AppSettings.UnreadableCopy(folder.SettingsFile))).IsFalse();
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
