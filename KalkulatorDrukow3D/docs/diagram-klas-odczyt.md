## Drukarka

Id
Nazwa
Status
Parametry


*ZmienStatus()

## ParametryDrukarki

Szerokosc
Glebokosc
Wysokosc
Materialy
Wielokolor
IloscSzpul




*AktualizujParametry()


## Zamowienie

Id
numerZewnetrzny
TerminRealizacji
Status


*ZmienStatus()


## Harmonogram

Id
DrukarkaId
ListaPrzydzialow


*DodajPrzydzial()
*UsunPrzydzil(id)

## PrzydzialDruku

Id
DataRozpoczecia
DataZakonczenia


*ZmienTermin()


## ZadanieDruku

Nazwa
Mteril
szerokoscMM
GlebokoscMM
wysokoscMM
LiczbaSztuk
CzasDruku
Status

*ObliczCzasDruku()


## KonfiguracjaApi

AdresApi
InterwalOdswiezania


*zapiszUstawienia()


## SklepApiService

*PobierzZamowieniaAsync()
*AktualizujSttusAsync()


## DrukarkaService

*DodajDrukarke()
*UsunDrukrke()
*EdytujDrukarke()
*zmianaStatusu()


## KompatybilnoscService

*SprawdzKomptybilnosc()

## HarmonogramService

*PrzydzielZadanie()
*GenerujHarmonogram()
*SprawdzTermin()
*PobierzHarmonogramDrukarki()


## ZamowienieService

*OdswiezZamowienia()
*ZmianaStatusu()
