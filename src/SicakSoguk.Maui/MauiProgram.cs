using Microsoft.Extensions.Logging;
using SicakSoguk.Maui.Services;
using SicakSoguk.Maui.ViewModels;
using SicakSoguk.Maui.Views;

namespace SicakSoguk.Maui;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				fonts.AddFont("Nunito-ExtraBold.ttf", "NunitoExtraBold");
				fonts.AddFont("DMSans-Medium.ttf", "DMSansMedium");
				fonts.AddFont("DMSans-Bold.ttf", "DMSansBold");
			});

		// Core Services
		builder.Services.AddSingleton<SessionState>();
		builder.Services.AddSingleton<ApiService>();
		builder.Services.AddSingleton<IRoomInviteService, RoomInviteService>();
		builder.Services.AddSingleton<IRewardedAdService, RewardedAdService>();
		builder.Services.AddSingleton<GameHubClient>();

		// ViewModels
		builder.Services.AddTransient<HomeViewModel>();
		builder.Services.AddTransient<LobbyViewModel>();
		builder.Services.AddTransient<GameRoundViewModel>();
		builder.Services.AddTransient<RoundRevealViewModel>();

		// Pages
		builder.Services.AddTransient<HomePage>();
		builder.Services.AddTransient<LobbyPage>();
		builder.Services.AddTransient<GameRoundPage>();
		builder.Services.AddTransient<RoundRevealPage>();

#if DEBUG
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
