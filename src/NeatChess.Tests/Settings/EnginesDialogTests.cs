using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class EnginesDialogTests
{
    [Test]
    public async Task Restart_AfterAddingThroughTheDialog_KeepsEngineAndOptionValue()
    {
        using var folder = new TestFolder();
        var fake = FakeEngine.Launch();

        using (var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile)))
        using (var dialog = EnginesDialog.Open(board))
        {
            await Add(dialog, fake);
            dialog.Type("Option Hash", "64");
        }

        using var restarted = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var reopened = EnginesDialog.Open(restarted);

        using (Assert.Multiple())
        {
            await Assert.That(reopened.EngineNames).IsEquivalentTo(["Fake"]);
            await Assert.That(reopened.Text("Command")).IsEqualTo(fake.Command);
            await Assert.That(reopened.Text("Option Hash")).IsEqualTo("64");
        }
    }

    [Test]
    public async Task Add_CommandDoesNotExist_SaysWhyAndAddsNothing()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);

        dialog.Type("Command", Path.Combine(folder.Path, "no-such-engine"));
        dialog.ClickButton("Add");
        await dialog.Settled();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.EngineNames).IsEmpty();
            await Assert.That(dialog.Problem).IsEqualTo("NeatChess couldn't start no-such-engine. Check the command and the working folder.");
            await Assert.That(File.Exists(folder.EnginesFile)).IsFalse();
        }
    }

    [Test]
    public async Task Remove_SavedEngine_LeavesTheListAndTheFile()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);
        await Add(dialog, FakeEngine.Launch());

        dialog.ClickButton("Remove Engine");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.EngineNames).IsEmpty();
            await Assert.That(EngineList.Load(folder.EnginesFile).Entries).IsEmpty();
        }
    }

    [Test]
    public async Task Duplicate_SelectedEngine_AddsACopyRightAfterItWhoseValuesAreItsOwn()
    {
        using var folder = new TestFolder();
        var fake = FakeEngine.Launch();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);
        dialog.Type("Working folder", fake.WorkingDirectory);
        await Add(dialog, fake);
        dialog.Type("Option Hash", "64");

        dialog.ClickButton("Duplicate Engine");
        dialog.Type("Option Hash", "128");

        var saved = EngineList.Load(folder.EnginesFile).Entries;
        using (Assert.Multiple())
        {
            await Assert.That(dialog.EngineNames).IsEquivalentTo(["Fake", "Fake 2"], CollectionOrdering.Matching);
            await Assert.That(saved.Select(entry => entry.Launch)).IsEquivalentTo([fake, fake]);
            await Assert.That(saved.Select(entry => entry.Overrides["Hash"])).IsEquivalentTo(["64", "128"], CollectionOrdering.Matching);
        }
    }

    [Test]
    public async Task Duplicate_NumberTakenInAnyCase_NamesTheCopyWithTheNextFreeOne()
    {
        using var folder = new TestFolder();
        var fake = FakeEngine.Launch();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);
        await Add(dialog, fake);
        dialog.ClickButton("Add Engine");
        await Add(dialog, fake);
        dialog.Type("Name", "fake 2");
        dialog.Select("Fake");

        dialog.ClickButton("Duplicate Engine");

        await Assert.That(dialog.EngineNames).IsEquivalentTo(["Fake", "Fake 3", "fake 2"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task Options_LeavePonderToTheGame()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);

        await Add(dialog, FakeEngine.Launch());

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Shows("Option Hash")).IsTrue();
            await Assert.That(dialog.Shows("Option Ponder")).IsFalse();
        }
    }

    [Test]
    public async Task Options_ShowCommonOnesFirstThenTheRestInTheEnginesOrder()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(EngineList.Load(folder.EnginesFile));
        using var dialog = EnginesDialog.Open(board);

        await Add(dialog, FakeEngine.Launch("--analysis-options", "3"));

        await Assert.That(dialog.Options).IsEquivalentTo(["Hash", "MultiPV", "Style", "Book", "UCI_AnalyseMode"], CollectionOrdering.Matching);
    }

    static async Task Add(EnginesDialog dialog, EngineLaunch launch)
    {
        dialog.Type("Command", launch.Command);
        dialog.Type("Arguments", launch.Arguments);
        dialog.ClickButton("Add");
        await dialog.Settled();
    }
}
