using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace NeatChess.Tests;

/// <summary>
/// The game sidebar: each player's row, the thinking panel, the trouble, claim, and review cards, the opening, the viewed move's
/// comment, and the evaluation graph.
/// </summary>
sealed class SidebarDriver(Ui ui, Func<GameViewer> viewer)
{
    /// <summary>
    /// The name of the player the sidebar marks as to move, or null while it marks neither, as when the game is over or the board
    /// shows an earlier move.
    /// </summary>
    public string? ToMove => ((string[])["White", "Black"]).Where(side => Row(side).Text("ToMove") != "").Select(PlayerName).SingleOrDefault();

    /// <summary>What the sidebar's trouble card says went wrong with an engine, or null while the card is hidden.</summary>
    public string? Trouble => ui.Named<Control>("Trouble") is { IsEffectivelyVisible: true } card
        ? ui.Within(card).All<TextBlock>().Single().Text
        : null;

    /// <summary>The comment the sidebar shows for the viewed move, or null while it shows none.</summary>
    public string? MoveComment => ui.Named<TextBlock>("MoveComment") is { IsEffectivelyVisible: true } line ? line.Text : null;

    /// <summary>The opening the sidebar names above the moves, or null while it names none.</summary>
    public string? Opening => ui.Named<TextBlock>("Opening") is { IsEffectivelyVisible: true } line ? line.Text : null;

    public string? OpeningTip => ToolTip.GetTip(ui.Named<TextBlock>("Opening")) as string;

    public bool ReviewBarVisible => ui.Named<Control>("Review").IsEffectivelyVisible;

    public bool ClaimCardVisible => ui.Named<Control>("Claim").IsEffectivelyVisible;

    public bool ThinkingPanelVisible => ui.Named<Control>("Thinking").IsEffectivelyVisible;

    /// <summary>How many times an engine's new thinking has made the window read it. The window does that at most once a frame.</summary>
    public int ThinkingUpdates => viewer().ThinkingUpdates;

    public EvaluationGraph Graph => ui.Named<EvaluationGraph>("Evaluation");

    public bool GraphVisible => Graph.IsEffectivelyVisible;

    /// <summary>The ply each point of the evaluation graph stands for, left to right.</summary>
    public int[] GraphPlies => [.. viewer().Evaluations.ToArray().Select(point => point.Ply)];

    public string? PlayerName(string side) => Row(side).Named<TextBlock>("PlayerName").Text;

    public string? Lead(string side) => Row(side).Named<TextBlock>("Lead") is { IsEffectivelyVisible: true } lead ? lead.Text : null;

    public string? Clock(string side) => ClockFace(side) is { IsEffectivelyVisible: true } clock ? clock.Text : null;

    public IBrush? ClockColor(string side) => ClockFace(side).Foreground;

    /// <summary>What the thinking panel shows for <paramref name="side"/>, "White" or "Black", or null when it shows no block for it.</summary>
    public ThinkingText? Thinking(string side) => ThinkingBlock(side) is { } block
        ? new ThinkingText(block.Text("Score"), block.Text("Depth"), block.Text("Effort"), block.Text("Tables"), block.Text("Line"))
        : null;

    public string? ThinkingEngine(string side) => ThinkingBlock(side)?.Text("Engine");

    public string? ThinkingLineTip(string side) => ToolTip.GetTip(ThinkingPart(side, "Line")) as string;

    public Rect ThinkingPartBounds(string side, string part) => ui.Bounds(ThinkingPart(side, part));

    /// <summary>Whether the part of <paramref name="side"/>'s thinking block named <paramref name="part"/> shows all of its text, with none trimmed away.</summary>
    public bool ShowsWholeThinkingPart(string side, string part) => ThinkingPart(side, part).TextLayout.TextLines.All(line => !line.HasCollapsed);

    public void ClickGraphPoint(int index)
    {
        var graph = Graph;
        ui.Click(graph.TranslatePoint(graph.Center(viewer().Evaluations[index]), ui.Window)
            ?? throw new InvalidOperationException("The evaluation graph is not in the window."));
    }

    /// <summary>One player's row, named for its side, which <see cref="TileWindow"/> reads the same way on a tile.</summary>
    Ui Row(string side) => ui.Within(ui.Named<Control>(side));

    TextBlock ClockFace(string side) => Row(side).Named<TextBlock>("Clock");

    Ui? ThinkingBlock(string side) =>
        ui.Named<Control>($"{side}Thinking") is { IsEffectivelyVisible: true } block ? ui.Within(block) : null;

    TextBlock ThinkingPart(string side, string name) => ui.Within(ui.Named<Control>($"{side}Thinking")).Named<TextBlock>(name);
}
