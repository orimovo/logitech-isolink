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
    }

    protected override BitmapImage GetCommandImage(string parameter, PluginImageSize size)
        => KeyArt.Draw(face, size);

    protected override void RunCommand(string parameter)
    {
        if (Interlocked.Exchange(ref busy, 1) == 0) _ = Task.Run(OpenAsync);
    }

    protected override bool OnUnload()
    {
        lifetime.Cancel();
        return true;
    }

    private async Task OpenAsync()
    {
        var stop = lifetime.Token;
        void Show(Tile tile)
        {
            if (stop.IsCancellationRequested) return;
            face = tile;
            try { ActionImageChanged(); }
            catch (ObjectDisposedException) { }
        }
        try
        {
            Show(new(action.Face.Icon, "Opening"));
            await using var client = new ConnectClient();
            await client.OpenAsync(stop);
            if (!Keypad.CanOpenDeviceAction(action, client.Grants)) Show(Keypad.Locked.Face);
            else if ((await client.CallAsync(action.Method, action.Args!, stop)).GetBoolean())
                Show(new("check", "Opened"));
            else Show(new("error", "Try again"));
        }
        catch (ConnectException) { Show(Keypad.Locked.Face); }
        catch (Exception) { Show(new("error", "Offline")); }
        finally
        {
            await Task.Delay(1400);
            Show(action.Face);
            Interlocked.Exchange(ref busy, 0);
        }
    }
}
