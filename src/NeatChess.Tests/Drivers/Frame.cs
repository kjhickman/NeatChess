using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace NeatChess.Tests;

readonly record struct Rgb(byte R, byte G, byte B)
{
    public int Brightness => R + G + B;

    public Ink Ink => this switch
    {
        (255, 255, 255) => Ink.White,
        (0, 0, 0) => Ink.Black,
        _ => Ink.None,
    };
}

enum Ink : byte { None, White, Black }

sealed class Frame
{
    const int PieceReach = 30;
    const int PieceStride = 4;

    readonly Rgb[] _pixels;
    readonly int _width;
    readonly Point _origin;
    readonly double _scale;
    readonly bool _flipped;

    Frame(Rgb[] pixels, int width, Rect boardPixels, bool flipped)
    {
        _pixels = pixels;
        _width = width;
        _origin = boardPixels.Position;
        _scale = boardPixels.Width / BoardWindow.Size;
        _flipped = flipped;
    }

    /// <summary>
    /// Reads the frame <paramref name="window"/> renders next, with the board where <paramref name="area"/> lies in
    /// <paramref name="control"/>, Black's side at the bottom when <paramref name="flipped"/>.
    /// </summary>
    public static Frame Capture(TopLevel window, Control control, Rect area, bool flipped)
    {
        using var bitmap = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("The headless window rendered no frame.");
        var pixelsPerUnit = bitmap.PixelSize.Width / window.ClientSize.Width;
        var origin = control.TranslatePoint(area.Position, window) ?? throw new InvalidOperationException($"{control} is not in the window.");
        return From(bitmap, new Rect(origin * pixelsPerUnit, area.Size * pixelsPerUnit), flipped);
    }

    /// <summary>The pixel at the corner of the area the frame was captured around.</summary>
    public Rgb Origin => _pixels[(int)_origin.Y * _width + (int)_origin.X];

    static Frame From(WriteableBitmap bitmap, Rect boardPixels, bool flipped)
    {
        using var buffer = bitmap.Lock();
        var width = buffer.Size.Width;
        var height = buffer.Size.Height;
        var row = new byte[buffer.RowBytes];
        var pixels = new Rgb[width * height];
        var rgba = buffer.Format == PixelFormat.Rgba8888;
        for (var y = 0; y < height; y++)
        {
            Marshal.Copy(buffer.Address + y * buffer.RowBytes, row, 0, row.Length);
            for (var x = 0; x < width; x++)
            {
                pixels[y * width + x] = Decode(row.AsSpan(x * 4), rgba);
            }
        }

        return new Frame(pixels, width, boardPixels, flipped);
    }

    static Rgb Decode(ReadOnlySpan<byte> p, bool rgba) => rgba ? new Rgb(p[0], p[1], p[2]) : new Rgb(p[2], p[1], p[0]);

    public Rgb At(string square, double dx = 0, double dy = 0)
    {
        var center = BoardWindow.Center(square, _flipped);
        var x = (int)(_origin.X + (center.X + dx) * _scale);
        var y = (int)(_origin.Y + (center.Y + dy) * _scale);
        return _pixels[y * _width + x];
    }

    public Rgb Corner(string square) => At(square, -30, -30);

    public Rgb SelectionCorner(string square) => At(square, 28, -28);

    public Rgb AboveKing(string square) => At(square, 0, -29);

    public Ink[] Piece(string square)
    {
        var samples = new List<Ink>();
        for (var dy = -PieceReach; dy <= PieceReach; dy += PieceStride)
        {
            for (var dx = -PieceReach; dx <= PieceReach; dx += PieceStride)
            {
                samples.Add(At(square, dx, dy).Ink);
            }
        }

        return [.. samples];
    }
}
