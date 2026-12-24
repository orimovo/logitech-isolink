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

public sealed class Isolink : IsolinkFolder
{
    public Isolink() : base(Page.Home, "Isolink", "folder") { }
}

public sealed class Recent : IsolinkFolder
{
    public Recent() : base(Page.Recent, "Recent", "people") { }
}

public sealed class MyDevices : IsolinkFolder
{
    public MyDevices() : base(Page.Devices, "My devices", "devices") { }
}

public sealed class QuickGrab : IsolinkFolder
{
    public QuickGrab() : base(Page.Grab, "Quick grab", "grab") { }
}

// A folder, so the next press can choose a destination. DeviceClipboard
// remains available for existing one-key My devices review assignments.
public sealed class PasteClipboard : IsolinkFolder
{
    public PasteClipboard() : base(Page.Clipboard, "Clipboard", "paste") { }
}

public sealed class QuickCapture : IsolinkFolder
{
    public QuickCapture() : base(Page.QuickCapture, "Capture", "snip") { }
}

public abstract class IsolinkFolder : PluginDynamicFolder
{
    private readonly int first;
    private readonly Page? draftFolder;
    private readonly string[] keys;
    private readonly Tile cover;
    private Session? active;
    private readonly HashSet<int> held = [];

    private protected IsolinkFolder(Page page, string title, string icon)
    {
        draftFolder = page is Page.Clipboard or Page.QuickCapture ? page : null;
        first = draftFolder != null ? 0 : (int)page * Keypad.PageSize;
        int count = (page == Page.Home ? Keypad.PageCount : 1) * Keypad.PageSize;
        keys = Enumerable.Range(first, count).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
        cover = new(icon, title);
        DisplayName = title;
        GroupName = "Isolink";
        // Older services read the legacy property before asking for a device.
#pragma warning disable CS0618
        Navigation = PluginDynamicFolderNavigation.EncoderArea;
#pragma warning restore CS0618
    }

    // The full folder offers four pages. Direct shortcuts open one page.
    public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType device)
        => PluginDynamicFolderNavigation.EncoderArea;

    public override IEnumerable<string> GetButtonPressActionNames(DeviceType device)
        => keys.Select(key => CreateCommandName(key));

    public override bool Activate()
    {
        lock (held) held.Clear();
        var session = new Session(new ConnectClient(), RefreshKeys, CloseFolder, Capture, draftFolder);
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
            foreach (var key in keys) CommandImageChanged(key);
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

    private bool Parse(string name, out int key)
        => int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out key) &&
            key >= first && key < first + keys.Length;

    public override BitmapImage GetButtonImage(PluginImageSize size) => KeyArt.Draw(cover, size);

    public override BitmapImage GetCommandImage(string parameter, PluginImageSize size)
    {
        var session = Volatile.Read(ref active);
        var face = session != null && Parse(parameter, out int key) ? session.Face(key) : Keypad.Blank.Face;
        return KeyArt.Draw(face, size);
    }

    // Standalone Home shortcut. Contact and My devices captures go through
    // compose.open instead, so they start a reviewable Isolink draft.
    internal static void Capture()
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
