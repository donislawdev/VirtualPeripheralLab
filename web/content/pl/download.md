---
title: Pobierz Virtual Peripheral Lab
linkTitle: Pobierz
slug: pobierz
seoTitle: Pobierz Virtual Peripheral Lab dla Windows 11
description: "Pobierz Virtual Peripheral Lab dla Windows 11: okno i wiersz poleceń w jednym archiwum albo sam wiersz poleceń dla agenta CI. Niczego nie trzeba instalować."
lead: "Pobierz archiwum ze [strony wydań](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest), rozpakuj je i uruchom. Niczego nie trzeba instalować, a oba programy mają w sobie własne środowisko .NET."
translatedFrom: "c976b09207d2"
---

## Pliki

{{< release-files >}}

Folder `scenarios` z repozytorium to biblioteka gotowych scenariuszy, a archiwum też go zawiera.

## Czego potrzebujesz

- **Windows 11, 64-bit.** Na nim zmierzono wszystko, co jest na tej stronie. Windows 10 i Windows Server nie były jeszcze sprawdzane, a zgłoszenie z któregoś z nich jest mile widziane.
- **Uprawnień administratora, żeby utworzyć urządzenie.** Windows podłącza urządzenie przez swoją usługę inicjatora iSCSI, a tylko administrator może ją uruchomić i dodać dysk. Uruchom okno albo terminal jako administrator. Bez tych uprawnień narzędzie mówi o tym i niczego nie tworzy. Podgląd i odczyt scenariusza nie wymagają żadnych uprawnień.
- **Inicjatora iSCSI Windows**, który jest częścią systemu. Narzędzie samo uruchamia jego usługę, jeśli nie działa.
- **Pamięci na urządzenie.** Urządzenie trzyma swoje bajty w pamięci, więc scenariusz z dyskiem 64 MB potrzebuje w trakcie przebiegu około 64 MB więcej.

Narzędzie nie przechowuje żadnych własnych ustawień i nie zapisuje żadnych plików poza raportami, o które poprosisz.

## Windows SmartScreen

Oba programy mają podpis Authenticode, więc Windows pokazuje wydawcę zamiast nieznanego. SmartScreen może mimo to ostrzegać przed zupełnie nową wersją, dopóki nie uruchomi jej dość osób. Tę reputację zdobywa się pobraniami, a podpis jej nie kupuje.

## Sprawdź pobrane pliki

Każde wydanie publikuje obok archiwów plik `SHA256SUMS`. W folderze z pobranymi plikami, w PowerShell:

{{< readme-code "### Check what you downloaded" 1 >}}

Każdy wiersz dopasowuje cały wpis - skrót i nazwę pliku, przy której stoi - a nie szuka skrótu gdziekolwiek w pliku. Inaczej przeszedłby plik sum, który ma Twój skrót przy innej nazwie.

## Zbuduj ze źródeł {#zbuduj-ze-zrodel}

Z .NET 10 SDK w wersji 10.0.405 albo nowszej z pasma 10.0.400, na Windows:

{{< readme-code "## Building from source" 1 >}}

Testy nie tworzą żadnego urządzenia: odrzucają każde polecenie, które by je utworzyło. Urządzenie tworzą `vpl device create` i `vpl run --launch-profile` uruchomione przez Ciebie - najlepiej w maszynie wirtualnej, bo każdy przebieg podłącza do Windows prawdziwy dysk na cały swój czas.

## Dalej

[Pierwsze kroki](/docs/getting-started/) prowadzą od pobrania do pierwszego przebiegu.
