using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace NeatChess.Tests;

/// <summary>The colors a <see cref="ChessWindow"/> paints with now, as its views resolve them: what a theme or a mode changes.</summary>
sealed class LookDriver(Ui ui)
{
    /// <summary>The background of the window's chrome.</summary>
    public Color Chrome => Background(NeatTheme.Chrome);

    /// <summary>The background of the first panel.</summary>
    public Color Canvas => Background(NeatTheme.Panel);

    /// <summary>The window's text color, which Fluent2 gives every text that sets none.</summary>
    public Color Text => ((ISolidColorBrush)ui.Window.Foreground!).Color;

    /// <summary>The accent the board selects with.</summary>
    public Color Accent => ui.All<Board>().First().Look.Accent;

    /// <summary>Opens the title bar's menu, reads the background it floats on, and closes it with Escape.</summary>
    public Color MenuBackground()
    {
        var menu = ui.Within(ui.Named<Control>("TitleBar")).Showing<Button>("Menu");
        ui.Click(menu);
        var presenter = ((MenuFlyout)menu.Flyout!).Items.OfType<Control>().First().GetVisualAncestors().OfType<MenuFlyoutPresenter>().First();
        var background = ((ISolidColorBrush)presenter.Background!).Color;
        ui.Press(Key.Escape);
        return background;
    }

    Color Background(string kind) => ((ISolidColorBrush)ui.All<Border>().First(border => border.Classes.Contains(kind)).Background!).Color;
}
