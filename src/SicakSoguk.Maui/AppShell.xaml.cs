using SicakSoguk.Maui.Views;

namespace SicakSoguk.Maui;

public partial class AppShell : Shell
{
	public AppShell()
	{
		InitializeComponent();

		Routing.RegisterRoute(nameof(LobbyPage), typeof(LobbyPage));
		Routing.RegisterRoute(nameof(GameRoundPage), typeof(GameRoundPage));
		Routing.RegisterRoute(nameof(RoundRevealPage), typeof(RoundRevealPage));
	}
}
