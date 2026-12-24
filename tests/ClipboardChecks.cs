using System.Text.Json;
using Loupedeck.MXIsolinkPlugin;

internal static class ClipboardChecks
{
    private static void Check(bool valid, string description)
    {
        if (!valid) throw new Exception(description);
    }

    private static PasteStep Press(ClipboardMenu menu, int key) =>
        menu.Plan((PasteAction)menu.At(key).Args!);

    internal static void Run(Snapshot snapshot, long now)
    {
        var devicePage = Keypad.Root(2);
        var timeline = Keypad.At(devicePage, 1, snapshot, now);
        Check(timeline.Method == "chats.openMyDevices" && timeline.Args is DeviceQuery {filter: "timeline"}
            && timeline.Next?.Page == Page.Timeline, "Timeline opens My devices and the filter grid");
        var filters = timeline.Next!;
        Check(Keypad.At(filters, 0, snapshot, now).Next == devicePage, "filters return to devices");
        string[] categories = ["timeline", "photos", "files", "notes", "videos", "audio", "links", "archives"];
        for (int key = 1; key <= categories.Length; key++)
        {
            var filter = categories[key - 1];
            var filtered = snapshot with {ActiveFilter = filter};
            var choice = Keypad.At(filters, key, filtered, now);
            Check(choice.Args is DeviceQuery query && query.filter == filter, "typed filter");
            var reopen = Keypad.At(devicePage, 1, filtered, now);
            Check(reopen.Face.Detail == choice.Face.Label && Equals(reopen.Args, choice.Args),
                "Timeline displays and reopens the active filter");
            for (int i = 0; i < 9; i++)
                Check(Keypad.At(filters, i, filtered, now).Face.Selected == (key == i), "one active filter");
        }
        var empty = snapshot with {Photos = [], ActiveFilter = "files"};
        Check(Keypad.At(devicePage, 8, snapshot, now) == Keypad.Blank &&
            Keypad.At(devicePage, 7, empty, now) == Keypad.Blank && Keypad.At(devicePage, 8, empty, now) == Keypad.Blank,
            "empty image slots never become filter shortcuts");
        var grab = Keypad.At(devicePage, 6, snapshot, now).Next!;
        Check(grab.Page == Page.Grab && Keypad.At(grab, 0, snapshot, now).Next == devicePage, "grab returns to devices");

        var contact = new View(Page.Contact, snapshot.Chats[0].Handle);
        var permitted = snapshot with {Grants = new HashSet<string>(snapshot.Grants) { "clipboardSend" }};
        Check(Keypad.At(Keypad.Root(0), 8, permitted, now) == ClipboardMenu.Begin, "Home clipboard opens frequent contacts");
        Check(Keypad.At(devicePage, 4, permitted, now) == ClipboardMenu.Begin, "device paste opens frequent contacts");
        Check(Keypad.At(contact, 5, permitted, now) == ClipboardMenu.BeginFor(contact.Chat!), "contact paste stages that chat");
        Check(Keypad.At(contact, 5, snapshot, now).Method == "compose.open", "old desktop fallback");
        foreach (var capability in new[] { "chats", "compose", "clipboardSend" })
            Check(!ClipboardMenu.Allowed(permitted.Grants.Where(g => g != capability).ToHashSet()), "missing " + capability);

        var menu = new ClipboardMenu("opaque", new("note", "Clipboard"), snapshot.Chats.Take(6).ToArray(),
        [
            new("a", "Phone", true, "phone"),
            new("b", "Tablet", true, "tablet"),
            new("c", "Mac", true, "desktop"),
            new("d", "Laptop", false, "laptop"),
            new("e", "iPad", true, "tablet")
        ]);
        Check(menu.At(3).Face.Icon == "person" && menu.At(8).Face.Label == snapshot.Chats[5].Name, "six frequent contacts");
        var chat = Press(menu, 3);
        Check(chat.Method == "clipboardSend.preview" && JsonSerializer.Serialize(chat.Args) ==
            JsonSerializer.Serialize(new { draft = "opaque", chat = snapshot.Chats[0].Handle }), "tap only stages chat");
        var review = chat.Next!;
        Check(Press(review, 3).Method == "clipboardSend.cancel", "review cancel");
        Check(Press(review, 8).Method == "clipboardSend.send" && Press(review, 8).Next == null, "only explicit Send commits");
        Check(Press(review, 0).Next?.Recipient == null && Press(review, 0).Method == "clipboardSend.preview", "back disarms");
        Check(Press(review, 5).Args is DraftAction {action: "preview"}, "review preview");
        Check(Press(review, 7).Next!.At(7).Face.Selected, "add note is active");
        Check(Press(review, 6).Args is DraftAction {action: "paste"}, "paste again");
        Check(Press(review with {IsCapture = true}, 6).Args is DraftAction {action: "retake"}, "retake capture");
        var devices = Press(menu, 2).Next!;
        Check(devices.At(8).Method == "" && devices.At(6).Method == "" && devices.At(6).Face.Disabled, "no empty or offline send");
        var one = Press(devices, 3).Next!;
        var two = Press(one, 4).Next!;
        Check(two.At(3).Face.Selected && two.At(4).Face.Selected && two.At(8).Face.Label == "Send (2)", "selected pairs and count");
        Check(!one.At(8).SameTarget(two.At(8)), "selection change invalidates previously painted send");
        Check(Press(two, 3).Next!.Selected!.SequenceEqual(["b"]), "second tap deselects");
        Check(Press(two, 2).Next!.At(8).Method == "", "reset disarms");
        Check(Press(two, 7).Next!.Selected!.SequenceEqual(["a", "b", "c"]), "page selection skips offline devices");
        var more = Press(two, 1).Next!;
        Check(more.At(3).Face.Label == "iPad" && !more.At(3).SameTarget(two.At(3)), "device pages preserve identity");
        var add = Press(more, 3);
        Check(JsonSerializer.Serialize(add.Args) == JsonSerializer.Serialize(new {draft = "opaque", devices = new[] {"a", "b", "e"}}),
            "subsequent page includes previous selections");
        Check(Press(add.Next!, 0).Next!.Selected!.Length == 0, "return to people clears device choices");
        Check(Press(menu, 0).Method == "clipboardSend.cancel", "back closes snapshot");
    }
}
