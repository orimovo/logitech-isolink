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
var person = At(home, 0);
var moved = full with { Chats = people.Reverse().ToArray(), Photos = images.Reverse().ToArray() };
Assert(!person.SameTarget(Keypad.At(home, 0, moved, now)), "reject an unseen recipient after a reorder");
Assert(!At(home, 8).SameTarget(Keypad.At(home, 8, moved, now)), "reject a stale photo key");
var detail = person.Next!;
var recent = At(home, 3).Next!;
var devices = At(home, 5).Next!;
var grab = At(home, 7).Next!;
Assert(At(detail, 0).Next == home && At(At(recent, 7).Next!, 0).Next == recent, "Back preserves parent");
Assert(At(detail, 4).Method == "compose.open" && Parameters(At(detail, 4), new {chat = "chat-0", source = "drop", showChat = true}), "fixed recipient");
Assert(Parameters(At(devices, 3), new {target = "myDevices", source = "drop", showChat = true}), "device drop");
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
Assert(At(grab, 8).Face.Label == "7m" && Parameters(At(home, 8), new {id = "image-0"}), "age and latest");
Assert(Parameters(At(detail, 7), new {id = "image-2"}), "per-conversation media");
Assert(At(detail, 2).Method == "chatActions.pin" && At(detail, 8).Method == "chatActions.mute", "chat actions");
var noGrants = full with {Grants = new HashSet<string>(), Chats = [], Photos = []};
foreach (var view in new[] { home, recent, devices, grab, detail })
{
    for (int key = 0; key < 9; key++)
    {
        var item = At(view, key);
        Assert(item.Face != Keypad.Blank.Face, $"missing {view.Page} key {key}");
        var limited = Keypad.At(view, key, noGrants, now);
        Assert(!limited.Method.Contains('.'), "No RPC without grants");
    }
}
Console.WriteLine("Passed layouts, targets, permissions and navigation.");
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
        Assert(grants.SetEquals(client.Grants), "grants");
        var library = new Library(client);
        var first = await library.ReadAsync([], stop);
        Assert(first.Chats.Length == 3 && first.Chats.Count(c => c.Avatar != null) == 2, "contact list");
        Assert(first.Photos.Length == 3 && first.Photos.All(p => p.Thumbnail?.Length > 0), "photos");
        var chat = first.Chats[0].Handle;
        var data = await library.ReadAsync([chat], stop);
        var target = Keypad.At(home, 0, data, now).Next!;
        foreach (var b in direct)
            Assert((await client.CallAsync(b.Method, b.Args!, stop)).GetBoolean(), b.Face.Label);
        foreach (var (view, key) in new[] { (home,4), (home, 0), (target,2), (target,3), (target,4), (target,5), (target,6),
            (target,7), (target,8), (devices,1), (devices,2), (devices,3), (devices,4), (devices,5), (devices,6), (devices,7), (devices,8), (grab,1) })
        {
            var b = Keypad.At(view, key, data, now);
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
    var session = new Session(new ConnectClient(port, path), () => {}, () => {}, () => throw new Exception("unexpected capture"));
    session.Start();
    try
    {
        await Until(() => session.Face(0).Icon == "person", "contact tiles ready");
        Assert(File.ReadAllBytes(path).SequenceEqual(identity), "pairing reused");
        session.Press(0, () => {});
        Assert(session.Face(4).Label == "Add file", "drop key appears immediately");
        session.Press(4, () => {});
        await Until(() => session.Face(4).Label == "Opened", "drop window opens after a rapid second tap");
        await Until(() => session.Face(7).Icon == "last", "per-chat copy last");
        session.Press(7, () => {});
        await Until(() => session.Face(7).Label == "Copied", "green feedback");
        Assert(session.Face(0).Label == "Back", "details back key");
        session.Press(0, () => {});
        Assert(session.Face(0).Icon == "person", "back to Home");
        const int firstPhoto = 3 * Keypad.PageSize + 1;
        Assert(session.Face(firstPhoto).Image != null, "Quick grab thumbnail");
        await host.StandardInput.WriteLineAsync("deny media");
        await Until(() => session.Face(firstPhoto).Icon == "lock" && session.Face(0).Icon == "person",
            "revoking media clears photos and leaves chats available");
        Assert(session.Face(firstPhoto).Image == null && session.Face(8).Icon == "lock", "no cached image or Copy last");
        await host.StandardInput.WriteLineAsync("allow media");
        await Until(() => session.Face(firstPhoto).Image != null, "new photo handles after restoring media");
        await host.StandardInput.WriteLineAsync("deny chats");
        await Until(() => session.Face(0).Icon == "lock" && session.Face(firstPhoto).Image != null,
            "revoking chats clears contacts independently");
        host.StandardInput.Close();
        await Until(() => session.Face(4).Label == "Offline" && session.Face(firstPhoto).Image == null, "disconnect clears pictures");
    }
    finally { session.Stop(); await session.Completion.WaitAsync(TimeSpan.FromSeconds(4)); }
    Console.WriteLine("Passed Dart Connect interoperability, media, composition, actions, token reuse, revocation and disconnect.");
}
finally
{
    host.StandardInput.Close();
    if (!host.WaitForExit(4000)) host.Kill(entireProcessTree: true);
    dir.Delete(recursive: true);
}
