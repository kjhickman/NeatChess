using System.Globalization;
using Avalonia.Input;
using TUnit.Assertions.Enums;

namespace NeatChess.Tests;

public class NewGameTimeTests
{
    static readonly string[] EveryKind = ["No limit", "Whole game", "Moves per period", "Per move", "Hourglass"];
    static readonly string[] EveryField = ["moves", "minutes", "seconds", "increment", "per move"];

    static EngineList Engines(TestFolder folder) =>
        TestEngines.List(folder, ("Stockfish", FakeEngine.Launch("uci")), ("GNU Chess", FakeEngine.Launch("xboard")));

    [Test]
    public async Task Open_FirstGame_OffersOneTimeEditorAtNoLimit()
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame();

        using (Assert.Multiple())
        {
            await Assert.That(dialog.Shows("Time")).IsTrue();
            await Assert.That(dialog.Shows("White's time") || dialog.Shows("Black's time")).IsFalse();
            await Assert.That(dialog.OwnsTimes).IsFalse();
            await Assert.That(dialog.TimeKind("Time")).IsEqualTo("No limit");
            await Assert.That(dialog.TimeKinds("Time")).IsEquivalentTo(EveryKind, CollectionOrdering.Matching);
            await Assert.That(EveryField.Any(field => dialog.Shows($"Time {field}"))).IsFalse();
        }
    }

    [Test]
    [Arguments("No limit", "")]
    [Arguments("Whole game", "minutes|seconds|increment")]
    [Arguments("Moves per period", "moves|minutes|seconds|increment")]
    [Arguments("Per move", "per move")]
    [Arguments("Hourglass", "minutes|seconds")]
    public async Task PickAKind_ShowsOnlyTheFieldsItUses(string kind, string fields)
    {
        using var board = BoardWindow.Open();

        var dialog = board.NewGame().Time("Time", kind);

        await Assert.That(EveryField.Where(field => dialog.Shows($"Time {field}")))
            .IsEquivalentTo(fields.Split('|', StringSplitOptions.RemoveEmptyEntries), CollectionOrdering.Matching);
    }

    [Test]
    public async Task SharedEditor_WholeGameOfOneMinute_SetsBothSides()
    {
        using var board = BoardWindow.Open();

        board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 1).Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("1:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("1:00");
        }
    }

    [Test]
    public async Task OwnTimes_EachSideGetsItsOwn()
    {
        using var board = BoardWindow.Open();

        board.NewGame()
            .ToggleOwnTimes()
            .Time("White's time", "Whole game").Enter("White's time minutes", 5)
            .Time("Black's time", "Per move").Enter("Black's time per move", 1)
            .Start();

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("5:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("0:01.0");
        }
    }

    [Test]
    public async Task JoinTheEditors_BothSidesTakeWhitesTime()
    {
        using var board = BoardWindow.Open();
        var dialog = board.NewGame()
            .ToggleOwnTimes()
            .Time("White's time", "Hourglass").Enter("White's time minutes", 3)
            .Time("Black's time", "Per move");

        dialog.ToggleOwnTimes();
        var shared = (dialog.TimeKind("Time"), dialog.Text("Time minutes"));
        dialog.Start();

        using (Assert.Multiple())
        {
            await Assert.That(shared).IsEqualTo(("Hourglass", "3"));
            await Assert.That(board.Clock("White")).IsEqualTo("3:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("3:00");
        }
    }

    [Test]
    public async Task Choose_AnEngineAtNoLimit_GetsOneSecondAMoveAndSplitsTheEditors()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));

        var dialog = board.NewGame().Choose("Black", "Stockfish");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.OwnsTimes).IsTrue();
            await Assert.That(dialog.Shows("Time")).IsFalse();
            await Assert.That(dialog.TimeKind("White's time")).IsEqualTo("No limit");
            await Assert.That(dialog.TimeKind("Black's time")).IsEqualTo("Per move");
            await Assert.That(dialog.Text("Black's time per move")).IsEqualTo("1");
        }
    }

    [Test]
    public async Task Choose_AnEngineOnAClock_KeepsTheClockAndTheSharedEditor()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));

        board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 2).Choose("Black", "Stockfish").Start();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(board.Clock("White")).IsEqualTo("2:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("2:00");
        }
    }

    [Test]
    public async Task EngineSide_OffersNoNoLimit()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));
        var dialog = board.NewGame().Choose("Black", "Stockfish");
        var (white, black) = (dialog.TimeKinds("White's time"), dialog.TimeKinds("Black's time"));

        dialog.ToggleOwnTimes();

        using (Assert.Multiple())
        {
            await Assert.That(white).IsEquivalentTo(EveryKind, CollectionOrdering.Matching);
            await Assert.That(black).DoesNotContain("No limit");
            await Assert.That(dialog.TimeKinds("Time")).DoesNotContain("No limit");
            await Assert.That(dialog.TimeKind("Time")).IsEqualTo("Per move");
        }
    }

    [Test]
    public async Task Choose_APersonAfterAnEngine_KeepsTheSidesClock()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));
        var dialog = board.NewGame().Choose("Black", "Stockfish").Enter("Black's time per move", 3);

        dialog.Choose("Black", "Person");

        using (Assert.Multiple())
        {
            await Assert.That(dialog.TimeKind("Black's time")).IsEqualTo("Per move");
            await Assert.That(dialog.Text("Black's time per move")).IsEqualTo("3");
            await Assert.That(dialog.TimeKinds("Black's time")).Contains("No limit");
        }
    }

    [Test]
    public async Task EngineLimits_ShowOnlyForEngines_AndNodesOnlyForUci()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));
        var dialog = board.NewGame();
        var forAPerson = dialog.Shows("White depth") || dialog.Shows("White margin");

        dialog.Choose("White", "Stockfish").Choose("Black", "GNU Chess");

        using (Assert.Multiple())
        {
            await Assert.That(forAPerson).IsFalse();
            await Assert.That((dialog.Shows("White depth"), dialog.Shows("White nodes"), dialog.Shows("White margin"))).IsEqualTo((true, true, true));
            await Assert.That((dialog.Shows("Black depth"), dialog.Shows("Black nodes"), dialog.Shows("Black margin"))).IsEqualTo((true, false, true));
            await Assert.That((dialog.Text("White depth"), dialog.Text("White nodes"), dialog.Text("White margin"))).IsEqualTo(("", "", "100"));
        }
    }

    [Test]
    public async Task EngineLimits_ReachTheStartedGamesPlayer()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));

        board.NewGame().Choose("Black", "Stockfish").Enter("Black depth", 3).Enter("Black nodes", 777).Enter("Black margin", 250).Start();
        await board.EnginesSettled();

        await Assert.That(board.Viewer.Game.Players.Black is EnginePlayer { Depth: 3, Nodes: 777 } engine && engine.Margin == TimeSpan.FromMilliseconds(250))
            .IsTrue();
    }

    [Test]
    public async Task Swap_AnotherEngine_KeepsPonderingDepthAndMarginButNodesOnlyForUci()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));
        var dialog = board.NewGame().Choose("White", "Stockfish").TogglePonder("White")
            .Enter("White depth", 3).Enter("White nodes", 777).Enter("White margin", 250);

        dialog.Choose("White", "GNU Chess");
        var onXboard = (dialog.Ponders("White"), dialog.Text("White depth"), dialog.Text("White margin"), dialog.Shows("White nodes"));
        dialog.Choose("White", "Stockfish");

        using (Assert.Multiple())
        {
            await Assert.That(onXboard).IsEqualTo((true, "3", "250", false));
            await Assert.That(dialog.Text("White nodes")).IsEqualTo("");
        }
    }

    [Test]
    public async Task ZeroTime_TurnsStartOffAndSaysWhy()
    {
        using var board = BoardWindow.Open();
        board.Play("e2e4");
        var dialog = board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 0);
        var stopped = (dialog.CanStart, dialog.TimeProblem);

        dialog.Start();
        dialog.Press(Key.Enter);
        var moves = board.MoveRows;
        dialog.Enter("Time seconds", 30);

        using (Assert.Multiple())
        {
            await Assert.That(stopped).IsEqualTo((false, "Set a time above zero to start."));
            await Assert.That(moves).IsEquivalentTo(["1. e4"], CollectionOrdering.Matching);
            await Assert.That((dialog.CanStart, dialog.TimeProblem)).IsEqualTo((true, (string?)null));
        }
    }

    [Test]
    public async Task Rematch_KeepsTheClocksAndLimits_AndTheSplitEditors()
    {
        using var folder = new TestFolder();
        using var board = BoardWindow.Open(Engines(folder));
        board.NewGame().Choose("Black", "Stockfish").TogglePonder("Black")
            .Time("White's time", "Whole game").Enter("White's time minutes", 5)
            .Enter("Black's time per move", 2).Enter("Black depth", 3).Enter("Black margin", 250)
            .Start();
        await board.EnginesSettled();
        var first = board.Viewer.Game.Players;

        var rematch = board.NewGame();
        var shown = (rematch.OwnsTimes, rematch.TimeKind("White's time"), rematch.TimeKind("Black's time"), rematch.Text("Black depth"), rematch.Text("Black margin"));
        rematch.Start();
        await board.EnginesSettled();

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo((true, "Whole game", "Per move", "3", "250"));
            await Assert.That(board.Viewer.Game.Players).IsEqualTo(first);
            await Assert.That(board.Clock("White")).IsEqualTo("5:00");
            await Assert.That(board.Clock("Black")).IsEqualTo("0:02.0");
        }
    }

    [Test]
    public async Task Rematch_TenSecondsPlusATenth_ComesBackExactly()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 0).Enter("Time seconds", 10).Enter("Time increment", 0.1m).Start();

        var rematch = board.NewGame();
        var shown = (rematch.Text("Time minutes"), rematch.Text("Time seconds"), rematch.Text("Time increment"));
        rematch.Time("Time", "Hourglass").Time("Time", "Whole game").Start();
        board.Advance(TimeSpan.FromSeconds(1));
        board.Play("e2e4");

        using (Assert.Multiple())
        {
            await Assert.That(shown).IsEqualTo(("0", "10", 0.1m.ToString(CultureInfo.CurrentCulture)));
            await Assert.That(board.Clock("White")).IsEqualTo("0:09.1");
        }
    }

    [Test]
    public async Task OneMinuteFromTheDialog_WhiteNeverMoves_BlackWinsOnTime()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 1).Start();

        board.Advance(TimeSpan.FromMinutes(1));

        using (Assert.Multiple())
        {
            await Assert.That(board.Status).IsEqualTo("White ran out of time, Black wins");
            await Assert.That(board.ResultHeadline).IsEqualTo("Out of time");
        }
    }

    [Test]
    public async Task IncrementFromTheDialog_ShowsOnWhitesClockAfterItsMove()
    {
        using var board = BoardWindow.Open();
        board.NewGame().Time("Time", "Whole game").Enter("Time minutes", 1).Enter("Time increment", 2).Start();

        board.Advance(TimeSpan.FromSeconds(5));
        board.Play("e2e4");

        await Assert.That(board.Clock("White")).IsEqualTo("0:57");
    }
}
