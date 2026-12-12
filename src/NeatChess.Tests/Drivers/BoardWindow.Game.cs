using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

sealed partial class BoardWindow
{
    /// <summary>
    /// The name of the player the sidebar marks as to move, or null while it marks neither, as when the game is over or the board
    /// shows an earlier move.
    /// </summary>
    public string? ToMove => ((string[])["White", "Black"]).Where(side => Shown(Named<Control>(side), "ToMove") != "").Select(PlayerName).SingleOrDefault();

    /// <summary>What the sidebar's trouble card says went wrong with an engine, or null while the card is hidden.</summary>
    public string? Trouble => Named<Control>("Trouble") is { IsEffectivelyVisible: true } card
        ? card.GetVisualDescendants().OfType<TextBlock>().Single().Text
        : null;

    public bool ReviewBarVisible => Named<Control>("Review").IsEffectivelyVisible;

    public bool ClaimCardVisible => Named<Control>("Claim").IsEffectivelyVisible;

    public string? PlayerName(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "PlayerName").Text;

    public string? Lead(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Lead") is { IsEffectivelyVisible: true } lead
            ? lead.Text
            : null;

    public string? Clock(string side) => ClockFace(side) is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    public IBrush? ClockColor(string side) => ClockFace(side).Foreground;

    public bool ThinkingPanelVisible => Named<Control>("Thinking").IsEffectivelyVisible;

    /// <summary>How many times an engine's new thinking has made the window read it. The window does that at most once a frame.</summary>
    public int ThinkingUpdates => Viewer.ThinkingUpdates;

    /// <summary>What the thinking panel shows for <paramref name="side"/>, "White" or "Black", or null when it shows no block for it.</summary>
    public ThinkingText? Thinking(string side) => Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block
        ? new ThinkingText(Shown(block, "Score"), Shown(block, "Depth"), Shown(block, "Effort"), Shown(block, "Line"))
        : null;

    public EvaluationGraph Graph => Named<EvaluationGraph>("Evaluation");

    public bool GraphVisible => Graph.IsEffectivelyVisible;

    /// <summary>The ply each point of the evaluation graph stands for, left to right.</summary>
    public int[] GraphPlies => [.. Viewer.Evaluations.ToArray().Select(point => point.Ply)];

    public string? ThinkingEngine(string side) =>
        Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block ? Shown(block, "Engine") : null;

    public string? ThinkingLineTip(string side) => ToolTip.GetTip(ThinkingPart(side, "Line")) as string;

    public Rect ThinkingPartBounds(string side, string part)
    {
        var text = ThinkingPart(side, part);
        var origin = text.TranslatePoint(default, _window) ?? throw new InvalidOperationException($"{part} is not in the window.");
        return new Rect(origin, text.Bounds.Size);
    }

    public string? ResultHeadline =>
        Named<Control>("Result").IsEffectivelyVisible ? Named<TextBlock>("ResultHeadline").Text : null;

    /// <summary>The result card's score, headline, and detail, or null while the card is hidden.</summary>
    public (string? Score, string? Headline, string? Detail)? ResultCard =>
        Named<Control>("Result").IsEffectivelyVisible
            ? (Named<TextBlock>("ResultScore").Text, Named<TextBlock>("ResultHeadline").Text, Named<TextBlock>("ResultDetail").Text)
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
        (MoveCells[ply - 1].GetVisualDescendants().OfType<TextBlock>().Single().Foreground as ISolidColorBrush)?.Color;

    public void Flip() => Type(Key.F);

    public void Undo() => Type(Hotkeys.Undo[0].Key, Hotkeys.Undo[0].KeyModifiers);

    public NewGameDialog NewGame()
    {
        Type(Key.N, Hotkeys.CommandModifiers);
        return NewGameDialog.Of(this);
    }

    public void ClickMove(int ply) => ClickAt(MoveCells[ply - 1]);

    public void ClickGraphPoint(int index)
    {
        var graph = Graph;
        var at = graph.TranslatePoint(graph.Center(Viewer.Evaluations[index]), _window)
            ?? throw new InvalidOperationException("The evaluation graph is not in the window.");
        Settle(() => _window.MouseDown(at, MouseButton.Left));
        Settle(() => _window.MouseUp(at, MouseButton.Left));
    }

    public void FocusMove(int ply) => Settle(() => MoveCells[ply - 1].Focus(NavigationMethod.Tab));

    public void ScrollMovesToTop()
    {
        var center = Moves.TranslatePoint(new Rect(Moves.Bounds.Size).Center, _window)
            ?? throw new InvalidOperationException("The move list is not in the window.");
        Settle(() => _window.MouseWheel(center, new Vector(0, 100)));
    }

    public double MoveTop(int ply) => MoveCells[ply - 1].TranslatePoint(default, _window)?.Y
        ?? throw new InvalidOperationException($"Move {ply} is not in the window.");

    public bool IsMoveVisible(int ply)
    {
        var (moves, cell) = (Moves, MoveCells[ply - 1]);
        var top = cell.TranslatePoint(default, moves)
            ?? throw new InvalidOperationException($"Move {ply} is not in the move list.");
        return top.Y >= 0 && top.Y + cell.Bounds.Height <= moves.Viewport.Height;
    }

    TextBlock ClockFace(string side) =>
        Named<Control>(side).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Clock");

    ScrollViewer Moves => Named<ScrollViewer>("Moves");

    Grid MoveGrid => (Grid)Moves.Content!;

    ToggleButton[] MoveCells =>
        [.. MoveGrid.Children.OfType<ToggleButton>().OrderBy(Grid.GetRow).ThenBy(Grid.GetColumn)];

    TextBlock ThinkingPart(string side, string name) =>
        Named<Control>($"{side}Thinking").GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == name);

    static string? Text(Control control) =>
        control is TextBlock text ? text.Text : (string?)((ContentControl)control).Content;
}
