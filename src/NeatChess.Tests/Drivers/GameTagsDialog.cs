using Avalonia.Controls;

namespace NeatChess.Tests;

sealed class GameTagsDialog
{
    readonly GameTagsWindow _window;
    readonly Ui _ui;

    GameTagsDialog(GameTagsWindow window) => (_window, _ui) = (window, new Ui(window));

    public bool IsOpen => _window.IsVisible;

    /// <summary>The accessible name of each text box, top to bottom.</summary>
    public string[] Fields => [.. _ui.All<TextBox>().Select(Ui.LabelOf)];

    /// <summary>Each tag the dialog lists without editing, as its name and value.</summary>
    public string[] OtherTags => _ui.All<Grid>().SingleOrDefault(grid => grid.Name == "OtherTags") is { } others
        ? [.. others.Children.OfType<TextBlock>().GroupBy(Grid.GetRow).OrderBy(row => row.Key).Select(row => string.Join(' ', row.OrderBy(Grid.GetColumn).Select(text => text.Text)))]
        : [];

    /// <summary>Opens the dialog from the title bar's menu of <paramref name="board"/>.</summary>
    public static GameTagsDialog Open(BoardWindow board)
    {
        board.Menu.Choose("Game Tags…");
        return new(board.OwnedWindow<GameTagsWindow>());
    }

    public string Text(string field) => _ui.Labelled<TextBox>(field).Text ?? "";

    /// <summary>Types <paramref name="text"/> into the text box named <paramref name="field"/>, in place of what it held.</summary>
    public GameTagsDialog Type(string field, string text)
    {
        _ui.Replace(_ui.Labelled<TextBox>(field), text);
        return this;
    }

    public void Ok() => _ui.Click(_ui.Labelled<Button>("OK"));

    public void Cancel() => _ui.Click(_ui.Labelled<Button>("Cancel"));
}
