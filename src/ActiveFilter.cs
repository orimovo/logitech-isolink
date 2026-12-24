namespace Loupedeck.MXIsolinkPlugin;

// All active pages observe the same desktop timeline. An assigned key
// alone never connects. A press can keep its existing connection while
// the timeline is open, so a mouse or another page can move the check.
internal static class ActiveFilter
{
    private static readonly object Gate = new();
    private static readonly HashSet<ConnectClient> Sources = [];
    private static ConnectClient? watching;
    private static TaskCompletionSource? done;
    private static volatile string? current;

    public static string? Current => current;
    public static event Action? Changed;

    public static void Publish(ConnectClient client, string? filter)
    {
        lock (Gate)
        {
            if (!client.Grants.Contains("chats")) return;
            Sources.Add(client);
            if (filter == null) done?.TrySetResult();
            if (current == filter) return;
            current = filter;
        }
        Changed?.Invoke();
    }

    public static void Forget(ConnectClient client)
    {
        lock (Gate)
        {
            if (client == watching) done?.TrySetResult();
            if (!Sources.Remove(client) || Sources.Count > 0 || current == null) return;
            current = null;
        }
        Changed?.Invoke();
    }

    public static async Task WatchAsync(ConnectClient client, CancellationToken stop)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Gate)
        {
            if (current == null || !Sources.Contains(client)) return;
            done?.TrySetResult();
            watching = client;
            done = ended;
        }
        try { await ended.Task.WaitAsync(TimeSpan.FromMinutes(5), stop); }
        catch (TimeoutException) { }
        catch (OperationCanceledException) { }
        finally
        {
            lock (Gate)
                if (watching == client) { watching = null; done = null; }
        }
    }
}
