# IPA dla Sideloadly

Workflow `.github/workflows/ios-ipa.yml` jest w głównym katalogu repozytorium.
Buduje projekt `KalkulatorDrukow3D/KalkulatorDrukow3D.csproj` na macOS dla
fizycznego urządzenia iOS (`ios-arm64`).

## Podpisywanie podczas instalacji

Workflow nie wymaga sekretów Apple. Usunięto walidację certyfikatów i ich import.
Nowa wersja nie używa wcześniej opisanych sekretów IOS_CERTIFICATE_BASE64,
IOS_CERTIFICATE_PASSWORD, IOS_PROVISIONING_PROFILE_BASE64 ani IOS_CODESIGN_KEY.

Wyłączamy podpisywanie (`EnableCodeSigning=false`) i wymaganie profilu
(`CodesignRequireProvisioningProfile=false`). Najpierw powstaje aplikacja .app,
następnie jest pakowana do archiwum ze strukturą `Payload/<nazwa>.app`
i rozszerzeniem `.ipa`. Workflow sprawdza platformę iPhoneOS i integralność ZIP.

IPA jest niepodpisany. Sideloadly podpisuje go kontem Apple podczas instalacji.

## Uruchomienie

1. Wypchnij nowy workflow do GitHuba.
2. Otwórz Actions → Build iOS IPA (.NET 10) → Run workflow.
3. Wybierz gałąź zawierającą nowy plik. Re-run jobs starego przebiegu korzysta
   ze starego workflow i może ponownie wymagać sekretów.
4. Pobierz artefakt `KalkulatorDrukow3D-iOS-IPA` i rozpakuj pobrany ZIP.
5. Otwórz znajdujący się w środku `KalkulatorDrukow3D-unsigned.ipa` w Sideloadly.
6. Wybierz telefon i konto Apple, a następnie uruchom instalację.
7. Jeśli iOS tego zażąda, zaufaj profilowi programisty i włącz tryb dewelopera.

## Opcjonalne zmienne repozytorium

W Settings → Secrets and variables → Actions → Variables można ustawić:

| Zmienna | Domyślnie | Znaczenie |
| --- | --- | --- |
| IOS_BUNDLE_ID | com.companyname.kalkulatordrukow3d | Identyfikator aplikacji |
| KALKULATOR_API_URL | *(brak — lokalny fallback)* | Publiczny adres HTTPS backendu kalkulatora (`KalkulatorApiBaseUrl`) |

## Przypięte wersje narzędzi

Workflow używa runnera `macos-26` oraz zgodnego zestawu:

- SDK .NET: `10.0.401`;
- workload set: `10.0.401` (iOS SDK `26.5.10318`);
- Xcode: `26.6`.

Wydanie https://github.com/dotnet/macios/releases/tag/dotnet-10.0.1xx-xcode26.5-10318
wskazuje workload set 10.0.401 jako zestaw dla Xcode 26.6.
Wcześniej automatycznie pobierany iOS SDK 27.1.10018 wymagał Xcode 27.1,
którego nie było na runnerze.

Workflow tworzy na czas kompilacji global.json, aby wymusić użycie wybranego
SDK nawet wtedy, gdy runner zawiera też nowsze wersje .NET. Nie dodaje tego
pliku do repozytorium i nie zmienia lokalnego środowiska Windows.

Te trzy wersje są zapisane bezpośrednio w sekcji env workflow i należy je
aktualizować razem. Zmienne repozytorium IOS_DOTNET_VERSION,
IOS_XCODE_VERSION i IOS_WORKLOAD_VERSION nie są już odczytywane.

## Połączenie z API

To kompilacja Release. Lokalny wyjątek certyfikatu w KalkulatorApiClient działa
tylko w Debug. Ustaw zmienną `KALKULATOR_API_URL` (przekazywaną jako
`KalkulatorApiBaseUrl`) na publiczny adres HTTPS backendu osiągalny z telefonu.
localhost na iPhonie oznacza telefon; 10.0.2.2 jest specjalnym
adresem emulatora Androida.

## Weryfikacja

Kompilację iOS trzeba sprawdzić przez uruchomienie nowego workflow na GitHubie,
a podpisywanie i instalację przez Sideloadly. Przygotowanie pliku na Windows
nie potwierdza wykonania tych etapów.

Dokumentacja:
- https://github.com/dotnet/macios/wiki/Project-file-properties
- https://sideloadly.io/
