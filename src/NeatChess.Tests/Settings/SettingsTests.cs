using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class SettingsTests
{
    const string Append = "Append Finished Games…";

    [Test]
    public async Task Gear_OpensSettingsOnGeneral()
    {
        using var board = BoardWindow.Open();

        using var settings = SettingsDialog.Open(board);

        using (Assert.Multiple())
        {
            await Assert.That(settings.Pages).IsEquivalentTo(["General", "Appearance", "Engines"], CollectionOrdering.Matching);
            await Assert.That(settings.Page).IsEqualTo("General");
            await Assert.That(settings.Shows(SettingsEditor.FinishedGamesName)).IsTrue();
            await Assert.That(settings.FinishedGames).IsEqualTo("");
            await Assert.That(settings.Shows("Command")).IsFalse();
        }
    }

    [Test]
    public async Task CommandComma_OnHome_OpensSettingsOnGeneral()
    {
        using var board = BoardWindow.OpenHome();

        board.Chord(Key.OemComma);
        using var settings = SettingsDialog.Of(board);

        await Assert.That(settings.Page).IsEqualTo("General");
    }

    [Test]
    public async Task Palette_ShowsSettingsWithTheCommaKey()
    {
        using var board = BoardWindow.Open();
        board.Palette.Toggle();

        board.Type("settings");

        await Assert.That(board.Palette.Keys("Settings…")[^1]).IsEqualTo(",");
    }

    [Test]
    public async Task EnginesCommand_OpensSettingsOnEngines()
    {
        using var board = BoardWindow.Open();

        board.Menu.Choose("Engines…");
        using var settings = SettingsDialog.Of(board);

        using (Assert.Multiple())
        {
            await Assert.That(settings.Page).IsEqualTo("Engines");
            await Assert.That(settings.Shows("Command")).IsTrue();
            await Assert.That(settings.Shows(SettingsEditor.FinishedGamesName)).IsFalse();
        }
    }

    [Test]
    public async Task NavClick_SwitchesPages()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);

        settings.Go("Engines");
        var onEngines = (settings.Page, Command: settings.Shows("Command"), File: settings.Shows(SettingsEditor.FinishedGamesName));
        settings.Go("General");

        using (Assert.Multiple())
        {
            await Assert.That(onEngines).IsEqualTo(("Engines", true, false));
            await Assert.That(settings.Page).IsEqualTo("General");
            await Assert.That(settings.Shows(SettingsEditor.FinishedGamesName)).IsTrue();
            await Assert.That(settings.Shows("Command")).IsFalse();
        }
    }

    [Test]
    public async Task Browse_SetsTheFinishedGamesFile_AndSavesIt()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        var files = new FilePicks().AppendingTo(archive);
        using var board = BoardWindow.Open(files: files, settings: AppSettings.Load(folder.SettingsFile));
        var settings = SettingsDialog.Open(board);
        var clearBefore = settings.IsEnabled(SettingsEditor.ClearFinishedGamesName);

        settings.ClickButton(SettingsEditor.BrowseFinishedGamesName);
        var shown = settings.FinishedGames;
        settings.ClickButton("Done");

        using (Assert.Multiple())
        {
            await Assert.That(clearBefore).IsFalse();
            await Assert.That(shown).IsEqualTo(archive);
            await Assert.That(files.AppendSuggestions).IsEquivalentTo(["Finished games.pgn"]);
            await Assert.That(AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo).IsEqualTo(archive);
            await Assert.That(settings.IsOpen).IsFalse();
            await Assert.That(board.Menu.IsChecked(Append)).IsTrue();
        }
    }

    [Test]
    public async Task Clear_StopsAppendingFinishedGames()
    {
        using var folder = new TestFolder();
        var archive = Path.Combine(folder.Path, "finished.pgn");
        using var board = BoardWindow.Open(files: new FilePicks().AppendingTo(archive), settings: AppSettings.Load(folder.SettingsFile));
        board.Menu.Choose(Append);
        var settings = SettingsDialog.Open(board);
        var shown = settings.FinishedGames;

        settings.ClickButton(SettingsEditor.ClearFinishedGamesName);
        var cleared = (settings.FinishedGames, CanClear: settings.IsEnabled(SettingsEditor.ClearFinishedGamesName));
        settings.ClickButton("Done");
        board.Play("f2f3", "e7e5", "g2g4", "d8h4");

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(archive);
            await Assert.That(cleared).IsEqualTo(("", false));
            await Assert.That(AppSettings.Load(folder.SettingsFile).AppendFinishedGamesTo).IsNull();
            await Assert.That(board.Menu.IsChecked(Append)).IsFalse();
            await Assert.That(File.Exists(archive)).IsFalse();
        }
    }

    [Test]
    public async Task Browse_Cancelled_KeepsTheFile()
    {
        using var board = BoardWindow.Open();
        using var settings = SettingsDialog.Open(board);

        settings.ClickButton(SettingsEditor.BrowseFinishedGamesName);

        await Assert.That(settings.FinishedGames).IsEqualTo("");
    }
}
