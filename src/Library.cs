using System.Text.Json;

namespace Loupedeck.MXIsolinkPlugin;

// This cache belongs to one folder activation and one set of permissions.
// Reuse unchanged pictures; never write them to profiles or disk.
internal sealed class Library(ConnectClient client)
{
    private Dictionary<string, byte[]> pictures = [];
    private bool supportsFilters = true;

    public async Task<Snapshot> ReadAsync(string[] selected, CancellationToken stop)
    {
        var grants = client.Grants;
        Dictionary<string, byte[]> next = [];
        async Task<byte[]?> Image(string key, string method, object args)
        {
            if (next.TryGetValue(key, out var cached)) return cached;
            if (pictures.TryGetValue(key, out cached)) return next[key] = cached;
            try
            {
                var reply = await client.CallAsync(method, args, stop);
                var data = reply.GetProperty("data").GetBytesFromBase64();
                if (data.Length > 0) return next[key] = data;
            }
            catch (ConnectException ex) when (ex.Code is "failed" or "bad_request" or "unknown_chat")
            {
                // A photo may have been cleared since the list arrived.
            }
            return null;
        }

        async Task<Chat> Contact(JsonElement item)
        {
            string handle = item.GetProperty("chat").GetString()!;
            var avatar = item.TryGetProperty("avatar", out var version)
                ? await Image("avatar:" + version.GetString(), "chats.avatar", new {chat = handle}) : null;
            return new(handle, item.GetProperty("name").GetString()!, item.GetProperty("unread").GetInt32(),
                item.TryGetProperty("online", out var online) && online.GetBoolean(),
                item.GetProperty("pinned").GetBoolean(), item.GetProperty("muted").GetBoolean(), avatar,
                item.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.True,
                item.TryGetProperty("avatarStyled", out var styled) && styled.ValueKind == JsonValueKind.True,
                version.ValueKind == JsonValueKind.String ? version.GetString() : null);
        }

        async Task<Photo[]> Photos(string? chat = null)
        {
            // The desktop resolves the focused chat (including My devices).
            // Copy last always follows its explicit contact, even if focus moves.
            var scope = chat == null && grants.Contains("chats") ? "current" : null;
            var items = await client.CallAsync("media.recent", new {chat, scope, limit = chat == null ? 8 : 1}, stop);
            List<Photo> result = [];
            foreach (var item in items.EnumerateArray())
            {
                string id = item.GetProperty("id").GetString()!;
                var thumb = await Image("photo:" + id, "media.thumbnail", new {id});
                result.Add(new(id, item.GetProperty("at").GetInt64(), thumb));
            }
            return result.ToArray();
        }

        List<Chat> chats = [];
        if (grants.Contains("chats"))
        {
            var items = await client.CallAsync("chats.recent", new {limit = 8}, stop);
            foreach (var item in items.EnumerateArray()) chats.Add(await Contact(item));
            // A ninth conversation can arrive while a person is selected.
            foreach (string chat in selected.Where(id => chats.All(c => c.Handle != id)))
            {
                try { chats.Add(await Contact(await client.CallAsync("chats.get", new {chat}, stop))); }
                catch (ConnectException e) when (e.Code == "unknown_chat") { }
            }
        }

        Photo[] photos = [];
        Dictionary<string, Photo?> last = [];
        if (grants.Contains("media"))
        {
            photos = await Photos();
            foreach (string id in selected.Where(id => chats.Any(c => c.Handle == id)))
            {
                try { last[id] = (await Photos(id)).FirstOrDefault(); }
                catch (ConnectException e) when (e.Code == "unknown_chat")
                {
                    // The contact left the list while thumbnails were loading.
                    chats.RemoveAll(c => c.Handle == id);
                }
            }
        }
        string? active = null;
        if (supportsFilters && grants.Contains("chats"))
        {
            try { active = (await client.CallAsync("chats.activeFilter", new {}, stop)).GetString(); }
            catch (ConnectException e) when (e.Code == "unsupported") { supportsFilters = false; }
        }
        pictures = next;
        return new(grants, chats.ToArray(), photos, last, active);
    }
}
