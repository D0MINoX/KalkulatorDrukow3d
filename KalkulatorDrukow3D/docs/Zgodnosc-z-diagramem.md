# Zgodność modeli z diagramem

Źródło: diagram-klas.drawio odzyskany bez zmian z metadanych PNG użytkownika.
Pełny odczyt nazw i pól: diagram-klas-odczyt.md.
Poprzednie stwierdzenie, że diagram nie zawiera pól i metod, było błędne:
ciemny podgląd PNG ukrywał tekst. Poniższe zmiany wynikają z odczytu XML.

## Przywrócone elementy

| Klasa | Pola diagramu w kodzie | Metody |
|---|---|---|
| Drukarka | Id, Nazwa, Status, Parametry | ZmienStatus |
| ParametryDrukarki | Szerokosc, Glebokosc, Wysokosc, Materialy, Wielokolor, IloscSzpul | AktualizujParametry |
| Zamowienie | Id, NumerZewnetrzny, TerminRealizacji, Status | ZmienStatus |
| Harmonogram | Id, DrukarkaId, ListaPrzydzialow | DodajPrzydzial, UsunPrzydzial |
| PrzydzialDruku | Id, DataRozpoczecia, DataZakonczenia | ZmienTermin |
| ZadanieDruku | Nazwa, Material, SzerokoscMm, GlebokoscMm, WysokoscMm, LiczbaSztuk, CzasDruku, Status | ObliczCzasDruku |
| KonfiguracjaApi | AdresApi, InterwalOdswiezania | ZapiszUstawienia |

Harmonogram dotyczy jednej drukarki, nie całej pracowni.
ListaPrzydzialow reprezentuje kompozycję harmonogramu i przydziałów.
PrzydzialDruku.Zadanie reprezentuje kompozycję przydziału i zadania.
W źródle romb relacji Zamowienie–ZadanieDruku znajduje się po stronie
ZadanieDruku. Odtworzono zatem ZadanieDruku.Zamowienie i usunięto wcześniejszą
Zamowienie.Zadania. Jest to nietypowa relacja biznesowa, lecz nie została
samowolnie odwrócona. Diagram nie określa krotności; pojedyncze właściwości
są przyjęciem implementacyjnym. Drukarka–Harmonogram jest odwzorowana przez
Harmonogram.DrukarkaId, bez drugiej referencji zwrotnej i cyklu w JSON.

## Różnice i uzasadnienie

- Literówki: Mteril → Material, UsunPrzydzil → UsunPrzydzial.
  numerZewnetrzny, zapiszUstawienia i nazwy wymiarów zapisano w PascalCase,
  końcówkę MM jako Mm. Znaczenie pozostaje bez zmian.
- Diagram nie podaje typów ani parametrów metod. Przyjęto Guid dla Id,
  decimal dla wymiarów w mm, DateTimeOffset dla dat, TimeSpan dla czasu,
  enum dla statusów i listy dla kolekcji. Wartości enum zamówień/zadań są
  nadal założeniem; trzy statusy drukarki pochodzą z diagramu przypadków użycia.
- Metody zmieniają obiekt. Pozostawiono deklaracje record, ponieważ używa
  ich działający formularz (kopiowanie przez with); record w C# jest klasą.
  Listy są mutowalne; nie jest to jeszcze model z pełną ochroną niezmienników.
- ObliczCzasDruku wymaga czasu jednej sztuki ze slicera i mnoży go przez
  LiczbaSztuk dla druku sekwencyjnego. Diagram nie określa algorytmu.
  Nie jest to oszacowanie z gabarytów ani czasu kilku sztuk drukowanych naraz.
  null oznacza brak oszacowania.
- ZapiszUstawienia przyjmuje Stream, żeby model nie zależał od ścieżek MAUI
  ani sam nie wybierał miejsca zapisu; metoda rzeczywiście serializuje dane.
- Harmonogram odrzuca duplikaty i nakładające się terminy przy dodawaniu.
  ZmienTermin w przydziale sprawdza kolejność dat, ale sprawdzenie kolizji po
  zmianie należy do przyszłego HarmonogramService.
- Pozostawiono Model i Notatki drukarki oraz ZamknietaKomora parametrów:
  istnieją w działającym formularzu jako dodatkowe dane urządzenia.
- SredniceDysz pozostaje zgodnie z późniejszym żądaniem użytkownika
  dotyczącym wymiennych dysz. SrednicaDyszy wskazuje wartość domyślną i jest
  również uzupełniana podczas migracji starszych zapisów.
- JSON parametrów używa bezpośrednio polskich nazw z diagramu: Materialy,
  Wielokolor, IloscSzpul, Szerokosc, Glebokosc i Wysokosc. Usunięto mapowanie
  tych właściwości na wcześniejsze angielskie klucze. Stare pliki zawierające
  Materials, Multicolor, SpoolCount, Width, Depth i Height wymagają migracji.
- Drukarka.Nazwa jest zapisywana bezpośrednio jako Nazwa. Usunięto wcześniejsze
  mapowanie na angielski klucz Name. DrukarkaService wykrywa stare klucze Name,
  Materials, Multicolor, SpoolCount, Width, Depth, Height, NozzleDiameters,
  NozzleDiameter, Enclosed i Notes, migruje je podczas odczytu i zapisuje plik
  ponownie z aktualnymi polskimi nazwami.
- Teksty kart drukarek znajdują się w DrukarkaListItemViewModel, a nie w modelu
  Drukarka. FilamentCatalog i modele wyboru są pomocnikami UI, nie klasami diagramu.

### Rozszerzenia wymagane przez sprawdzanie kompatybilności

ZadanieDruku otrzymało LiczbaKolorow, WymaganaSrednicaDyszy i
WymagaZamknietejKomory. Tych pól nie ma na diagramie klas, ale są potrzebne,
aby KompatybilnoscService mógł wykorzystać parametry drukarki dodane zgodnie
z wymaganiami aplikacji: wielokolor, liczbę szpul, wymienne dysze i komorę.
Brak wymaganej średnicy (null) oznacza, że zadanie nie narzuca konkretnej dyszy.
Sprawdzanie pola roboczego dopuszcza obrót modelu o 90 stopni w płaszczyźnie XY.
Status Drukuje lub Nieaktywna oznacza brak bieżącej dostępności do przydziału.

Usunięto wcześniejsze spekulacyjne dane: identyfikatory sklepu i konfiguracji
w zamówieniu, daty synchronizacji, globalną nazwę harmonogramu, rzeczywiste
czasy przydziału, czas przygotowania, identyfikatory i pliki zadania, kolory,
wymagania dyszy/komory zadania oraz rozszerzone ustawienia API.
Można je wprowadzić ponownie dopiero z uzasadnionym wymaganiem.

### Rozszerzenia wymagane przez planowanie kolejki

Dodano ZleceniePlanowania, OpcjePlanowania, WynikPlanowania oraz klasy wyników
pomocniczych. Nie zastępują one klas diagramu: przenoszą do HarmonogramService
dane potrzebne wyłącznie podczas obliczania planu, takie jak data utworzenia
zamówienia, cel rozpoczęcia do 48 godzin i przedział nocny 22:00–08:00.

ZadanieDruku otrzymało WymaganeMaterialy, ponieważ wielokolorowy plik 3MF może
używać kilku różnych rodzajów filamentu. Material pozostaje materiałem głównym
z diagramu, natomiast WymaganeMaterialy pochodzi z FilamentUsageJson i pozwala
sprawdzić każdy slot przed przydzieleniem drukarki.

HarmonogramService tworzy osobny Harmonogram dla każdej użytej drukarki.
Stosuje heurystykę, ponieważ globalnie optymalne planowanie wielu maszyn jest
problemem kombinatorycznym. Kolejność priorytetów to: ograniczenie przekroczeń
48 godzin od utworzenia zamówienia, zgodność, zachowanie wyspecjalizowanych
drukarek dla komory/wielokoloru, grupowanie zadań jednego zamówienia, nocny
start zadań od 6 godzin i możliwie wczesny start. Zadania bez czasu lub zgodnej
drukarki trafiają do jawnej listy Nieprzydzielone zamiast być pomijane.

## Serwisy

Wszystkie serwisy i metody z diagramu klas są zaimplementowane w katalogu `Services/`:

| Serwis na diagramie | Implementacja w kodzie | Metody z diagramu |
|---|---|---|
| `DrukarkaService` | `Services/DrukarkaService.cs` | `DodajDrukarkeAsync`, `EdytujDrukarkeAsync`, `UsunDrukarkeAsync`, `ZmianaStatusuAsync` (+ `LoadAsync`, `SaveAsync`, `DeleteAsync`, `ImportujLokalneAsync`) |
| `KompatybilnoscService` | `Services/KompatybilnoscService.cs` | `SprawdzKompatybilnosc` |
| `HarmonogramService` | `Services/HarmonogramService.cs` | `PrzydzielZadanie`, `GenerujHarmonogram`, `SprawdzTermin`, `PobierzHarmonogramDrukarki` (+ `UtworzOptymalnaKolejke`) |
| `ZamowienieService` | `Services/ZamowienieService.cs` | `OdswiezZamowieniaAsync`, `ZmianaStatusuAsync` (+ `ZmienStatusAsync`, `ZmienStatusyAsync`, `PrzygotujZlecenie`) |
| `SklepApiService` | `Services/KalkulatorApiClient.cs` | `PobierzZamowieniaAsync`, `AktualizujStatusAsync` (przemianowany na `KalkulatorApiClient`, ponieważ jest klientem API backendu kalkulatora) |

Nazwy oryginalne (w tym literówki z diagramu `UsunDrukrke`, `SprawdzKomptybilnosc`, `AktualizujSttusAsync`) zapisano w `diagram-klas-odczyt.md`.
