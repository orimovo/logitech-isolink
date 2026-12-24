#:package SkiaSharp@2.88.8

// Optional. Run dotnet run --file tools/Artwork.cs from the repository root.
// The generated PNGs are embedded at build time. No SkiaSharp dependency
// is required by the plugin itself.
using SkiaSharp;

Directory.CreateDirectory("src/keys");
static void Save(SKBitmap bitmap, string path)
{
    using var output = File.Create(path);
    bitmap.Encode(output, SKEncodedImageFormat.Png, 100);
}

static void Icon(string name, string[] colors, string geometry)
{
    using var bitmap = new SKBitmap(144, 144);
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(SKColors.Transparent);
    canvas.Scale(6);
    using var path = SKPath.ParseSvgPathData(geometry);
    using var gradient = SKShader.CreateLinearGradient(new(2, 2), new(20, 22),
        Array.ConvertAll(colors, SKColor.Parse), null, SKShaderTileMode.Clamp);
    using var brush = new SKPaint
    {
        IsAntialias = true, Shader = gradient, Style = SKPaintStyle.Stroke,
        StrokeWidth = 2.35f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
    };
    canvas.DrawPath(path, brush);
    Save(bitmap, $"src/keys/{name}.png");
}

string[] blue = ["#b2ebff", "#338aff"];
Icon("people", blue, "M15 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2 M12.4 6.6a3.9 3.9 0 1 1-7.8 0 3.9 3.9 0 1 1 7.8 0 M16.3 3a3.8 3.8 0 0 1 0 7.3M18 14.3a5 5 0 0 1 4 5V21");
Icon("back", blue, "M10 4 2.5 11l7.5 7M3 11h12q6 0 6 6v3");
Icon("files", blue, "M2 6q0-2 2-2h5l3 3h8q2 0 2 2v9q0 2-2 2H4q-2 0-2-2ZM2 11h20");
Icon("retry", blue, "M4 10A8.5 8.5 0 1 1 5 17 M3 4v7h7");
Icon("exit", blue, "M10 3H5q-2 0-2 2v14q0 2 2 2h5M10 12h12M16 6l6 6-6 6");

string[] mint = ["#b0ffdf", "#11d5b5"];
Icon("chat", mint, "M5 3h14q3 0 3 3v9q0 3-3 3h-9l-7 4V6q0-3 2-3ZM8 9h9M8 13h5");
Icon("grab", mint, "M3 15V5q0-2 2-2h11q2 0 2 2v2M8 9h12q2 0 2 2v8q0 2-2 2H8q-2 0-2-2v-8q0-2 2-2ZM7 19l5-5 3 3 2-2 4 4M17.5 12.4h.1");
Icon("check", mint, "M3 12l6 6L21 5");
Icon("unmute", mint, "M6 10a6 6 0 1 1 12 0v3l2 4H4l2-4ZM10 21h4M12 2v2");
Icon("photo", mint, "M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2ZM3 17l6-6 5 5 3-3 4 4M15 8h.1");

string[] purple = ["#f2d5ff", "#9861ff"];
Icon("clip", purple, "M8 5H6q-2 0-2 2v13q0 2 2 2h12q2 0 2-2V7q0-2-2-2h-2M10 2h4q2 0 2 2v2H8V4q0-2 2-2ZM9 12h6M9 16h4");
Icon("capture", purple, "M3 8V4q0-1 1-1h4M16 3h4q1 0 1 1v4M21 16v4q0 1-1 1h-4M8 21H4q-1 0-1-1v-4M16.2 12a4.2 4.2 0 1 1-8.4 0 4.2 4.2 0 0 1 8.4 0");
Icon("note", purple, "M5 3h14q2 0 2 2v10l-6 6H5q-2 0-2-2V5q0-2 2-2ZM14 21v-7h7M8 8h8M8 12h3");

string[] amber = ["#ffe291", "#ff8749"];
Icon("add", amber, "M2 6q0-2 2-2h5l3 3h8q2 0 2 2v9q0 2-2 2H4q-2 0-2-2ZM9 13h6M12 10v6");
Icon("pin", amber, "M15 2l7 7-3 1-5 5-1 5-9-9 5-1 5-5ZM8 16l-6 6");
Icon("mute", amber, "M4 4l16 16M8 8q-2 2-2 5l-2 4h13M10 21h4M11 4q7-1 7 8");
Icon("lock", amber, "M7 10V7a5 5 0 0 1 10 0v3M6 10h12q2 0 2 2v7q0 2-2 2H6q-2 0-2-2v-7q0-2 2-2ZM12 15v2");

string[] cyan = ["#adfffc", "#18afff"];
Icon("devices", cyan, "M10 16H4q-2 0-2-2V5q0-2 2-2h13q2 0 2 2v1M8 16v4M5 20h5 M15 9h5q2 0 2 2v9q0 1.5-2 1.5h-5q-1.5 0-1.5-1.5v-9q0-2 1.5-2Z M17.6 18.4h.3");
Icon("linked", cyan, "M10 13a4.5 4.5 0 0 0 6.5 0l4-4a4.5 4.5 0 0 0-6.4-6.4L11 6M14 11a4.5 4.5 0 0 0-6.5 0l-4 4a4.5 4.5 0 0 0 6.4 6.4L13 18");

string[] grey = ["#b3c4d7", "#728196"];
Icon("unpin", grey, "M3 3l18 18M12 5l2-3 8 8-3 2M8 10l-4 1 9 9 1-5M8 16l-6 6");

string[] coral = ["#ffcb91", "#ff4d5f"];
Icon("error", coral, "M12 3 2 21h20ZM12 10v4M12 17v.1");

// Isolink's logo-shield.svg, including its original gradient coordinates.
using (var bitmap = new SKBitmap(256, 256))
using (var canvas = new SKCanvas(bitmap))
using (var shield = SKPath.ParseSvgPathData("M50 4 C62.5 10.2 76.8 13 92 13 L92 46 C92 71.2 73.4 87.8 50 97 C26.6 87.8 8 71.2 8 46 L8 13 C23.2 13 37.5 10.2 50 4 Z"))
using (var letter = SKPath.ParseSvgPathData("M40.9 31.4 C40.9 35.95 38.95 38.98 35.05 40.5 L50 40.5 C55.03 40.5 59.1 36.43 59.1 31.4 C59.1 26.37 55.03 22.3 50 22.3 C44.97 22.3 40.9 26.37 40.9 31.4 Z M50 45.7 L50 45.7 C53.95 45.7 57.15 48.9 57.15 52.85 L57.15 64.55 C57.15 68.5 53.95 71.7 50 71.7 L50 71.7 C46.05 71.7 42.85 68.5 42.85 64.55 L42.85 52.85 C42.85 48.9 46.05 45.7 50 45.7 Z"))
using (var fill = SKShader.CreateLinearGradient(new(4, 4), new(96, 96),
    [SKColor.Parse("#0340e6"), SKColor.Parse("#0473f5"), SKColor.Parse("#03a9d6")],
    [0f, .5f, 1f], SKShaderTileMode.Clamp))
using (var brush = new SKPaint { IsAntialias = true, Shader = fill })
{
    canvas.Clear(SKColors.Transparent);
    canvas.Scale(2.56f);
    canvas.DrawPath(shield, brush);
    brush.Shader = null;
    brush.Color = SKColors.White;
    canvas.DrawPath(letter, brush);
    Save(bitmap, "metadata/Icon256x256.png");
    Save(bitmap, "src/keys/app.png");
}

// BitmapBuilder supports drawing encoded pictures but has no circular clip.
using (var bitmap = new SKBitmap(144, 144))
using (var canvas = new SKCanvas(bitmap))
using (var clear = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Clear })
{
    canvas.Clear(SKColor.Parse("#080c14"));
    canvas.DrawCircle(72, 72, 71, clear);
    Save(bitmap, "src/keys/mask.png");
}
