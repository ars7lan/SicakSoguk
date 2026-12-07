namespace SicakSoguk.Shared;

public sealed record MapNodeDto(
    string Id,
    string? ParentId,
    int Depth,
    bool IsLeaf,
    string DisplayName,
    bool IsLocked = false,
    string? UnlockKeyId = null);
