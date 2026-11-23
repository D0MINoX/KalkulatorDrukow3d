using KalkulatorDrukow3D.Services;

namespace KalkulatorDrukow3D;

public partial class AccountPage : ContentPage
{
    private readonly KalkulatorApiClient api;
    private bool register;

    public AccountPage(KalkulatorApiClient api, string? initialMessage = null)
    {
        this.api = api;
        InitializeComponent();
        if (!string.IsNullOrWhiteSpace(initialMessage))
            PokazKomunikat(initialMessage, false);
    }

    private void ToggleClicked(object? sender, EventArgs e) => UstawTryb(!register);

    private void UstawTryb(bool rejestracja)
    {
        register = rejestracja;
        Heading.Text = register ? "Rejestracja konta" : "Logowanie do kalkulatora";
        Submit.Text = register ? "Zarejestruj konto" : "Zaloguj się";
        Toggle.Text = register ? "Wróć do logowania" : "Utwórz konto";
        ShopFields.IsVisible = register;
        ShopPassword.Text = Password.Text = "";
        Message.IsVisible = false;
    }

    private async void SubmitClicked(object? sender, EventArgs e)
    {
        Submit.IsEnabled = Toggle.IsEnabled = false;
        Busy.IsVisible = Busy.IsRunning = true;
        Message.IsVisible = false;
        try
        {
            var email = Email.Text ?? "";
            var password = Password.Text ?? "";
            if (register)
            {
                if (password.Length < 12)
                    throw new ArgumentException("Hasło konta kalkulatora musi mieć co najmniej 12 znaków.");
                var sklep = string.IsNullOrWhiteSpace(ShopAddress.Text) ? "https://localhost:7109/" : ShopAddress.Text;
                await api.ZarejestrujAsync(new(email, password, sklep, ShopEmail.Text ?? "", ShopPassword.Text ?? ""));
                UstawTryb(false);
                PokazKomunikat("Konto zostało utworzone. Możesz się zalogować.", true);
                return;
            }
            await api.ZalogujAsync(email, password);
            Password.Text = ShopPassword.Text = "";
            if (Window is { } window) window.Page = new AppShell();
        }
        catch (Exception ex) when (ex is ArgumentException or ApiException)
        {
            PokazKomunikat(ex.Message, false);
        }
        finally
        {
            Busy.IsRunning = Busy.IsVisible = false;
            Submit.IsEnabled = Toggle.IsEnabled = true;
        }
    }

    private void PokazKomunikat(string message, bool success)
    {
        Message.Text = message;
        Message.SetDynamicResource(Label.TextColorProperty, success ? "StudioSuccess" : "StudioDanger");
        Message.IsVisible = true;
    }
}
