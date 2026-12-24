using System.Globalization;

namespace Loupedeck.MXIsolinkPlugin;

// Native profile pages are editable in Options+ and navigated with the
// hardware arrows. All three live pages share one set of session handles.
public sealed class RecommendedKey : PluginDynamicCommand
{
    private const int First = (int)Page.Recent * Keypad.PageSize;
    private const int End = Keypad.PageCount * Keypad.PageSize;
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(5);
    private readonly object gate = new();
    private readonly HashSet<int> held = [];
    private Session? active;
    private Timer? timeout;
    private volatile bool unloaded;
    private long lastPress;

    public RecommendedKey() : base("Isolink page", "One live key in the recommended Isolink profile", "Isolink")
    {
        for (int key = First; key < End; key++)
        {
            var title = Title(key);
            AddParameter(Parameter(key), $"{title} {key % Keypad.PageSize + 1}", $"Isolink / {title}");
        }
    }

    private static string Title(int key) => (Page)(key / Keypad.PageSize) switch
    {
        Page.Recent => "Recent",
        Page.Devices => "My devices",
        Page.Grab => "Quick grab",
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    };

    private static string Parameter(int key) => key.ToString(CultureInfo.InvariantCulture);

    private static bool Parse(string parameter, out int key) =>
        int.TryParse(parameter, NumberStyles.None, CultureInfo.InvariantCulture, out key) &&
        key >= First && key < End && parameter == Parameter(key);

    // Merely previewing or importing the profile must never prompt for access
    // or put personal photos on display. The first press starts the session.
    protected override BitmapImage GetCommandImage(string parameter, PluginImageSize size)
    {
        if (!Parse(parameter, out int key)) return KeyArt.Draw(Keypad.Blank.Face, size);
        Session? session;
        lock (gate) session = active;
        var face = session?.Face(key) ?? IdleFace(key);
        return KeyArt.Draw(face, size);
    }

    private static Tile IdleFace(int key) => (key % Keypad.PageSize) switch
    {
        0 => Keypad.BackFace,
        1 => new Tile((Page)(key / Keypad.PageSize) switch
        {
            Page.Recent => "people",
            Page.Devices => "devices",
            _ => "grab"
        }, Title(key)),
        4 => new Tile("app", "Connect"),
        _ => Keypad.Blank.Face
    };

    protected override bool ProcessButtonEvent2(string parameter, DeviceButtonEvent2 button)
    {
        if (!Parse(parameter, out int key)) return false;
        lock (gate)
        {
            if (button.EventType == DeviceButtonEventType.Release) held.Remove(key);
            if (button.EventType != DeviceButtonEventType.Press || !held.Add(key)) return true;
        }
        RunCommand(parameter);
        return true;
    }

    protected override void RunCommand(string parameter)
    {
        if (!Parse(parameter, out int key)) return;
        Session? session;
        lock (gate)
        {
            if (unloaded) return;
            session = active;
            lastPress = Environment.TickCount64;
        }
        if (session == null && key % Keypad.PageSize == 0) ReturnHome();
        else if (session == null) Start(null);
        else session.Press(key, () => Start(session));
    }

    private void ReturnHome()
    {
        Hide();
        Plugin.ExecuteGenericAction(GenericActionNames.FirstTouchPage, string.Empty, 0);
    }

    private void StepPage(bool forward) =>
        Plugin.ExecuteGenericAction(forward ? GenericActionNames.NextTouchPage : GenericActionNames.PreviousTouchPage, string.Empty, 0);

    private void Start(Session? previous)
    {
        lock (gate)
        {
            if (unloaded || active != previous) return;
            timeout?.Dispose();
            active = new Session(new ConnectClient(), Redraw, ReturnHome, IsolinkFolder.Capture, stepPage: StepPage);
            timeout = new Timer(_ => Hide(ifIdle: true), null, Idle, Timeout.InfiniteTimeSpan);
            active.Start();
        }
        previous?.Stop();
        Redraw();
    }

    private void Hide(bool ifIdle = false)
    {
        Session? session;
        lock (gate)
        {
            // An old timer can fire after a newer press. Never close a
            // fresh session while the user is selecting a destination.
            if (ifIdle)
            {
                var remaining = Idle - TimeSpan.FromMilliseconds(Environment.TickCount64 - lastPress);
                if (remaining > TimeSpan.Zero)
                {
                    timeout?.Change(remaining, Timeout.InfiniteTimeSpan);
                    return;
                }
            }
            session = active;
            timeout?.Dispose();
            timeout = null;
            active = null;
        }
        session?.Stop();
    }

    private void Redraw()
    {
        if (!IsInitialized || unloaded) return;
        try
        {
            for (int key = First; key < End; key++) ActionImageChanged(Parameter(key));
        }
        catch (ObjectDisposedException) { }
    }

    protected override bool OnUnload()
    {
        lock (gate)
        {
            unloaded = true;
            held.Clear();
        }
        Hide();
        return true;
    }
}

// Keep the standalone Back action for custom assignments. The recommended
// application profile has no parent on Home, so it uses the folder there.
public sealed class Back : PluginDynamicCommand
{
    public Back() : base("Back", "Return to the general keypad", "Isolink") { }

    protected override BitmapImage GetCommandImage(string parameter, PluginImageSize size) =>
        KeyArt.Draw(Keypad.BackFace, size);

    protected override void RunCommand(string parameter) =>
        Plugin.ExecuteGenericAction(GenericActionNames.ActivateSystem, string.Empty, 0);
}
