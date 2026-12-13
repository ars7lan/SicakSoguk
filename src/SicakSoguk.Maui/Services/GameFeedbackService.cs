namespace SicakSoguk.Maui.Services;

public static class GameFeedbackService
{
    public static void TapNode()
        => TryPerform(HapticFeedbackType.Click);

    public static void TemperatureHint(string? temperatureLabel)
    {
        if (string.IsNullOrWhiteSpace(temperatureLabel))
            return;

        var normalized = temperatureLabel.Trim().ToLowerInvariant();
        if (normalized.Contains("kayn") || normalized.Contains("çok sıcak") || normalized.Contains("hot"))
            TryPerform(HapticFeedbackType.LongPress);
        else if (normalized.Contains("sıcak") || normalized.Contains("ılık") || normalized.Contains("warm"))
            TryPerform(HapticFeedbackType.Click);
    }

    public static async Task PulseCriticalTimerAsync(VisualElement timerElement, int remainingSeconds)
    {
        if (remainingSeconds is > 5 or <= 0)
            return;

        TryPerform(HapticFeedbackType.Click);
        await timerElement.ScaleTo(1.14, 90, Easing.CubicOut);
        await timerElement.ScaleTo(1.0, 110, Easing.CubicIn);
    }

    public static async Task RoundWonAsync()
    {
        TryPerform(HapticFeedbackType.LongPress);
        await Task.Delay(90);
        TryPerform(HapticFeedbackType.Click);
    }

    private static void TryPerform(HapticFeedbackType type)
    {
        try
        {
            if (HapticFeedback.Default.IsSupported)
                HapticFeedback.Default.Perform(type);
        }
        catch
        {
            // Simülatör veya titreşimsiz cihazlarda sessizce devam et
        }
    }
}
