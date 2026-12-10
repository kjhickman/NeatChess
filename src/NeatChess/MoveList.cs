using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

sealed class MoveList
{
    readonly GameViewer _viewer;
    readonly Grid _grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,*") };
    readonly ScrollViewer _scroll;
    readonly List<MoveCell> _cells = [];
    readonly List<TextBlock> _numbers = [];
    (int Viewed, int Plies) _scrolledTo;

    public MoveList(GameViewer viewer)
    {
        _viewer = viewer;
        _scroll = new ScrollViewer { Name = "Moves", Content = _grid };
    }

    public Control View => _scroll;

    public void Show()
    {
        var game = _viewer.Game;
        var plies = game.PlyCount;
        var skipped = game.StartsWithBlack ? 1 : 0;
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
            number.Text = row == 0 && skipped == 1 ? $"{game.FirstMoveNumber}..." : $"{game.FirstMoveNumber + row}.";
            Grid.SetRow(number, row);
        }

        Resize(_cells, plies, NewCell);
        for (var ply = 1; ply <= plies; ply++)
        {
            var cell = _cells[ply - 1];
            var slot = ply - 1 + skipped;
            cell.Content = game.Plies[ply].San;
            cell.IsChecked = ply == _viewer.Viewed;
            cell.Classes.Set(NeatTheme.Book, game.Plies[ply].Origin is MoveOrigin.FromBook);
            Grid.SetRow(cell, slot / 2);
            Grid.SetColumn(cell, 1 + slot % 2);
        }

        var view = (_viewer.Viewed, plies);
        if (view == _scrolledTo)
        {
            return;
        }

        _scrolledTo = view;
        if (_viewer.Viewed == 0)
        {
            _scroll.ScrollToHome();
        }
        else
        {
            _cells[_viewer.Viewed - 1].BringIntoView();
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
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void Toggle()
        {
        }
    }
}
