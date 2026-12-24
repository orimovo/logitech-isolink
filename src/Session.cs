using System.Threading.Channels;

namespace Loupedeck.MXIsolinkPlugin;

// Serialize network work off the Logi callback thread. On revocation the
// reader clears all faces immediately, invalidating outstanding UI work.
internal sealed class Session(ConnectClient client, Action redraw, Action exit, Action capture)
{
    private readonly object gate = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<bool> refresh = Channel.CreateBounded<bool>(1);
    private readonly View[] views = Enumerable.Range(0, Keypad.PageCount).Select(Keypad.Root).ToArray();
    private readonly Dictionary<int, (Button Button, Tile Face, long Until)> receipts = [];
    private readonly Button?[] painted = new Button?[Keypad.PageCount * Keypad.PageSize];
    private Snapshot? data;
    private Library library = new(client);
    private int generation;
    private bool busy;
    private Task opening = Task.CompletedTask;
    private string status = "Connecting";
    private Task? worker;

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
            opening = Task.CompletedTask;
            busy = false;
            library = new(client);
            data = null;
            Array.Clear(painted);
            receipts.Clear();
            status = message;
            for (int i = 0; i < views.Length; i++) views[i] = Keypad.Root(i);
        }
        redraw();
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
                    var snapshot = await source.ReadAsync(selected, stop);
                    lock (gate)
                    {
                        if (generation != version || stop.IsCancellationRequested || !ReferenceEquals(snapshot.Grants, client.Grants)) continue;
                        if (!snapshot.Grants.Overlaps(["chats", "media", "compose"]))
                        {
                            status = "Access";
                            data = null;
                        }
                        else data = snapshot;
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
            await client.DisposeAsync();
        }
    }

    private Button Current(int key)
    {
        var index = key % Keypad.PageSize;
        return data == null ? Keypad.Status(index, status)
            : Keypad.At(views[key / Keypad.PageSize], index, data, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public Tile Face(int key)
    {
        lock (gate)
        {
            var button = Current(key);
            painted[key] = button;
            if (receipts.TryGetValue(key, out var receipt) && receipt.Until > Environment.TickCount64
                && receipt.Button == button) return receipt.Face;
            return button.Face;
        }
    }

    public void Press(int key, Action retry)
    {
        Button button;
        lock (gate)
        {
            if (lifetime.IsCancellationRequested || busy) return;
            // Reject a press between a reorder and the matching redraw.
            // Never substitute a newer recipient or photo for the visible one.
            if (painted[key] is not Button shown || !shown.SameTarget(Current(key))) return;
            button = shown;
            if (!opening.IsCompleted && button.Method == "chats.open") return;
            if (button.Next != null)
            {
                views[key / Keypad.PageSize] = button.Next;
                Array.Clear(painted, key - key % Keypad.PageSize, Keypad.PageSize);
                receipts.Clear();
                refresh.Writer.TryWrite(true);
            }
            if (button.Method is not ("" or "retry" or "exit"))
            {
                // A tap on Add file can arrive while the contact popup is
                // still starting. Keep the tapped destination and wait for it.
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
        if (button.Next != null) redraw();
        switch (button.Method)
        {
            case "": return;
            case "exit": exit(); return;
            case "retry": retry(); return;
        }
    }

    private async Task ExecuteAsync(Button button, int key, int version)
    {
        bool ok = false;
        var stop = lifetime.Token;
        try
        {
            lock (gate) { if (generation != version || stop.IsCancellationRequested) return; }
            if (button.Method == "capture") { capture(); ok = true; }
            else ok = (await client.CallAsync(button.Method, button.Args ?? new {}, stop)).GetBoolean();
        }
        catch (Exception) { /* The key shows the failure without logging personal data. */ }
        finally
        {
            lock (gate)
                if (generation == version && button.Next == null) busy = false;
        }

        bool feedback = !ok || button.Method is "media.copy" or "compose.open";
        lock (gate)
        {
            if (generation != version || stop.IsCancellationRequested ||
                (button.Next != null && views[key / Keypad.PageSize] != button.Next)) return;
            if (feedback)
            {
                // For a failed open the contact controls are already visible.
                int slot = button.Next != null ? key - (key % Keypad.PageSize) + 3 : key;
                var face = ok ? new Tile("check", button.Method == "media.copy" ? "Copied" : "Opened")
                    : new Tile("error", "Try again");
                receipts[slot] = (button.Next == null ? button : Current(slot), face, Environment.TickCount64 + 1400);
            }
        }
        refresh.Writer.TryWrite(true);
        if (feedback)
        {
            redraw();
            await Task.Delay(1450);
            if (!stop.IsCancellationRequested) redraw();
        }
    }
}
