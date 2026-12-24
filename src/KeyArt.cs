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
        // Only device toggles change their artwork. A selected filter
        // retains its ordinary icon, label and background beneath the badge.
        bool deviceOn = tile.Selected && tile.Icon is "laptop" or "phone" or "tablet" or "desktop";
        b.Clear(deviceOn ? 0xff0b2f33u : tile.Icon == "send" ? tile.Disabled ? 0xff303c4fu : 0xff086fe7u : Background);
        var label = tile.Label.ReplaceLineEndings(" ").Trim();
        if (tile.Icon == "blank" && label.Length == 0) return b.ToImage();

        // Fixed keys carry their caption in the artwork, so their font and
        // baseline match the rest of Dev Desk even on a different host OS.
        if (!deviceOn && tile.Image == null && Face(tile.Icon, label) is string face)
        {
            b.DrawImage(Icon("face-" + face), 0, 0, w, h, BitmapRotation.None);
            if (tile.Selected) CheckBadge(b);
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

        // These are command keys inside a page. Logitech supplies the
        // white folder tab only on a real folder cover.
        if (tile.Icon == "filter" || tile.Icon == "devices" && tile.Label == "Devices")
            b.FillRectangle(w * 32 / 100, 0, w * 36 / 100, Math.Max(2, h / 15), BitmapColor.White);
        if (tile.Detail is { } detail)
        {
            b.DrawText(label, 0, h * 55 / 100, w, h / 5, Caption, fontSize: w * 17 / 100);
            b.DrawText(detail, 0, h * 77 / 100, w, h / 5, Mint, fontSize: w * (detail.Length > 8 ? 13 : 15) / 100);
            return b.ToImage();
        }
        if (tile.Disabled && tile.Icon != "send")
        {
            b.DrawText(label, 0, h * 56 / 100, w, h / 5, Caption, fontSize: w * 14 / 100);
            b.DrawText("Offline", 0, h * 77 / 100, w, h / 5, BitmapColor.FromRgb(0x98a5bc), fontSize: w * 13 / 100);
            return b.ToImage();
        }
        if (label.Length > 0)
        {
            var text = new StringInfo(label);
            if (text.LengthInTextElements > 11) label = text.SubstringByTextElements(0, 9) + "…";
            int scale = text.LengthInTextElements switch { <= 6 => 27, <= 8 => 25, 9 => 23, _ => 21 };
            b.DrawText(label, 0, h * 69 / 100, w, h * 27 / 100, Caption, fontSize: w * scale / 144);
        }
        if (deviceOn)
        {
            int line = Math.Max(2, w / 40);
            b.FillRectangle(0, 0, w, line, Mint);
            b.FillRectangle(0, h - line, w, line, Mint);
            b.FillRectangle(0, 0, line, h, Mint);
            b.FillRectangle(w - line, 0, line, h, Mint);
        }
        if (tile.Selected) CheckBadge(b);
        return b.ToImage();
    }

    private static void CheckBadge(BitmapBuilder b)
    {
        int side = b.Width / 4, x = b.Width - side - b.Width / 19, y = b.Height / 17;
        b.FillCircle(x + side / 2f, y + side / 2f, side / 2f, Mint);
        b.DrawImage(Icon("tick"), x, y, side, side, BitmapRotation.None);
    }

    private static string? Face(string icon, string label) => (icon, label) switch
    {
        ("snip", "Capture") or ("paste", "Clipboard") or ("reset", "Reset") or ("select", "Select all") or ("cancel", "Cancel") => icon,
        ("again", "Paste again") or ("edit", "Add note") => icon,
        ("grab", "Photos") => "photos",
        ("chat", "Timeline") => "timeline",
        ("last", "Copy last") => "photo",
        ("app" or "folder", "Isolink") or ("people", "Recent") or ("devices", "My devices") or
        ("grab", "Quick grab") or ("add", "Add file") or ("clip", "Clipboard") or ("note", "Notes") or
        ("check", "Copied") or ("lock", "Access") or ("error", "Try again") or ("open", "Open app") => icon,
        ("documents" or "all" or "notes" or "photos" or "videos" or "audio" or "links" or "archives" or
         "preview" or "retake" or "back" or "capture" or "chat" or "files" or "linked" or "mute" or
         "pin" or "retry" or "unmute" or "unpin", _) when icon.Equals(label, StringComparison.OrdinalIgnoreCase) => icon,
        _ => null
    };

    private static void DrawIcon(BitmapBuilder b, Tile tile)
    {
        int w = b.Width, h = b.Height;
        if (tile.Icon == "last" && Picture(b, tile.Image, w / 6, h / 10, w * 2 / 3, h * 55 / 100)) return;
        bool folder = tile.Icon == "folder" || tile.Label is "Recent" or "Quick grab" or "My devices";
        bool device = tile.Icon is "laptop" or "phone" or "tablet" or "desktop";
        int side = Math.Min(w, h) * (tile.Detail != null ? 37 : tile.Disabled ? 41 : folder || tile.Selected ? 48 : 53) / 100;
        var icon = tile.Icon switch
        {
            "last" => "photo",
            "grab" when tile.Label == "Photos" => "photos",
            "chat" when tile.Label == "Timeline" => "timeline",
            _ when device && tile.Disabled => tile.Icon + "-off",
            _ when device && tile.Selected => tile.Icon + "-on",
            _ => tile.Icon
        };
        b.DrawImage(Icon(icon), (w - side) / 2, h * (folder || tile.Selected || tile.Detail != null ? 17 : 11) / 100, side, side, BitmapRotation.None);
    }

    private static void Portrait(BitmapBuilder b, Tile tile, string label)
    {
        int w = b.Width, side = Math.Min(w, b.Height) * 58 / 100;
        int x = (w - side) / 2, y = b.Height * 9 / 100;
        var hasPicture = Picture(b, tile.Image, x, y, side, side);
        if (hasPicture)
        {
            // Styled PNGs already include Isolink's shape and any enabled ring.
            if (!tile.AvatarStyled) b.DrawImage(Icon("mask"), x, y, side, side, BitmapRotation.None);
        }
        else
        {
            b.FillCircle(w / 2f, y + side / 2f, side / 2f, BitmapColor.FromRgb(0x164577));
            string initials = string.Concat(label.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Take(2).Select(part => StringInfo.GetNextTextElement(part))).ToUpperInvariant();
            b.DrawText(initials, x, y + side / 14, side, side, BitmapColor.White, fontSize: side * 2 / 5);
        }
        if (tile.Active && !(hasPicture && tile.AvatarStyled))
        {
            // Isolink includes the shape-aware stroke on styled portraits.
            // Standard photos and initials get the same stroke on a circle.
            float radius = side / 2f;
            for (float inset = .5f; inset < Math.Max(2, side * .05f); inset += .65f)
                b.DrawCircle(x + radius, y + radius, radius - inset, Mint);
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
