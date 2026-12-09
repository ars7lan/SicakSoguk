using SicakSoguk.Maui.ViewModels;

namespace SicakSoguk.Maui.Views;

public partial class LobbyPage : ContentPage
{
    public LobbyPage(LobbyViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
