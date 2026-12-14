#:package SkiaSharp@3.119.4
#:package SkiaSharp.NativeAssets.Linux.NoDependencies@3.119.4

using System.Buffers.Binary;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using SkiaSharp;

const string TileTop = "#3F72F7";
const string TileBottom = "#1739A8";
const string KnightBottom = "#E9DFCB";
const string ShadowColor = "#06134A";
const string EyeColor = "#FFC81E";
const byte SheenAlpha = 56;
const byte ShadowAlpha = 179;
const float CornerRadius = 0.225f;
const float KnightHeight = 0.68f;
const float SheenHeight = 0.5f;
const float ShadowOffset = 56f / 1242 * KnightHeight;
const float ShadowSigma = 44f / 1242 * KnightHeight;
const string Logo = "src/NeatChess/logo";

Art full = new(0, CornerRadius, KnightHeight);
Art appleGrid = full with { Inset = (1024 - 824) / 2f / 1024 };
Output[] outputs =
[
    new($"{Logo}/NeatChess.ico", Format.Ico, full,
        [new(16), new(20), new(24), new(32), new(40), new(48), new(64), new(128), new(256)]),
    new($"{Logo}/NeatChess.icns", Format.Icns, appleGrid,
        [new(16, "icp4"), new(32, "icp5"), new(64, "icp6"), new(128, "ic07"), new(256, "ic08"),
         new(512, "ic09"), new(1024, "ic10"), new(32, "ic11"), new(64, "ic12"), new(256, "ic13"), new(512, "ic14")]),
    new($"{Logo}/NeatChess.png", Format.Png, full, [new(256)]),
];

try
{
    var source = $"{Logo}/knight.svg";
    using var knight = SKPath.ParseSvgPathData(ReadPath(source));
    var bounds = knight?.TightBounds ?? default;
    if (knight is null || bounds.Height <= 0)
    {
        throw new InvalidDataException($"{source} has no drawable knight path");
    }

    using var eye = FindHoles(knight);
    foreach (var output in outputs)
    {
        var frames = output.Frames.Select(frame =>
            (Frame: frame, Png: Png(frame.Size, output.Art, knight, eye, bounds))).ToArray();
        using var writer = new BinaryWriter(File.Create(output.Path));
        switch (output.Format)
        {
            case Format.Ico:
                WriteIco(writer, frames);
                break;
            case Format.Icns:
                WriteIcns(writer, frames);
                break;
            case Format.Png:
                writer.Write(frames.Single().Png);
                break;
        }

        Console.WriteLine($"wrote {output.Path}: {frames.Length} PNG entries");
    }

    return 0;
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine($"GenerateIcons: {error.Message}");
    return 1;
}

static string ReadPath(string source)
{
    if (!File.Exists(source))
    {
        throw new InvalidDataException($"{source} not found; run from the repository root");
    }

    try
    {
        XNamespace svg = "http://www.w3.org/2000/svg";
        var paths = XDocument.Load(source).Root?.Elements(svg + "path").ToArray();
        return paths is [{ } path] && path.Attribute("d") is { Value.Length: > 0 } data
            ? data.Value
            : throw new InvalidDataException($"{source} must contain one path with a d attribute");
    }
    catch (XmlException error)
    {
        throw new InvalidDataException($"{source}: {error.Message}", error);
    }
}

static SKPath FindHoles(SKPath path)
{
    using var measure = new SKPathMeasure(path);
    using var outline = new SKPath();
    var outlineArea = 0f;
    var holes = new SKPath();
    do
    {
        using var contour = measure.GetSegment(0, measure.Length, true);
        if (contour is null)
        {
            continue;
        }

        var bounds = contour.TightBounds;
        var area = bounds.Width * bounds.Height;
        if (area > outlineArea)
        {
            holes.AddPath(outline);
            outline.Reset();
            outline.AddPath(contour);
            outlineArea = area;
        }
        else
        {
            holes.AddPath(contour);
        }
    } while (measure.NextContour());

    return holes;
}

static byte[] Png(int size, Art art, SKPath knight, SKPath eye, SKRect bounds)
{
    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
    var (tile, radius, matrix) = art.Fit(size, bounds);
    using var cobalt = VerticalGradient(tile.Top, tile.Bottom, SKColor.Parse(TileTop), SKColor.Parse(TileBottom));
    using var sheen = VerticalGradient(tile.Top, tile.Top + tile.Height * SheenHeight,
        SKColors.White.WithAlpha(SheenAlpha), SKColors.White.WithAlpha(0));
    using var tileShader = SKShader.CreateCompose(cobalt, sheen);
    using var tilePaint = new SKPaint { Shader = tileShader, IsAntialias = true };

    using var renderedKnight = new SKPath();
    using var renderedEye = new SKPath();
    knight.Transform(matrix, renderedKnight);
    eye.Transform(matrix, renderedEye);
    var knightBounds = matrix.MapRect(bounds);
    var sigma = tile.Height * ShadowSigma;
    using var ivory = VerticalGradient(knightBounds.Top, knightBounds.Bottom, SKColors.White, SKColor.Parse(KnightBottom));
    using var shadow = SKImageFilter.CreateDropShadow(0, tile.Height * ShadowOffset, sigma, sigma,
        SKColor.Parse(ShadowColor).WithAlpha(ShadowAlpha));
    using var knightPaint = new SKPaint { Shader = ivory, ImageFilter = shadow, IsAntialias = true };
    using var eyePaint = new SKPaint { Color = SKColor.Parse(EyeColor), IsAntialias = true };

    var canvas = surface.Canvas;
    canvas.Clear(SKColors.Transparent);
    canvas.DrawRoundRect(tile, radius, radius, tilePaint);
    canvas.DrawPath(renderedEye, eyePaint);
    canvas.DrawPath(renderedKnight, knightPaint);
    using var image = surface.Snapshot();
    using var png = image.Encode(SKEncodedImageFormat.Png, 100);
    return png.ToArray();
}

static SKShader VerticalGradient(float top, float bottom, SKColor start, SKColor end) =>
    SKShader.CreateLinearGradient(new(0, top), new(0, bottom), [start, end], SKShaderTileMode.Clamp);

static void WriteIco(BinaryWriter writer, (Frame Frame, byte[] Png)[] frames)
{
    const int HeaderSize = 6;
    const int EntrySize = 16;
    var offset = HeaderSize + EntrySize * frames.Length;
    writer.Write((ushort)0);
    writer.Write((ushort)1);
    writer.Write((ushort)frames.Length);
    foreach (var (frame, png) in frames)
    {
        var dimension = frame.Size == 256 ? (byte)0 : checked((byte)frame.Size);
        writer.Write(dimension);
        writer.Write(dimension);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(png.Length);
        writer.Write(offset);
        offset += png.Length;
    }

    foreach (var (_, png) in frames)
    {
        writer.Write(png);
    }
}

static void WriteIcns(BinaryWriter writer, (Frame Frame, byte[] Png)[] frames)
{
    const int HeaderSize = 8;
    writer.Write("icns"u8);
    writer.Write(BinaryPrimitives.ReverseEndianness(HeaderSize + frames.Sum(frame => HeaderSize + frame.Png.Length)));
    foreach (var (frame, png) in frames)
    {
        writer.Write(Encoding.ASCII.GetBytes(frame.IcnsType));
        writer.Write(BinaryPrimitives.ReverseEndianness(HeaderSize + png.Length));
        writer.Write(png);
    }
}

enum Format { Ico, Icns, Png }

readonly record struct Output(string Path, Format Format, Art Art, Frame[] Frames);

readonly record struct Frame(int Size, string IcnsType = "");

readonly record struct Art(float Inset, float CornerRadius, float KnightHeight)
{
    public (SKRect Tile, float Radius, SKMatrix Knight) Fit(int size, SKRect bounds)
    {
        var inset = size * Inset;
        var tile = new SKRect(inset, inset, size - inset, size - inset);
        var scale = tile.Height * KnightHeight / bounds.Height;
        var knight = SKMatrix.CreateScaleTranslation(scale, scale,
            tile.MidX - bounds.MidX * scale, tile.MidY - bounds.MidY * scale);
        return (tile, tile.Width * CornerRadius, knight);
    }
}
