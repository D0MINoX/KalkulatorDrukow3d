# KalkulatorDrukow3D (3DP-Studio)

Aplikacja wieloplatformowa **.NET 10 MAUI** (Android, Windows, iOS) wraz z backendem **ASP.NET Core Minimal API** do zarządzania parkiem drukarek 3D, pobierania zamówień ze sklepu internetowego 3D oraz automatycznego planowania kolejki produkcyjnej.

---

## Główne funkcje aplikacji

- **Pracownia (zarządzanie drukarkami 3D):**
  - dodawanie, edycja, usuwanie oraz zmiana statusu drukarek (*Aktywna / Nieaktywna / Drukuje*),
  - konfiguracja parametrów technicznych: obsługiwane materiały (PLA, PETG, ABS, ASA, TPU, PLA-CF, PETG-CF, nylon, PC i inne), wymienne średnice dysz (`0.2`, `0.4`, `0.6`, `0.8 mm`), aktualnie zamontowana dysza, pole robocze (`X / Y / Z`), zamknięta komora oraz obsługa druku wielokolorowego i liczby szpul.
- **Zamówienia ze sklepu 3D:**
  - pobieranie bieżących zamówień przez backend kalkulatora wraz ze szczegółami pozycji (plik modelu, materiał, kolor, liczba sztuk, wymiary, dysza, warstwa, wypełnienie, masa, przewidywany czas druku oraz ostrzeżenia magazynowe),
  - filtrowanie zamówień i automatyczne odświeżanie.
- **Automatyczna kolejka produkcji (harmonogram):**
  - sprawdzanie kompatybilności każdego zadania z dostępnymi drukarkami,
  - układanie harmonogramu z priorytetem rozpoczęcia wydruku do 48 h od zamówienia, kierowaniem długich wydruków (domyślnie od 6 h) na nocne okno startowe, oszczędzaniem drukarek z zamkniętą komorą i wielokolorem, bonusem za ciągłość materiału/dyszy oraz buforem przezbrojenia i opcjonalnymi godzinami pracy operatora,
  - wspólna kolejka zapisywana na serwerze (z kontrolą wersji), zarządzanie postępem (*Rozpocznij*, *Zakończ*, *Cofnij start*, *Nieudany*, *Ponów*), ręczna zmiana kolejności, przenoszenie zadań między drukarkami oraz obsługa awarii drukarki z automatycznym przeplanowaniem,
  - synchronizacja zmienionych statusów zamówień z powrotem do API sklepu.
- **Statystyki i historia wydruków:**
  - raporty dla okresów 7 / 30 / 90 dni: liczba ukończonych i nieudanych wydruków, skuteczność, łączny czas druku, obciążenie poszczególnych drukarek, zestawienie materiałów oraz lista ostatnich wydruków.
- **Konto i bezpieczeństwo:**
  - rejestracja i logowanie użytkownika (token Bearer ważny 8 godzin, hasła haszowane przez `PasswordHasher`),
  - szyfrowane przechowywanie hasła do API sklepu po stronie backendu (`ASP.NET Data Protection`), ograniczenie prób logowania (rate limiting) oraz biała lista dozwolonych adresów sklepów (`Shop:AllowedUrls`).

---

## Architektura i struktura repozytorium

Aplikacja kliencka nie łączy się bezpośrednio z bazą danych ani ze sklepem — cała komunikacja odbywa się przez backend kalkulatora:

```text
Aplikacja .NET MAUI (Android / Windows / iOS)
        │  HTTPS + Bearer Token
        ▼
Backend ASP.NET Core Minimal API (Kalkulator3D.Api)
   ├──▶ Baza MariaDB / MySQL (konta, drukarki, harmonogramy, historia wydrukow)
   └──▶ API Sklepu 3D (logowanie administratora, pobieranie zamówień, aktualizacja statusów)
```

Najważniejsze katalogi:
- `KalkulatorDrukow3D/` — projekt kliencki .NET 10 MAUI (widoki XAML, `Models/`, `Services/`, `ViewModels/`, `Resources/`)
- `KalkulatorDrukow3D/Backend/` — backend ASP.NET Core Minimal API (`Kalkulator3D.Api.csproj`, `Program.cs`, `Baza.cs`, `Kolejka.cs`, `Sklep.cs`, `Statystyki.cs`, `schema.sql`)
- `KalkulatorDrukow3D/docs/` — dokumentacja zgodności z diagramem klas
- `.github/workflows/` — budowanie niepodpisanego pliku `.ipa` dla iOS (Sideloadly) oraz weryfikacja kompilacji backendu

---

## Środowisko testowe (szybki start)

Aplikacja jest połączona z backendem kalkulatora oraz testową wersją sklepu 3D (bez płatności i adresów dostawy):

- **Strona testowa sklepu (dodawanie zamówień do kolejki):** https://test.3dpstudio.pl

### Gotowe konto testowe w aplikacji
- **E-mail użytkownika aplikacji:** `admin@test.3dpstudio.pl`
- **Hasło aplikacji:** `AdminTest3DP!2026`

### Tworzenie własnego konta w aplikacji
Możesz założyć własne konto na ekranie startowym (przycisk **Utwórz konto**, hasło min. 12 znaków). W polach połączenia ze sklepem podaj dane administratora środowiska testowego:
- **Adres API sklepu:** `https://test.3dpstudio.pl`
- **E-mail administratora sklepu:** `admin@test.3dpstudio.pl`
- **Hasło administratora sklepu:** `AdminTest3DP!2026`

### Jak przetestować przepływ zamówienia
1. Wejdź na **https://test.3dpstudio.pl**, wgraj dowolny plik `.stl` lub `.3mf` i poczekaj na automatyczną wycenę slicera.
2. Dodaj model do koszyka i kliknij **Złóż zamówienie testowe** → **Dodaj zamówienie do bazy (bez płatności)**.
3. Zaloguj się w aplikacji `KalkulatorDrukow3D`, dodaj drukarkę w zakładce **Drukarki**, a następnie przejdź do **Zamówienia** i **Kolejka** → **Przelicz kolejkę** oraz **Zatwierdź kolejkę**.

---

## Wymagania i budowanie ze źródeł

- **.NET 10 SDK** z zainstalowanym workloadem MAUI (`dotnet workload install maui`)
- **MariaDB / MySQL** (dla lokalnego uruchomienia backendu — schemat bazy znajduje się w `KalkulatorDrukow3D/Backend/schema.sql`)

### Uruchomienie backendu lokalnie
```bash
cd KalkulatorDrukow3D/Backend
dotnet run
```

### Kompilacja aplikacji klienckiej
```bash
# Windows
dotnet build KalkulatorDrukow3D/KalkulatorDrukow3D.csproj -f net10.0-windows10.0.19041.0

# Android (APK Release)
dotnet publish KalkulatorDrukow3D/KalkulatorDrukow3D.csproj -f net10.0-android -c Release -p:AndroidPackageFormat=apk
```

Wersja na **iOS (`.ipa`)** buduje się automatycznie przez GitHub Actions (`.github/workflows/ios-ipa.yml`) i jest dostępna do pobrania jako artefakt gotowy do wgrania przez Sideloadly.
