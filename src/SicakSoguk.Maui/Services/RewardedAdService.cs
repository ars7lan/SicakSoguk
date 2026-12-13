namespace SicakSoguk.Maui.Services;

public sealed record RewardedAdResult(bool Completed, int TicketsGranted, string Message);

public interface IRewardedAdService
{
    bool IsReady { get; }
    Task<RewardedAdResult> ShowRewardedTicketAdAsync(CancellationToken cancellationToken = default);
}

public sealed class RewardedAdService : IRewardedAdService
{
    private const int DefaultTicketReward = 2;
    private bool _isShowing;

    public bool IsReady => !_isShowing;

    public async Task<RewardedAdResult> ShowRewardedTicketAdAsync(CancellationToken cancellationToken = default)
    {
        if (_isShowing)
            return new RewardedAdResult(false, 0, "Reklam zaten yükleniyor.");

        try
        {
            _isShowing = true;

            // Simülatör / Geliştirme ortamı için 2.5 saniyelik test reklam akışı
            // Faz 5'te buraya AdMob RewardedAd SDK çağrısı bağlanacak
            await Task.Delay(TimeSpan.FromSeconds(2.5), cancellationToken);

            await GameFeedbackService.RoundWonAsync();
            return new RewardedAdResult(
                Completed: true,
                TicketsGranted: DefaultTicketReward,
                Message: $"+{DefaultTicketReward} Bilet cüzdanına eklendi!");
        }
        catch (OperationCanceledException)
        {
            return new RewardedAdResult(false, 0, "Reklam tamamlanmadan kapatıldı.");
        }
        finally
        {
            _isShowing = false;
        }
    }
}
