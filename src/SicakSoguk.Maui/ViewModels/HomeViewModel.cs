using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class HomeViewModel : ObservableObject
{
    [ObservableProperty]
    private string _displayName = "Fatih";

    [ObservableProperty]
    private int _ticketCount = 3;

    [ObservableProperty]
    private Difficulty _selectedDifficulty = Difficulty.Hard;

    [ObservableProperty]
    private int _selectedRoundDurationSeconds = 15;

    [ObservableProperty]
    private bool _isBluffMode = true;

    [ObservableProperty]
    private string _codeChar1 = "K";

    [ObservableProperty]
    private string _codeChar2 = "7";

    [ObservableProperty]
    private string _codeChar3 = "M";

    [ObservableProperty]
    private string _codeChar4 = "9";

    [ObservableProperty]
    private string? _joinErrorMessage;

    [ObservableProperty]
    private bool _isBusy;

    public RoomSettingsDto CurrentRoomSettings => new(
        Difficulty: SelectedDifficulty,
        RoundDurationSeconds: SelectedRoundDurationSeconds,
        OpenTemperatureMode: !IsBluffMode);

    public string EnteredRoomCode =>
        $"{CodeChar1}{CodeChar2}{CodeChar3}{CodeChar4}".Trim().ToUpperInvariant();

    [RelayCommand]
    private void SelectDifficulty(Difficulty difficulty)
    {
        SelectedDifficulty = difficulty;
    }

    [RelayCommand]
    private void SelectRoundDuration(int seconds)
    {
        SelectedRoundDurationSeconds = seconds;
    }

    [RelayCommand]
    private void ToggleBluffMode()
    {
        IsBluffMode = !IsBluffMode;
    }

    [RelayCommand]
    private async Task CreateRoomAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        JoinErrorMessage = null;

        try
        {
            var settings = CurrentRoomSettings;
            var generatedCode = GenerateRoomCode();
            var hostPlayer = new PlayerLobbyDto(
                UserId: "user-host",
                DisplayName: DisplayName,
                IsHost: true,
                IsBot: false,
                IsReady: true);

            var snapshot = new RoomSnapshotDto(
                RoomCode: generatedCode,
                State: RoomState.WaitingInLobby,
                Settings: settings,
                CurrentRound: 0,
                TotalRounds: settings.Difficulty switch
                {
                    Difficulty.Easy => 5,
                    Difficulty.Medium => 6,
                    _ => 7
                },
                Players: new List<PlayerLobbyDto> { hostPlayer });

            if (Shell.Current is not null)
            {
                await Shell.Current.GoToAsync("LobbyPage", new Dictionary<string, object>
                {
                    ["RoomSnapshot"] = snapshot,
                    ["CurrentUserId"] = hostPlayer.UserId,
                    ["TicketCount"] = TicketCount
                });
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task JoinRoomAsync()
    {
        if (IsBusy) return;

        var code = EnteredRoomCode;
        if (code.Length != 4)
        {
            JoinErrorMessage = "Lütfen 4 haneli oda kodunu eksiksiz girin.";
            return;
        }

        IsBusy = true;
        JoinErrorMessage = null;

        try
        {
            var joinedPlayer = new PlayerLobbyDto(
                UserId: "user-guest",
                DisplayName: DisplayName,
                IsHost: false,
                IsBot: false,
                IsReady: true);

            var snapshot = new RoomSnapshotDto(
                RoomCode: code,
                State: RoomState.WaitingInLobby,
                Settings: CurrentRoomSettings,
                CurrentRound: 0,
                TotalRounds: 7,
                Players: new List<PlayerLobbyDto>
                {
                    new("user-1", "Ece", true, false, true),
                    joinedPlayer
                });

            if (Shell.Current is not null)
            {
                await Shell.Current.GoToAsync("LobbyPage", new Dictionary<string, object>
                {
                    ["RoomSnapshot"] = snapshot,
                    ["CurrentUserId"] = joinedPlayer.UserId,
                    ["TicketCount"] = TicketCount
                });
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task OpenHistoryAsync()
    {
        if (Shell.Current is not null)
        {
            await Shell.Current.DisplayAlertAsync(
                "Oyun Geçmişi",
                "Henüz tamamlanmış bir oda geçmişi yok. İlk odanı kurarak başla!",
                "Tamam");
        }
    }

    [RelayCommand]
    private async Task OpenTicketsInfoAsync()
    {
        if (Shell.Current is not null)
        {
            await Shell.Current.DisplayAlertAsync(
                "Biletlerim",
                $"Şu anda {TicketCount} Bilet hakkın var. Her yeni oyun başlatmada 1 bilet kullanılır.",
                "Tamam");
        }
    }

    private static string GenerateRoomCode()
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string digits = "23456789";
        var random = Random.Shared;
        return string.Create(4, random, static (span, rng) =>
        {
            span[0] = letters[rng.Next(letters.Length)];
            span[1] = digits[rng.Next(digits.Length)];
            span[2] = letters[rng.Next(letters.Length)];
            span[3] = digits[rng.Next(digits.Length)];
        });
    }
}
