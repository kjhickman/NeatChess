using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;

enum Icon : byte { SquarePen, ChevronsLeft, ChevronLeft, ChevronRight, ChevronsRight, Handshake, History, Plus, Minus, Check, Search, X, ChevronUp, ChevronDown, Menu, Trophy, Settings, Cpu, SlidersHorizontal, Timer, BookOpen, Scale, FileOutput, TriangleAlert, Palette, Users, Copy }

static class Icons
{
    const double ArtSize = 24;

    static readonly Geometry[] Outlines = Array.ConvertAll(
        [
            "M12 3H5a2 2 0 0 0 -2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2 -2v-7M18.375 2.625a1 1 0 0 1 3 3l-9.013 9.014a2 2 0 0 1 -0.853 0.505l-2.873 0.84a0.5 0.5 0 0 1 -0.62 -0.62l0.84 -2.873a2 2 0 0 1 0.506 -0.852z",
            "M11 17l-5-5 5-5M18 17l-5-5 5-5",
            "M15 18l-6-6 6-6",
            "M9 18l6-6-6-6",
            "M6 17l5-5-5-5M13 17l5-5-5-5",
            "M11 17l2 2a1 1 0 1 0 3 -3M14 14l2.5 2.5a1 1 0 1 0 3 -3l-3.88 -3.88a3 3 0 0 0 -4.24 0l-0.88 0.88a1 1 0 1 1 -3 -3l2.81 -2.81a5.79 5.79 0 0 1 7.06 -0.87l0.47 0.28a2 2 0 0 0 1.42 0.25L21 4M21 3l1 11h-2M3 3L2 14l6.5 6.5a1 1 0 1 0 3 -3M3 4h8",
            "M3 12a9 9 0 1 0 9 -9a9.75 9.75 0 0 0 -6.74 2.74L3 8M3 3v5h5M12 7v5l4 2",
            "M5 12h14M12 5v14",
            "M5 12h14",
            "M20 6L9 17l-5-5",
            "M3 11a8 8 0 1 0 16 0a8 8 0 1 0 -16 0M21 21l-4.34 -4.34",
            "M18 6L6 18M6 6l12 12",
            "M18 15l-6-6-6 6",
            "M6 9l6 6 6-6",
            "M4 6h16M4 12h16M4 18h16",
            "M10 14.66v1.626a2 2 0 0 1 -0.976 1.696A5 5 0 0 0 7 21.978M14 14.66v1.626a2 2 0 0 0 0.976 1.696A5 5 0 0 1 17 21.978M18 9h1.5a1 1 0 0 0 0 -5H18M4 22h16M6 9a6 6 0 0 0 12 0V3a1 1 0 0 0 -1 -1H7a1 1 0 0 0 -1 1zM6 9H4.5a1 1 0 0 1 0 -5H6",
            "M9.671 4.136a2.34 2.34 0 0 1 4.659 0a2.34 2.34 0 0 0 3.319 1.915a2.34 2.34 0 0 1 2.33 4.033a2.34 2.34 0 0 0 0 3.831a2.34 2.34 0 0 1 -2.33 4.033a2.34 2.34 0 0 0 -3.319 1.915a2.34 2.34 0 0 1 -4.659 0a2.34 2.34 0 0 0 -3.32 -1.915a2.34 2.34 0 0 1 -2.33 -4.033a2.34 2.34 0 0 0 0 -3.831A2.34 2.34 0 0 1 6.35 6.051a2.34 2.34 0 0 0 3.319 -1.915M9 12a3 3 0 1 0 6 0a3 3 0 1 0 -6 0",
            "M12 20v2M12 2v2M17 20v2M17 2v2M2 12h2M2 17h2M2 7h2M20 12h2M20 17h2M20 7h2M7 20v2M7 2v2M6 4h12a2 2 0 0 1 2 2v12a2 2 0 0 1 -2 2h-12a2 2 0 0 1 -2 -2v-12a2 2 0 0 1 2 -2zM9 8h6a1 1 0 0 1 1 1v6a1 1 0 0 1 -1 1h-6a1 1 0 0 1 -1 -1v-6a1 1 0 0 1 1 -1z",
            "M10 5H3M12 19H3M14 3v4M16 17v4M21 12h-9M21 19h-5M21 5h-7M8 10v4M8 12H3",
            "M10 2h4M12 14l3 -3M4 14a8 8 0 1 0 16 0a8 8 0 1 0 -16 0",
            "M12 5v16M20.001 19A2 2 0 0 0 22 17V5a2 2 0 0 0 -1.999 -2L16 3.002A5 5 0 0 0 12 5a5 5 0 0 0 -4 -2H4a2 2 0 0 0 -2 2v12a2 2 0 0 0 1.999 2H8a5 5 0 0 1 4 2a5 5 0 0 1 4 -2z",
            "M12 3v18M19 8l3 8a5 5 0 0 1 -6 0zV7M3 7h1a17 17 0 0 0 8 -2a17 17 0 0 0 8 2h1M5 8l3 8a5 5 0 0 1 -6 0zV7M7 21h10",
            "M14 2v5a1 1 0 0 0 1 1h5M4 9.344V4a2 2 0 0 1 2 -2h8a2.4 2.4 0 0 1 1.706 0.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1 -2 2H6a2 2 0 0 1 -1.821 -1.172M7 12l-3 3M7 18l-3 -3h8",
            "M21.73 18l-8 -14a2 2 0 0 0 -3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73 -3M12 9v4M12 17h0.01",
            "M12 22a1 1 0 0 1 0 -20a10 9 0 0 1 10 9a5 5 0 0 1 -5 5h-2.25a1.75 1.75 0 0 0 -1.4 2.8l0.3 0.4a1.75 1.75 0 0 1 -1.4 2.8zM13 6.5a0.5 0.5 0 1 0 1 0a0.5 0.5 0 1 0 -1 0M17 10.5a0.5 0.5 0 1 0 1 0a0.5 0.5 0 1 0 -1 0M6 12.5a0.5 0.5 0 1 0 1 0a0.5 0.5 0 1 0 -1 0M8 7.5a0.5 0.5 0 1 0 1 0a0.5 0.5 0 1 0 -1 0",
            "M16 21v-2a4 4 0 0 0 -4 -4H6a4 4 0 0 0 -4 4v2M5 7a4 4 0 1 0 8 0a4 4 0 1 0 -8 0M22 21v-2a4 4 0 0 0 -3 -3.87M16 3.13a4 4 0 0 1 0 7.75",
            "M10 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1 -2 2h-10a2 2 0 0 1 -2 -2v-10a2 2 0 0 1 2 -2zM4 16c-1.1 0 -2 -0.9 -2 -2V4c0 -1.1 0.9 -2 2 -2h10c1.1 0 2 0.9 2 2",
        ],
        Geometry.Parse);

    public static Control Create(Icon icon, double size = 18)
    {
        var outline = new Path
        {
            Data = Outlines[(int)icon],
            Width = ArtSize,
            Height = ArtSize,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        };
        outline.Bind(Shape.StrokeProperty, outline.GetObservable(TextElement.ForegroundProperty));
        return new Viewbox { Width = size, Height = size, Child = outline };
    }

    public static StackPanel WithLabel(Icon? icon, string label)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (icon is { } shape)
        {
            content.Children.Add(Create(shape, 15));
        }

        content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        return content;
    }
}
