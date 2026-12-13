using System.ComponentModel;
using System.Reflection;
using SicakSoguk.Maui.Services;
using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class GameRoundPage : ContentPage
{
    private readonly GameRoundViewModel _viewModel;
    private int _lastPulsedSecond = -1;

    public GameRoundPage(GameRoundViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = _viewModel;
    }

    public GameRoundPage()
        : this(IPlatformApplication.Current?.Services.GetService<GameRoundViewModel>()
               ?? throw new InvalidOperationException("GameRoundViewModel servisi bulunamadı."))
    {
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _lastPulsedSecond = -1;

        if (_viewModel is INotifyPropertyChanged notify)
        {
            notify.PropertyChanged -= OnViewModelPropertyChanged;
            notify.PropertyChanged += OnViewModelPropertyChanged;
        }

        await _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        if (_viewModel is INotifyPropertyChanged notify)
            notify.PropertyChanged -= OnViewModelPropertyChanged;

        _viewModel.Cleanup();
        base.OnDisappearing();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName))
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            switch (e.PropertyName)
            {
                case "RemainingSeconds":
                case "SecondsRemaining":
                case "TimeLeft":
                case "SecondsLeft":
                    {
                        var seconds = GetIntProperty(_viewModel, e.PropertyName);
                        var timerLabel = this.FindByName<Label>("TimerLabel")
                                         ?? this.FindByName<Label>("CountdownLabel");

                        if (seconds is > 0 and <= 5 && seconds != _lastPulsedSecond)
                        {
                            _lastPulsedSecond = seconds;
                            if (timerLabel is not null)
                            {
                                timerLabel.TextColor = Color.FromArgb("#DE5939");
                                await GameFeedbackService.PulseCriticalTimerAsync(timerLabel, seconds);
                            }
                            else
                            {
                                GameFeedbackService.TapNode();
                            }
                        }
                        else if (seconds > 5)
                        {
                            _lastPulsedSecond = -1;
                            if (timerLabel is not null)
                                timerLabel.TextColor = Color.FromArgb("#1C1B18");
                        }
                        break;
                    }

                case "TemperatureText":
                case "TemperatureLabel":
                case "CurrentTemperature":
                case "HintText":
                    {
                        var hint = GetStringProperty(_viewModel, e.PropertyName);
                        GameFeedbackService.TemperatureHint(hint);
                        break;
                    }

                case "SelectedNode":
                case "SelectedNodeId":
                case "SelectedCell":
                case "SelectedTile":
                    {
                        GameFeedbackService.TapNode();
                        break;
                    }

                case "IsRoundWon":
                case "RoundWon":
                case "IsWinner":
                    {
                        if (GetBoolProperty(_viewModel, e.PropertyName))
                            await GameFeedbackService.RoundWonAsync();
                        break;
                    }
            }
        });
    }

    private void OnNodeTapped(object? sender, TappedEventArgs e)
        => GameFeedbackService.TapNode();

    private void OnNodeClicked(object? sender, EventArgs e)
        => GameFeedbackService.TapNode();

    private static int GetIntProperty(object target, string propertyName)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(target) is int value ? value : -1;
    }

    private static string? GetStringProperty(object target, string propertyName)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(target) as string;
    }

    private static bool GetBoolProperty(object target, string propertyName)
    {
        var prop = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        return prop?.GetValue(target) is true;
    }
}
