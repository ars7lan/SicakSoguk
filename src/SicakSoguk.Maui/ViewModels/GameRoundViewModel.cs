using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SicakSoguk.Maui.Services;
using SicakSoguk.Shared;
using SicakSoguk.Shared.Contracts;

namespace SicakSoguk.Maui.ViewModels;

public partial class GameRoundViewModel : ObservableObject, IQueryAttributable
{
    private readonly GameHubClient _hubClient;
    private readonly ApiService _apiService;
    private readonly SessionState _session;

    private readonly List<MapNodeDto> _allNodes = new();
    private readonly HashSet<string> _lockedUserIds = new();
    private IDispatcherTimer? _countdownTimer;
    private bool _isSubscribed;
    private bool _isNavigatingToReveal;

    [ObservableProperty]
    private RoomSnapshotDto _roomSnapshot = new(
        string.Empty,
        default,
        new RoomSettingsDto(Difficulty.Hard, 15),
        1,
        3,
        Array.Empty<PlayerLobbyDto>());

    [ObservableProperty]
    private string _currentUserId = string.Empty;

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

    public GameRoundViewModel(GameHubClient hubClient, ApiService apiService, SessionState session)
    {
        _hubClient = hubClient;
        _apiService = apiService;
        _session = session;
        CurrentUserId = session.UserIdString;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("RoomSnapshot", out var snapshotObj) && snapshotObj is RoomSnapshotDto snapshot)
            RoomSnapshot = snapshot;

        if (query.TryGetValue("CurrentUserId", out var userIdObj) && userIdObj is string userId && !string.IsNullOrWhiteSpace(userId))
            CurrentUserId = userId;
        else if (!string.IsNullOrWhiteSpace(_session.UserIdString))
            CurrentUserId = _session.UserIdString;

        if (query.TryGetValue("RoundNumber", out var roundObj) && roundObj is int roundNumber && roundNumber > 0)
            RoomSnapshot = RoomSnapshot with { CurrentRound = roundNumber };

        if (query.TryGetValue("DurationSeconds", out var durationObj) && durationObj is int duration && duration > 0)
            RemainingSeconds = duration;
        else if (RoomSnapshot.Settings.RoundDurationSeconds > 0)
            RemainingSeconds = RoomSnapshot.Settings.RoundDurationSeconds;

        if (query.TryGetValue("MapNodes", out var nodesObj) && nodesObj is IEnumerable<MapNodeDto> mapNodes)
        {
            _allNodes.Clear();
            _allNodes.AddRange(mapNodes);
        }

        _lockedUserIds.Clear();
        IsMoveLocked = false;
        SelectedNode = null;
        SelectedNodeId = null;
        SelectionStatusText = "Bir bölge veya nokta seç";
        NavigateToRoot();
    }

    public async Task InitializeAsync()
    {
        _isNavigatingToReveal = false;
        SubscribeToHub();

        if (_allNodes.Count == 0)
        {
            var fallbackNodes = await _apiService.GetMapAsync(RoomSnapshot.Settings.Difficulty);
            _allNodes.Clear();
            _allNodes.AddRange(fallbackNodes);
            NavigateToRoot();
        }

        StartRoundTimer();

        if (!string.IsNullOrWhiteSpace(RoomSnapshot.RoomCode))
        {
            try
            {
                await _hubClient.EnsureConnectedAsync();
                await _hubClient.RequestSyncAsync(RoomSnapshot.RoomCode);
            }
            catch (Exception ex)
            {
                SelectionStatusText = $"Senkronizasyon uyarısı: {ex.Message}";
            }
        }
    }

    public void Cleanup()
    {
        StopRoundTimer();

        if (!_isSubscribed)
            return;

        _hubClient.RoomUpdated -= OnRoomUpdated;
        _hubClient.PlayerLockedMove -= OnPlayerLockedMove;
        _hubClient.RoundEnded -= OnRoundEnded;
        _hubClient.GameFinished -= OnGameFinished;
        _hubClient.ChatMessageReceived -= OnChatMessageReceived;
        _hubClient.GameStateSynced -= OnGameStateSynced;
        _hubClient.ErrorOccurred -= OnErrorOccurred;
        _isSubscribed = false;
    }

    public void StartRoundTimer()
    {
        StopRoundTimer();

        _countdownTimer = Application.Current?.Dispatcher.CreateTimer();
        if (_countdownTimer is null)
            return;

        _countdownTimer.Interval = TimeSpan.FromSeconds(1);
        _countdownTimer.Tick += OnCountdownTick;
        _countdownTimer.Start();
    }

    public void StopRoundTimer()
    {
        if (_countdownTimer is null)
            return;

        _countdownTimer.Stop();
        _countdownTimer.Tick -= OnCountdownTick;
        _countdownTimer = null;
    }

    private void SubscribeToHub()
    {
        if (_isSubscribed)
            return;

        _hubClient.RoomUpdated += OnRoomUpdated;
        _hubClient.PlayerLockedMove += OnPlayerLockedMove;
        _hubClient.RoundEnded += OnRoundEnded;
        _hubClient.GameFinished += OnGameFinished;
        _hubClient.ChatMessageReceived += OnChatMessageReceived;
        _hubClient.GameStateSynced += OnGameStateSynced;
        _hubClient.ErrorOccurred += OnErrorOccurred;
        _isSubscribed = true;
    }

    private void OnCountdownTick(object? sender, EventArgs e)
    {
        if (RemainingSeconds > 0)
        {
            RemainingSeconds--;
            return;
        }

        StopRoundTimer();
        SelectionStatusText = "Süre doldu! Tur sonuçları hesaplanıyor...";
    }

    private void OnRoomUpdated(RoomSnapshotDto snapshot)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
        });
    }

    private void OnGameStateSynced(RoomSnapshotDto snapshot, int remainingSeconds, IReadOnlyList<MapNodeDto> mapNodes)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            RoomSnapshot = snapshot;
            if (remainingSeconds > 0)
                RemainingSeconds = remainingSeconds;

            if (_allNodes.Count == 0 && mapNodes.Count > 0)
            {
                _allNodes.AddRange(mapNodes);
                NavigateToRoot();
            }
        });
    }

    private void OnPlayerLockedMove(string userId)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _lockedUserIds.Add(userId);
            if (userId == CurrentUserId)
                IsMoveLocked = true;

            if (IsMoveLocked)
            {
                var label = SelectedNode?.DisplayName ?? "Seçim";
                SelectionStatusText = $"Kilitlendi: {label} ({_lockedUserIds.Count}/{RoomSnapshot.Players.Count} oyuncu hazır)";
            }
        });
    }

    private void OnRoundEnded(RoundRevealDto reveal)
    {
        NavigateToReveal(reveal, isGameFinished: false, secretLeafId: null);
    }

    private void OnGameFinished(RoundRevealDto finalReveal, string secretLeafId)
    {
        NavigateToReveal(finalReveal, isGameFinished: true, secretLeafId: secretLeafId);
    }

    private void NavigateToReveal(RoundRevealDto reveal, bool isGameFinished, string? secretLeafId)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_isNavigatingToReveal)
                return;

            _isNavigatingToReveal = true;
            Cleanup();

            var navParams = new Dictionary<string, object>
            {
                ["RoomSnapshot"] = RoomSnapshot,
                ["CurrentUserId"] = CurrentUserId,
                ["RoundReveal"] = reveal,
                ["Reveal"] = reveal,
                ["MapNodes"] = _allNodes.ToList(),
                ["IsGameFinished"] = isGameFinished
            };

            if (!string.IsNullOrWhiteSpace(secretLeafId))
                navParams["SecretLeafId"] = secretLeafId;

            await Shell.Current.GoToAsync("RoundRevealPage", navParams);
        });
    }

    private void OnChatMessageReceived(ChatMessageDto message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (ChatMessages.All(m => m.MessageId != message.MessageId))
                ChatMessages.Add(message);
        });
    }

    private void OnErrorOccurred(string errorCode, string message)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            SelectionStatusText = message;
        });
    }

    [RelayCommand]
    private void NavigateToRoot()
    {
        CurrentParentNode = null;
        BreadcrumbNodes.Clear();
        if (!IsMoveLocked)
        {
            SelectedNode = null;
            SelectedNodeId = null;
            SelectionStatusText = "Bir bölge veya nokta seç";
        }
        LoadChildrenForParent(null);
    }

    [RelayCommand]
    private void NavigateBreadcrumb(MapNodeDto node)
    {
        var index = BreadcrumbNodes.IndexOf(node);
        if (index >= 0)
        {
            while (BreadcrumbNodes.Count > index + 1)
                BreadcrumbNodes.RemoveAt(BreadcrumbNodes.Count - 1);
        }

        CurrentParentNode = node;
        if (!IsMoveLocked)
        {
            SelectedNode = null;
            SelectedNodeId = null;
            SelectionStatusText = $"{node.DisplayName} altından bir seçim yap";
        }
        LoadChildrenForParent(node.Id);
    }

    [RelayCommand]
    private void SelectNode(MapNodeDto node)
    {
        if (IsMoveLocked)
        {
            SelectionStatusText = "Hamlen kilitlendi, diğer oyuncular bekleniyor...";
            return;
        }

        if (node.IsLocked)
        {
            SelectionStatusText = $"{node.DisplayName} kilitli bir bölge.";
            return;
        }

        if (!node.IsLeaf)
        {
            CurrentParentNode = node;
            if (!BreadcrumbNodes.Contains(node))
                BreadcrumbNodes.Add(node);

            SelectedNode = null;
            SelectedNodeId = null;
            SelectionStatusText = $"{node.DisplayName} altından bir seçim yap";
            LoadChildrenForParent(node.Id);
            return;
        }

        SelectedNode = node;
        SelectedNodeId = node.Id;
        SelectionStatusText = $"Seçilen: {node.DisplayName}";
    }

    [RelayCommand]
    private async Task LockMoveAsync()
    {
        if (IsMoveLocked || SelectedNode is null || !SelectedNode.IsLeaf)
            return;

        try
        {
            await _hubClient.LockMoveAsync(RoomSnapshot.RoomCode, SelectedNode.Id);
            IsMoveLocked = true;
            _lockedUserIds.Add(CurrentUserId);
            SelectionStatusText = $"Kilitlendi: {SelectedNode.DisplayName} — Rakipler bekleniyor...";
        }
        catch (Exception ex)
        {
            SelectionStatusText = ex.Message;
        }
    }

    [RelayCommand]
    private void ToggleChat()
    {
        IsChatOpen = !IsChatOpen;
    }

    [RelayCommand]
    private async Task SendChatMessageAsync()
    {
        var content = ChatInputText?.Trim();
        if (string.IsNullOrWhiteSpace(content))
            return;

        try
        {
            ChatInputText = string.Empty;
            await _hubClient.SendChatAsync(RoomSnapshot.RoomCode, content);
        }
        catch (Exception ex)
        {
            SelectionStatusText = ex.Message;
        }
    }

    private void LoadChildrenForParent(string? parentId)
    {
        VisibleNodes.Clear();
        foreach (var child in _allNodes.Where(n => n.ParentId == parentId))
        {
            VisibleNodes.Add(child);
        }
    }
}
