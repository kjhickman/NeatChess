using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>
    /// The name of the player the sidebar marks as to move, or null while it marks neither, as when the game is over or the board
    /// shows an earlier move.
    /// </summary>
    public string? ToMove => ((string[])["White", "Black"]).Where(side => Row(side).Text("ToMove") != "").Select(PlayerName).SingleOrDefault();

    /// <summary>What the sidebar's trouble card says went wrong with an engine, or null while the card is hidden.</summary>
    public string? Trouble => _ui.Named<Control>("Trouble") is { IsEffectivelyVisible: true } card
        ? _ui.Within(card).All<TextBlock>().Single().Text
        : null;

    public bool ReviewBarVisible => _ui.Named<Control>("Review").IsEffectivelyVisible;

    public bool ClaimCardVisible => _ui.Named<Control>("Claim").IsEffectivelyVisible;

    public string? PlayerName(string side) => Row(side).Named<TextBlock>("PlayerName").Text;

    public string? Lead(string side) => Row(side).Named<TextBlock>("Lead") is { IsEffectivelyVisible: true } lead ? lead.Text : null;

    public string? Clock(string side) => ClockFace(side) is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    public IBrush? ClockColor(string side) => ClockFace(side).Foreground;

    public bool ThinkingPanelVisible => _ui.Named<Control>("Thinking").IsEffectivelyVisible;

    /// <summary>How many times an engine's new thinking has made the window read it. The window does that at most once a frame.</summary>
    public int ThinkingUpdates => Viewer.ThinkingUpdates;

    /// <summary>What the thinking panel shows for <paramref name="side"/>, "White" or "Black", or null when it shows no block for it.</summary>
    public ThinkingText? Thinking(string side) => ThinkingBlock(side) is { } block
        ? new ThinkingText(block.Text("Score"), block.Text("Depth"), block.Text("Effort"), block.Text("Line"))
        : null;

    public EvaluationGraph Graph => _ui.Named<EvaluationGraph>("Evaluation");

    public bool GraphVisible => Graph.IsEffectivelyVisible;

    /// <summary>The ply each point of the evaluation graph stands for, left to right.</summary>
    public int[] GraphPlies => [.. Viewer.Evaluations.ToArray().Select(point => point.Ply)];

    public string? ThinkingEngine(string side) => ThinkingBlock(side)?.Text("Engine");

    public string? ThinkingLineTip(string side) => ToolTip.GetTip(ThinkingPart(side, "Line")) as string;

    public Rect ThinkingPartBounds(string side, string part) => _ui.Bounds(ThinkingPart(side, part));

    public string? ResultHeadline =>
        _ui.Named<Control>("Result").IsEffectivelyVisible ? _ui.Named<TextBlock>("ResultHeadline").Text : null;

    /// <summary>The result card's score, headline, and detail, or null while the card is hidden.</summary>
    public (string? Score, string? Headline, string? Detail)? ResultCard =>
        _ui.Named<Control>("Result").IsEffectivelyVisible
            ? (_ui.Named<TextBlock>("ResultScore").Text, _ui.Named<TextBlock>("ResultHeadline").Text, _ui.Named<TextBlock>("ResultDetail").Text)
            : null;

    public string[] MoveRows =>
    [
        .. MoveGrid.Children
            .GroupBy(Grid.GetRow)
            .OrderBy(row => row.Key)
            .Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(Text))),
    ];

    public int HighlightedPly => Array.FindIndex(MoveCells, cell => cell.IsChecked == true) + 1;

    public Color? MoveColor(int ply) =>
        (_ui.Within(MoveCells[ply - 1]).All<TextBlock>().Single().Foreground as ISolidColorBrush)?.Color;

    public void Flip() => Type(Key.F);

    public void Undo() => Type(Ui.Hotkeys.Undo[0].Key, Ui.Hotkeys.Undo[0].KeyModifiers);

    public NewGameDialog NewGame()
    {
        Type(Key.N, Ui.Hotkeys.CommandModifiers);
        return NewGameDialog.Of(this);
    }

    public void ClickMove(int ply) => _ui.Click(MoveCells[ply - 1]);

    public void ClickGraphPoint(int index)
    {
        var graph = Graph;
        _ui.Click(graph.TranslatePoint(graph.Center(Viewer.Evaluations[index]), _window)
            ?? throw new InvalidOperationException("The evaluation graph is not in the window."));
    }

    public void FocusMove(int ply) => Ui.Settle(() => MoveCells[ply - 1].Focus(NavigationMethod.Tab));

    public void ScrollMovesToTop() => _ui.Wheel(Moves, new Vector(0, 100));

    public double MoveTop(int ply) => _ui.Bounds(MoveCells[ply - 1]).Y;

    public bool IsMoveVisible(int ply)
    {
        var (moves, cell) = (Moves, MoveCells[ply - 1]);
        var top = cell.TranslatePoint(default, moves)
            ?? throw new InvalidOperationException($"Move {ply} is not in the move list.");
        return top.Y >= 0 && top.Y + cell.Bounds.Height <= moves.Viewport.Height;
    }

    TextBlock ClockFace(string side) => Row(side).Named<TextBlock>("Clock");

    Ui Row(string side) => _ui.Within(_ui.Named<Control>(side));

    Ui? ThinkingBlock(string side) =>
        _ui.Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block ? _ui.Within(block) : null;

    ScrollViewer Moves => _ui.Named<ScrollViewer>("Moves");

    Grid MoveGrid => (Grid)Moves.Content!;

    ToggleButton[] MoveCells =>
        [.. MoveGrid.Children.OfType<ToggleButton>().OrderBy(Grid.GetRow).ThenBy(Grid.GetColumn)];

    TextBlock ThinkingPart(string side, string name) => _ui.Within(_ui.Named<Control>($"{side}Thinking")).Named<TextBlock>(name);

    static string? Text(Control control) =>
        control is TextBlock text ? text.Text : (string?)((ContentControl)control).Content;
}
