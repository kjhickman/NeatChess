using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

const string SourceDirectory = "src/NeatChess/pieces/cburnett";
const string OutputPath = "src/NeatChess/Board/PieceArt.cs";

try
{
    if (!Directory.Exists(SourceDirectory))
    {
        throw new InvalidDataException($"{SourceDirectory} not found; run from the repository root");
    }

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
    return 0;
}
catch (InvalidDataException error)
{
    Console.Error.WriteLine($"GeneratePieces: {error.Message}");
    return 1;
}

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

    public bool IsRigid =>
        Math.Abs(A * A + B * B - 1) < 1e-3
        && Math.Abs(C * C + D * D - 1) < 1e-3
        && Math.Abs(A * C + B * D) < 1e-3
        && A * D - B * C > 0;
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
    static readonly XNamespace Namespace = "http://www.w3.org/2000/svg";

    public static List<Layer> Read(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"{path} not found");
        }

        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
        using var reader = XmlReader.Create(path, settings);
        var root = XDocument.Load(reader).Root!;
        if (root.Name != Namespace + "svg")
        {
            throw new InvalidDataException($"{path}: root element is <{root.Name.LocalName}>, expected <svg>");
        }

        var layers = new List<Layer>();
        Walk(path, root, Paint.SvgDefault, layers);
        if (layers.Count == 0)
        {
            throw new InvalidDataException($"{path}: no drawable elements");
        }

        return layers;
    }

    public static string Number(double value) => value.ToString("G15", CultureInfo.InvariantCulture);

    static void Walk(string path, XElement element, Paint inherited, List<Layer> layers)
    {
        var where = $"{path}: <{element.Name.LocalName}>";
        if (element.Name.Namespace != Namespace)
        {
            throw new InvalidDataException($"{where} is outside the SVG namespace");
        }

        if (element.Name.LocalName is not ("svg" or "g" or "path" or "circle"))
        {
            throw new InvalidDataException($"{where} is not a supported element");
        }

        var geometry = new Dictionary<string, string>();
        var paint = inherited;
        foreach (var attribute in element.Attributes().Where(a => !a.IsNamespaceDeclaration))
        {
            var name = attribute.Name.LocalName;
            if (attribute.Name.Namespace != XNamespace.None)
            {
                throw new InvalidDataException($"{where} has unsupported attribute {attribute.Name}");
            }

            switch (name)
            {
                case "style" or "id":
                    break;
                case "transform" when element.Name.LocalName != "svg":
                    paint = paint with { Transform = Transform(where, attribute.Value).Then(paint.Transform) };
                    break;
                default:
                    if (IsGeometryAttribute(element.Name.LocalName, name))
                    {
                        geometry[name] = attribute.Value;
                    }
                    else
                    {
                        paint = Apply(where, paint, name, attribute.Value);
                    }

                    break;
            }
        }

        if (element.Attribute("style") is { } style)
        {
            foreach (var declaration in style.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var colon = declaration.IndexOf(':');
                if (colon < 0)
                {
                    throw new InvalidDataException($"{where} has malformed style declaration '{declaration}'");
                }

                paint = Apply(where, paint, declaration[..colon].Trim(), declaration[(colon + 1)..].Trim());
            }
        }

        switch (element.Name.LocalName)
        {
            case "svg":
                if (geometry.GetValueOrDefault("width") != "45" || geometry.GetValueOrDefault("height") != "45")
                {
                    throw new InvalidDataException($"{where} canvas must be 45x45");
                }

                Children(path, element, paint, layers);
                break;
            case "g":
                Children(path, element, paint, layers);
                break;
            case "path":
                NoChildren(where, element);
                layers.Add(new Layer(PathData(where, Required(where, geometry, "d")), Checked(where, paint)));
                break;
            case "circle":
                NoChildren(where, element);
                layers.Add(new Layer(Circle(where, geometry), Checked(where, paint)));
                break;
        }
    }

    static bool IsGeometryAttribute(string element, string attribute) => (element, attribute) switch
    {
        ("svg", "version" or "width" or "height") => true,
        ("path", "d") => true,
        ("circle", "cx" or "cy" or "r") => true,
        _ => false,
    };

    static void Children(string path, XElement element, Paint paint, List<Layer> layers)
    {
        foreach (var child in element.Elements())
        {
            Walk(path, child, paint, layers);
        }
    }

    static void NoChildren(string where, XElement element)
    {
        if (element.HasElements)
        {
            throw new InvalidDataException($"{where} has child elements");
        }
    }

    static Paint Checked(string where, Paint paint)
    {
        if (paint.Transform != Affine.Identity && !paint.Transform.IsRigid)
        {
            throw new InvalidDataException($"{where} has a transform that is not a rotation plus translation, which would scale its stroke");
        }

        return paint;
    }

    static Paint Apply(string where, Paint paint, string property, string value) => property switch
    {
        "fill" => paint with { Fill = Color(where, value) },
        "stroke" => paint with { Stroke = Color(where, value) },
        "stroke-width" => paint with { StrokeWidth = Positive(where, property, value) },
        "stroke-linecap" => paint with
        {
            Cap = value switch
            {
                "butt" => Cap.Flat,
                "round" => Cap.Round,
                "square" => Cap.Square,
                _ => throw Unsupported(where, property, value),
            },
        },
        "stroke-linejoin" => paint with
        {
            Join = value switch
            {
                "miter" => Join.Miter,
                "round" => Join.Round,
                "bevel" => Join.Bevel,
                _ => throw Unsupported(where, property, value),
            },
        },
        "fill-rule" => paint with
        {
            EvenOdd = value switch
            {
                "evenodd" => true,
                "nonzero" => false,
                _ => throw Unsupported(where, property, value),
            },
        },
        "stroke-miterlimit" => Fixed(where, paint, property, value, "4"),
        "opacity" or "fill-opacity" or "stroke-opacity" => Fixed(where, paint, property, value, "1"),
        "stroke-dasharray" => Fixed(where, paint, property, value, "none"),
        _ => throw new InvalidDataException($"{where} has unsupported property {property}"),
    };

    static Paint Fixed(string where, Paint paint, string property, string value, string expected) =>
        value == expected ? paint : throw Unsupported(where, property, value);

    static Ink Color(string where, string value) => value switch
    {
        "none" => Ink.None,
        "#000" or "#000000" => Ink.Black,
        "#fff" or "#ffffff" => Ink.White,
        _ => throw new InvalidDataException($"{where} has unsupported color '{value}'"),
    };

    static InvalidDataException Unsupported(string where, string property, string value) =>
        new($"{where} has unsupported {property} '{value}'");

    static double Parse(string where, string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value
            : throw new InvalidDataException($"{where} has malformed number '{text}'");

    static double Positive(string where, string property, string value)
    {
        var number = Parse(where, value);
        return number > 0 ? number : throw Unsupported(where, property, value);
    }

    static string Required(string where, Dictionary<string, string> geometry, string name) =>
        geometry.TryGetValue(name, out var value) ? value : throw new InvalidDataException($"{where} is missing {name}");

    static Affine Transform(string where, string text)
    {
        var match = TransformPattern().Match(text);
        if (!match.Success)
        {
            throw new InvalidDataException($"{where} has unsupported transform '{text}'");
        }

        var args = match.Groups[2].Value
            .Split([',', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(arg => Parse(where, arg))
            .ToArray();
        return (match.Groups[1].Value, args.Length) switch
        {
            ("translate", 1) => Affine.Identity with { E = args[0] },
            ("translate", 2) => Affine.Identity with { E = args[0], F = args[1] },
            ("matrix", 6) => new Affine(args[0], args[1], args[2], args[3], args[4], args[5]),
            _ => throw new InvalidDataException($"{where} has unsupported transform '{text}'"),
        };
    }

    static string PathData(string where, string data)
    {
        var normalized = Whitespace().Replace(data.Trim(), " ");
        if (!PathAlphabet().IsMatch(normalized))
        {
            throw new InvalidDataException($"{where} has path data outside the SVG path grammar alphabet");
        }

        return normalized;
    }

    static string Circle(string where, Dictionary<string, string> geometry)
    {
        var cx = Parse(where, Required(where, geometry, "cx"));
        var cy = Parse(where, Required(where, geometry, "cy"));
        var r = Positive(where, "r", Required(where, geometry, "r"));
        var radius = $"{Number(r)},{Number(r)}";
        return $"M {Number(cx - r)},{Number(cy)} A {radius} 0 1 0 {Number(cx + r)},{Number(cy)} A {radius} 0 1 0 {Number(cx - r)},{Number(cy)} Z";
    }

    [GeneratedRegex(@"^\s*(translate|matrix)\s*\(([^()]*)\)\s*$")]
    private static partial Regex TransformPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^[MmLlHhVvCcSsQqTtAaZz0-9eE.,+\- ]+$")]
    private static partial Regex PathAlphabet();
}
