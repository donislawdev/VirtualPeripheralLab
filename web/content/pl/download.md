---
title: Pobierz Virtual Peripheral Lab
linkTitle: Pobierz
slug: pobierz
seoTitle: Pobierz Virtual Peripheral Lab dla Windows 11
description: "Pobierz Virtual Peripheral Lab dla Windows 11: instalator, okno i wiersz poleceń w jednym archiwum albo sam wiersz poleceń dla agenta CI."
lead: "Pobierz instalator albo archiwum ze [strony wydań](https://github.com/donislawdev/VirtualPeripheralLab/releases/latest). Archiwum nie wymaga instalacji - rozpakuj je i uruchom - a oba programy mają w sobie własne środowisko .NET."
translatedFrom: "58f3cba14e3e"
---

## Pliki

{{< release-files >}}

Folder `scenarios` z repozytorium to biblioteka gotowych scenariuszy, a każdy z plików powyżej też go zawiera.

## Instalator czy archiwum

Instalator umieszcza oba programy i bibliotekę scenariuszy w `Program Files\Virtual Peripheral Lab` dla każdego konta na komputerze, dodaje skrót do okna w menu Start i wpisuje `vpl` do ścieżki PATH komputera, więc polecenie działa w nowym terminalu. Odinstalowanie usuwa to wszystko, a zapisane raporty zostają tam, gdzie je zapisano. Skrót w menu Start otwiera okno bez uprawnień administratora - żeby utworzyć urządzenie, wybierz z jego menu *Uruchom jako administrator*.

Archiwum rozpakowuje się do folderu, z którego uruchamiasz programy. Nie rozdzielaj tego folderu: okno wczytuje pięć bibliotek WPF leżących obok niego i bez nich się nie uruchomi.

**Trzymaj narzędzie w folderze, który może zmieniać tylko administrator.** Żeby utworzyć urządzenie, uruchamiasz je jako administrator, a ono, jak większość programów, ufa temu, co leży obok niego: biblioteka dołożona do jego folderu albo podmieniony program też działałyby z uprawnieniami administratora. Instalator używa `Program Files`, czyli właśnie takiego folderu. Archiwum rozpakowane do Pobranych albo na pulpit nie ma tej ochrony, bo tam mógłby to zrobić każdy program z Twojego konta.

**Przed aktualizacją zamknij okno i każde `vpl`.** Instalator niczego nie zamyka, a kopia zostawiona w działaniu może w trakcie przebiegu zatrzymać się z błędem i zostawić podłączone urządzenie.

## Czego potrzebujesz

- **Windows 11, 64-bit.** Na nim zmierzono większość tego, co jest na tej stronie. W naszych próbach działał też w Windows Server 2025. Windows 10 i starsze serwery nie były jeszcze sprawdzane, a zgłoszenie z nich jest mile widziane.
- **Uprawnień administratora, żeby utworzyć urządzenie.** Windows podłącza urządzenie przez swoją usługę inicjatora iSCSI, a tylko administrator może ją uruchomić i dodać dysk. Uruchom okno albo terminal jako administrator. Bez tych uprawnień narzędzie mówi o tym i niczego nie tworzy. Podgląd i odczyt scenariusza nie wymagają żadnych uprawnień.
- **Inicjatora iSCSI Windows**, który jest częścią systemu. Narzędzie samo uruchamia jego usługę, jeśli nie działa.
- **Pamięci na urządzenie.** Urządzenie trzyma swoje bajty w pamięci, więc scenariusz z dyskiem 64 MB potrzebuje w trakcie przebiegu około 64 MB więcej.

Narzędzie nie przechowuje żadnych własnych ustawień i nie zapisuje żadnych plików poza raportami, o które poprosisz.

## Windows SmartScreen

Oba programy i instalator mają podpis Authenticode ze znacznikiem czasu, więc Windows pokazuje wydawcę zamiast nieznanego. SmartScreen może mimo to ostrzegać przed zupełnie nową wersją, dopóki nie uruchomi jej dość osób. Tę reputację zdobywa się pobraniami, a podpis jej nie kupuje.

## Sprawdź pobrane pliki

Każde wydanie publikuje plik `SHA256SUMS`, a obok każdego pliku wykaz składników z listą wszystkiego, co w nim napisał ktoś inny, wraz z podpisanym poświadczeniem tego wykazu. W folderze z pobranymi plikami, w PowerShell, uruchom wiersze dla plików, które pobrano:

{{< readme-code "### Check what you downloaded" 1 >}}

Pierwsze trzy wiersze dopasowują cały wpis - skrót i nazwę pliku, przy której stoi - a nie szukają skrótu gdziekolwiek w pliku. Inaczej przeszedłby plik sum, który ma Twój skrót przy innej nazwie. Ostatnie trzy wymagają [GitHub CLI](https://cli.github.com/) i sprawdzają poświadczenie z plikiem `.sigstore.json` leżącym obok każdego pobranego pliku. Nie usuwaj z nich `--predicate-type`: bez tej opcji narzędzia szukają innego rodzaju poświadczenia i nie znajdują żadnego.

## Zbuduj ze źródeł {#zbuduj-ze-zrodel}

Z .NET 10 SDK w wersji 10.0.405 albo nowszej z pasma 10.0.400, na Windows:

{{< readme-code "## Building from source" 1 >}}

Testy nie tworzą żadnego urządzenia: odrzucają każde polecenie, które by je utworzyło. Urządzenie tworzą `vpl device create` i `vpl run --launch-profile` uruchomione przez Ciebie - najlepiej w maszynie wirtualnej, bo każdy przebieg podłącza do Windows prawdziwy dysk na cały swój czas.

## Dalej

[Pierwsze kroki](/docs/getting-started/) prowadzą od pobrania do pierwszego przebiegu.
