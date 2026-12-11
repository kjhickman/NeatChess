using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using ChessLite;
using ChessLite.Primitives;

sealed class Sidebar : Border
{
    const double Gap = 10;
    const double CardGap = 8;

    readonly GameViewer _viewer;
    readonly PlayerRow _white = new(PlayerColor.White);
    readonly PlayerRow _black = new(PlayerColor.Black);
    readonly ThinkingBlock _whiteThinking = new(PlayerColor.White);
    readonly ThinkingBlock _blackThinking = new(PlayerColor.Black);
    readonly Border _thinkingRule = new() { Classes = { NeatTheme.Rule }, UseLayoutRounding = false };
    readonly Border _thinking;
    readonly MoveList _moves;
    readonly EvaluationGraph _evaluation;
    readonly Border _claim;
    readonly TextBlock _claimReason = new() { Classes = { NeatTheme.Caption } };
    readonly Border _review;
    readonly TextBlock _reviewing = new()
    {
        Classes = { NeatTheme.Emphasis },
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    public Sidebar(GameViewer viewer, CommandSet commands)
    {
        _viewer = viewer;
        _moves = new MoveList(viewer);
        _evaluation = new EvaluationGraph(viewer);
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        var divider = new Border { Classes = { NeatTheme.Divider }, UseLayoutRounding = false };
        Grid.SetRow(divider, 1);
        var players = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        players.Children.AddRange([_white, divider, _black]);
        var playersCard = new Border { Classes = { NeatTheme.Card }, Child = players };

        Grid.SetRow(_thinkingRule, 1);
        var thinking = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        thinking.Children.AddRange([_whiteThinking, _thinkingRule, _blackThinking]);
        _thinking = new Border { Name = "Thinking", Classes = { NeatTheme.Card }, Child = thinking };

        var claimText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        claimText.Children.AddRange([new TextBlock { Text = "Draw available", Classes = { NeatTheme.Title } }, _claimReason]);
        _claim = Card("Claim", Icon.Handshake, claimText, Primary(commands.Button(Commands.ClaimDraw, "Claim")));
        _review = Card("Review", Icon.History, _reviewing, Primary(commands.Button(Commands.Last, "Back to game")));

        var steps = new UniformGrid { Columns = 4 };
        foreach (var command in (Command[])[Commands.First, Commands.Previous, Commands.Next, Commands.Last])
        {
            var step = commands.IconButton(command);
            step.Classes.Add(NeatTheme.Nav);
            steps.Children.Add(step);
        }

        var navigation = new Border { Classes = { NeatTheme.Segmented }, Child = steps };
        var heading = new TextBlock { Text = "Moves", Classes = { NeatTheme.Section }, Margin = new Thickness(6, 4, 0, 0) };
        var layout = new DockPanel { VerticalSpacing = Gap };
        DockPanel.SetDock(playersCard, Dock.Top);
        DockPanel.SetDock(_thinking, Dock.Top);
        DockPanel.SetDock(_claim, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(navigation, Dock.Bottom);
        DockPanel.SetDock(_review, Dock.Bottom);
        DockPanel.SetDock(_evaluation, Dock.Bottom);
        layout.Children.AddRange([playersCard, _thinking, _claim, heading, navigation, _review, _evaluation, _moves.View]);
        Child = layout;

        viewer.Changed += Refresh;
        viewer.ClockTicked += ShowClocks;
        viewer.ThinkingChanged += ShowThinking;
        Refresh();
    }

    protected override Type StyleKeyOverride => typeof(Border);

    static Button Primary(Button button)
    {
        button.Classes.Add(NeatTheme.Primary);
        return button;
    }

    static Border Card(string name, Icon icon, Control text, Button action)
    {
        var symbol = Icons.Create(icon, 16);
        symbol.Classes.Add(NeatTheme.Accent);
        var row = new DockPanel { HorizontalSpacing = CardGap };
        DockPanel.SetDock(symbol, Dock.Left);
        DockPanel.SetDock(action, Dock.Right);
        row.Children.AddRange([symbol, action, text]);
        return new Border { Name = name, Classes = { NeatTheme.Tinted }, Child = row };
    }

    void Refresh()
    {
        var material = _viewer.ShownMaterial;
        var whiteToMove = _viewer.Shown.Position.WhiteToMove;
        var live = !_viewer.IsReviewing && !_viewer.Game.IsOver;
        _white.Show(_viewer.PlayerName(PlayerColor.White), material, toMove: live && whiteToMove);
        _black.Show(_viewer.PlayerName(PlayerColor.Black), material, toMove: live && !whiteToMove);
        ShowClocks();
        var whiteOnTop = _viewer.Bottom == PlayerColor.Black;
        Grid.SetRow(_white, whiteOnTop ? 0 : 2);
        Grid.SetRow(_black, whiteOnTop ? 2 : 0);
        Grid.SetRow(_whiteThinking, whiteOnTop ? 0 : 2);
        Grid.SetRow(_blackThinking, whiteOnTop ? 2 : 0);
        _thinking.IsVisible = _viewer.HasEngine;
        _evaluation.IsVisible = _viewer.HasEngine || !_viewer.Evaluations.IsEmpty;
        ShowThinking();

        var reason = _viewer.DrawClaimReason;
        _claim.IsVisible = reason is not null;
        _claimReason.Text = reason;
        _review.IsVisible = _viewer.IsReviewing;
        _reviewing.Text = _viewer.Viewed == 0 ? "Viewing the start" : $"Viewing move {_viewer.Game.MoveNumberAt(_viewer.Viewed)}";
        _moves.Show();
    }

    void ShowThinking()
    {
        var white = _viewer.Thinking(PlayerColor.White);
        var black = _viewer.Thinking(PlayerColor.Black);
        _whiteThinking.Show(_viewer.PlayerName(PlayerColor.White), white);
        _blackThinking.Show(_viewer.PlayerName(PlayerColor.Black), black);
        _thinkingRule.IsVisible = white is not null && black is not null;
    }

    void ShowClocks()
    {
        _white.ShowClock(_viewer.ClockText(PlayerColor.White), _viewer.ClockRuns(PlayerColor.White));
        _black.ShowClock(_viewer.ClockText(PlayerColor.Black), _viewer.ClockRuns(PlayerColor.Black));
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
        readonly TextBlock _lead = new() { Name = "Lead", Classes = { NeatTheme.Lead }, Margin = new Thickness(6, 0, 0, 0) };
        readonly TextBlock _clock = new() { Name = "Clock", Classes = { NeatTheme.Clock }, HorizontalAlignment = HorizontalAlignment.Right };
        readonly Ellipse _toMoveDot = new() { Classes = { NeatTheme.Accent } };
        readonly TextBlock _toMoveText = new() { Classes = { NeatTheme.ToMove } };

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
        readonly TextBlock _line = new() { Name = "Line", Classes = { NeatTheme.Variation } };

        public ThinkingBlock(PlayerColor side)
        {
            var white = side == PlayerColor.White;
            Name = white ? "WhiteThinking" : "BlackThinking";
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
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
            SetRow(_line, 2);
            SetColumnSpan(_line, 3);
            Children.AddRange([piece, _engine, _score, search, _line]);
        }

        public void Show(string engine, ThinkingText? thinking)
        {
            IsVisible = thinking is not null;
            _engine.Text = engine;
            (_score.Text, _depth.Text, _effort.Text, _line.Text) = thinking is null
                ? (null, null, null, null)
                : (thinking.Score, thinking.Depth, thinking.Effort, thinking.Line);
            ToolTip.SetTip(_line, string.IsNullOrEmpty(_line.Text) ? null : _line.Text);
        }
    }

    sealed class PieceIcon : Control
    {
        static readonly ImmutablePen Halo = new(new ImmutableSolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 4);

        readonly double _size;
        PieceType _piece;

        public PieceIcon(double size)
        {
            _size = size;
            Width = size;
            Height = size;
            ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        }

        public PieceType Piece
        {
            get => _piece;
            set
            {
                _piece = value;
                InvalidateVisual();
            }
        }

        public override void Render(DrawingContext context)
        {
            if (_piece == PieceType.None)
            {
                return;
            }

            using var scale = context.PushTransform(Matrix.CreateScale(_size / 64, _size / 64));
            if (_piece >= PieceType.BlackPawn && ActualThemeVariant == ThemeVariant.Dark)
            {
                PieceShapes.DrawHalo(context, _piece, Halo);
            }

            PieceShapes.Draw(context, _piece);
        }
    }
}
