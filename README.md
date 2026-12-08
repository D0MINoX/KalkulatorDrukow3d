# KalkulatorDrukow3D

Wieloplatformowy system do zarządzania drukarnią 3D, integracji z zewnętrznym sklepem druku 3D oraz automatycznego planowania kolejki produkcyjnej.

Projekt składa się z aplikacji klienckiej **.NET 10 MAUI** (Android, Windows, iOS) oraz dedykowanego backendu **ASP.NET Core Minimal API** z bazą **MariaDB / MySQL**.

---

## Cel projektu

Aplikacja wspiera właściciela i operatorów drukarni 3D w codziennym planowaniu produkcji:
- utrzymuje rejestr drukarek 3D wraz z ich dokładnymi parametrami technicznymi,
- pobiera na bieżąco zamówienia z API sklepu 3D i analizuje wymagania każdego modelu,
- automatycznie dopasowuje zadania do kompatybilnych drukarek i układa optymalny harmonogram wydruków,
- pozwala zarządzać przebiegiem produkcji (start, zakończenie, awarie, przenoszenie zadań) i synchronizować statusy zamówień z powrotem do sklepu,
- gromadzi historię wydruków i generuje statystyki wykorzystania parku maszynowego.

---

## Stos technologiczny

| Warstwa | Technologie |
| --- | --- |
| **Aplikacja kliencka** | .NET 10, .NET MAUI (XAML + C#), Android, Windows (WinUI), iOS |
| **Backend API** | ASP.NET Core Minimal API (.NET 10), `MySqlConnector`, ASP.NET Data Protection, Bearer Token Auth, Rate Limiting |
| **Baza danych** | MariaDB / MySQL (`InnoDB`, kolumny JSON z walidacją `JSON_VALID`) |
| **CI/CD** | GitHub Actions (budowanie backendu oraz paczki `.ipa` dla iOS) |

---

## Architektura

Aplikacja kliencka nie łączy się bezpośrednio z bazą danych ani z API sklepu — cała komunikacja oraz logika dostępu przechodzi przez backend kalkulatora:

```text
Aplikacja .NET MAUI (Android / Windows / iOS)
        │  HTTPS + Bearer Token
        ▼
Backend ASP.NET Core Minimal API (Kalkulator3D.Api)
   ├──▶ Baza MariaDB / MySQL (konta, drukarki, harmonogramy, historia wydrukow)
   └──▶ Zewnętrzne API sklepu 3D (autoryzacja, pobieranie zamówień, aktualizacja statusów)
```

Takie rozdzielenie zapewnia:
- brak przechowywania poświadczeń do bazy i sklepu na urządzeniach mobilnych,
- współdzielenie jednego stanu drukarek i harmonogramu między wieloma urządzeniami użytkownika z kontrolą współbieżności (optimistic concurrency),
- centralną walidację dozwolonych adresów sklepów (`Shop:AllowedUrls`).

---

## Kluczowe funkcjonalności

### 1. Zarządzanie parkiem drukarek
- Pełny CRUD drukarek 3D (`Aktywna`, `Nieaktywna`, `Drukuje`).
- Parametry techniczne każdej maszyny:
  - katalog obsługiwanych filamentów (m.in. PLA, PETG, ABS, ASA, TPU, PLA-CF, PETG-CF, PA/Nylon, PC oraz własne materiały),
  - lista wymiennych średnic dysz (`0.2`, `0.4`, `0.6`, `0.8 mm`) oraz aktualnie zamontowana dysza,
  - pole robocze `X × Y × Z`,
  - zamknięta komora i obsługa druku wielokolorowego wraz z liczbą obsługiwanych szpul.

### 2. Sprawdzanie kompatybilności
Usługa `KompatybilnoscService` weryfikuje możliwość wykonania zadania na konkretnej drukarce pod kątem:
- dostępności (statusu) drukarki,
- obsługi wymaganego materiału (w tym wielu materiałów jednocześnie w druku wielokolorowym),
- wymiarów modelu względem pola roboczego,
- obsługi wymaganej średnicy dyszy i zamkniętej komory,
- obsługi wymaganej liczby kolorów / szpul.

### 3. Algorytm planowania kolejki (`HarmonogramService`)
Planista układa harmonogram dla wszystkich aktywnych drukarek z uwzględnieniem:
- priorytetu rozpoczęcia wydruku przed zadanym celem startu (domyślnie 48 h od zamówienia),
- kierowania długich wydruków (domyślnie od 6 h) w nocne okno startowe, o ile nie zagraża to terminowi realizacji,
- oszczędzania drukarek specjalistycznych (z komorą lub wielokolorem) dla zadań, które faktycznie ich wymagają,
- premii za ciągłość materiału i zamontowanej dyszy (ograniczenie przezbrojeń),
- konfigurowalnego bufora przezbrojenia między zadaniami oraz opcjonalnych godzin pracy operatora.

### 4. Obsługa produkcji i synchronizacja ze sklepem
- Zatwierdzanie kolejki jako wspólnego harmonogramu na serwerze (`wersja` + wykrywanie konfliktów edycji).
- Zmiana statusu zadań (`Zaplanowane` → `Drukuje` → `Ukonczone` / `Nieudane`), cofanie startu, ponawianie wydruku, ręczna zmiana kolejności oraz przenoszenie zadania na inną zgodną drukarkę.
- Obsługa awarii drukarki z automatycznym wyłączeniem maszyny i przeplanowaniem jej niezakończonych zadań na pozostałe urządzenia.
- Zbiorcza synchronizacja statusów zamówień z powrotem do API sklepu i ukrywanie zakończonych wydruków po potwierdzeniu.

### 5. Statystyki i historia wydruków
- Zestawienia dla zakresów `7 / 30 / 90` dni: liczba ukończonych i nieudanych wydruków, skuteczność, łączny czas druku, udział i obciążenie poszczególnych drukarek, podział wg materiałów oraz dziennik ostatnich wydruków.

### 6. Bezpieczeństwo
- Hasła kont kalkulatora haszowane przez `PasswordHasher`.
- Hasła do konta sklepu szyfrowane przez **ASP.NET Data Protection** z trwałym zapisem kluczy.
- Sesje oparte o tokeny Bearer (ważność 8 godzin, przechowywane wyłącznie w pamięci aplikacji).
- Ograniczenie liczby prób logowania i rejestracji (rate limiting) oraz biała lista dozwolonych adresów sklepów.

---

## Endpointy backendu (`Kalkulator3D.Api`)

| Obszar | Endpointy |
| --- | --- |
| **Konto** | `POST /api/account/register`, `POST /api/account/login`, `GET /api/account/me`, `PUT /api/account/shop` |
| **Drukarki** | `GET /api/printers`, `PUT /api/printers/{id}`, `POST /api/printers/import`, `DELETE /api/printers/{id}` |
| **Zamówienia** | `GET /api/orders`, `PATCH /api/orders/{id}/status`, `POST /api/orders/statuses` |
| **Kolejka** | `GET /api/schedule`, `PUT /api/schedule`, `PATCH /api/schedule/assignments/{id}/status`, `POST /api/schedule/assignments/{id}/reorder`, `POST /api/schedule/assignments/{id}/move`, `POST /api/schedule/printers/{id}/breakdown` |
| **Statystyki i stan** | `GET /api/stats`, `GET /health` |

---

## Struktura repozytorium

```text
KalkulatorDrukow3D/
├── .github/workflows/          # Workflowy CI/CD (build backendu i iOS .ipa)
└── KalkulatorDrukow3D/
    ├── Models/                 # Modele domenowe (Drukarka, ParametryDrukarki, Zamowienie, ZadanieDruku, Harmonogram, PrzydzialDruku)
    ├── Services/               # Logika biznesowa, klient API, kompatybilność i planista kolejki
    ├── ViewModels/             # Modele widoków list i statystyk
    ├── Resources/              # Style, kolory, czcionki i zasoby graficzne
    ├── Backend/                # ASP.NET Core Minimal API (Program.cs, Baza.cs, Kolejka.cs, Sklep.cs, Statystyki.cs, schema.sql)
    ├── docs/                   # Dokumentacja zgodności z diagramem klas
    └── *.xaml / *.xaml.cs      # Widoki MAUI (AccountPage, MainPage, PrinterEditorPage, OrdersPage, SchedulePage, StatisticsPage, ApiSettingsPage)
```

---

## Uruchomienie i budowanie lokalne

### Wymagania
- **.NET 10 SDK** wraz z workloadem MAUI (`dotnet workload install maui`)
- **MariaDB** lub **MySQL** (np. XAMPP lub serwer lokalny)

### 1. Baza danych i backend
1. Utwórz bazę i tabele na podstawie pliku [`KalkulatorDrukow3D/Backend/schema.sql`](KalkulatorDrukow3D/Backend/schema.sql).
2. Skonfiguruj połączenie z bazą (`ConnectionStrings:Kalkulator`) oraz listę dozwolonych adresów sklepu (`Shop:AllowedUrls`) w konfiguracji backendu lub zmiennych środowiskowych.
3. Uruchom API:
   ```bash
   cd KalkulatorDrukow3D/Backend
   dotnet run
   ```

### 2. Aplikacja kliencka (.NET MAUI)
```bash
# Windows
dotnet build KalkulatorDrukow3D/KalkulatorDrukow3D.csproj -f net10.0-windows10.0.19041.0

# Android (APK Release)
dotnet publish KalkulatorDrukow3D/KalkulatorDrukow3D.csproj -f net10.0-android -c Release -p:AndroidPackageFormat=apk
```

Paczka **iOS (`.ipa`)** dla instalacji przez Sideloadly jest budowana automatycznie w GitHub Actions (`.github/workflows/ios-ipa.yml`).
