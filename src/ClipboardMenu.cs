using System.Text.Json;

namespace Loupedeck.MXIsolinkPlugin;

// A paste session lives entirely in Isolink. Only opaque handles and display
// metadata reach the plugin. Even the thumbnail comes from an earlier grab.
internal record PasteDevice(string Id, string Name, bool Online, string Icon);
internal record PasteAction(ClipboardMenu Source, string Key, string? Target = null);
internal record PasteStep(string? Method, object? Args, ClipboardMenu? Next);
internal record PasteSource(string? chat = null, string? photo = null, string? source = null);
internal record DraftAction(string draft, string action);

internal record ClipboardMenu(string Draft, Tile Item, Chat[] Chats, PasteDevice[] Devices,
    Chat? Recipient = null, int DeviceOffset = -1, string[]? Selected = null, bool IsCapture = false, bool Editing = false)
{
    public static readonly Button Begin = new(new("clip", "Clipboard"), "clipboardSend.begin", new PasteSource());
    public static Button BeginFor(string chat) => Begin with { Args = new PasteSource(chat) };
    public static readonly Button Capture = new(new("capture", "Capture"), "clipboardSend.begin", new PasteSource(source: "capture"));
    public static Button CaptureFor(string chat) => Capture with { Args = new PasteSource(chat, source: "capture") };
    public static bool Allowed(IReadOnlySet<string> grants) =>
        grants.Contains("clipboardSend") && grants.Contains("compose") && grants.Contains("chats");

    // Snapshot every handle and picture before showing any of them. An
    // incoming chat can change the recent list while this menu is visible.
    public static async Task<ClipboardMenu> ReadAsync(ConnectClient client, JsonElement result,
        Snapshot snapshot, byte[]? thumbnail, bool capture, CancellationToken stop)
    {
        var draft = result.GetProperty("draft").GetString() ?? throw new InvalidDataException();
        var devices = result.GetProperty("devices").EnumerateArray().Select(device =>
        {
            var kind = device.GetProperty("kind").GetString();
            return new PasteDevice(device.GetProperty("id").GetString() ?? throw new InvalidDataException(),
                device.GetProperty("name").GetString() ?? "", device.GetProperty("online").GetBoolean(),
                kind is "phone" or "tablet" or "laptop" ? kind : "desktop");
        }).ToArray();
        List<Chat> chats = [];
        foreach (var item in result.GetProperty("chats").EnumerateArray().Take(6))
        {
            string id = item.GetProperty("chat").GetString() ?? throw new InvalidDataException();
            var cached = snapshot.Chats.FirstOrDefault(c => c.Handle == id);
            string? version = item.TryGetProperty("avatar", out var token) ? token.GetString() : null;
            var picture = version != null && cached?.AvatarVersion == version ? cached.Avatar : null;
            if (picture == null && version != null)
            {
                try
                {
                    var avatar = await client.CallAsync("chats.avatar", new {chat = id}, stop);
                    picture = avatar.GetProperty("data").GetBytesFromBase64();
                }
                catch (ConnectException e) when (e.Code == "failed") { }
            }
            chats.Add(new(id, item.GetProperty("name").GetString() ?? "", 0, false, false, false, picture,
                item.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True,
                item.TryGetProperty("avatarStyled", out var styled) && styled.ValueKind == JsonValueKind.True, version));
        }
        var kind = result.GetProperty("kind").GetString();
        var icon = kind switch { "text" => "note", "file" => "files", "image" => "photos", _ => "clip" };
        var tile = thumbnail == null ? new Tile(icon, "Clipboard") : new Tile("last", "Clipboard", thumbnail);
        return new(draft, capture ? new("capture", "Snippet") : tile, chats.ToArray(), devices, IsCapture: capture);
    }

    private const int PageSize = 4;
    private Button Key(Tile face, string command, string? target = null) =>
        new(face, "paste", new PasteAction(this, command, target));

    public Button At(int index)
    {
        if (index == 0) return Key(Keypad.BackFace, DeviceOffset >= 0 || Recipient != null ? "back" : "cancel");
        if (Recipient != null)
        {
            return index switch
            {
                1 => new(Recipient.Portrait),
                2 => Key(new("chat", "Chat"), "open"),
                3 => Key(new("cancel", "Cancel"), "cancel"),
                4 => new(Item.Image == null ? Item : Item with { Icon = "photo" }),
                5 => Key(new("preview", "Preview"), "preview"),
                6 when IsCapture => Key(new("retake", "Retake"), "retake"),
                6 => Key(new("again", "Paste again"), "paste"),
                7 => Key(new("edit", "Add note", Selected: Editing), "note"),
                8 => Key(new("send", "Send"), "send"),
                _ => Keypad.Blank
            };
        }
        if (index == 1)
        {
            if (DeviceOffset >= 0 && Devices.Length > PageSize)
                return Key(Item with {Label = $"More {DeviceOffset / PageSize + 1}/{(Devices.Length + PageSize - 1) / PageSize}"}, "more");
            return new(Item);
        }
        if (DeviceOffset < 0)
        {
            if (index == 2) return Key(new("devices", "Devices"), "devices");
            if (Chats.ElementAtOrDefault(index - 3) is { } chat) return Key(chat.Portrait, "chat", chat.Handle);
            return index == 3 ? new(new("people", "No chats")) : Keypad.Blank;
        }

        int count = Selected?.Length ?? 0;
        if (index == 2) return count == 0 ? new(new("reset", "Reset")) : Key(new("reset", "Reset"), "reset");
        if (index == 7)
        {
            if (!Devices.Any(d => d.Online)) return Keypad.Blank;
            return Key(new("select", Devices.Length > PageSize ? "This page" : "Select all"), "select");
        }
        if (index == 8) return count == 0 ? new(new("send", "Send (0)", Disabled: true))
            : Key(new("send", $"Send ({count})"), "send");
        if (Devices.ElementAtOrDefault(DeviceOffset + index - 3) is not { } d)
            return index == 3 ? new(new("devices", "No devices")) : Keypad.Blank;
        var face = new Tile(d.Icon, d.Name, Selected: Selected?.Contains(d.Id) == true, Disabled: !d.Online);
        return d.Online ? Key(face, "toggle", d.Id) : new(face);
    }

    // Only acknowledged previews become visible or actionable. Embedding
    // the old state in PasteAction invalidates a previously painted Send.
    public PasteStep Plan(PasteAction action)
    {
        if (!ReferenceEquals(action.Source, this)) throw new InvalidOperationException();
        var draft = Draft;
        PasteStep Preview(string[] devices, int offset) =>
            new("clipboardSend.preview", new {draft, devices}, this with { Selected = devices, DeviceOffset = offset, Recipient = null, Editing = false });
        switch (action.Key)
        {
            case "cancel": return new("clipboardSend.cancel", new {draft}, null);
            case "send" when Recipient != null || Selected?.Length > 0:
                return new("clipboardSend.send", new {draft}, null);
            case "open" when Recipient != null:
                return new("chats.open", new {chat = Recipient.Handle, mode = "auto"}, this);
            case "note" or "preview" or "paste" or "retake" when Recipient != null:
                var item = action.Key == "paste" ? new Tile("clip", "Clipboard") : Item;
                return new("clipboardSend.action", new DraftAction(draft, action.Key),
                    this with { Item = item, Editing = action.Key == "note" });
            case "chat":
                var chat = Chats.Single(c => c.Handle == action.Target);
                return new("clipboardSend.preview", new {draft, chat = chat.Handle}, this with { Recipient = chat });
            case "devices": return new(null, null, this with { DeviceOffset = 0 });
            case "more":
                int next = DeviceOffset + PageSize;
                return new(null, null, this with { DeviceOffset = next < Devices.Length ? next : 0 });
            case "back": return Recipient == null && !(Selected?.Length > 0)
                ? new(null, null, this with { DeviceOffset = -1 }) : Preview([], -1);
            case "reset": return Preview([], DeviceOffset);
            case "select":
            case "toggle":
                var selected = new HashSet<string>(Selected ?? []);
                if (action.Key == "select")
                    selected.UnionWith(Devices.Skip(DeviceOffset).Take(PageSize).Where(d => d.Online).Select(d => d.Id));
                else
                {
                    var device = Devices.Single(d => d.Online && d.Id == action.Target);
                    if (!selected.Add(device.Id)) selected.Remove(device.Id);
                }
                return Preview(selected.ToArray(), DeviceOffset);
            default: throw new InvalidOperationException();
        }
    }
}
