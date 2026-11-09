# Kalkulator druków 3D

Aplikacja .NET MAUI. Pierwszy etap obejmuje zarządzanie drukarkami:
- dodawanie, edycję i usuwanie z potwierdzeniem,
- materiały wybierane checkboxami z katalogu oraz własne pozycje,
- druk wielokolorowy i liczbę szpul,
- pole robocze X/Y/Z w mm, listę wymiennych dysz i zamkniętą komorę,
- statusy: aktywna, nieaktywna, drukuje,
- notatki oraz lokalny zapis JSON w katalogu danych aplikacji.
- ekran podglądu surowego JSON z kopiowaniem i udostępnianiem pliku.

Formularz wymaga nazwy, co najmniej jednego materiału, dodatnich wymiarów
i co najmniej jednej zaznaczonej dyszy. Wielokolor wymaga całkowitej liczby szpul >= 2.
Wartości dziesiętne można wpisywać z przecinkiem lub kropką.
Anulowanie formularza nie zmienia danych. Zapis najpierw tworzy plik
tymczasowy, a dopiero potem zastępuje plik docelowy.

## Struktura zgodna z zakresem diagramów

- Models/Drukarka.cs — tożsamość urządzenia, nazwa, model, status i notatki.
- Models/ParametryDrukarki.cs — możliwości technologiczne urządzenia.
- Services/DrukarkaService.cs — odczyt i zapis kolekcji drukarek.
- MainPage.xaml — lista urządzeń.
- PrinterEditorPage.xaml — formularz edycji i szablony checkboxów; PrinterEditorPage.xaml.cs — obsługa zdarzeń i walidacja.

Modele z diagramu są zdefiniowane w katalogu Models:
Drukarka, ParametryDrukarki, KonfiguracjaApi, Zamowienie, ZadanieDruku,
PrzydzialDruku i Harmonogram. Klasy danych są deklarowane jako sealed record,
tak jak dotychczasowy model drukarki.

Dokładne mapowanie pól, metod i relacji oraz uzasadnienie odstępstw: [docs/Zgodnosc-z-diagramem.md](docs/Zgodnosc-z-diagramem.md). Źródło draw.io odzyskano z metadanych PNG. Modele zostały skorygowane według rzeczywistej zawartości diagramu. Serwisy API i planowania pozostają do implementacji.

Do integracji potrzebna będzie specyfikacja API sklepu: adresy endpointów,
uwierzytelnianie, format zamówień, parametry wydruku i sposób aktualizacji statusu.
Obecna aplikacja nie pobiera zamówień ani nie wylicza harmonogramu.

## Uruchomienie

Otwórz projekt w Visual Studio z obsługą .NET MAUI i wybierz Windows Machine.
Kompilacja Windows:
dotnet build KalkulatorDrukow3D.csproj -f net10.0-windows10.0.19041.0

## Kontrola ręczna

1. Dodaj drukarkę z PLA i PETG, polem 220 × 220 × 250 oraz dyszą 0,4.
2. Włącz wielokolor, ustaw 4 szpule i zapisz.
3. Edytuj status na „Drukuje”, zapisz i sprawdź kartę na liście.
4. Uruchom aplikację ponownie — konfiguracja powinna pozostać.
5. Sprawdź odrzucenie pustej nazwy, pustej listy materiałów, zerowego
   wymiaru oraz jednej szpuli przy włączonym wielokolorze.
6. Anuluj zmianę nazwy — poprzednia nazwa powinna pozostać.
7. Anuluj usuwanie, a następnie potwierdź usunięcie.

## Platformy testowe

Priorytet: Android (Google Pixel 10 Pro) oraz iOS. Windows pozostaje
wspieraną dodatkową platformą. Nie stosujemy wymiarów ekranu zaszytych
pod jeden model telefonu; układ korzysta z jednostek niezależnych od pikseli.

Na telefonach sprawdzamy także:
- przewijanie formularza z otwartą klawiaturą i ukrywanie jej dotknięciem tła,
- wybór kilku dysz i zachowanie wyboru po ponownym uruchomieniu,
- nawigację wstecz bez zapisu i powrót po zapisaniu,
- orientację pionową i poziomą, większy rozmiar tekstu oraz jasny/ciemny motyw,
- dostępność przycisków przy pasku gestów i wycięciu ekranu.

Uruchamianie Androida: wybierz w Visual Studio cel Android oraz podłączone
urządzenie z włączonym debugowaniem USB lub emulator.
Testy iOS należy wykonywać w środowisku Apple z odpowiednim Xcode,
podpisywaniem i urządzeniem/symulatorem; kompilacja Windows nie potwierdza
działania wersji iOS.

## Katalog materiałów i dysz

Katalog to lista wyboru możliwości zadeklarowanych przez operatora,
nie automatyczna gwarancja kompatybilności. Warianty handlowe (PLA+, Silk,
Matte, Aero) nie mają jednego wspólnego profilu temperatur.
PLA Aero / LW-PLA jest zbiorczą kategorią lekkiego PLA, nie stwierdzeniem,
że produkty różnych producentów mają identyczne ustawienia.

Źródła:
- https://help.prusa3d.com/filament-material-guide
- https://help.prusa3d.com/article/prusa-nozzle-types-for-nextruder-printers_928993
- https://bambu-lab-global.myshopify.com/en-sg/products/pla-aero

Lista dysz: 0,2 / 0,25 / 0,3 / 0,4 / 0,5 / 0,6 / 0,8 / 1,0 mm.
Dawny NozzleDiameter jest migrowany do SrednicaDyszy, a NozzleDiameters do
SredniceDysz. Jeśli lista nie istnieje lub jest pusta, używana jest pojedyncza
SrednicaDyszy. Niestandardowe zapisane średnice i materiały
pozostają dostępne w formularzu. Zapis wymaga przynajmniej jednej dyszy.

Dodatkowe scenariusze kontroli:
- zaznacz 0,4 i 0,6 mm, zapisz, otwórz formularz ponownie,
- odznacz wszystkie dysze i sprawdź komunikat walidacji,
- otwórz starszy JSON z NozzleDiameter=0.6 bez NozzleDiameters,
- dodaj własny materiał, zapisz i sprawdź po ponownym uruchomieniu,
- anuluj zmianę checkboxów i sprawdź, że zapisany profil nie zmienił się.



