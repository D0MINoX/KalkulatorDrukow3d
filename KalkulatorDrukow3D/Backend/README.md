# API Kalkulator3D

API ASP.NET Core działa jako osobny proces. XAMPP udostępnia MariaDB, a aplikacja
MAUI rozmawia z API przez HTTPS. API kalkulatora uwierzytelnia konto aplikacji
i pobiera zamówienia przez istniejące API sklepu.

## Konfiguracja lokalna

1. Uruchom MySQL w XAMPP i wykonaj [schema.sql](schema.sql). Skrypt tworzy
   bazę `kalkulator3d` oraz tabele `konta`, `drukarki`, `harmonogramy` i `historia_wydrukow`.
2. Utwórz w MariaDB konto serwisowe, np. `kalkulator3d_app`, z uprawnieniami
   `SELECT, INSERT, UPDATE, DELETE` tylko do `kalkulator3d.*`. Serwer API
   nie wymaga uprawnień do tworzenia tabel ani dostępu do bazy sklepu.
3. Lokalny szablon połączenia jest w `appsettings.Development.json` pod kluczem
   `ConnectionStrings:Kalkulator`. Rzeczywiste hasło ustaw lokalnie. Do
   nadpisania szablonu bez zapisywania hasła w repozytorium służą sekrety .NET
   lub zmienna środowiskowa `ConnectionStrings__Kalkulator`.
4. Z katalogu aplikacji uruchom `dotnet run --project Backend/Kalkulator3D.Api.csproj`.
   Profil deweloperski udostępnia API pod `https://localhost:7240/`.
5. Wybierz „Utwórz konto”. Domyślny adres API kalkulatora jest ustawiony w
   `Services/KalkulatorApiClient.cs`: na emulatorze Android to
   `https://10.0.2.2:7240/`, a na Windows `https://localhost:7240/`.
   Dla wydań produkcyjnych można go nadpisać właściwością MSBuild
   `-p:KalkulatorApiBaseUrl=https://twoj-serwer.pl/`.
   W polu adresu sklepu wpisz
   adres widziany z serwera kalkulatora, lokalnie `https://localhost:7109/`,
   oraz e-mail i hasło istniejącego administratora sklepu. Rejestracja
   sprawdza, czy to konto może pobrać zamówienia.

Hasło kalkulatora jest haszowane. Hasło sklepu jest szyfrowane przy użyciu
ASP.NET Core Data Protection. W środowisku produkcyjnym ustaw
`DataProtection:KeysPath` (np. przez `DataProtection__KeysPath`), aby klucze
były przechowywane trwale poza katalogiem tymczasowym aplikacji i zabezpiecz
ten katalog; utrata kluczy uniemożliwi odczytanie zapisanych haseł sklepu.

Jeśli backend działa za reverse proxy (Nginx, Caddy, Cloudflare), włącz
`ForwardedHeaders:Enabled=true` oraz podaj zaufane adresy w
`ForwardedHeaders:KnownProxies` lub `ForwardedHeaders:KnownNetworks`, aby
ograniczanie liczby prób logowania korzystało z prawdziwego IP klienta.

W środowisku produkcyjnym skonfiguruj dozwolone adresy w `Shop:AllowedUrls`
(np. przez `Shop__AllowedUrls__0`). Oba API powinny mieć HTTPS z certyfikatem
zaufanym przez klientów. Wyjątek certyfikatu rozwojowego dotyczy tylko
lokalnych połączeń w trybie deweloperskim. Fizyczny telefon wymaga adresu
API kalkulatora dostępnego przez sieć, przekazanego przy kompilacji przez
`-p:KalkulatorApiBaseUrl=...` (lub zmienną `KALKULATOR_API_URL` w GitHub Actions).

Dotychczasowe drukarki można skopiować z urządzenia z ekranu drukarek.
Import przypisuje je do aktualnego konta i pomija identyfikatory już na nim
zapisane.

Kolejka produkcji jest przechowywana w tabeli `harmonogramy` w bazie
`kalkulator3d` (oddzielnie dla każdego konta i adresu sklepu) wraz z numerem
wersji chroniącym przed nadpisaniem zmian z innego urządzenia (`409 Conflict`).
Endpointy kolejki:
- `GET /api/schedule` — pobranie aktualnej kolejki konta i numeru wersji,
- `PUT /api/schedule` — zapis zatwierdzonej kolejki z kontrolą wersji,
- `PATCH /api/schedule/assignments/{id}/status` — transakcyjna zmiana statusu
  przydziału (`Zaplanowane`, `Drukuje`, `Ukonczone`, `Nieudane`) z jednoczesną
  aktualizacją statusu drukarki (`Drukuje` ↔ `Aktywna`),
- `POST /api/schedule/assignments/{id}/reorder` — ręczna zmiana kolejności
  sąsiednich zaplanowanych zadań na drukarce,
- `POST /api/schedule/assignments/{id}/move` — ręczne przeniesienie zadania na
  inną kompatybilną drukarkę,
- `POST /api/schedule/printers/{id}/breakdown` — wyłączenie awaryjnej drukarki
  (`Nieaktywna`) i automatyczne przeplanowanie jej niezakończonych zadań na
  pozostałe zgodne urządzenia,
- `GET /api/stats?days=30` — statystyki wykorzystania drukarek, materiałów,
  skuteczności oraz historia ukończonych i nieudanych wydruków z tabeli
  `historia_wydrukow`.

## Wdrożenie na Raspberry Pi

Gotowy plik usługi `systemd` (`kalkulator3d-api.service`), szablon `api.env`,
konfiguracje Caddy/Nginx oraz skrypt instalacyjny znajdują się w katalogu
[deploy/raspberry-pi](deploy/raspberry-pi/README.md).

Starszą lokalną kolejkę z pliku urządzenia można jednorazowo zaimportować na
konto z ekranu Kolejka.
