using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

/// <summary>A key gesture as a row of key caps, as the command palette and the home tab show a command's key.</summary>
static class Keybind
{
    static readonly (KeyModifiers Modifier, string Mac, string Other)[] ModifierCaps =
    [
        (KeyModifiers.Control, "⌃", "Ctrl"),
        (KeyModifiers.Alt, "⌥", "Alt"),
        (KeyModifiers.Shift, "⇧", "Shift"),
        (KeyModifiers.Meta, "⌘", "Win"),
    ];

    /// <summary>A row named Keybind with a cap for each modifier of <paramref name="gesture"/> and one for its key, or none without one.</summary>
    public static StackPanel Of(KeyGesture? gesture)
    {
        var keybind = new StackPanel { Name = "Keybind", Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        if (gesture is not null)
        {
            keybind.Children.AddRange(Caps(gesture).Select(cap => new Border { Classes = { NeatTheme.Keycap }, Child = new CapText { Text = cap } }));
        }

        return keybind;
    }

    static IEnumerable<string> Caps(KeyGesture gesture)
    {
        var mac = OperatingSystem.IsMacOS();
        foreach (var (modifier, macCap, otherCap) in ModifierCaps)
        {
            if (gesture.KeyModifiers.HasFlag(modifier))
            {
                yield return mac ? macCap : otherCap.ToUpperInvariant();
            }
        }

        yield return gesture.Key switch
        {
            Key.Left => "←",
            Key.Right => "→",
            Key.Up => "↑",
            Key.Down => "↓",
            var key => new KeyGesture(key).ToString("p", null).ToUpperInvariant(),
        };
    }

    /// <summary>
    /// A cap's text, drawn with its ink centered up and down in its line. A capital letter has no descender, so a plain text block
    /// leaves the room a descender takes empty under it and the letter sits high, while a symbol such as ⇧ fills its line.
    /// </summary>
    sealed class CapText : TextBlock
    {
        double _drop;

        protected override Type StyleKeyOverride => typeof(TextBlock);

        protected override void RenderTextLayout(DrawingContext context, Point origin) =>
            base.RenderTextLayout(context, new Point(origin.X, origin.Y + _drop));

        protected override Size MeasureOverride(Size availableSize)
        {
            var size = base.MeasureOverride(availableSize);
            var text = new FormattedText(Text ?? "", CultureInfo.InvariantCulture, FlowDirection, new Typeface(FontFamily, FontStyle, FontWeight), FontSize, Foreground);
            _drop = text.BuildGeometry(default) is { Bounds: { Height: > 0 } ink } ? (text.Height / 2) - ink.Center.Y : 0;
            return size;
        }
    }
}
