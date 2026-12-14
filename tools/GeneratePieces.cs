using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

const string SourceDirectory = "src/NeatChess/pieces/cburnett";
const string OutputPath = "src/NeatChess/Board/PieceArt.cs";

var pieces = new List<List<Layer>>();
foreach (var shade in "ld")
{
    foreach (var kind in "pnbrqk")
    {
        pieces.Add(Svg.Read(Path.Combine(SourceDirectory, $"Chess_{kind}{shade}t45.svg")));
    }
}

File.WriteAllText(OutputPath, Emit(pieces), new UTF8Encoding(false));
Console.WriteLine($"wrote {OutputPath}: {pieces.Count} pieces, {pieces.Sum(p => p.Count)} layers");

static string Emit(List<List<Layer>> pieces)
{
    var code = new StringBuilder();
    code.Append("using Avalonia;\n");
    code.Append("using Avalonia.Media;\n\n");
    code.Append("static partial class PieceShapes\n{\n");
    code.Append("    static readonly Layer[][] Art =\n    [\n");
    foreach (var piece in pieces)
    {
        code.Append("        [\n");
        foreach (var layer in piece)
        {
            code.Append("            ").Append(layer.ToCSharp()).Append(",\n");
        }

        code.Append("        ],\n");
    }

    code.Append("    ];\n}\n");
    return code.ToString();
}

enum Ink { None, Black, White }

enum Cap { Flat, Round, Square }

enum Join { Miter, Round, Bevel }

readonly record struct Affine(double A, double B, double C, double D, double E, double F)
{
    public static readonly Affine Identity = new(1, 0, 0, 1, 0, 0);

    public Affine Then(Affine outer) => new(
        outer.A * A + outer.C * B,
        outer.B * A + outer.D * B,
        outer.A * C + outer.C * D,
        outer.B * C + outer.D * D,
        outer.A * E + outer.C * F + outer.E,
        outer.B * E + outer.D * F + outer.F);
}

readonly record struct Paint(
    Ink Fill,
    Ink Stroke,
    double StrokeWidth,
    Cap Cap,
    Join Join,
    bool EvenOdd,
    Affine Transform)
{
    public static readonly Paint SvgDefault = new(Ink.Black, Ink.None, 1, Cap.Flat, Join.Miter, false, Affine.Identity);
}

readonly record struct Layer(string Data, Paint Paint)
{
    public string ToCSharp()
    {
        var transform = Paint.Transform == Affine.Identity
            ? "null"
            : $"new Matrix({Svg.Number(Paint.Transform.A)}, {Svg.Number(Paint.Transform.B)}, {Svg.Number(Paint.Transform.C)}, {Svg.Number(Paint.Transform.D)}, {Svg.Number(Paint.Transform.E)}, {Svg.Number(Paint.Transform.F)})";
        return $"new(\"{Data}\", {(Paint.EvenOdd ? "true" : "false")}, Ink.{Paint.Fill}, Ink.{Paint.Stroke}, {Svg.Number(Paint.StrokeWidth)}, PenLineCap.{Paint.Cap}, PenLineJoin.{Paint.Join}, {transform})";
    }
}

static partial class Svg
{
    public static List<Layer> Read(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        var layers = new List<Layer>();
        Walk(XDocument.Load(reader).Root!, Paint.SvgDefault, layers);
        return layers;
    }

    public static string Number(double value) => value.ToString("G15", CultureInfo.InvariantCulture);

    static void Walk(XElement element, Paint inherited, List<Layer> layers)
    {
        var paint = inherited;
        foreach (var attribute in element.Attributes())
        {
            paint = attribute.Name.LocalName == "transform"
                ? paint with { Transform = Transform(attribute.Value).Then(paint.Transform) }
                : Apply(paint, attribute.Name.LocalName, attribute.Value);
        }

        if (element.Attribute("style") is { } style)
        {
            foreach (var declaration in style.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var property = declaration.Split(':', 2, StringSplitOptions.TrimEntries);
                paint = Apply(paint, property[0], property[1]);
            }
        }

        switch (element.Name.LocalName)
        {
            case "path":
                layers.Add(new Layer(Whitespace().Replace(element.Attribute("d")!.Value.Trim(), " "), paint));
                break;
            case "circle":
                layers.Add(new Layer(Circle(element), paint));
                break;
            default:
                foreach (var child in element.Elements())
                {
                    Walk(child, paint, layers);
                }

                break;
        }
    }

    static Paint Apply(Paint paint, string property, string value) => property switch
    {
        "fill" => paint with { Fill = Color(value) },
        "stroke" => paint with { Stroke = Color(value) },
        "stroke-width" => paint with { StrokeWidth = Parse(value) },
        "stroke-linecap" => paint with
        {
            Cap = value switch
            {
                "butt" => Cap.Flat,
                "round" => Cap.Round,
                "square" => Cap.Square,
                _ => throw Unsupported(property, value),
            },
        },
        "stroke-linejoin" => paint with
        {
            Join = value switch
            {
                "miter" => Join.Miter,
                "round" => Join.Round,
                "bevel" => Join.Bevel,
                _ => throw Unsupported(property, value),
            },
        },
        "fill-rule" => paint with
        {
            EvenOdd = value switch
            {
                "evenodd" => true,
                "nonzero" => false,
                _ => throw Unsupported(property, value),
            },
        },
        _ => paint,
    };

    static Ink Color(string value) => value switch
    {
        "none" => Ink.None,
        "#000" or "#000000" => Ink.Black,
        "#fff" or "#ffffff" => Ink.White,
        _ => throw Unsupported("color", value),
    };

    static InvalidDataException Unsupported(string property, string value) => new($"unsupported {property} '{value}'");

    static double Parse(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    static Affine Transform(string text)
    {
        var match = TransformPattern().Match(text);
        var args = match.Groups[2].Value
            .Split([',', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Parse)
            .ToArray();
        return (match.Groups[1].Value, args.Length) switch
        {
            ("translate", 1) => Affine.Identity with { E = args[0] },
            ("translate", 2) => Affine.Identity with { E = args[0], F = args[1] },
            ("matrix", 6) => new Affine(args[0], args[1], args[2], args[3], args[4], args[5]),
            _ => throw Unsupported("transform", text),
        };
    }

    static string Circle(XElement circle)
    {
        var cx = Parse(circle.Attribute("cx")!.Value);
        var cy = Parse(circle.Attribute("cy")!.Value);
        var r = Parse(circle.Attribute("r")!.Value);
        var radius = $"{Number(r)},{Number(r)}";
        return $"M {Number(cx - r)},{Number(cy)} A {radius} 0 1 0 {Number(cx + r)},{Number(cy)} A {radius} 0 1 0 {Number(cx - r)},{Number(cy)} Z";
    }

    [GeneratedRegex(@"^\s*(translate|matrix)\s*\(([^()]*)\)\s*$")]
    private static partial Regex TransformPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
