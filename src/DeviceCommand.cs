namespace Loupedeck.MXIsolinkPlugin;

public sealed class AddFile : DeviceCommand
{
    public AddFile() : base(Keypad.DeviceDrop, "Open a My devices draft") { }
}

public sealed class DeviceClipboard : DeviceCommand
{
    public DeviceClipboard() : base(Keypad.DevicePaste, "Preview the clipboard in a My devices draft") { }
}

public sealed class MyFiles : DeviceCommand
{
    public MyFiles() : base(Keypad.DeviceFiles, "Show files in My devices") { }
}

public sealed class MyPhotos : DeviceCommand
{
    public MyPhotos() : base(Keypad.DevicePhotos, "Show photos in My devices") { }
}

// No connection until the key is pressed. Isolink handles file selection,
// clipboard contents and confirmation inside its own review window.
public abstract class DeviceCommand : PluginDynamicCommand
{
    private readonly Button action;
    private volatile Tile face;
    private readonly CancellationTokenSource lifetime = new();
    private int busy;

    private protected DeviceCommand(Button action, string description)
        : base(action.Face.Label, description, "Isolink")
    {
        this.action = action;
        face = action.Face;
        if (action.Args is DeviceQuery) ActiveFilter.Changed += Redraw;
    }

    private void Redraw()
    {
        if (!IsInitialized || lifetime.IsCancellationRequested) return;
        try { ActionImageChanged(); }
        catch (ObjectDisposedException) { }
    }

    protected override BitmapImage GetCommandImage(string parameter, PluginImageSize size)
    {
        var current = face;
        if (current == action.Face && action.Args is DeviceQuery query && query.filter == ActiveFilter.Current)
            current = current with {Selected = true};
        return KeyArt.Draw(current, size);
    }

    protected override void RunCommand(string parameter)
    {
        if (Interlocked.Exchange(ref busy, 1) == 0) _ = Task.Run(OpenAsync);
    }

    protected override bool OnUnload()
    {
        ActiveFilter.Changed -= Redraw;
        lifetime.Cancel();
        return true;
    }

    private async Task OpenAsync()
    {
        var stop = lifetime.Token;
        bool watching = false;
        void Show(Tile tile)
        {
            if (stop.IsCancellationRequested) return;
            face = tile;
            Redraw();
        }
        try
        {
            Show(new(action.Face.Icon, "Opening"));
            await using var client = new ConnectClient();
            await client.OpenAsync(stop);
            if (!Keypad.CanOpenDeviceAction(action, client.Grants)) Show(Keypad.Locked.Face);
            else if (!(await client.CallAsync(action.Method, action.Args!, stop)).GetBoolean())
                Show(new("error", "Try again"));
            else if (action.Args is DeviceQuery)
            {
                try
                {
                    await client.CallAsync("chats.activeFilter", new {}, stop);
                    Show(action.Face);
                    watching = true;
                    Interlocked.Exchange(ref busy, 0);
                    await ActiveFilter.WatchAsync(client, stop);
                }
                catch (ConnectException e) when (e.Code == "unsupported") { Show(new("check", "Opened")); }
            }
            else Show(new("check", "Opened"));
        }
        catch (ConnectException) { Show(Keypad.Locked.Face); }
        catch (Exception) { Show(new("error", "Offline")); }
        finally
        {
            if (!watching)
            {
                await Task.Delay(1400);
                Show(action.Face);
                Interlocked.Exchange(ref busy, 0);
            }
        }
    }
}
