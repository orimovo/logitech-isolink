namespace Loupedeck.MXIsolinkPlugin;

internal record Tile(string Icon, string Label, byte[]? Image = null, int Unread = 0, bool Online = false, bool Selected = false, bool Disabled = false, string? Detail = null,
    bool Active = false, bool AvatarStyled = false);
