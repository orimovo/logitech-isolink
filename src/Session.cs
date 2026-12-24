using System.Threading.Channels;

namespace Loupedeck.MXIsolinkPlugin;

// Serialize network work off the Logi callback thread. On revocation the
// reader clears all faces immediately, invalidating outstanding UI work.
internal sealed class Session(ConnectClient client, Action redraw, Action exit, Action capture, Page? draftFolder = null,
    Action<bool>? stepPage = null)
{
    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<bool> refresh = Channel.CreateBounded<bool>(1);
    private readonly View[] views = Enumerable.Range(0, Keypad.PageCount).Select(Keypad.Root).ToArray();
    private readonly Dictionary<int, (Button Button, Tile Face, long Until)> receipts = [];
    private readonly Button?[] painted = new Button?[Keypad.DraftStart + (draftFolder == null ? 0 : Keypad.PageSize)];
    private Snapshot? data;
    private Library library = new(client);
    private int generation;
    private int offset;
    private bool busy;
    private Task opening = Task.CompletedTask;
    private string status = "Connecting";
    private Task? worker;
    private ClipboardMenu? menu;
    private int menuPage;
    private string? lastClosed;
    private Button Begin => draftFolder == Page.QuickCapture ? ClipboardMenu.Capture : ClipboardMenu.Begin;
    private Button Manual => draftFolder == Page.QuickCapture ? Keypad.DeviceCapture : Keypad.DevicePaste;

    public void Start() => worker = Task.Run(RunAsync);

    public void Stop()
    {
        lifetime.Cancel();
        Reset("Offline");
    }

    internal Task Completion => worker ?? Task.CompletedTask;

    private void Reset(string message)
    {
        lock (gate)
        {
            generation++;
            offset = 0;
            opening = Task.CompletedTask;
            busy = false;
            library = new(client);
            menu = null;
            data = null;
            Array.Clear(painted);
            receipts.Clear();
            status = message;
            for (int i = 0; i < views.Length; i++) views[i] = Keypad.Root(i);
        }
        redraw();
    }

    // The desktop may cancel, confirm or time out a draft between presses.
    private void ClipboardClosed(string draft)
    {
        lock (gate)
        {
            lastClosed = draft;
            if (menu?.Draft != draft) return;
            SetMenu(null);
        }
        redraw();
    }

    private void SetMenu(ClipboardMenu? next, int page = 0)
    {
        if (menu != null) Array.Clear(painted, menuPage * Keypad.PageSize, Keypad.PageSize);
        if (next != null) Array.Clear(painted, page * Keypad.PageSize, Keypad.PageSize);
        menuPage = page;
        menu = next;
        receipts.Clear();
    }

    private void Changed(string name)
    {
        if (name == "closed") { Reset("Offline"); refresh.Writer.TryWrite(true); }
        else
        {
            if (name == "capabilities.changed") Reset("Updating");
            refresh.Writer.TryWrite(true);
        }
    }

    private async Task RunAsync()
    {
        var stop = lifetime.Token;
        try
        {
            await client.OpenAsync(stop);
            client.Changed += Changed;
            client.ClipboardClosed += ClipboardClosed;
            bool autoPaste = draftFolder != null;
            refresh.Writer.TryWrite(true);
            while (!stop.IsCancellationRequested)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
                wait.CancelAfter(TimeSpan.FromSeconds(30)); // Update photo ages and expired mutes.
                try { await refresh.Reader.ReadAsync(wait.Token); }
                catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
                stop.ThrowIfCancellationRequested();
                int version;
                string[] selected;
                Library source;
                lock (gate)
                {
                    if (status == "Offline") break;
                    version = generation;
                    selected = views.Select(v => v.Chat).OfType<string>().Distinct().ToArray();
                    source = library;
                }
                try
                {
                    // Start a requested paste or capture without waiting for
                    // the other pages' thumbnails. ExecuteAsync queues a refresh.
                    var snapshot = autoPaste && client.Grants.Contains("compose")
                        ? new Snapshot(client.Grants, [], [], new Dictionary<string, Photo?>())
                        : await source.ReadAsync(selected, stop);
                    bool startPaste = false;
                    lock (gate)
                    {
                        if (generation != version || stop.IsCancellationRequested || !ReferenceEquals(snapshot.Grants, client.Grants)) continue;
                        if (!snapshot.Grants.Overlaps(["chats", "media", "compose"]))
                        {
                            status = "Access";
                            data = null;
                        }
                        else data = snapshot;
                        if (autoPaste && snapshot.Grants.Contains("compose")) startPaste = busy = true;
                        autoPaste = false;
                    }
                    if (startPaste)
                    {
                        var action = ClipboardMenu.Allowed(snapshot.Grants) ? Begin : Manual;
                        await ExecuteAsync(action, Keypad.DraftStart + 4, version);
                    }
                    redraw();
                }
                catch (ConnectException e) when (e.Code == "not_allowed")
                {
                    // The desktop may be locked or have just changed accounts.
                    lock (gate) { if (generation != version) continue; }
                    Reset("Access");
                }
            }
        }
        catch (ConnectException e) when (e.Code is "denied" or "turned_off" or "consent_required")
        {
            Reset("Access");
        }
        catch (Exception) { Reset("Offline"); }
        finally
        {
            client.Changed -= Changed;
            client.ClipboardClosed -= ClipboardClosed;
            await client.DisposeAsync();
        }
    }

    private Button Current(int key)
    {
        var index = key % Keypad.PageSize;
        if (data == null) return Keypad.Status(index, status);
        if (menu != null && key / Keypad.PageSize == menuPage) return menu.At(index);
        if (key >= Keypad.DraftStart)
        {
            return index switch
            {
                0 => Keypad.Leave,
                4 when busy => new(new("clip", "Opening")),
                4 when ClipboardMenu.Allowed(data.Grants) => Begin,
                4 when data.Grants.Contains("compose") => Manual,
                4 => Keypad.Locked,
                7 when ClipboardMenu.Allowed(data.Grants) => Manual with {Face = new("devices", "Save draft")},
                _ => Keypad.Blank
            };
        }
        return Keypad.At(views[key / Keypad.PageSize], index, data, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    // Folder commands are fixed in groups of nine. Align their order with
    // the destination of a shortcut, so Next never repeats that page.
    // The draft page stays put. Native profile pages use the actual arrows.
    private int LogicalKey(int key) => key >= Keypad.DraftStart ? key : (key + offset) % Keypad.DraftStart;

    private bool? Navigate(int page, View next)
    {
        int target = (int)next.Page < Keypad.PageCount ? (int)next.Page : page;
        bool? step = null;
        if (target != page)
        {
            if (views[page].Parent == next) views[page] = Keypad.Root(page);
            if (stepPage != null)
                step = target > page; // My devices and Quick grab are adjacent.
            else
                offset = (offset + (target - page) * Keypad.PageSize + Keypad.DraftStart) % Keypad.DraftStart;
            Array.Clear(painted);
        }
        else Array.Clear(painted, page * Keypad.PageSize, Keypad.PageSize);
        views[target] = next;
        receipts.Clear();
        refresh.Writer.TryWrite(true);
        return step;
    }

    public Tile Face(int key)
    {
        lock (gate)
        {
            key = LogicalKey(key);
            var button = Current(key);
            painted[key] = button;
            if (receipts.TryGetValue(key, out var receipt) && receipt.Until > Environment.TickCount64
                && receipt.Button == button)
            {
                painted[key] = null;
                return receipt.Face;
            }
            return button.Face;
        }
    }

    public void Press(int key, Action retry)
    {
        Button button;
        bool? step = null;
        lock (gate)
        {
            key = LogicalKey(key);
            if (lifetime.IsCancellationRequested || busy) return;
            // Reject a press between a reorder and the matching redraw.
            // Never substitute a newer recipient or photo for the visible one.
            if (painted[key] is not Button shown || !shown.SameTarget(Current(key))) return;
            button = shown;
            if (!opening.IsCompleted && button.Method == "chats.open") return;
            if (button.Next != null) step = Navigate(key / Keypad.PageSize, button.Next);
            if (button.Method is not ("" or "retry" or "leave"))
            {
                // A filter press can arrive as the timeline is opening.
                // Keep the selected filter and apply it after the open.
                int version = generation;
                var previous = opening;
                var action = Task.Run(async () =>
                {
                    await previous;
                    await ExecuteAsync(button, key, version);
                });
                if (button.Next != null) opening = action;
                else busy = true;
            }
        }
        if (step.HasValue) stepPage!(step.Value);
        if (button.Next != null) redraw();
        switch (button.Method)
        {
            case "": return;
            case "leave": exit(); return;
            case "retry": retry(); return;
        }
    }

    private async Task BeginPasteAsync(PasteSource source, byte[]? image, int page, int version)
    {
        var stop = lifetime.Token;
        Snapshot snapshot;
        lock (gate)
        {
            if (generation != version || data == null || !ClipboardMenu.Allowed(data.Grants)) return;
            SetMenu(null);
            snapshot = data;
        }
        var result = await client.CallAsync("clipboardSend.begin", source, stop);
        var draft = result.GetProperty("draft").GetString()!;
        try
        {
            var next = await ClipboardMenu.ReadAsync(client, result, snapshot, image, source.source == "capture", stop);
            if (source.chat != null)
            {
                var step = next.Plan(new PasteAction(next, "chat", source.chat));
                if (!(await client.CallAsync(step.Method!, step.Args!, stop)).GetBoolean()) throw new InvalidDataException();
                next = step.Next!;
            }
            lock (gate)
            {
                if (generation != version || stop.IsCancellationRequested || lastClosed == draft) return;
                SetMenu(next, page);
            }
        }
        catch
        {
            await CancelAsync(draft);
            throw;
        }
    }

    private async Task CancelAsync(string draft)
    {
        try { await client.CallAsync("clipboardSend.cancel", new {draft}, lifetime.Token); }
        catch (Exception) { /* The draft may already have closed or expired. */ }
    }

    private async Task<bool> PasteAsync(PasteAction action, int page)
    {
        var step = action.Source.Plan(action);
        bool ok = false, restored = false;
        try
        {
            ok = step.Method == null || (await client.CallAsync(step.Method, step.Args!, lifetime.Token)).GetBoolean();
            // Cancelling a new rectangle or pasting an empty clipboard
            // leaves the same recipient and original draft open on desktop.
            restored = !ok && action.Key is "paste" or "retake";
            return ok;
        }
        finally
        {
            // A failed selection must disarm the old Send, even if its key
            // was already painted. Closing the folder also closes its session.
            lock (gate)
                if (ReferenceEquals(menu, action.Source) && !restored) SetMenu(ok ? step.Next : null, page);
            if (!ok && !restored && step.Method is not ("clipboardSend.send" or "clipboardSend.cancel")) await CancelAsync(action.Source.Draft);
        }
    }

    private async Task ExecuteAsync(Button button, int key, int version)
    {
        bool ok = false;
        int page = key / Keypad.PageSize;
        var stop = lifetime.Token;
        try
        {
            lock (gate) { if (generation != version || stop.IsCancellationRequested) return; }
            if (button.Args is PasteAction paste) ok = await PasteAsync(paste, page);
            else if (button.Args is PasteSource source)
            {
                await BeginPasteAsync(source, null, page, version);
                ok = true;
            }
            else if (button.Method == "capture") { capture(); ok = true; }
            else
            {
                ok = (await client.CallAsync(button.Method, button.Args ?? new {}, stop)).GetBoolean();
                if (ok && button.Args is PhotoQuery photo && ClipboardMenu.Allowed(client.Grants))
                    await BeginPasteAsync(new PasteSource(photo: photo.id), button.Face.Image, page, version);
            }
        }
        catch (Exception) { /* The key shows the failure without logging personal data. */ }
        finally
        {
            lock (gate)
                if (generation == version && button.Next == null) busy = false;
        }

        bool feedback;
        lock (gate)
        {
            if (generation != version || stop.IsCancellationRequested ||
                (button.Next != null && views[page] != button.Next)) return;
            // A failed toggle keeps the contact controls available.
            if (ok && button.Collapse && views[page].Parent is { } parent)
            {
                views[page] = parent;
                Array.Clear(painted, page * Keypad.PageSize, Keypad.PageSize);
                receipts.Clear();
            }
            bool copied = button.Method == "media.copy" && menu == null;
            bool sent = button.Args is PasteAction { Key: "send" };
            feedback = !ok || copied || sent || button.Method == "compose.open";
            if (feedback)
            {
                // For a failed open the contact controls are already visible.
                int slot = button.Next != null ? page * Keypad.PageSize + 3 : key;
                if (button.Args is PasteAction) slot = page * Keypad.PageSize + 4;
                var face = ok ? new Tile("check", sent ? "Sent" : copied ? "Copied" : "Opened")
                    : new Tile("error", button.Args is PasteSource ? "No draft" : "Try again");
                receipts[slot] = (Current(slot), face, Environment.TickCount64 + 1400);
            }
        }
        refresh.Writer.TryWrite(true);
        if (feedback || button.Collapse || button.Args is PasteAction or PasteSource or PhotoQuery) redraw();
        if (feedback)
        {
            await Task.Delay(1450);
            if (!stop.IsCancellationRequested) redraw();
        }
    }
}
