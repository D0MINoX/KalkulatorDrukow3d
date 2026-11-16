# API Kalkulator3D

API ASP.NET Core działa jako osobny proces. XAMPP udostępnia MariaDB, a aplikacja
MAUI rozmawia z API przez HTTPS. API kalkulatora uwierzytelnia konto aplikacji
i pobiera zamówienia przez istniejące API sklepu.

## Konfiguracja lokalna

1. Uruchom MySQL w XAMPP i wykonaj [schema.sql](schema.sql). Skrypt tworzy
   bazę `kalkulator3d` oraz tabele `konta` i `drukarki`.
2. Utwórz w MariaDB konto serwisowe, np. `kalkulator3d_app`, z uprawnieniami
   `SELECT, INSERT, UPDATE, DELETE` tylko do `kalkulator3d.*`. Serwer API
   nie wymaga uprawnień do tworzenia tabel ani dostępu do bazy sklepu.
3. Lokalny szablon połączenia jest w `appsettings.Development.json` pod kluczem
   `ConnectionStrings:Kalkulator`. Rzeczywiste hasło ustaw lokalnie. Do
   nadpisania szablonu bez zapisywania hasła w repozytorium służą sekrety .NET
   lub zmienna środowiskowa `ConnectionStrings__Kalkulator`.
4. Z katalogu aplikacji uruchom `dotnet run --project Backend/Kalkulator3D.Api.csproj`.
   Profil deweloperski udostępnia API pod `https://localhost:7240/`.
5. Wybierz „Utwórz konto”. Adres API kalkulatora jest ustawiony w
   `Services/SklepApiService.cs`: na emulatorze Android to
   `https://10.0.2.2:7240/`, a na Windows `https://localhost:7240/`.
   W polu adresu sklepu wpisz
   adres widziany z serwera kalkulatora, lokalnie `https://localhost:7109/`,
   oraz e-mail i hasło istniejącego administratora sklepu. Rejestracja
   sprawdza, czy to konto może pobrać zamówienia.

Hasło kalkulatora jest haszowane. Hasło sklepu jest szyfrowane przy użyciu
ASP.NET Core Data Protection. Domyślny magazyn kluczy jest powiązany z kontem
użytkownika systemu uruchamiającego backend. Przy wdrożeniu należy zachować
magazyn kluczy i zapewnić jego ochronę; utrata kluczy uniemożliwi odczytanie
zapisanych haseł sklepu.

W środowisku produkcyjnym skonfiguruj dozwolone adresy w `Shop:AllowedUrls`
(np. przez `Shop__AllowedUrls__0`). Oba API powinny mieć HTTPS z certyfikatem
zaufanym przez klientów. Wyjątek certyfikatu rozwojowego dotyczy tylko
lokalnych połączeń w trybie deweloperskim. Fizyczny telefon wymaga adresu
API kalkulatora dostępnego przez sieć i ustawionego w kodzie aplikacji przed kompilacją.

Dotychczasowe drukarki można skopiować z urządzenia z ekranu drukarek.
Import przypisuje je do aktualnego konta i pomija identyfikatory już na nim
zapisane. Kolejka produkcji pozostaje zapisana na urządzeniu osobno dla konta.
