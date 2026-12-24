using System.Diagnostics;
using System.Globalization;

namespace Loupedeck.MXIsolinkPlugin;

public sealed class MXIsolinkPlugin : Plugin
{
    public override bool HasNoApplication => true;
    public override bool UsesApplicationApiOnly => true;
    public override void Load() { }
    public override void Unload() { }
}

public sealed class MXIsolinkApplication : ClientApplication
{
    protected override string GetProcessName() => "";
    protected override string GetBundleName() => "";
    public override ClientApplicationStatus GetApplicationStatus() => ClientApplicationStatus.Unknown;
}

public sealed class Isolink : PluginDynamicFolder
{
    private const int Count = Keypad.PageCount * Keypad.PageSize;
    private static readonly string[] Keys = Enumerable.Range(0, Count)
        .Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
    private Session? active;
    private readonly HashSet<int> held = [];

    public Isolink()
    {
        DisplayName = "Isolink";
        GroupName = "Isolink";
        // Older services read the legacy property before asking for a device.
#pragma warning disable CS0618
        Navigation = PluginDynamicFolderNavigation.EncoderArea;
#pragma warning restore CS0618
    }

    // Give the service four complete pages. It owns both physical arrows.
    public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType device)
        => PluginDynamicFolderNavigation.EncoderArea;

    public override IEnumerable<string> GetButtonPressActionNames(DeviceType device)
        => Keys.Select(key => CreateCommandName(key));

    public override bool Activate()
    {
        lock (held) held.Clear();
        var session = new Session(new ConnectClient(), RefreshKeys, CloseFolder, Capture);
        Interlocked.Exchange(ref active, session)?.Stop();
        RefreshKeys();
        session.Start();
        return true;
    }

    public override bool Deactivate()
    {
        Interlocked.Exchange(ref active, null)?.Stop();
        return true;
    }

    public override bool Unload() => Deactivate();

    private void CloseFolder()
    {
        Deactivate();
        Close();
    }

    private void RefreshKeys()
    {
        try
        {
            foreach (var key in Keys) CommandImageChanged(key);
        }
        catch (ObjectDisposedException) { /* The service has unloaded the folder. */ }
    }

    // A single gesture can change the action under the same key.
    public override bool ProcessButtonEvent2(string parameter, DeviceButtonEvent2 button)
    {
        if (!Parse(parameter, out int index)) return false;
        lock (held)
        {
            if (button.EventType == DeviceButtonEventType.Release) held.Remove(index);
            if (button.EventType != DeviceButtonEventType.Press || !held.Add(index)) return true;
        }
        RunCommand(parameter);
        return true;
    }

    public override void RunCommand(string parameter)
    {
        if (Parse(parameter, out var index))
            Volatile.Read(ref active)?.Press(index, () => Activate());
    }

    private static bool Parse(string name, out int key)
        => int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out key) && key is >= 0 and < Count;

    public override BitmapImage GetButtonImage(PluginImageSize size) => KeyArt.Draw(new("app", "Isolink"), size);

    public override BitmapImage GetCommandImage(string parameter, PluginImageSize size)
    {
        var session = Volatile.Read(ref active);
        var face = session != null && Parse(parameter, out int key) ? session.Face(key) : Keypad.Blank.Face;
        return KeyArt.Draw(face, size);
    }

    // Standalone Home shortcut. Contact and My devices captures go through
    // compose.open instead, so they start a reviewable Isolink draft.
    private static void Capture()
    {
        if (OperatingSystem.IsMacOS())
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/sbin/screencapture", "-i -s -c -x")
                { UseShellExecute = false });
        }
        else if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo("ms-screenclip:") { UseShellExecute = true });
        }
        else throw new PlatformNotSupportedException();
    }
}
