using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using ChessLite;
using ChessLite.Primitives;

sealed class Sidebar : Border
{
    const double Gap = 10;
    const double CardGap = 8;
    const double MinMovesHeight = 56;

    readonly GameViewer _viewer;
    readonly DockPanel _layout;
    readonly PlayerRow _white = new(PlayerColor.White);
    readonly PlayerRow _black = new(PlayerColor.Black);
    readonly ThinkingBlock _whiteThinking = new(PlayerColor.White);
    readonly ThinkingBlock _blackThinking = new(PlayerColor.Black);
    readonly Border _thinkingRule = new() { Classes = { NeatTheme.Rule }, UseLayoutRounding = false };
    readonly Border _thinking;
    readonly AnalysisCard _analysis;
    readonly MoveList _moves;
    readonly EvaluationGraph _evaluation;
    bool _hasEvaluation;
    readonly TextBlock _opening = new()
    {
        Name = "Opening",
        Classes = { NeatTheme.Caption },
        Margin = new Thickness(6, 0, 0, 0),
        TextWrapping = TextWrapping.Wrap,
        MaxLines = 2,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    readonly TextBlock _comment = new()
    {
        Name = "MoveComment",
        Classes = { NeatTheme.Caption },
        Margin = new Thickness(6, 0, 0, 0),
        TextWrapping = TextWrapping.Wrap,
        MaxLines = 2,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    readonly Border _trouble;
    readonly TextBlock _troubleText = new() { Classes = { NeatTheme.Emphasis }, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    readonly Border _claim;
    readonly TextBlock _claimReason = new() { Classes = { NeatTheme.Caption } };
    readonly Border _review;
    readonly TextBlock _reviewing = new()
    {
        Classes = { NeatTheme.Emphasis },
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <param name="heading">What shows above the players, such as the way back to a tournament's games, or null for nothing.</param>
    public Sidebar(AnalysisSwitch analysis, CommandSet commands, Control? heading)
    {
        var viewer = analysis.Viewer;
        _viewer = viewer;
        _moves = new MoveList(viewer);
        _evaluation = new EvaluationGraph(viewer);
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        var divider = new Border { Classes = { NeatTheme.Rule }, Margin = new Thickness(52, 0, 0, 0), UseLayoutRounding = false };
        Grid.SetRow(divider, 1);
        var players = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        players.Children.AddRange([_white, divider, _black]);
        var playersCard = new Border { Classes = { NeatTheme.Card }, Child = players };

        Grid.SetRow(_thinkingRule, 1);
        var thinking = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        thinking.Children.AddRange([_whiteThinking, _thinkingRule, _blackThinking]);
        _thinking = new Border { Name = "Thinking", Classes = { NeatTheme.Card }, Child = thinking };
        _analysis = new AnalysisCard(analysis, commands);

        var claimText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        claimText.Children.AddRange([new TextBlock { Text = "Draw available", Classes = { NeatTheme.Title } }, _claimReason]);
        _trouble = Card("Trouble", Icon.TriangleAlert, _troubleText, action: null, NeatTheme.Problem);
        _claim = Card("Claim", Icon.Handshake, claimText, Primary(commands.Button(Commands.ClaimDraw, "Claim")), NeatTheme.Accent);
        _review = Card("Review", Icon.History, _reviewing, Primary(commands.Button(Commands.Last, "Back to game")), NeatTheme.Accent);

        var steps = new UniformGrid { Columns = 4 };
        foreach (var command in (Command[])[Commands.First, Commands.Previous, Commands.Next, Commands.Last])
        {
            var step = commands.IconButton(command);
            step.Classes.Add(NeatTheme.Nav);
            steps.Children.Add(step);
        }

        var navigation = new Border { Classes = { NeatTheme.Segmented }, Child = steps };
        var moves = new StackPanel { Spacing = 2 };
        moves.Children.AddRange([new TextBlock { Text = "Moves", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) }, _opening]);
        _layout = new DockPanel { VerticalSpacing = Gap };
        if (heading is not null)
        {
            DockPanel.SetDock(heading, Dock.Top);
            _layout.Children.Add(heading);
        }

        DockPanel.SetDock(playersCard, Dock.Top);
        DockPanel.SetDock(_trouble, Dock.Top);
        DockPanel.SetDock(_thinking, Dock.Top);
        DockPanel.SetDock(_analysis, Dock.Top);
        DockPanel.SetDock(_claim, Dock.Top);
        DockPanel.SetDock(moves, Dock.Top);
        DockPanel.SetDock(navigation, Dock.Bottom);
        DockPanel.SetDock(_review, Dock.Bottom);
        DockPanel.SetDock(_evaluation, Dock.Bottom);
        DockPanel.SetDock(_comment, Dock.Bottom);
        _layout.Children.AddRange([playersCard, _trouble, _thinking, _analysis, _claim, moves, navigation, _review, _evaluation, _comment, _moves.View]);
        Child = _layout;

        viewer.Changed += Refresh;
        viewer.ClockTicked += ShowClocks;
        viewer.ThinkingChanged += ShowThinking;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (!_hasEvaluation || double.IsInfinity(availableSize.Height))
        {
            return size;
        }

        var remaining = RemainingForMoves(availableSize.Height);
        var shouldShow = _evaluation.IsVisible
            ? remaining >= MinMovesHeight
            : remaining - (_evaluation.Height + Gap) >= MinMovesHeight;
        if (shouldShow == _evaluation.IsVisible)
        {
            return size;
        }

        _evaluation.IsVisible = shouldShow;
        return base.MeasureOverride(availableSize);
    }

    double RemainingForMoves(double availableHeight)
    {
        var innerHeight = availableHeight - Padding.Top - Padding.Bottom - BorderThickness.Top - BorderThickness.Bottom;
        var used = 0.0;
        var docked = 0;
        for (var i = 0; i < _layout.Children.Count; i++)
        {
            var child = _layout.Children[i];
            if (child == _moves.View || !child.IsVisible)
            {
                continue;
            }

            used += child.DesiredSize.Height;
            docked++;
        }

        return innerHeight - used - docked * Gap;
    }

    static Button Primary(Button button)
    {
        button.Classes.Add(NeatTheme.Primary);
        return button;
    }

    static Border Card(string name, Icon icon, Control text, Button? action, string tone)
    {
        var symbol = Icons.Create(icon, 16);
        symbol.Classes.Add(tone);
        var row = new DockPanel { HorizontalSpacing = CardGap };
        DockPanel.SetDock(symbol, Dock.Left);
        row.Children.Add(symbol);
        if (action is not null)
        {
            DockPanel.SetDock(action, Dock.Right);
            row.Children.Add(action);
        }

        row.Children.Add(text);
        return new Border { Name = name, Classes = { NeatTheme.Tinted, tone }, Child = row };
    }

    void Refresh()
    {
        var material = _viewer.ShownMaterial;
        var whiteToMove = _viewer.Shown.Position.SideToMove == PlayerColor.White;
        var live = !_viewer.IsReviewing && !_viewer.Game.IsOver;
        _white.Show(_viewer.PlayerName(PlayerColor.White), material, toMove: live && whiteToMove);
        _black.Show(_viewer.PlayerName(PlayerColor.Black), material, toMove: live && !whiteToMove);
        ShowClocks();
        var whiteOnTop = _viewer.Bottom == PlayerColor.Black;
        Grid.SetRow(_white, whiteOnTop ? 0 : 2);
        Grid.SetRow(_black, whiteOnTop ? 2 : 0);
        Grid.SetRow(_whiteThinking, whiteOnTop ? 0 : 2);
        Grid.SetRow(_blackThinking, whiteOnTop ? 2 : 0);
        var trouble = _viewer.Trouble;
        _trouble.IsVisible = trouble is not null;
        _troubleText.Text = trouble;
        _thinking.IsVisible = _viewer.HasEngine && _viewer.Analysis is null;
        var hasEvaluation = _viewer.HasEngine || !_viewer.Evaluations.IsEmpty;
        if (!hasEvaluation || !_hasEvaluation)
        {
            _evaluation.IsVisible = hasEvaluation;
        }

        _hasEvaluation = hasEvaluation;
        var comment = _viewer.ShownComment;
        _comment.IsVisible = comment is not null;
        _comment.Text = comment;
        var opening = _viewer.ShownOpening;
        _opening.IsVisible = opening is not null;
        _opening.Text = opening;
        ToolTip.SetTip(_opening, opening);
        ShowThinking();

        var reason = _viewer.DrawClaimReason;
        _claim.IsVisible = reason is not null;
        _claimReason.Text = reason;
        _review.IsVisible = _viewer.IsReviewing;
        _reviewing.Text = _viewer.Viewed == 0 ? "Viewing the start" : $"Viewing move {_viewer.Game.Plies[_viewer.Viewed - 1].Position.FullmoveNumber}";
        _moves.Show();
    }

    void ShowThinking()
    {
        var white = _viewer.Thinking(PlayerColor.White);
        var black = _viewer.Thinking(PlayerColor.Black);
        _whiteThinking.Show(_viewer.PlayerName(PlayerColor.White), white);
        _blackThinking.Show(_viewer.PlayerName(PlayerColor.Black), black);
        _thinkingRule.IsVisible = white is not null && black is not null;
        _analysis.Show();
    }

    void ShowClocks()
    {
        _white.ShowClock(_viewer.ClockText(PlayerColor.White), _viewer.Game.Clocks.Runs(PlayerColor.White));
        _black.ShowClock(_viewer.ClockText(PlayerColor.Black), _viewer.Game.Clocks.Runs(PlayerColor.Black));
    }

    sealed class PlayerRow : Grid
    {
        const double CapturedSize = 17;
        const double OverlapWithinKind = 9;
        const double OverlapBetweenKinds = 5;
        const string ToMove = "To move";

        readonly PlayerColor _side;
        readonly TextBlock _name = new() { Name = "PlayerName", Classes = { NeatTheme.PlayerName }, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly StackPanel _captured = new() { Orientation = Orientation.Horizontal };
        readonly List<PieceIcon> _icons = [];
        readonly TextBlock _lead = new() { Name = "Lead", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 0, 0, 0) };
        readonly TextBlock _clock = new() { Name = "Clock", Classes = { NeatTheme.Clock }, HorizontalAlignment = HorizontalAlignment.Right };
        readonly Ellipse _toMoveDot = new() { Classes = { NeatTheme.Accent } };
        readonly TextBlock _toMoveText = new() { Name = "ToMove", Classes = { NeatTheme.ToMove } };

        public PlayerRow(PlayerColor side)
        {
            _side = side;
            var white = side == PlayerColor.White;
            Name = white ? "White" : "Black";
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            ColumnSpacing = 10;
            Margin = new Thickness(10, 8);

            var avatar = new Border
            {
                Classes = { white ? NeatTheme.WhiteAvatar : NeatTheme.BlackAvatar },
                Child = new PieceIcon(22) { Piece = white ? PieceType.WhiteKing : PieceType.BlackKing },
            };

            var detail = new StackPanel { Orientation = Orientation.Horizontal, MinHeight = CapturedSize };
            detail.Children.AddRange([_captured, _lead]);
            var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            identity.Children.AddRange([_name, detail]);

            var toMove = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Right };
            toMove.Children.AddRange([_toMoveDot, _toMoveText]);
            var turn = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            turn.Children.AddRange([_clock, toMove]);
            SetColumn(identity, 1);
            SetColumn(turn, 2);
            Children.AddRange([avatar, identity, turn]);
        }

        public void Show(string name, Material material, bool toMove)
        {
            _name.Text = name;
            var taken = material.TakenBy(_side);
            while (_icons.Count < taken.Length)
            {
                var icon = new PieceIcon(CapturedSize);
                _icons.Add(icon);
                _captured.Children.Add(icon);
            }

            for (var i = 0; i < _icons.Count; i++)
            {
                var icon = _icons[i];
                icon.IsVisible = i < taken.Length;
                if (icon.IsVisible)
                {
                    icon.Piece = taken[i];
                    icon.Margin = new Thickness(i == 0 ? 0 : taken[i] == taken[i - 1] ? -OverlapWithinKind : -OverlapBetweenKinds, 0, 0, 0);
                }
            }

            var lead = material.LeadFor(_side);
            _lead.Text = lead > 0 ? $"+{lead}" : null;
            _lead.IsVisible = lead > 0;
            _toMoveDot.IsVisible = toMove;
            _toMoveText.Text = toMove ? ToMove : null;
        }

        public void ShowClock(string? time, bool running)
        {
            _clock.Text = time;
            _clock.IsVisible = time is not null;
            _clock.Classes.Set(NeatTheme.Running, running);
        }
    }

    sealed class ThinkingBlock : Grid
    {
        const double SideSize = 16;

        readonly TextBlock _engine = new() { Name = "Engine", Classes = { NeatTheme.Emphasis }, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _score = new() { Name = "Score", Classes = { NeatTheme.Evaluation } };
        readonly TextBlock _depth = new() { Name = "Depth", Classes = { NeatTheme.Caption } };
        readonly TextBlock _effort = new()
        {
            Name = "Effort",
            Classes = { NeatTheme.Caption },
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        readonly TextBlock _tables = new() { Name = "Tables", Classes = { NeatTheme.Caption }, TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _line = new() { Name = "Line", Classes = { NeatTheme.Variation } };

        public ThinkingBlock(PlayerColor side)
        {
            var white = side == PlayerColor.White;
            Name = white ? "WhiteThinking" : "BlackThinking";
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto");
            ColumnSpacing = 6;
            RowSpacing = 2;
            Margin = new Thickness(10, 8);

            var piece = new PieceIcon(SideSize) { Piece = white ? PieceType.WhiteKing : PieceType.BlackKing };
            var search = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
            SetColumn(_effort, 1);
            search.Children.AddRange([_depth, _effort]);
            SetColumn(_engine, 1);
            SetColumn(_score, 2);
            SetRow(search, 1);
            SetColumnSpan(search, 3);
            SetRow(_tables, 2);
            SetColumnSpan(_tables, 3);
            SetRow(_line, 3);
            SetColumnSpan(_line, 3);
            Children.AddRange([piece, _engine, _score, search, _tables, _line]);
        }

        public void Show(string engine, ThinkingText? thinking)
        {
            IsVisible = thinking is not null;
            _engine.Text = engine;
            (_score.Text, _depth.Text, _effort.Text, _tables.Text, _line.Text) = thinking is null
                ? (null, null, null, null, null)
                : (thinking.Score, thinking.Depth, thinking.Effort, thinking.Tables, thinking.Line);
            _tables.IsVisible = !string.IsNullOrEmpty(_tables.Text);
            ToolTip.SetTip(_line, string.IsNullOrEmpty(_line.Text) ? null : _line.Text);
        }
    }
}
