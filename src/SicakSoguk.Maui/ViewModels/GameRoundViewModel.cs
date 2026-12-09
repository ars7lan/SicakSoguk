using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class GameRoundViewModel : ObservableObject, IQueryAttributable
{
    private readonly List<MapNodeDto> _allNodes = BuildSampleMapNodes();
    private IDispatcherTimer? _countdownTimer;
    private MapNodeDto _targetNode = null!;

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        RoomCode: "K7M9",
        State: RoomState.RoundActive,
        Settings: new RoomSettingsDto(Difficulty.Hard, 15, OpenTemperatureMode: false),
        CurrentRound: 3,
        TotalRounds: 7,
        Players: new List<PlayerLobbyDto>
        {
            new("user-host", "Fatih", true, false, false),
            new("bot-ece", "Ece", false, true, true),
            new("bot-mert", "Mert", false, true, true),
            new("bot-selin", "Selin", false, true, false)
        });

    [ObservableProperty]
    private string _currentUserId = "user-host";

    [ObservableProperty]
    private int _remainingSeconds = 15;

    [ObservableProperty]
    private MapNodeDto? _currentParentNode;

    [ObservableProperty]
    private MapNodeDto? _selectedNode;

    [ObservableProperty]
    private string? _selectedNodeId;

    [ObservableProperty]
    private bool _isMoveLocked;

    [ObservableProperty]
    private bool _isChatOpen;

    [ObservableProperty]
    private string _chatInputText = string.Empty;

    [ObservableProperty]
    private string _selectionStatusText = "Bir bölge veya nokta seç";

    public ObservableCollection<MapNodeDto> BreadcrumbNodes { get; } = new();
    public ObservableCollection<MapNodeDto> VisibleNodes { get; } = new();
    public ObservableCollection<ChatMessageDto> ChatMessages { get; } = new();

    public GameRoundViewModel()
    {
        var leaves = _allNodes.Where(n => n.IsLeaf).ToList();
        _targetNode = leaves[Random.Shared.Next(leaves.Count)];
        LoadChildrenForParent(null);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
        {
            // Reset readiness at start of round; bots lock after brief delay
            var resetPlayers = snapshot.Players
                .Select(p => p with { IsReady = false })
                .ToList();
            RoomSnapshot = snapshot with
            {
                State = RoomState.RoundActive,
                Players = resetPlayers
            };
            RemainingSeconds = snapshot.Settings.RoundDurationSeconds;
        }

        if (query.TryGetValue("CurrentUserId", out var uidObj) && uidObj is string uid)
        {
            CurrentUserId = uid;
        }

        if (query.TryGetValue("ChatMessages", out var chatObj) && chatObj is IEnumerable<ChatMessageDto> history)
        {
            ChatMessages.Clear();
            foreach (var msg in history)
                ChatMessages.Add(msg);
        }

        IsMoveLocked = false;
        SelectedNode = null;
        SelectedNodeId = null;
        SelectionStatusText = "Bir bölge veya nokta seç";
        BreadcrumbNodes.Clear();
        LoadChildrenForParent(null);

        var leaves = _allNodes.Where(n => n.IsLeaf).ToList();
        _targetNode = leaves[Random.Shared.Next(leaves.Count)];

        StartRoundTimer();
    }

    public void StartRoundTimer()
    {
        StopRoundTimer();

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
            return;

        _countdownTimer = dispatcher.CreateTimer();
        _countdownTimer.Interval = TimeSpan.FromSeconds(1);
        _countdownTimer.Tick += OnCountdownTick;
        _countdownTimer.Start();
    }

    public void StopRoundTimer()
    {
        if (_countdownTimer is not null)
        {
            _countdownTimer.Tick -= OnCountdownTick;
            _countdownTimer.Stop();
            _countdownTimer = null;
        }
    }

    private async void OnCountdownTick(object? sender, EventArgs e)
    {
        if (RemainingSeconds > 0)
        {
            RemainingSeconds--;

            // Simulate bots locking in organically during the round
            if (RemainingSeconds == RoomSnapshot.Settings.RoundDurationSeconds - 3 ||
                RemainingSeconds == RoomSnapshot.Settings.RoundDurationSeconds - 6)
            {
                LockNextUnlockedBot();
            }
        }

        if (RemainingSeconds <= 0)
        {
            StopRoundTimer();
            await FinishRoundAndNavigateAsync();
        }
    }

    private void LockNextUnlockedBot()
    {
        var updated = RoomSnapshot.Players.ToList();
        var nextBotIdx = updated.FindIndex(p => p.IsBot && !p.IsReady);
        if (nextBotIdx >= 0)
        {
            updated[nextBotIdx] = updated[nextBotIdx] with { IsReady = true };
            RoomSnapshot = RoomSnapshot with { Players = updated };
        }
    }

    [RelayCommand]
    private void NavigateToRoot()
    {
        if (IsMoveLocked) return;
        BreadcrumbNodes.Clear();
        CurrentParentNode = null;
        SelectedNode = null;
        SelectedNodeId = null;
        SelectionStatusText = "Bir bölge veya nokta seç";
        LoadChildrenForParent(null);
    }

    [RelayCommand]
    private void NavigateBreadcrumb(MapNodeDto node)
    {
        if (IsMoveLocked) return;

        var idx = BreadcrumbNodes.IndexOf(node);
        if (idx < 0) return;

        while (BreadcrumbNodes.Count > idx + 1)
        {
            BreadcrumbNodes.RemoveAt(BreadcrumbNodes.Count - 1);
        }

        CurrentParentNode = node;
        SelectedNode = null;
        SelectedNodeId = null;
        SelectionStatusText = $"{node.UnlockKeyId} içinde seçim yap";
        LoadChildrenForParent(node.Id);
    }

    [RelayCommand]
    private void SelectNode(MapNodeDto node)
    {
        if (IsMoveLocked) return;

        if (!node.IsLeaf)
        {
            CurrentParentNode = node;
            BreadcrumbNodes.Add(node);
            SelectedNode = null;
            SelectedNodeId = null;
            SelectionStatusText = $"{node.UnlockKeyId} içinde hedef seç";
            LoadChildrenForParent(node.Id);
            return;
        }

        SelectedNode = node;
        SelectedNodeId = node.Id;
        SelectionStatusText = $"Seçili: {node.UnlockKeyId}";
    }

    [RelayCommand]
    private async Task LockMoveAsync()
    {
        if (IsMoveLocked || SelectedNode is null)
            return;

        IsMoveLocked = true;
        StopRoundTimer();

        var updatedPlayers = RoomSnapshot.Players
            .Select(p => p.UserId == CurrentUserId || p.IsBot ? p with { IsReady = true } : p)
            .ToList();

        RoomSnapshot = RoomSnapshot with { Players = updatedPlayers };
        SelectionStatusText = $"Hamle kilitlendi: {SelectedNode.UnlockKeyId}";

        await Task.Delay(350);
        await FinishRoundAndNavigateAsync();
    }

    [RelayCommand]
    private void ToggleChat()
    {
        IsChatOpen = !IsChatOpen;
    }

    [RelayCommand]
    private void SendChatMessage()
    {
        var trimmed = ChatInputText?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return;

        var me = RoomSnapshot.Players.FirstOrDefault(p => p.UserId == CurrentUserId);
        ChatMessages.Add(new ChatMessageDto(
            MessageId: Guid.NewGuid().ToString("N"),
            SenderId: CurrentUserId,
            SenderName: me?.DisplayName ?? "Fatih",
            Content: trimmed,
            SentAtUtc: DateTimeOffset.UtcNow));

        ChatInputText = string.Empty;
    }

    private void LoadChildrenForParent(string? parentId)
    {
        VisibleNodes.Clear();
        foreach (var node in _allNodes.Where(n => n.ParentId == parentId))
        {
            VisibleNodes.Add(node);
        }
    }

    private async Task FinishRoundAndNavigateAsync()
    {
        var leaves = _allNodes.Where(n => n.IsLeaf).ToList();
        var chosenLeaf = SelectedNode ?? leaves[Random.Shared.Next(leaves.Count)];
        var results = new List<PlayerRevealDto>();
        bool targetFound = false;

        foreach (var player in RoomSnapshot.Players)
        {
            var pick = player.UserId == CurrentUserId
                ? chosenLeaf
                : leaves[Random.Shared.Next(leaves.Count)];

            var temp = EvaluateTemperature(pick, _targetNode);
            if (temp == Temperature.Exact)
                targetFound = true;

            int roundPts = temp switch
            {
                Temperature.Exact => 100,
                Temperature.VeryHot => 80,
                Temperature.Hot => 60,
                Temperature.Warm => 40,
                Temperature.Cool => 20,
                _ => 10
            };

            var topCategoryId = GetTopCategoryName(pick);

            results.Add(new PlayerRevealDto(
                UserId: player.UserId,
                DisplayName: player.DisplayName,
                TopCategoryId: topCategoryId,
                SelectedLeafId: pick.UnlockKeyId,
                Temperature: temp,
                RoundPoints: roundPts,
                TotalScore: roundPts + (RoomSnapshot.CurrentRound - 1) * 45));
        }

        var reveal = new RoundRevealDto(
            RoundNumber: RoomSnapshot.CurrentRound,
            PlayerResults: results,
            TargetFound: targetFound);

        var nextSnapshot = RoomSnapshot with { State = RoomState.RoundReveal };

        if (Shell.Current is not null)
        {
            await Shell.Current.GoToAsync("RoundRevealPage", new Dictionary<string, object>
            {
                ["RoomSnapshot"] = nextSnapshot,
                ["RoundReveal"] = reveal,
                ["CurrentUserId"] = CurrentUserId
            });
        }
    }

    private Temperature EvaluateTemperature(MapNodeDto guess, MapNodeDto target)
    {
        if (guess.Id == target.Id) return Temperature.Exact;
        if (guess.ParentId == target.ParentId) return Temperature.VeryHot;

        var guessTop = GetTopCategoryId(guess);
        var targetTop = GetTopCategoryId(target);
        if (guessTop == targetTop) return Temperature.Hot;

        var temps = new[] { Temperature.Warm, Temperature.Cool, Temperature.Ice };
        return temps[Math.Abs(guess.Id.GetHashCode() - target.Id.GetHashCode()) % temps.Length];
    }

    private string GetTopCategoryId(MapNodeDto node)
    {
        var current = node;
        while (current.ParentId is not null)
        {
            var parent = _allNodes.FirstOrDefault(n => n.Id == current.ParentId);
            if (parent is null) break;
            current = parent;
        }
        return current.Id;
    }

    private string GetTopCategoryName(MapNodeDto node)
    {
        var current = node;
        while (current.ParentId is not null)
        {
            var parent = _allNodes.FirstOrDefault(n => n.Id == current.ParentId);
            if (parent is null) break;
            current = parent;
        }
        return current.UnlockKeyId;
    }

    private static List<MapNodeDto> BuildSampleMapNodes() => new()
    {
        // Depth 0: Bölgeler
        new("marmara", null, 0, false, "Marmara"),
        new("ege", null, 0, false, "Ege"),
        new("akdeniz", null, 0, false, "Akdeniz"),
        new("ic-anadolu", null, 0, false, "İç Anadolu"),

        // Depth 1: Şehirler
        new("istanbul", "marmara", 1, false, "İstanbul"),
        new("bursa", "marmara", 1, false, "Bursa"),
        new("izmir", "ege", 1, false, "İzmir"),
        new("mugla", "ege", 1, false, "Muğla"),
        new("antalya", "akdeniz", 1, false, "Antalya"),
        new("ankara", "ic-anadolu", 1, false, "Ankara"),

        // Depth 2: Leaf Noktalar
        new("kadikoy", "istanbul", 2, true, "Kadıköy İskelesi"),
        new("galata", "istanbul", 2, true, "Galata Kulesi"),
        new("besiktas", "istanbul", 2, true, "Beşiktaş Meydanı"),
        new("uludag", "bursa", 2, true, "Uludağ Zirve"),
        new("cumalikizik", "bursa", 2, true, "Cumalıkızık"),
        new("alsancak", "izmir", 2, true, "Alsancak Kordon"),
        new("cesme", "izmir", 2, true, "Çeşme Kalesi"),
        new("bodrum", "mugla", 2, true, "Bodrum Marina"),
        new("fethiye", "mugla", 2, true, "Ölüdeniz"),
        new("kaleici", "antalya", 2, true, "Kaleiçi"),
        new("kas", "antalya", 2, true, "Kaş Limanı"),
        new("anitkabir", "ankara", 2, true, "Anıtkabir"),
        new("kizilay", "ankara", 2, true, "Kızılay Meydanı")
    };
}
