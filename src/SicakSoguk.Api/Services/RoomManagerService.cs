using System.Collections.Concurrent;
using SicakSoguk.Api.Engine;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Api.Services;

public sealed class RoomManagerService
{
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // 0, O, 1, I karışıklığı hariç
    private readonly ConcurrentDictionary<string, GameRoomInstance> _rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly MapCatalogService _catalog;
    private readonly LcaEngine _lcaEngine;

    public RoomManagerService(MapCatalogService catalog, LcaEngine lcaEngine)
    {
        _catalog = catalog;
        _lcaEngine = lcaEngine;
    }

    public async Task<RoomSnapshotDto> CreateRoomAsync(string hostUserId, string hostDisplayName, RoomSettingsDto settings)
    {
        if (!GameConstants.RoundDurations.Contains(settings.RoundDurationSeconds))
            throw new ArgumentException("Tur süresi yalnızca 10, 15 veya 20 saniye olabilir.");

        GameRoomInstance room;
        string code;

        // Benzersiz 4 haneli oda kodu üret ve atomik olarak sözlüğe ekle
        do
        {
            code = GenerateRoomCode();
            room = new GameRoomInstance(code, settings, _catalog, _lcaEngine);
        } while (!_rooms.TryAdd(code, room));

        return await room.AddPlayerAsync(hostUserId, hostDisplayName);
    }

    public async Task<RoomSnapshotDto> JoinRoomAsync(string roomCode, string userId, string displayName)
    {
        var room = GetRoomOrThrow(roomCode);
        return await room.AddPlayerAsync(userId, displayName);
    }

    public GameRoomInstance GetRoomOrThrow(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode) || !_rooms.TryGetValue(roomCode.Trim(), out var room))
            throw new KeyNotFoundException($"'{roomCode}' kodlu oda bulunamadı.");

        return room;
    }

    public async Task RemoveRoomAsync(string roomCode)
    {
        if (_rooms.TryRemove(roomCode.Trim(), out var room))
        {
            await room.DisposeAsync();
        }
    }

    private static string GenerateRoomCode()
    {
        Span<char> buffer = stackalloc char[GameConstants.RoomCodeLength];
        for (int i = 0; i < buffer.Length; i++)
        {
            buffer[i] = CodeAlphabet[Random.Shared.Next(CodeAlphabet.Length)];
        }
        return new string(buffer);
    }
}
