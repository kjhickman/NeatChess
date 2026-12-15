using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using ChessLite;
using ChessLite.State;

sealed class MoveList
{
    readonly GameViewer _viewer;
    readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,*") };
    readonly ScrollViewer _scroll;
    readonly List<MoveCell> _cells = [];
    readonly List<TextBlock> _numbers = [];
    int _checked;
    (int Viewed, int Plies) _scrolledTo;

    public MoveList(GameViewer viewer)
    {
        _viewer = viewer;
        _scroll = new ScrollViewer { Name = "Moves", Content = _grid };
        _scroll.SizeChanged += (_, _) => BringViewedIntoView();
    }

    public Control View => _scroll;

    public void Show()
    {
        var game = _viewer.Game;
        var plies = game.PlyCount;
        var initial = game.Plies[0].Position;
        var skipped = initial.SideToMove == PlayerColor.White ? 0 : 1;
        var rows = plies == 0 ? 0 : (plies + skipped + 1) / 2;
        var keptCells = KeptCells(game.Plies);
        var keptRows = keptCells == 0 ? 0 : Math.Min(_numbers.Count, rows);

        while (_grid.RowDefinitions.Count < rows)
        {
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        while (_grid.RowDefinitions.Count > rows)
        {
            _grid.RowDefinitions.RemoveAt(_grid.RowDefinitions.Count - 1);
        }

        Resize(_numbers, rows, _ => new TextBlock { Classes = { NeatTheme.MoveNumber } });
        for (var row = keptRows; row < rows; row++)
        {
            var number = _numbers[row];
            number.Text = row == 0 && skipped == 1 ? $"{initial.FullmoveNumber}..." : $"{initial.FullmoveNumber + row}.";
            Grid.SetRow(number, row);
        }

        Resize(_cells, plies, NewCell);
        for (var ply = keptCells + 1; ply <= plies; ply++)
        {
            var cell = _cells[ply - 1];
            var slot = ply - 1 + skipped;
            cell.After = game.Plies[ply].Position;
            cell.Content = game.Plies[ply].San;
            cell.Classes.Set(NeatTheme.Book, game.Plies[ply].Origin is MoveOrigin.FromBook);
            Grid.SetRow(cell, slot / 2);
            Grid.SetColumn(cell, 1 + slot % 2);
        }

        Check(_viewer.Viewed);
        var view = (_viewer.Viewed, plies);
        if (view == _scrolledTo)
        {
            return;
        }

        _scrolledTo = view;
        BringViewedIntoView();
    }

    void BringViewedIntoView()
    {
        if (_checked == 0)
        {
            _scroll.ScrollToHome();
        }
        else
        {
            _cells[_checked - 1].BringIntoView();
        }
    }

    int KeptCells(ReadOnlySpan<Ply> plies)
    {
        var common = Math.Min(_cells.Count, plies.Length - 1);
        return common > 0 && ReferenceEquals(_cells[common - 1].After, plies[common].Position) ? common : 0;
    }

    void Check(int viewed)
    {
        if (_checked != viewed && _checked >= 1 && _checked <= _cells.Count)
        {
            _cells[_checked - 1].IsChecked = false;
        }

        _checked = viewed;
        if (viewed >= 1)
        {
            _cells[viewed - 1].IsChecked = true;
        }
    }

    MoveCell NewCell(int index)
    {
        var cell = new MoveCell { HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { NeatTheme.Ply } };
        cell.Click += (_, _) => _viewer.View(index + 1);
        return cell;
    }

    void Resize<T>(List<T> items, int count, Func<int, T> create) where T : Control
    {
        while (items.Count < count)
        {
            var item = create(items.Count);
            items.Add(item);
            _grid.Children.Add(item);
        }

        while (items.Count > count)
        {
            _grid.Children.Remove(items[^1]);
            items.RemoveAt(items.Count - 1);
        }
    }

    sealed class MoveCell : ToggleButton
    {
        public Position? After { get; set; }

        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void Toggle()
        {
        }
    }
}
