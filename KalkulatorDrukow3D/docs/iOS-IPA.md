# Budowanie IPA przez GitHub Actions

Workflow `.github/workflows/ios-ipa.yml` musi znajdować się w głównym katalogu
repozytorium, obok pliku rozwiązania. Projekt ma ścieżkę
`KalkulatorDrukow3D/KalkulatorDrukow3D.csproj` względem tego katalogu.

## Podpisywanie i instalacja na telefonie

Do standardowej instalacji na fizycznym iPhonie przygotuj certyfikat Apple
Distribution z kluczem prywatnym (eksport jako .p12 zabezpieczony hasłem) oraz
profil dystrybucji Ad Hoc. Profil musi zawierać UDID telefonu i odpowiadać
certyfikatowi oraz identyfikatorowi aplikacji. Ten sposób dystrybucji wymaga
Apple Developer Program.

`CodesignKey="-"` nie zastępuje podpisu Apple i profilu do instalacji na urządzeniu.
Plik IPA z profilem App Store służy do wysyłki do App Store Connect/TestFlight,
a nie do bezpośredniej instalacji tak jak IPA Ad Hoc. Workflow nie wysyła
automatycznie aplikacji do Apple.

W GitHub: Settings → Secrets and variables → Actions → Secrets ustaw:

| Sekret | Zawartość |
| --- | --- |
| IOS_CERTIFICATE_BASE64 | Cały plik .p12 zakodowany jako Base64 |
| IOS_CERTIFICATE_PASSWORD | Hasło eksportu pliku .p12 |
| IOS_PROVISIONING_PROFILE_BASE64 | Plik .mobileprovision zakodowany jako Base64 |
| IOS_CODESIGN_KEY | Pełna nazwa certyfikatu, np. Apple Distribution: Imię Nazwisko (TEAMID) |

Przykład w PowerShell: odczyt pliku i skopiowanie Base64 do schowka, bez
wypisywania certyfikatu w terminalu:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('C:\certyfikaty\distribution.p12')) | Set-Clipboard
[Convert]::ToBase64String([IO.File]::ReadAllBytes('C:\certyfikaty\app.mobileprovision')) | Set-Clipboard
```

Uruchom te polecenia osobno i po każdym wklej wynik do właściwego sekretu.
Nie umieszczaj certyfikatu, profilu ani hasła w repozytorium.

## Identyfikator i narzędzia

W zakładce Variables można ustawić `IOS_BUNDLE_ID`. Domyślnie odpowiada
projektowi: `com.companyname.kalkulatordrukow3d`. Musi pasować do profilu Apple.

Domyślnie workflow wybiera .NET `10.0.x`, workload maui-ios oraz
`latest-stable` Xcode dostępne na runnerze `macos-latest`. Najnowsze wersje
nie zawsze są zgodne ze sobą. Do powtarzalnych kompilacji ustaw razem:

- IOS_DOTNET_VERSION — konkretna wersja SDK .NET 10;
- IOS_WORKLOAD_VERSION — zgodny workload set;
- IOS_XCODE_VERSION — wersja wymagana przez dany workload, dostępna na runnerze.

Dobierz zestaw na podstawie informacji o wydaniu dotnet/macios:
https://github.com/dotnet/macios/releases

Instalujemy wyłącznie maui-ios. Podczas publikacji ograniczamy TargetFrameworks
do net10.0-ios, aby nie przywracać zależności Androida i Mac Catalyst.

## Uruchomienie

1. Wypchnij workflow i kod do repozytorium.
2. Ustaw sekrety i opcjonalne zmienne.
3. Otwórz Actions → Build iOS IPA (.NET 10) → Run workflow.
4. Po udanej kompilacji pobierz artefakt KalkulatorDrukow3D-iOS-IPA.
5. Rozpakuj archiwum artefaktu; w środku będzie podpisany plik .ipa.

Workflow uruchamia się również po zmianach projektu/workflow na main lub master.
Kolejne uruchomienia otrzymują kolejne numery kompilacji.

## Połączenie z API

IPA jest budowane w Release. Wyjątek dla lokalnego certyfikatu w SklepApiService
działa tylko w Debug. Do testowania tego IPA ustaw w aplikacji adres API
osiągalny z telefonu i certyfikat HTTPS zaufany na urządzeniu. localhost na
iPhonie oznacza telefon; adres 10.0.2.2 dotyczy emulatora Androida.

## Sprawdzenie

Workflow przygotowano na Windows. Rzeczywistą kompilację i podpis sprawdzi
dopiero GitHub Actions na macOS po skonfigurowaniu sekretów Apple.

Dokumentacja:
- https://learn.microsoft.com/dotnet/maui/ios/deployment/publish-cli?view=net-maui-10.0
- https://docs.github.com/en/actions/how-tos/deploy/deploy-to-third-party-platforms/sign-xcode-applications
