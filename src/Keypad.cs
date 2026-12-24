namespace Loupedeck.MXIsolinkPlugin;

internal record Chat(string Handle, string Name, int Unread, bool Online, bool Pinned, bool Muted, byte[]? Avatar,
    bool Active = false, bool AvatarStyled = false, string? AvatarVersion = null)
{
    public Tile Portrait => new("person", Name, Avatar, Unread, Online, Active: Active, AvatarStyled: AvatarStyled);
}
internal record Photo(string Id, long SentAt, byte[]? Thumbnail);
internal record Snapshot(IReadOnlySet<string> Grants, Chat[] Chats, Photo[] Photos,
    IReadOnlyDictionary<string, Photo?> LastSent, string? ActiveFilter = null);

internal record PhotoQuery(string id);
internal record DeviceQuery(string filter);
internal enum Page { Home, Recent, Devices, Grab, Contact, Clipboard, Filter, QuickCapture }
internal record View(Page Page, string? Chat = null, View? Parent = null);

// A button holds the same opaque handle as its picture. Never resolve a
// delayed press by position in a freshly reordered list.
internal record Button(Tile Face, string Method = "", object? Args = null, View? Next = null, bool Collapse = false)
{
    public bool SameTarget(Button other) => Method == other.Method && Equals(Args, other.Args) && Next == other.Next && Collapse == other.Collapse;
}

internal static class Keypad
{
    public const int PageSize = 9;
    public const int PageCount = 4;
    public const int DraftStart = PageCount * PageSize;
    public static View Root(int page) => new((Page)page);

    // The service splits this list every nine commands for the hardware
    // arrows. Keep each command tied to its page, even when opened directly.
    public static IEnumerable<int> FolderKeys(Page first)
    {
        if (first is Page.Clipboard or Page.QuickCapture)
            return Enumerable.Range(DraftStart, PageSize).Concat(Enumerable.Range(0, DraftStart));
        int offset = (int)first * PageSize;
        return Enumerable.Range(0, DraftStart).Select(key => (key + offset) % DraftStart);
    }
    public static readonly Button Blank = new(new("blank", ""));
    public static readonly Tile BackFace = new("back", "Back");
    public static readonly Button Leave = new(BackFace, "leave");
    public static readonly Button Locked = new(new("lock", "Access"));
    private static Button DeviceDraft(string icon, string label, string source) =>
        new(new(icon, label), "compose.open", new {target = "myDevices", source, showChat = false});
    private static Button DeviceFilter(string icon, string label, string filter) =>
        new(new(icon, label), "chats.openMyDevices", new DeviceQuery(filter));

    private static readonly (string Icon, string Label, string Filter)[] Filters =
    [
        ("all", "All", "timeline"), ("photos", "Photos", "photos"), ("documents", "Documents", "files"),
        ("notes", "Notes", "notes"), ("videos", "Videos", "videos"), ("audio", "Audio", "audio"),
        ("links", "Links", "links"), ("archives", "Archives", "archives")
    ];

    // A draft opens its own review window, never the main timeline.
    public static readonly Button DeviceDrop = DeviceDraft("add", "Add file", "drop");
    public static readonly Button DeviceCapture = DeviceDraft("capture", "Capture", "capture");
    public static readonly Button DevicePaste = DeviceDraft("clip", "Clipboard", "clipboard");
    public static readonly Button DeviceFiles = DeviceFilter("files", "Files", "files");
    public static readonly Button DevicePhotos = DeviceFilter("grab", "Photos", "photos");

    public static bool CanOpenDeviceAction(Button action, IReadOnlySet<string> grants) => action.Method switch
    {
        "compose.open" => grants.Contains("compose"),
        "chats.openMyDevices" => grants.Contains("chats"),
        _ => false
    };

    public static Button Status(int index, string status) => index switch
    {
        0 => Leave,
        4 => new(new("app", status)),
        7 when status != "Connecting" => new(new("retry", "Retry"), "retry"),
        _ => Blank
    };

    public static Button At(View view, int index, Snapshot data, long now)
    {
        bool Has(string capability) => data.Grants.Contains(capability);
        Button Back() => view.Parent == null ? Leave : new(BackFace, Next: view.Parent);
        Button Folder(string icon, string label, Page page) => new(new(icon, label), Next: new(page, Parent: view));
        Button Person(int position)
        {
            if (!Has("chats")) return position == 0 ? Locked : Blank;
            if (data.Chats.ElementAtOrDefault(position) is not Chat c)
                return position == 0 ? new(new("people", "No chats")) : Blank;
            var detail = new View(Page.Contact, c.Handle, view);
            return view.Page == Page.Recent
                ? new(c.Portrait, Next: detail)
                : new(c.Portrait, "chats.open", new {chat = c.Handle, mode = "auto"}, detail);
        }
        Button Copy(Photo? photo, bool last)
        {
            if (!Has("media")) return Locked;
            if (photo == null) return new(new("grab", "No photos"));
            var text = last ? "Copy last" : Age(now - photo.SentAt);
            return new(new(last ? "last" : "photo", text, photo.Thumbnail), "media.copy", new PhotoQuery(photo.Id));
        }

        if (index == 0) return Back();
        switch (view.Page)
        {
            case Page.Home:
                return index switch
                {
                    < 3 => Person(index - 1),
                    3 => Folder("people", "Recent", Page.Recent),
                    4 => Has("chats") ? new(new("app", "Isolink"), "chats.show") : Locked,
                    5 => Folder("devices", "My devices", Page.Devices),
                    6 when ClipboardMenu.Allowed(data.Grants) => ClipboardMenu.Capture,
                    6 when Has("compose") => DeviceCapture,
                    6 => new(new("capture", "Capture"), "capture"),
                    7 => Folder("grab", "Quick grab", Page.Grab),
                    _ => Copy(data.Photos.FirstOrDefault(), true)
                };
            case Page.Recent: return Person(index - 1);
            case Page.Filter:
                if (!Has("chats")) return Locked;
                var (icon, label, filter) = Filters[index - 1];
                return new(new(icon, label, Selected: filter == (data.ActiveFilter ?? "timeline")),
                    "chats.openMyDevices", new DeviceQuery(filter));
            case Page.Devices:
                if (index == 6)
                {
                    if (!Has("chats")) return Locked;
                    var active = Filters.FirstOrDefault(f => f.Filter == data.ActiveFilter).Label ?? "All";
                    return new(new("filter", "Filter", Detail: active), Next: new(Page.Filter, Parent: view));
                }
                if (index is 7 or 8 && data.ActiveFilter is null or "timeline" or "photos" &&
                    Has("media") && data.Photos.ElementAtOrDefault(8 - index) is { } last)
                    return Copy(last, false);
                if (ClipboardMenu.Allowed(data.Grants))
                {
                    if (index == 4) return ClipboardMenu.Begin;
                    if (index == 5) return ClipboardMenu.Capture;
                }
                var action = index switch
                {
                    1 => DeviceFilter("chat", "Timeline", "timeline"),
                    2 => DeviceFilter("linked", "Linked", "linked"),
                    3 => DeviceDrop,
                    4 => DevicePaste,
                    5 => DeviceCapture,
                    7 => DeviceFilter("documents", "Documents", "files"),
                    _ => DeviceFilter("notes", "Notes", "notes")
                };
                if (!CanOpenDeviceAction(action, data.Grants)) return Locked;
                if (index != 1 && action.Args is DeviceQuery query && query.filter == data.ActiveFilter)
                    return action with { Face = action.Face with { Selected = true } };
                return action;
            case Page.Grab:
                var photo = data.Photos.ElementAtOrDefault(index - 1);
                return photo != null || index == 1 ? Copy(photo, false) : Blank;
            case Page.Contact:
                var person = data.Chats.FirstOrDefault(c => c.Handle == view.Chat);
                if (person == null) return index == 4 ? new(new("error", "Unavailable")) : Blank;
                var chat = person.Handle;
                Button Compose(string icon, string label, string source) => Has("compose")
                    ? new(new(icon, label), "compose.open", new {chat, source, showChat = false}) : Locked;
                return index switch
                {
                    1 => new(person.Portrait, "chats.open", new {chat, mode = "auto"}, Collapse: true),
                    2 or 8 when !Has("chatActions") => Locked,
                    2 => new(person.Pinned ? new("unpin", "Unpin") : new("pin", "Pin"),
                        "chatActions.pin", new {chat, pinned = !person.Pinned}),
                    3 => new(new("chat", "Chat"), "chats.open", new {chat, mode = "auto"}),
                    4 => Compose("add", "Add file", "drop"),
                    5 when ClipboardMenu.Allowed(data.Grants) => ClipboardMenu.BeginFor(chat),
                    5 => Compose("clip", "Clipboard", "clipboard"),
                    6 when ClipboardMenu.Allowed(data.Grants) => ClipboardMenu.CaptureFor(chat),
                    6 => Compose("capture", "Capture", "capture"),
                    7 => Copy(data.LastSent.GetValueOrDefault(chat), true),
                    _ => new(person.Muted ? new("unmute", "Unmute") : new("mute", "Mute"),
                        "chatActions.mute", new {chat, duration = person.Muted ? "off" : "forever"})
                };
            default: return Blank;
        }
    }

    private static string Age(long ms) => ms switch
    {
        < 60000 => "Now",
        < 3600000 => $"{ms / 60000}m",
        < 86400000 => $"{ms / 3600000}h",
        _ => $"{Math.Min(999, ms / 86400000)}d"
    };
}
