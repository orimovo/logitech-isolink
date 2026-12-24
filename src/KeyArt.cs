using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;

namespace Loupedeck.MXIsolinkPlugin;

internal static class KeyArt
{
    private const uint Background = 0xff080b13;
    private static readonly BitmapColor Caption = BitmapColor.FromRgb(0xf5f8ff);
    private static readonly BitmapColor Dark = BitmapColor.FromArgb(Background);
    private static readonly BitmapColor Blue = BitmapColor.FromRgb(0x087bff);
    private static readonly BitmapColor Mint = BitmapColor.FromRgb(0x57ebc7);

    // Only packaged artwork lives for the lifetime of the plugin. User
    // images belong to the current session and are never stored here.
    private static readonly ConcurrentDictionary<string, byte[]> Icons = new();

    private static byte[] Icon(string name) => Icons.GetOrAdd(name, static key =>
    {
        var path = $"{typeof(KeyArt).Namespace}.keys.{key}.png";
        using var stream = typeof(KeyArt).Assembly.GetManifestResourceStream(path)
            ?? throw new InvalidOperationException($"Missing key artwork: {key}");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    });

    internal static BitmapImage Draw(Tile tile, PluginImageSize size)
    {
        using var b = new BitmapBuilder(size);
        int w = b.Width, h = b.Height;
        b.Clear(tile.Selected ? 0xff0b2c50u : Background);
        var label = tile.Label.ReplaceLineEndings(" ").Trim();
        if (tile.Icon == "blank" && label.Length == 0) return b.ToImage();

        // Fixed keys carry their caption in the artwork, so their font and
        // baseline match the rest of Dev Desk even on a different host OS.
        if (!tile.Selected && tile.Image == null && Face(tile.Icon, label) is string face)
        {
            b.DrawImage(Icon("face-" + face), 0, 0, w, h, BitmapRotation.None);
            return b.ToImage();
        }

        if (tile.Icon == "person")
        {
            Portrait(b, tile, label);
        }
        else if (tile.Icon == "photo" && Picture(b, tile.Image, 0, 0, w, h))
        {
            int width = Math.Min(w * 9 / 10, Math.Max(w * 35 / 100, (1 + label.Length) * w / 9));
            int x = w / 20, y = h * 71 / 100, height = h / 4;
            b.FillRectangle(x, y, width, height, Dark);
            b.DrawText(label, x, y + h / 35, width, height, BitmapColor.White, fontSize: w * 16 / 100);
            return b.ToImage();
        }
        else if (tile.Icon != "blank")
        {
            DrawIcon(b, tile);
        }

        if (label.Length > 0)
        {
            var text = new StringInfo(label);
            if (text.LengthInTextElements > 11) label = text.SubstringByTextElements(0, 9) + "…";
            int scale = text.LengthInTextElements switch { <= 6 => 27, <= 8 => 25, 9 => 23, _ => 21 };
            b.DrawText(label, 0, h * 69 / 100, w, h * 27 / 100, Caption, fontSize: w * scale / 144);
        }
        if (tile.Selected)
            b.FillRectangle(w / 4, h - h / 24, w / 2, Math.Max(1, h / 24), Blue);
        return b.ToImage();
    }

    private static string? Face(string icon, string label) => (icon, label) switch
    {
        ("grab", "Photos") => "photos",
        ("chat", "Timeline") => "timeline",
        ("last", "Copy last") => "photo",
        ("app" or "folder", "Isolink") or ("people", "Recent") or ("devices", "My devices") or
        ("grab", "Quick grab") or ("add", "Add file") or ("clip", "Clipboard") or ("note", "Notes") or
        ("check", "Copied") or ("lock", "Access") or ("error", "Try again") or ("open", "Open app") => icon,
        ("back" or "capture" or "chat" or "exit" or "files" or "linked" or "mute" or
         "pin" or "retry" or "unmute" or "unpin", _) when icon.Equals(label, StringComparison.OrdinalIgnoreCase) => icon,
        _ => null
    };

    private static void DrawIcon(BitmapBuilder b, Tile tile)
    {
        int w = b.Width, h = b.Height;
        if (tile.Icon == "last" && Picture(b, tile.Image, w / 6, h / 10, w * 2 / 3, h * 55 / 100)) return;
        bool folder = tile.Icon == "folder" || tile.Label is "Recent" or "Quick grab" or "My devices";
        int side = Math.Min(w, h) * (folder ? 48 : 53) / 100;
        var icon = tile.Icon == "last" ? "photo" : tile.Icon;
        b.DrawImage(Icon(icon), (w - side) / 2, h * (folder ? 17 : 11) / 100, side, side, BitmapRotation.None);
    }

    private static void Portrait(BitmapBuilder b, Tile tile, string label)
    {
        int w = b.Width, side = Math.Min(w, b.Height) * 58 / 100;
        int x = (w - side) / 2, y = b.Height * 9 / 100;
        if (Picture(b, tile.Image, x, y, side, side))
        {
            b.DrawImage(Icon("mask"), x, y, side, side, BitmapRotation.None);
        }
        else
        {
            b.FillCircle(w / 2f, y + side / 2f, side / 2f, BitmapColor.FromRgb(0x164577));
            string initials = string.Concat(label.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Take(2).Select(part => StringInfo.GetNextTextElement(part))).ToUpperInvariant();
            b.DrawText(initials, x, y + side / 14, side, side, BitmapColor.White, fontSize: side * 2 / 5);
        }
        if (tile.Online)
        {
            int right = x + side * 86 / 100, bottom = y + side * 86 / 100;
            b.FillCircle(right, bottom, w * .1f, Dark);
            b.FillCircle(right, bottom, w * .073f, Mint);
        }
        if (tile.Unread > 0)
        {
            int radius = w / 8, cx = x + side - w / 40, cy = y + radius * 2 / 3;
            b.FillCircle(cx, cy, radius + w * .024f, Dark);
            b.FillCircle(cx, cy, radius, Blue);
            var count = tile.Unread > 9 ? "9+" : tile.Unread.ToString(CultureInfo.InvariantCulture);
            b.DrawText(count, cx - radius, cy - radius + radius / 3, 2 * radius, 2 * radius, BitmapColor.White,
                fontSize: w * (count.Length == 1 ? 16 : 13) / 100);
        }
    }

    // Connect sends small PNG previews. Reject invalid dimensions before
    // decoding, then fill the key without stretching a portrait or landscape.
    private static bool Picture(BitmapBuilder b, byte[]? data, int x, int y, int width, int height)
    {
        if (data is not { Length: >= 33 and <= 160 * 1024 } ||
            BinaryPrimitives.ReadUInt64BigEndian(data) != 0x89504e470d0a1a0aUL ||
            !data.AsSpan(data.Length - 8, 4).SequenceEqual("IEND"u8)) return false;
        int sw = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16));
        int sh = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20));
        if (sw is < 1 or > 144 || sh is < 1 or > 144) return false;
        if (!BitmapImage.TryCreateFromArray(data, out var image)) return false;
        using (image)
        {
            if (sw == sh && width == height)
            {
                b.DrawImage(image, x, y, width, height, BitmapRotation.None);
            }
            else
            {
                using var crop = new BitmapBuilder(width, height);
                crop.Clear(Background);
                double scale = Math.Max((double)width / sw, (double)height / sh);
                int dw = (int)Math.Round(sw * scale), dh = (int)Math.Round(sh * scale);
                crop.DrawImage(image, (width - dw) / 2, (height - dh) / 2, dw, dh, BitmapRotation.None);
                using var result = crop.ToImage();
                b.DrawImage(result, x, y, BitmapRotation.None);
            }
        }
        return true;
    }
}
