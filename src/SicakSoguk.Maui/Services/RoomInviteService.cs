namespace SicakSoguk.Maui.Services;

public interface IRoomInviteService
{
    Task CopyRoomCodeAsync(string roomCode);
    Task ShareRoomInviteAsync(string roomCode, string? difficultyLabel = null);
}

public sealed class RoomInviteService : IRoomInviteService
{
    public async Task CopyRoomCodeAsync(string roomCode)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return;

        var cleanCode = roomCode.Trim().TrimStart('#').ToUpperInvariant();
        await Clipboard.Default.SetTextAsync(cleanCode);
        GameFeedbackService.TapNode();
    }

    public async Task ShareRoomInviteAsync(string roomCode, string? difficultyLabel = null)
    {
        if (string.IsNullOrWhiteSpace(roomCode))
            return;

        var cleanCode = roomCode.Trim().TrimStart('#').ToUpperInvariant();
        await Clipboard.Default.SetTextAsync(cleanCode);

        var modeInfo = string.IsNullOrWhiteSpace(difficultyLabel)
            ? string.Empty
            : $" ({difficultyLabel})";

        var message = $"Sıcak Soğuk{modeInfo} odama katıl! 🔥❄️\nOda Kodu: {cleanCode}";

        await Share.Default.RequestAsync(new ShareTextRequest
        {
            Title = "Sıcak Soğuk Oda Daveti",
            Text = message
        });
    }
}
