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

    readonly GameSession _session;
    readonly PlayerRow _white = new(PlayerColor.White);
    readonly PlayerRow _black = new(PlayerColor.Black);
    readonly MoveList _moves;
    readonly Border _claim;
    readonly TextBlock _claimReason = new() { Classes = { NeatTheme.Caption } };
    readonly Border _review;
    readonly TextBlock _reviewing = new()
    {
        Classes = { NeatTheme.Emphasis },
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };
    readonly TextBlock _notice = new() { Name = "Notice", TextWrapping = TextWrapping.Wrap };

    public Sidebar(GameSession session, CommandSet commands)
    {
        _session = session;
        _moves = new MoveList(session);
        Width = NeatTheme.SidebarWidth;
        Classes.Add(NeatTheme.Sidebar);

        var divider = new Border { Classes = { NeatTheme.Divider }, UseLayoutRounding = false };
        Grid.SetRow(divider, 1);
        var players = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto") };
        players.Children.AddRange([_white, divider, _black]);
        var playersCard = new Border { Classes = { NeatTheme.Card }, Child = players };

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
        DockPanel.SetDock(_claim, Dock.Top);
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(navigation, Dock.Bottom);
        DockPanel.SetDock(_review, Dock.Bottom);
        DockPanel.SetDock(_notice, Dock.Bottom);
        layout.Children.AddRange([playersCard, _claim, heading, navigation, _review, _notice, _moves.View]);
        Child = layout;

        session.Changed += Refresh;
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
        var material = _session.ShownMaterial;
        var whiteToMove = _session.Shown.Position.WhiteToMove;
        var live = !_session.IsReviewing && !_session.IsOver;
        _white.Show(material, toMove: live && whiteToMove);
        _black.Show(material, toMove: live && !whiteToMove);
        var whiteOnTop = _session.Bottom == PlayerColor.Black;
        Grid.SetRow(_white, whiteOnTop ? 0 : 2);
        Grid.SetRow(_black, whiteOnTop ? 2 : 0);

        var reason = _session.DrawClaimReason;
        _claim.IsVisible = reason is not null;
        _claimReason.Text = reason;
        _review.IsVisible = _session.IsReviewing;
        _reviewing.Text = _session.Viewed == 0 ? "Viewing the start" : $"Viewing move {_session.MoveNumberAt(_session.Viewed)}";
        _notice.Text = _session.Notice;
        _notice.IsVisible = _session.Notice is not null;
        _moves.Show();
    }

    sealed class PlayerRow : Grid
    {
        const double CapturedSize = 17;
        const double OverlapWithinKind = 9;
        const double OverlapBetweenKinds = 5;

        readonly PlayerColor _side;
        readonly StackPanel _captured = new() { Orientation = Orientation.Horizontal };
        readonly List<PieceIcon> _icons = [];
        readonly TextBlock _lead = new() { Name = "Lead", Classes = { NeatTheme.Lead }, Margin = new Thickness(6, 0, 0, 0) };
        readonly StackPanel _toMove = new() { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };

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
            identity.Children.AddRange([new TextBlock { Text = Name, Classes = { NeatTheme.PlayerName } }, detail]);

            _toMove.Children.AddRange([new Ellipse { Classes = { NeatTheme.Accent } }, new TextBlock { Text = "To move", Classes = { NeatTheme.ToMove } }]);
            SetColumn(identity, 1);
            SetColumn(_toMove, 2);
            Children.AddRange([avatar, identity, _toMove]);
        }

        public void Show(Material material, bool toMove)
        {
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
            _toMove.IsVisible = toMove;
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
