namespace Loupedeck.MXIsolinkPlugin;

// Opens a reviewable My devices draft. The plugin never handles the files.
public sealed class AddFile : PluginDynamicCommand
{
    private static readonly Tile Default = Keypad.DeviceDrop.Face;
    private volatile Tile face = Default;
    private readonly CancellationTokenSource lifetime = new();
    private int busy;

    public AddFile() : base("Add file", "Open a My devices draft", "Isolink") { }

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
            Show(new("add", "Opening"));
            await using var client = new ConnectClient();
            await client.OpenAsync(stop);
            var action = Keypad.DeviceDrop;
            if (!client.Grants.Contains("compose")) Show(Keypad.Locked.Face);
            else if ((await client.CallAsync(action.Method, action.Args!, stop)).GetBoolean())
                Show(new("check", "Opened"));
            else Show(new("error", "Try again"));
        }
        catch (ConnectException) { Show(Keypad.Locked.Face); }
        catch (Exception) { Show(new("error", "Offline")); }
        finally
        {
            await Task.Delay(1400);
            Show(Default);
            Interlocked.Exchange(ref busy, 0);
        }
    }
}
