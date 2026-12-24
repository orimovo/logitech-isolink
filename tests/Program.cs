using System.Diagnostics;
using System.Text.Json;
using Loupedeck.MXIsolinkPlugin;

static void Assert(bool valid, string check)
{
    if (!valid) throw new Exception(check);
}

static async Task Until(Func<bool> test, string check)
{
    for (int i = 0; i < 200 && !test(); i++) await Task.Delay(25);
    Assert(test(), check);
}

var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
var grants = new HashSet<string> {"chats", "media", "presence", "chatActions", "compose"};
var people = Enumerable.Range(0, 8).Select(i => new Chat($"chat-{i}", $"Name {i}", i, true, false, false, null)).ToArray();
var images = Enumerable.Range(0, 8).Select(i => new Photo($"image-{i}", now - 60000 * i, null)).ToArray();
var full = new Snapshot(grants, people, images, new Dictionary<string, Photo?> { ["chat-0"] = images[2] });
static bool Parameters(Button b, object expected) => JsonSerializer.Serialize(b.Args) == JsonSerializer.Serialize(expected);
var home = Keypad.Root(0);
Button At(View view, int i) => Keypad.At(view, i, full, now);
var person = At(home, 1);
var moved = full with { Chats = people.Reverse().ToArray(), Photos = images.Reverse().ToArray() };
Assert(!person.SameTarget(Keypad.At(home, 1, moved, now)), "reject an unseen recipient after a reorder");
var detail = person.Next!;
var recent = At(home, 3).Next!;
var devices = At(home, 5).Next!;
var grab = At(home, 7).Next!;
Assert(!At(grab, 1).SameTarget(Keypad.At(grab, 1, moved, now)), "reject a stale photo key");
Assert(At(detail, 0).Next == home && At(At(recent, 7).Next!, 0).Next == recent, "Back preserves parent");
foreach (var page in Enumerable.Range(0, Keypad.PageCount))
{
    var rootBack = At(Keypad.Root(page), 0);
    Assert(rootBack.Face is { Icon: "back", Label: "Back" } && rootBack.Method == "leave", $"Back on page {page}");
}
// The SDK splits these command sequences into nine-key hardware pages.
foreach (var first in new[] { Page.Home, Page.Recent, Page.Devices, Page.Grab, Page.Clipboard, Page.QuickCapture })
{
    bool draft = first is Page.Clipboard or Page.QuickCapture;
    var keys = Keypad.FolderKeys(first).Chunk(Keypad.PageSize).ToArray();
    Assert(keys.Length == Keypad.PageCount + (draft ? 1 : 0), $"all pages available in {first}");
    Assert(keys[0][0] == (draft ? Keypad.DraftStart : (int)first * Keypad.PageSize), $"open at {first}");
    Assert(keys.SelectMany(page => page).Order().SequenceEqual(Enumerable.Range(0, keys.Length * Keypad.PageSize)),
        $"complete and unique commands in {first}");
    foreach (var page in keys)
        Assert(page[0] % Keypad.PageSize == 0 && page.SequenceEqual(Enumerable.Range(page[0], Keypad.PageSize)),
            $"Back and all eight actions stay together in {first}");
}
Assert(Keypad.Status(0, "Offline").Face == Keypad.BackFace, "offline Back");
Assert(At(recent, 1).Method == "" && At(recent, 1).Next?.Page == Page.Contact, "Recent opens contact controls first");
var avatarButton = At(At(recent, 1).Next!, 1);
Assert(avatarButton.Collapse && avatarButton.Method == "chats.open" &&
    Parameters(avatarButton, new {chat = "chat-0", mode = "auto", togglePopup = true}), "portrait toggles the popup");
Assert(Parameters(At(detail, 3), new {chat = "chat-0", mode = "auto"}), "Chat always opens");
Assert(At(home, 1).Method == "" && At(detail, 1).SameTarget(avatarButton), "Home also opens contact controls first");
Assert(At(home, 4).Face.Label == "Open app" && At(home, 4).Method == "chats.show", "explicit app launch");
var portrait = (people[0] with {Active = true, AvatarStyled = true}).Portrait;
Assert(portrait is {Active: true, AvatarStyled: true, Selected: false}, "active is an outline, not a selection tick");
Assert(At(detail, 4).Method == "compose.open" && Parameters(At(detail, 4), new {chat = "chat-0", source = "drop", showChat = false}), "fixed recipient");
Assert(Parameters(At(devices, 3), new {target = "myDevices", source = "drop", showChat = false}), "device drop");
var direct = new[] { Keypad.DeviceDrop, Keypad.DevicePaste, Keypad.DeviceFiles, Keypad.DevicePhotos };
Assert(Parameters(Keypad.DeviceDrop, new {target = "myDevices", source = "drop", showChat = false}), "drop without main window");
Assert(Parameters(Keypad.DevicePaste, new {target = "myDevices", source = "clipboard", showChat = false}), "clipboard without main window");
Assert(Parameters(Keypad.DeviceFiles, new {filter = "files"}) && Parameters(Keypad.DevicePhotos, new {filter = "photos"}), "timeline filters");
foreach (var action in direct)
{
    bool draft = action == Keypad.DeviceDrop || action == Keypad.DevicePaste;
    Assert(Keypad.CanOpenDeviceAction(action, new HashSet<string> {"compose"}) == draft, "compose only opens drafts");
    Assert(Keypad.CanOpenDeviceAction(action, new HashSet<string> {"chats"}) == !draft, "chats only opens filters");
}
Assert(At(grab, 8).Face.Label == "7m" && Parameters(At(grab, 1), new {id = "image-0"}), "age and latest");
Assert(Parameters(At(detail, 7), new {id = "image-2"}), "per-conversation media");
Assert(At(detail, 2).Method == "chatActions.pin" && At(detail, 8).Method == "chatActions.mute", "chat actions");
var noGrants = full with {Grants = new HashSet<string>(), Chats = [], Photos = []};
foreach (var view in new[] { home, recent, devices, grab, detail })
{
    for (int key = 0; key < 9; key++)
    {
        var item = At(view, key);
        bool unused = view.Page == Page.Devices && key is 7 or 8;
        Assert((item == Keypad.Blank) == unused, $"unexpected {view.Page} key {key}");
        var limited = Keypad.At(view, key, noGrants, now);
        Assert(!limited.Method.Contains('.'), "No RPC without grants");
    }
}
ClipboardChecks.Run(full, now);
Console.WriteLine("Passed layouts, filters, clipboard destinations, permissions and navigation.");
if (args.Length == 0) return;

// Only a temporary Dart host with a randomly assigned port and an empty
// throwaway token directory is allowed here. No installed profile or account.
var sdk = Path.GetFullPath(args.Single());
var dir = Directory.CreateTempSubdirectory("mx-isolink-tests-");
var path = Path.Combine(dir.FullName, "test.token");
using var host = Process.Start(new ProcessStartInfo("dart", "run tool/test_host.dart --desktop")
    {WorkingDirectory = sdk, UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true})
    ?? throw new Exception("Could not start Dart fixture");
try
{
    int port = int.Parse((await host.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(50)))!);
    Assert(port > 0 && port != 47231, "Expected a fixture port");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var stop = timeout.Token;
    await using (var client = new ConnectClient(port, path))
    {
        await client.OpenAsync(stop);
        Assert(grants.Append("clipboardSend").ToHashSet().SetEquals(client.Grants), "grants");
        var library = new Library(client);
        var first = await library.ReadAsync([], stop);
        Assert(first.Chats.Length == 3 && first.Chats.Count(c => c.Avatar != null) == 2, "contact list");
        Assert(first.Photos.Length == 3 && first.Photos.All(p => p.Thumbnail?.Length > 0), "photos");
        Assert(first.Chats.Where(c => c.Avatar != null).All(c => c.AvatarStyled), "Isolink avatar styling");
        var chat = first.Chats[0].Handle;
        var data = await library.ReadAsync([chat], stop);
        await client.CallAsync("chats.open", new {chat}, stop);
        var focused = await library.ReadAsync([], stop);
        Assert(focused.Photos.Single().Id == data.LastSent[chat]!.Id, "Quick grab follows the open chat");
        await client.CallAsync("chats.openMyDevices", new {filter = "photos"}, stop);
        var notes = (await library.ReadAsync([], stop)).Photos.Single();
        Assert(first.Photos.All(p => p.Id != notes.Id), "Quick grab switches to My devices");
        Assert((await client.CallAsync("media.copy", new {id = notes.Id}, stop)).GetBoolean(), "copy My devices image");
        var target = Keypad.At(home, 1, data, now).Next!;
        foreach (var b in direct)
            Assert((await client.CallAsync(b.Method, b.Args!, stop)).GetBoolean(), b.Face.Label);
        foreach (var (view, key) in new[] { (home,4), (home, 8), (target,2), (target,3), (target,4), (target,5), (target,6),
            (target,7), (target,8), (devices,1), (devices,2), (devices,3), (devices,4), (devices,5), (grab,1) })
        {
            var b = Keypad.At(view, key, data with {Grants = grants}, now);
            Assert((await client.CallAsync(b.Method, b.Args ?? new {}, stop)).GetBoolean(), b.Method);
        }
        Assert(!(await client.CallAsync("chats.open", new {chat, mode = "popup"}, stop)).GetBoolean(), "popup disabled");
        await client.CallAsync("chatActions.markRead", new {chat}, stop);
        var updated = (await library.ReadAsync([chat], stop)).Chats.Single(c => c.Handle == chat);
        Assert(updated.Pinned && updated.Muted, "actions persisted");
        try { await client.CallAsync("media.copy", new {id = "missing"}, stop); throw new Exception("accepted stale ID"); }
        catch (ConnectException e) when (e.Code == "bad_request") {}
    }

    var identity = File.ReadAllBytes(path);
    if (!OperatingSystem.IsWindows()) Assert(File.GetUnixFileMode(path) == (UnixFileMode.UserWrite | UnixFileMode.UserRead), "token mode");
    const int draftStart = Keypad.DraftStart;
    var standalone = new Session(new ConnectClient(port, path), () => {}, () => {}, () => {}, draftFolder: Page.Clipboard);
    standalone.Start();
    try
    {
        await Until(() => standalone.Face(draftStart + 2).Label == "Devices", "standalone clipboard starts immediately");
        Assert(standalone.Face(draftStart + 1).Image == null && standalone.Face(draftStart + 3).Icon == "person", "system clipboard stays local");
        standalone.Press(draftStart + 3, () => {});
        await Until(() => standalone.Face(draftStart + 8).Label == "Send", "staged draft");
        await Until(() => standalone.Face(Keypad.PageSize + 1).Icon == "person" &&
            standalone.Face(3 * Keypad.PageSize + 1).Image != null, "draft folder includes Recent and Quick grab");
        Assert(standalone.Face(2 * Keypad.PageSize + 1).Label == "Timeline", "draft folder includes My devices");
        Assert(standalone.Face(0) == Keypad.BackFace && standalone.Face(draftStart + 8).Label == "Send",
            "paging through Home keeps the pending draft");
        await host.StandardInput.WriteLineAsync("deny clipboardSend");
        await Until(() => standalone.Face(draftStart + 4).Label == "Clipboard" && standalone.Face(draftStart + 7).Icon == "blank", "revocation clears staged target");
        Assert(standalone.Face(draftStart + 8).Icon == "blank", "no send on revoked grant");
        await host.StandardInput.WriteLineAsync("allow clipboardSend");
        await Until(() => standalone.Face(draftStart + 4).Label == "Clipboard" && standalone.Face(draftStart + 7).Icon == "devices", "grant restoration does not read clipboard");
    }
    finally { standalone.Stop(); await standalone.Completion.WaitAsync(TimeSpan.FromSeconds(4)); }
    var captureFolder = new Session(new ConnectClient(port, path), () => {}, () => {}, () => {}, Page.QuickCapture);
    captureFolder.Start();
    try
    {
        await Until(() => captureFolder.Face(draftStart + 1).Label == "Snippet", "capture folder starts with the region picker");
        Assert(captureFolder.Face(draftStart + 3).Icon == "person", "capture frequent contact");
        captureFolder.Press(draftStart + 3, () => {});
        await Until(() => captureFolder.Face(draftStart + 6).Label == "Retake", "capture preserves picker instead of Paste");
        Assert(captureFolder.Face(draftStart + 8).Label == "Send", "capture cannot send without confirmation");
        await Until(() => captureFolder.Face(3 * Keypad.PageSize + 1).Image != null, "capture can page to Quick grab");
        Assert(captureFolder.Face(draftStart + 6).Label == "Retake", "paging preserves the original capture");
        await host.StandardInput.WriteLineAsync("cancel clipboard");
        await Until(() => captureFolder.Face(draftStart + 4).Label == "Capture", "capture dismissal restores folder");
    }
    finally { captureFolder.Stop(); await captureFolder.Completion.WaitAsync(TimeSpan.FromSeconds(4)); }
    var session = new Session(new ConnectClient(port, path), () => {}, () => {}, () => throw new Exception("unexpected capture"));
    session.Start();
    try
    {
        await Until(() => session.Face(1).Icon == "person", "contact tiles ready");
        Assert(File.ReadAllBytes(path).SequenceEqual(identity), "pairing reused");
        Assert(session.Face(3).Label == "Recent", "shortcut on Home");
        session.Press(3, () => {});
        Assert(session.Face(3).Icon == "person" && session.Face(10).Label == "Timeline",
            "hardware Next after Recent goes to devices");
        session.Face(0);
        session.Press(0, () => {});
        Assert(session.Face(5).Label == "My devices", "Back from Recent restores Home");
        session.Press(5, () => {});
        Assert(session.Face(6).Label == "Quick grab", "folder devices");
        session.Press(6, () => {});
        Assert(session.Face(1).Icon == "photo" && session.Face(12).Label == "Recent",
            "hardware Next after Quick grab goes to Home");
        session.Face(0);
        session.Press(0, () => {});
        Assert(session.Face(1).Label == "Timeline", "Back from Quick grab restores devices");
        session.Face(0);
        session.Press(0, () => {});
        Assert(session.Face(3).Label == "Recent", "Back from devices restores Home");
        const int timeline = 2 * Keypad.PageSize;
        Assert(session.Face(timeline + 1).Label == "Timeline", "timeline entry");
        session.Press(timeline + 1, () => {});
        Assert(session.Face(timeline + 2).Label == "Photos", "filter grid");
        session.Press(timeline + 2, () => {});
        await Until(() => session.Face(timeline + 2).Selected && ActiveFilter.Current == "photos", "active photo filter");
        await host.StandardInput.WriteLineAsync("filter videos");
        await Until(() => session.Face(timeline + 5).Selected && !session.Face(timeline + 2).Selected &&
            ActiveFilter.Current == "videos", "desktop selection updates keypad");
        Assert(session.Face(1).Icon == "person" && session.Face(timeline + 5).Selected, "filter survives paging");
        Assert(session.Face(timeline + 0).Label == "Back", "filter back");
        session.Press(timeline, () => {});
        Assert(session.Face(timeline + 1).Detail == "Videos", "active filter label remains visible");
        const int recents = Keypad.PageSize;
        Assert(session.Face(recents + 2).Icon == "person", "second portrait ready");
        var selected = session.Face(recents + 2).Label;
        session.Press(recents + 2, () => {});
        Assert(session.Face(recents + 1).Label == selected && session.Face(recents + 3).Label == "Chat", "contact controls");
        Assert(session.Face(timeline + 1).Detail == "Videos" && session.Face(recents + 1).Label == selected,
            "paging to My devices and back preserves contact controls");
        session.Press(recents + 1, () => {});
        await Until(() => session.Face(recents + 3).Icon == "person" &&
            session.Face(recents + 2).Active, "portrait raises chat, collapses to Recent and shows active border");
        Assert(session.Face(recents + 2).Label == selected, "active border follows chat handle");
        foreach (bool active in new[] { false, true })
        {
            Assert(session.Face(recents + 2).Label == selected, "same profile in Recent");
            session.Press(recents + 2, () => {});
            Assert(session.Face(recents + 1).Label == selected, "profile chosen");
            session.Press(recents + 1, () => {});
            await Until(() => session.Face(recents + 3).Icon == "person" &&
                session.Face(recents + 2).Active == active, "portrait folds and reopens the bubble");
        }
        Assert(session.Face(1).Icon == "person", "home contact");
        session.Press(1, () => {});
        Assert(session.Face(4).Label == "Add file", "drop key appears immediately");
        session.Press(4, () => {});
        await Until(() => session.Face(4).Label == "Opened", "drop window opens after a rapid second tap");
        await Until(() => session.Face(7).Icon == "last", "per-chat copy last");
        session.Press(7, () => {});
        await Until(() => session.Face(2).Label == "Devices", "copy opens destination menu");
        Assert(session.Face(1).Image != null && session.Face(3).Icon == "person", "known photo and frequent contacts");
        Assert(session.Face(0).Label == "Back", "clipboard back key");
        session.Press(0, () => {});
        await Until(() => session.Face(5).Label == "Clipboard", "back to contact");
        var recipient = session.Face(1).Label;
        session.Press(5, () => {});
        await Until(() => session.Face(8).Label == "Send", "contact review");
        Assert(session.Face(1).Label == recipient && session.Face(3).Label == "Cancel", "recipient and cancel");
        Assert(session.Face(7).Label == "Add note", "review note action");
        session.Press(7, () => {});
        await Until(() => session.Face(7).Selected, "focus caption");
        Assert(session.Face(6).Label == "Paste again", "paste clipboard again");
        session.Press(6, () => {});
        await Until(() => !session.Face(7).Selected, "paste resets edit state");
        await host.StandardInput.WriteLineAsync("cancel clipboard");
        await Until(() => session.Face(4).Label == "Add file", "desktop cancellation disarms keypad send");
        Assert(session.Face(6).Label == "Capture", "capture available");
        session.Press(6, () => {});
        await Until(() => session.Face(6).Label == "Retake", "capture draft opened");
        Assert(session.Face(7).Label == "Add note", "capture note");
        session.Press(7, () => {});
        await Until(() => session.Face(7).Selected, "capture caption focused");
        session.Face(6);
        session.Press(6, () => {});
        await Until(() => !session.Face(7).Selected, "retake resets edit state");
        session.Face(3);
        session.Press(3, () => {});
        await Until(() => session.Face(4).Label == "Add file", "capture cancelled");
        Assert(session.Face(0).Label == "Back", "details back key");
        session.Press(0, () => {});
        Assert(session.Face(1).Icon == "person", "back to Home");
        const int firstPhoto = 3 * Keypad.PageSize + 1;
        Assert(session.Face(firstPhoto).Image != null, "Quick grab thumbnail");
        session.Press(firstPhoto, () => {});
        await Until(() => session.Face(firstPhoto + 2).Icon == "person", "quick grab contacts");
        session.Press(firstPhoto + 2, () => {});
        await Until(() => session.Face(firstPhoto + 7).Label == "Send", "quick grab review");
        session.Press(firstPhoto + 7, () => {});
        session.Press(firstPhoto + 7, () => {});
        await Until(() => session.Face(firstPhoto + 3).Label == "Sent", "single-use confirmed send");
        await host.StandardInput.WriteLineAsync("deny media");
        await Until(() => session.Face(firstPhoto).Icon == "lock" && session.Face(1).Icon == "person",
            "revoking media clears photos and leaves chats available");
        Assert(session.Face(firstPhoto).Image == null && session.Face(8).Label == "Clipboard", "no cached image, Clipboard remains available");
        await host.StandardInput.WriteLineAsync("allow media");
        await Until(() => session.Face(firstPhoto).Image != null, "new photo handles after restoring media");
        await host.StandardInput.WriteLineAsync("deny chats");
        await Until(() => session.Face(1).Icon == "lock" && session.Face(firstPhoto).Image != null,
            "revoking chats clears contacts independently");
        host.StandardInput.Close();
        await Until(() => session.Face(4).Label == "Offline" && session.Face(firstPhoto).Image == null, "disconnect clears pictures");
    }
    finally { session.Stop(); await session.Completion.WaitAsync(TimeSpan.FromSeconds(4)); }
    Assert(ActiveFilter.Current == null, "disconnect clears filter check");
    Console.WriteLine("Passed Dart interoperability, active filters, paste, capture, media, revocation and disconnect.");
}
finally
{
    host.StandardInput.Close();
    if (!host.WaitForExit(4000)) host.Kill(entireProcessTree: true);
    dir.Delete(recursive: true);
}
