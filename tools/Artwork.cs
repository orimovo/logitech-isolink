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

const string background = "#080b13";
using var font = SKTypeface.FromFamilyName("Helvetica", SKFontStyle.Bold);

// Keep the same fixed baseline and two icon sizes as the other Dev Desk keys.
// Logitech adds the folder tab over the top edge of an assigned folder.
void Icon(string name, string label, string[] colors, string geometry, bool folder = false, bool logo = false)
{
    using var bitmap = new SKBitmap(144, 144);
    using var canvas = new SKCanvas(bitmap);
    using var path = SKPath.ParseSvgPathData(geometry);
    using var gradient = SKShader.CreateLinearGradient(
        logo ? new(50, 4) : new(5, 2), logo ? new(50, 96) : new(18, 22),
        Array.ConvertAll(colors, SKColor.Parse), [0f, .46f, 1f], SKShaderTileMode.Clamp);
    using var brush = new SKPaint
    {
        IsAntialias = true, Shader = gradient, Style = logo ? SKPaintStyle.Fill : SKPaintStyle.Stroke,
        StrokeWidth = folder ? 2.4f : 2.25f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
    };
    void Paint(float side, float y)
    {
        canvas.Save();
        canvas.Translate((144 - side) / 2, y);
        canvas.Scale(side / (logo ? 100 : 24));
        canvas.DrawPath(path, brush);
        canvas.Restore();
    }

    // Keep the glyph alone for dynamic text, including transient error states.
    canvas.Clear(SKColors.Transparent);
    Paint(144, 0);
    Save(bitmap, $"src/keys/{name}.png");

    if (label.Length == 0) return;
    canvas.Clear(SKColor.Parse(background));
    Paint(folder ? 69.6f : 76.8f, folder ? 24 : 15);
    using var caption = new SKPaint
    {
        IsAntialias = true, Color = SKColor.Parse("#f5f8ff"), Typeface = font,
        TextAlign = SKTextAlign.Center, TextSize = label.Length switch { > 9 => 21, > 8 => 23, > 6 => 25, _ => 27 }
    };
    canvas.DrawText(label, 72, 128, caption);
    Save(bitmap, $"src/keys/face-{name}.png");
}

string[] blue = ["#abe5ff", "#77baff", "#4094ff"];
string[] cyan = ["#a1faff", "#64deff", "#2fafff"];
string[] mint = ["#a1ffdf", "#52f4cb", "#1ec9ba"];
string[] purple = ["#ebcfff", "#c6a0ff", "#a06bff"];
string[] amber = ["#ffe8a6", "#ffca67", "#ff933e"];
string[] coral = ["#ffcd9e", "#ffa07c", "#ff686e"];
string[] grey = ["#ced9e6", "#9cacc3", "#728196"];
string[] brand = ["#2774ff", "#04acff", "#24ece6"];

// The standalone i from Isolink's logo.svg.
const string mark = "M33.2 21.2 C33.2 29.6 29.6 35.2 22.4 38 L50 38 C59.28 38 66.8 30.48 66.8 21.2 C66.8 11.92 59.28 4.4 50 4.4 C40.72 4.4 33.2 11.92 33.2 21.2 Z M50 47.6 L50 47.6 C57.29 47.6 63.2 53.51 63.2 60.8 L63.2 82.4 C63.2 89.69 57.29 95.6 50 95.6 L50 95.6 C42.71 95.6 36.8 89.69 36.8 82.4 L36.8 60.8 C36.8 53.51 42.71 47.6 50 47.6 Z";
Icon("app", "Isolink", brand, mark, logo: true);
Icon("folder", "Isolink", brand, mark, folder: true, logo: true);
Icon("add", "Add file", amber, "M2 6q0-2 2-2h5l3 3h8q2 0 2 2v9q0 2-2 2H4q-2 0-2-2ZM9 13h6M12 10v6");
Icon("back", "Back", blue, "M21 12H3M11 4L3 12L11 20");
Icon("capture", "Capture", purple, "M8 3H3V8M16 3H21V8M21 16V21H16M3 16V21H8M7 12a5 5 0 1 0 10 0a5 5 0 1 0 -10 0");
Icon("snip", "Capture", purple, "M8 3H3V8M16 3H21V8M21 16V21H16M3 16V21H8M7 12a5 5 0 1 0 10 0a5 5 0 1 0 -10 0", folder: true);
Icon("chat", "Chat", mint, "M5 3h14q3 0 3 3v9q0 3-3 3h-9l-7 4V6q0-3 2-3ZM8 9h9M8 13h5");
Icon("check", "Copied", mint, "M3 12l6 6L21 5");
const string paste = "M8 5H6q-2 0-2 2v13q0 2 2 2h12q2 0 2-2V7q0-2-2-2h-2M10 2h4q2 0 2 2v2H8V4q0-2 2-2ZM9 12h6M9 16h4";
Icon("clip", "Clipboard", purple, paste);
Icon("paste", "Clipboard", purple, paste, folder: true);
Icon("devices", "My devices", cyan, "M10 16H4q-2 0-2-2V5q0-2 2-2h13q2 0 2 2v1M8 16v4M5 20h5 M15 9h5q2 0 2 2v9q0 1.5-2 1.5h-5q-1.5 0-1.5-1.5v-9q0-2 1.5-2Z M17.6 18.4h.3", folder: true);
Icon("error", "Try again", coral, "M12 3 2 21h20ZM12 10v4M12 17v.1");
Icon("exit", "Exit", blue, "M10 3H5q-2 0-2 2v14q0 2 2 2h5M10 12h12M16 6l6 6-6 6");
Icon("files", "Files", blue, "M2 6q0-2 2-2h5l3 3h8q2 0 2 2v9q0 2-2 2H4q-2 0-2-2ZM2 11h20");
Icon("grab", "Quick grab", mint, "M3 15V5q0-2 2-2h11q2 0 2 2v2M8 9h12q2 0 2 2v8q0 2-2 2H8q-2 0-2-2v-8q0-2 2-2ZM7 19l5-5 3 3 2-2 4 4M17.5 12.4h.1", folder: true);
Icon("linked", "Linked", cyan, "M9 9L13 5A5 5 0 1 1 20 12L17 15 M15 15L11 19A5 5 0 1 1 4 12L7 9 M8 16L16 8");
Icon("lock", "Access", amber, "M7 10V7a5 5 0 0 1 10 0v3M6 10h12q2 0 2 2v7q0 2-2 2H6q-2 0-2-2v-7q0-2 2-2ZM12 15v2");
Icon("mute", "Mute", amber, "M4 4l16 16M8 8q-2 2-2 5l-2 4h13M10 21h4M11 4q7-1 7 8");
Icon("note", "Notes", purple, "M5 3h14q2 0 2 2v10l-6 6H5q-2 0-2-2V5q0-2 2-2ZM14 21v-7h7M8 8h8M8 12h3");
Icon("open", "Open app", cyan, "M10 4H5Q3 4 3 6V19Q3 21 5 21H18Q20 21 20 19V14M11 13L21 3M14 3H21V10");
Icon("people", "Recent", blue, "M15 21v-2a5 5 0 0 0-5-5H7a5 5 0 0 0-5 5v2 M12.4 6.6a3.9 3.9 0 1 1-7.8 0 3.9 3.9 0 1 1 7.8 0 M16.3 3a3.8 3.8 0 0 1 0 7.3M18 14.3a5 5 0 0 1 4 5V21", folder: true);
Icon("photo", "Copy last", mint, "M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2ZM3 17l6-6 5 5 3-3 4 4M15 8h.1");
Icon("photos", "Photos", mint, "M5 3h14q2 0 2 2v14q0 2-2 2H5q-2 0-2-2V5q0-2 2-2ZM3 17l6-6 5 5 3-3 4 4M15 8h.1");
Icon("pin", "Pin", amber, "M15 2l7 7-3 1-5 5-1 5-9-9 5-1 5-5ZM8 16l-6 6");
Icon("retry", "Retry", blue, "M4 10A8.5 8.5 0 1 1 5 17 M3 4v7h7");
Icon("timeline", "Timeline", mint, "M5 4H19Q22 4 22 7V15Q22 18 19 18H10L4 22V18Q2 18 2 16V7Q2 4 5 4ZM7 11H7.1M12 11H12.1M17 11H17.1");
Icon("unmute", "Unmute", mint, "M6 10a6 6 0 1 1 12 0v3l2 4H4l2-4ZM10 21h4M12 2v2");
Icon("unpin", "Unpin", grey, "M3 3l18 18M12 5l2-3 8 8-3 2M8 10l-4 1 9 9 1-5M8 16l-6 6");

// BitmapBuilder supports drawing encoded pictures but has no circular clip.
using (var bitmap = new SKBitmap(144, 144))
using (var canvas = new SKCanvas(bitmap))
using (var clear = new SKPaint { IsAntialias = true, BlendMode = SKBlendMode.Clear })
{
    canvas.Clear(SKColor.Parse(background));
    canvas.DrawCircle(72, 72, 71, clear);
    Save(bitmap, "src/keys/mask.png");
}

Icon("reset", "Reset", purple, "M4 10A8.5 8.5 0 1 1 5 17 M3 4v7h7");
Icon("cancel", "Cancel", coral, "M5 5L19 19M5 19L19 5");
Icon("select", "Select all", blue, "M2 5l1.5 1.5L7 3M10 5h11M2 12l1.5 1.5L7 10M10 12h11M2 19l1.5 1.5L7 17M10 19h11");
Icon("send", "", ["#ffffff", "#ffffff", "#ffffff"], "M2 10L22 2L14 22L10 14ZM10 14L22 2");
Icon("tick", "", ["#052838", "#052838", "#052838"], "M5 12l4 4L19 6");
foreach (var (kind, shape) in new[] {
    ("phone", "M8 2h8q2 0 2 2v16q0 2-2 2H8q-2 0-2-2V4q0-2 2-2ZM12 18h.1"),
    ("tablet", "M6 2h12q2 0 2 2v16q0 2-2 2H6q-2 0-2-2V4q0-2 2-2ZM12 18h.1"),
    ("laptop", "M4 16V6q0-2 2-2h12q2 0 2 2v10M4 16h16l2 4H2Z"),
    ("desktop", "M4 3h16q2 0 2 2v10q0 2-2 2H4q-2 0-2-2V5q0-2 2-2ZM12 17v4M7 21h10")
})
{
    Icon(kind, "", blue, shape);
    Icon(kind + "-on", "", mint, shape);
    Icon(kind + "-off", "", grey, shape);
}

Icon("filter", "Filter", cyan, "M3 5h18M6 12h12M10 19h4", folder: true);
Icon("all", "All", blue, "M2 7L12 2L22 7L12 12ZM2 12L12 17L22 12M2 17L12 22L22 17");
Icon("documents", "Documents", amber, "M5 2H14L20 8V20Q20 22 18 22H5Q3 22 3 20V4Q3 2 5 2ZM13 2V9H20M7 9H9M7 13H16M7 17H16");
Icon("notes", "Notes", purple, "M6 2H18Q21 2 21 5V19Q21 22 18 22H6ZM3 6H8M3 10H8M3 14H8M3 18H8M11 7H17M11 11H17M11 15H14");
Icon("videos", "Videos", coral, "M4 5H14Q16 5 16 7V17Q16 19 14 19H4Q2 19 2 17V7Q2 5 4 5ZM16 10L22 6V18L16 14");
Icon("audio", "Audio", mint, "M2 10V14M7 5V19M12 2V22M17 7V17M22 10V14");
Icon("links", "Links", blue, "M9 6H7A6 6 0 0 0 7 18H9M15 6H17A6 6 0 0 1 17 18H15M8 12H16");
Icon("archives", "Archives", amber, "M2 3H22V8H2ZM4 8V21H20V8M10 13H14");
Icon("preview", "Preview", purple, "M8 3H3V8M16 3H21V8M21 16V21H16M3 16V21H8");
Icon("retake", "Retake", blue, "M8 3H3V8M16 3H21V8M21 16V21H16M3 16V21H8");
Icon("again", "Paste again", cyan, "M8 5H6q-2 0-2 2v13q0 2 2 2h12q2 0 2-2V7q0-2-2-2h-2M10 2h4q2 0 2 2v2H8V4q0-2 2-2Z");
Icon("edit", "Add note", amber, "M3 21L5 15L17 3Q19 1 21 3Q23 5 21 7L9 19ZM14 6L18 10M13 21H22");
