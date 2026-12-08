using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

sealed class MoveList
{
    readonly GameSession _session;
    readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,*") };
    readonly ScrollViewer _scroll;
    readonly List<MoveCell> _cells = [];
    readonly List<TextBlock> _numbers = [];
    (int Viewed, int Plies) _scrolledTo;

    public MoveList(GameSession session)
    {
        _session = session;
        _scroll = new ScrollViewer { Name = "Moves", Content = _grid };
    }

    public Control View => _scroll;

    public void Show()
    {
        var plies = _session.PlyCount;
        var skipped = _session.StartsWithBlack ? 1 : 0;
        var rows = plies == 0 ? 0 : (plies + skipped + 1) / 2;

        while (_grid.RowDefinitions.Count < rows)
        {
            _grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        }

        while (_grid.RowDefinitions.Count > rows)
        {
            _grid.RowDefinitions.RemoveAt(_grid.RowDefinitions.Count - 1);
        }

        Resize(_numbers, rows, _ => new TextBlock { Classes = { NeatTheme.MoveNumber } });
        for (var row = 0; row < rows; row++)
        {
            var number = _numbers[row];
            number.Text = row == 0 && skipped == 1 ? $"{_session.FirstMoveNumber}..." : $"{_session.FirstMoveNumber + row}.";
            Grid.SetRow(number, row);
        }

        Resize(_cells, plies, NewCell);
        for (var ply = 1; ply <= plies; ply++)
        {
            var cell = _cells[ply - 1];
            var slot = ply - 1 + skipped;
            cell.Content = _session.SanAt(ply);
            cell.IsChecked = ply == _session.Viewed;
            Grid.SetRow(cell, slot / 2);
            Grid.SetColumn(cell, 1 + slot % 2);
        }

        var view = (_session.Viewed, plies);
        if (view == _scrolledTo)
        {
            return;
        }

        _scrolledTo = view;
        if (_session.Viewed == 0)
        {
            _scroll.ScrollToHome();
        }
        else
        {
            _cells[_session.Viewed - 1].BringIntoView();
        }
    }

    MoveCell NewCell(int index)
    {
        var cell = new MoveCell { HorizontalAlignment = HorizontalAlignment.Stretch, Classes = { NeatTheme.Ply } };
        cell.Click += (_, _) => _session.View(index + 1);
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
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void Toggle()
        {
        }
    }
}
