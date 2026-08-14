namespace FtpImageViewer.Models;

public enum FavoriteKind
{
    Folder,
    Image
}

public sealed class FavoriteItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required string ConnectionId { get; init; }
    public required string ConnectionName { get; init; }
    public required FavoriteKind Kind { get; init; }
    public required string RemotePath { get; init; }
    public required string DisplayName { get; init; }
    public DateTimeOffset AddedAt { get; init; } = DateTimeOffset.UtcNow;
}
