namespace Loupedeck.MXIsolinkPlugin;

internal record Chat(string Handle, string Name, int Unread, bool Online, bool Pinned, bool Muted, byte[]? Avatar);
internal record Photo(string Id, long SentAt, byte[]? Thumbnail);
internal record Snapshot(IReadOnlySet<string> Grants, Chat[] Chats, Photo[] Photos,
    IReadOnlyDictionary<string, Photo?> LastSent);

internal enum Page { Home, Recent, Devices, Grab, Contact }
internal record View(Page Page, string? Chat = null, View? Parent = null);

// A button holds the same opaque handle as its picture. Never resolve a
// delayed press by position in a freshly reordered list.
internal record Button(Tile Face, string Method = "", object? Args = null, View? Next = null)
{
    public bool SameTarget(Button other) => Method == other.Method && Equals(Args, other.Args) && Next == other.Next;
}

internal static class Keypad
{
    public const int PageSize = 9;
    public const int PageCount = 4;
    public static View Root(int page) => new((Page)page);
    public static readonly Button Blank = new(new("blank", ""));
    public static readonly Button Exit = new(new("exit", "Exit"), "exit");
    public static readonly Button Locked = new(new("lock", "Access"));
    private static Button DeviceDraft(string icon, string label, string source, bool showChat) =>
        new(new(icon, label), "compose.open", new {target = "myDevices", source, showChat});
    private static Button DeviceFilter(string icon, string label, string filter) =>
        new(new(icon, label), "chats.openMyDevices", new {filter});

    // Standalone drafts open only the review window. In-folder actions
    // keep showing the destination alongside the draft.
    public static readonly Button DeviceDrop = DeviceDraft("add", "Add file", "drop", false);
    public static readonly Button DevicePaste = DeviceDraft("clip", "Clipboard", "clipboard", false);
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
        0 => Exit,
        4 => new(new("app", status)),
        7 when status != "Connecting" => new(new("retry", "Retry"), "retry"),
        _ => Blank
    };

    public static Button At(View view, int index, Snapshot data, long now)
    {
        bool Has(string capability) => data.Grants.Contains(capability);
        Button Back() => view.Parent == null ? Exit : new(new("back", "Back"), Next: view.Parent);
        Button Folder(string icon, string label, Page page) => new(new(icon, label), Next: new(page, Parent: view));
        Button Person(int position)
        {
            if (!Has("chats")) return position == 0 ? Locked : Blank;
            if (data.Chats.ElementAtOrDefault(position) is not Chat c)
                return position == 0 ? new(new("people", "No chats")) : Blank;
            return new(Avatar(c), "chats.open", new {chat = c.Handle, mode = "auto"}, new(Page.Contact, c.Handle, view));
        }
        Button Copy(Photo? photo, bool last)
        {
            if (!Has("media")) return Locked;
            if (photo == null) return new(new("grab", "No photos"));
            var text = last ? "Copy last" : Age(now - photo.SentAt);
            return new(new(last ? "last" : "photo", text, photo.Thumbnail), "media.copy", new {id = photo.Id});
        }

        if (index == 0 && view.Page != Page.Home) return Back();
        switch (view.Page)
        {
            case Page.Home:
                return index switch
                {
                    < 3 => Person(index),
                    3 => Folder("people", "Recent", Page.Recent),
                    4 => Has("chats") ? new(new("app", "Isolink"), "chats.show") : Exit,
                    5 => Folder("devices", "My devices", Page.Devices),
                    6 => new(new("capture", "Capture"), "capture"),
                    7 => Folder("grab", "Quick grab", Page.Grab),
                    _ => Copy(data.Photos.FirstOrDefault(), true)
                };
            case Page.Recent: return Person(index - 1);
            case Page.Devices:
                var action = index switch
                {
                    1 => DeviceFilter("chat", "Timeline", "timeline"),
                    2 => DeviceFilter("linked", "Linked", "linked"),
                    3 => DeviceDraft("add", "Add file", "drop", true),
                    4 => DeviceDraft("clip", "Clipboard", "clipboard", true),
                    5 => DeviceDraft("capture", "Capture", "capture", true),
                    6 => DeviceFiles,
                    7 => DevicePhotos,
                    _ => DeviceFilter("note", "Notes", "notes")
                };
                return CanOpenDeviceAction(action, data.Grants) ? action : Locked;
            case Page.Grab:
                var photo = data.Photos.ElementAtOrDefault(index - 1);
                return photo != null || index == 1 ? Copy(photo, false) : Blank;
            case Page.Contact:
                var person = data.Chats.FirstOrDefault(c => c.Handle == view.Chat);
                if (person == null) return index == 4 ? new(new("error", "Unavailable")) : Blank;
                var chat = person.Handle;
                Button Compose(string icon, string label, string source) => Has("compose")
                    ? new(new(icon, label), "compose.open", new {chat, source, showChat = true}) : Locked;
                return index switch
                {
                    1 => new(Avatar(person), "chats.open", new {chat}),
                    2 or 8 when !Has("chatActions") => Locked,
                    2 => new(person.Pinned ? new("unpin", "Unpin") : new("pin", "Pin"),
                        "chatActions.pin", new {chat, pinned = !person.Pinned}),
                    3 => new(new("chat", "Chat"), "chats.open", new {chat, mode = "auto"}),
                    4 => Compose("add", "Add file", "drop"),
                    5 => Compose("clip", "Clipboard", "clipboard"),
                    6 => Compose("capture", "Capture", "capture"),
                    7 => Copy(data.LastSent.GetValueOrDefault(chat), true),
                    _ => new(person.Muted ? new("unmute", "Unmute") : new("mute", "Mute"),
                        "chatActions.mute", new {chat, duration = person.Muted ? "off" : "forever"})
                };
            default: return Blank;
        }
    }

    private static Tile Avatar(Chat c) => new("person", c.Name, c.Avatar, c.Unread, c.Online);
    private static string Age(long ms) => ms switch
    {
        < 60000 => "Now",
        < 3600000 => $"{ms / 60000}m",
        < 86400000 => $"{ms / 3600000}h",
        _ => $"{Math.Min(999, ms / 86400000)}d"
    };
}
