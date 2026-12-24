using System.Collections.Frozen;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Loupedeck.MXIsolinkPlugin;

internal sealed class ConnectException(string code) : IOException("Isolink Connect: " + code)
{
    public string Code { get; } = code;
}

/// One Connect session. The server executes requests in order, but can send
/// change notifications at any point, including while the keypad is idle.
internal sealed class ConnectClient(int port = 47231, string? tokenPath = null) : IAsyncDisposable
{
    // Sent once per connection. Older hosts ignore this optional field.
    private static readonly Lazy<JsonElement?> Layout = new(() =>
    {
        using var resource = typeof(ConnectClient).Assembly.GetManifestResourceStream(
            "Loupedeck.MXIsolinkPlugin.shortcut-components.json");
        if (resource == null) return null;
        using var document = JsonDocument.Parse(resource);
        return document.RootElement.Clone();
    });

    private const int MaxFrame = 256 * 1024;
    private static readonly string[] Requested = ["chats", "chatActions", "compose", "media", "presence", "clipboardSend"];
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private readonly TokenStore tokens = new(tokenPath);
    private readonly TcpClient socket = new(AddressFamily.InterNetwork) { NoDelay = true };
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile FrozenSet<string> grants = FrozenSet<string>.Empty;
    private volatile Pending? pending;
    private Task? reader;
    private int nextId;
    private volatile bool opened;

    private sealed record Pending(int Id, string Method, TaskCompletionSource<JsonElement> Reply);

    public IReadOnlySet<string> Grants => grants;
    public event Action<string>? Changed;
    public event Action<string>? ClipboardClosed;

    public async Task OpenAsync(CancellationToken cancellation)
    {
        if (reader != null) throw new InvalidOperationException("A client holds a single Connect session");
        try
        {
            using var dial = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            dial.CancelAfter(TimeSpan.FromSeconds(4));
            await socket.ConnectAsync(IPAddress.Loopback, port, dial.Token).ConfigureAwait(false);
            var token = tokens.Read();
            reader = ReadFramesAsync(socket.GetStream());
            var result = await RequestAsync("hello", new
            {
                protocol = 1,
                app = new { id = "com.orimovo.logitech.isolink", name = "Isolink Connect", publisher = "Orimovo" },
                token,
                shortcutUI = Layout.Value,
                capabilities = Requested
            }, TimeSpan.FromSeconds(90), cancellation).ConfigureAwait(false);
            if (result.TryGetProperty("token", out var fresh))
                tokens.Save(fresh.GetString() ?? throw new InvalidDataException());
            if (!opened) throw new ConnectException("not_connected");
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            await DisposeAsync().ConfigureAwait(false);
            throw new TimeoutException("Could not connect to Isolink");
        }
        catch
        {
            await DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public Task<JsonElement> CallAsync(string method, object args, CancellationToken cancellation)
    {
        if (!opened) throw new ConnectException("not_connected");
        // The person can take up to two minutes to select a region. Refresh
        // requests queued behind that picker must not tear down its session.
        bool capture = args is PasteSource { source: "capture" } or DraftAction { action: "retake" };
        return RequestAsync(method, args, TimeSpan.FromSeconds(capture ? 150 : 15), cancellation);
    }

    private async Task<JsonElement> RequestAsync(string method, object args, TimeSpan limit, CancellationToken cancellation)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        await gate.WaitAsync(cancellation).ConfigureAwait(false);
        deadline.CancelAfter(limit);
        try
        {
            int id = ++nextId;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new { id, m = method, p = args }, Json);
            if (bytes.Length > MaxFrame) throw new ConnectException("too_big");
            Array.Resize(ref bytes, bytes.Length + 1);
            bytes[^1] = (byte)'\n';
            var request = new Pending(id, method, new(TaskCreationOptions.RunContinuationsAsynchronously));
            pending = request;
            await socket.GetStream().WriteAsync(bytes, deadline.Token).ConfigureAwait(false);
            return await request.Reply.Task.WaitAsync(deadline.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            socket.Dispose();
            throw new TimeoutException("Isolink Connect timed out");
        }
        catch (Exception error) when (error is OperationCanceledException or SocketException ||
                                     error is IOException and not ConnectException)
        {
            // A cancelled write could leave an incomplete JSON frame.
            socket.Dispose();
            throw;
        }
        finally
        {
            pending = null;
            gate.Release();
        }
    }

    // Cap bytes before parsing. StreamReader.ReadLineAsync has no length limit.
    private async Task ReadFramesAsync(NetworkStream stream)
    {
        var buffer = new byte[MaxFrame + 1];
        int used = 0;
        try
        {
            while (used < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(used)).ConfigureAwait(false);
                if (read == 0) return;
                int start = 0;
                for (int i = used; i < used + read; i++)
                {
                    if (buffer[i] != '\n') continue;
                    using var frame = JsonDocument.Parse(buffer.AsMemory(start, i - start));
                    if (!Handle(frame.RootElement)) return;
                    start = i + 1;
                }
                used += read - start;
                if (start != 0) Buffer.BlockCopy(buffer, start, buffer, 0, used);
            }
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or
                                     JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // Never log a malformed payload, token, name or image.
        }
        finally
        {
            opened = false;
            grants = FrozenSet<string>.Empty;
            ActiveFilter.Forget(this);
            socket.Dispose();
            pending?.Reply.TrySetException(new ConnectException("not_connected"));
            Changed?.Invoke("closed");
        }
    }

    private static FrozenSet<string> ReadGrants(JsonElement payload) =>
        payload.GetProperty("capabilities").EnumerateArray().Select(c => c.GetString() ?? "")
            .Where(c => Requested.Contains(c)).ToFrozenSet(StringComparer.Ordinal);

    private bool Handle(JsonElement frame)
    {
        if (frame.TryGetProperty("ev", out var ev))
        {
            var name = ev.GetString();
            if (name == "closed") return false;
            if (name == "clipboardSend.closed" && frame.GetProperty("p").GetProperty("draft").GetString() is string draft)
                ClipboardClosed?.Invoke(draft);
            if (name == "capabilities.changed")
            {
                grants = ReadGrants(frame.GetProperty("p"));
                if (!grants.Contains("chats")) ActiveFilter.Forget(this);
            }
            if (name == "chats.filterChanged")
                ActiveFilter.Publish(this, frame.GetProperty("p").GetProperty("filter").GetString());
            if (name is "capabilities.changed" or "chats.changed" or "media.changed" or "presence.changed" or "chats.filterChanged")
                Changed?.Invoke(name);
            return true;
        }

        var request = pending;
        if (request == null || request.Id != frame.GetProperty("id").GetInt32()) return false;
        if (frame.TryGetProperty("e", out var error))
        {
            request.Reply.TrySetException(new ConnectException(error.GetProperty("code").GetString() ?? "failed"));
            return true;
        }

        var result = frame.GetProperty("r");
        if (request.Method == "chats.activeFilter") ActiveFilter.Publish(this, result.GetString());
        if (request.Id == 1)
        {
            if (result.GetProperty("protocol").GetInt32() != 1 || result.GetProperty("mode").GetString() != "host")
                return false;
            // Apply on the reader thread, before any following revocation.
            grants = ReadGrants(result);
            opened = true;
        }
        request.Reply.TrySetResult(result.Clone());
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        socket.Dispose();
        if (reader != null) await reader.ConfigureAwait(false);
    }
}
