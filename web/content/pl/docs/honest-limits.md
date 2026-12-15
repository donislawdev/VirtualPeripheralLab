---
title: Uczciwe ograniczenia
slug: ograniczenia
seoTitle: Uczciwe ograniczenia - czego narzędzie jeszcze nie umie
description: "Czego jeszcze nie zbudowano, co jest ograniczone z założenia i co Windows robi sam: jeszcze bez werdyktów, dwie awarie w planach, tylko pamięć masowa."
lead: "Narzędzie, które po cichu czegoś nie obejmuje, jest gorsze od takiego, które mówi, czego nie umie. Oto lista."
translatedFrom: "f9095c56bd76"
---

## Jeszcze nie zbudowane

- **Jeszcze bez werdyktów.** Raport ma dziewięć reguł - zignorowany błąd, burza ponowień, porzucony niepełny plik, wyciek uchwytu, brak komunikatu dla użytkownika, pozostawione pliki tymczasowe, zapis zgłoszony przed zrzuceniem, dane odczytane bez sprawdzenia i dane, które zmieniły się na nośniku. W przebiegu z Twoją aplikacją żadna z nich jeszcze nie przechodzi ani nie pada. Każda reguła, do której dochodzą awarie, mówi, że nie mogła ocenić, i dlaczego: większość potrzebuje progu, którego nikt jeszcze nie zmierzył, a zgadnięty dawałby fałszywe alarmy. Taki przebieg kończy się więc kodem wyjścia `11` i niesie dowody - co zrobiły awarie i co zrobiła Twoja aplikacja - zamiast werdyktu.
- **Jeszcze bez wyrwanego urządzenia i bez zwolnionego tempa.** `abrupt-disconnect` - pendrive wyrwany w połowie zapisu - i `slow-motion` - każda operacja rozciągnięta, żeby dało się obejrzeć pasek postępu i przycisk Anuluj, które Twoja aplikacja pokazuje zwykle przez ułamek sekundy - są w planach. Do tego czasu [`unflushed-write-cache`](/faults/unflushed-write-cache/) obejmuje dane, które nigdy nie zostały zrzucone, a [`latency`](/faults/latency/) spowalnia każdą operację o stałe opóźnienie.
- **Tylko pamięć masowa.** Klawiatur, myszy i portów szeregowych nie ma w tej wersji.
- **Formaty mogą się jeszcze zmienić.** Format scenariusza, raport JSON, kody wyjścia i wiersz poleceń mogą się zmienić tak, że istniejące pliki i skrypty przestaną działać, dopóki każde z nich nie zostanie ogłoszone jako stabilne. Każda taka zmiana jest wymieniona w [liście zmian](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md), a zmiana formatu scenariusza podnosi `scenarioSchema`, więc stary program odrzuca nowszy plik z kodem wyjścia `6`, zamiast go źle odczytać.

## Z założenia

- **Twoja aplikacja działa z uprawnieniami narzędzia, czyli jako administrator.** Narzędzie potrzebuje tych uprawnień, żeby utworzyć urządzenie, a program, który uruchamia, je dziedziczy. To nie jest piaskownica - testuj programy, którym ufasz na tyle, żeby uruchomić je jako administrator.
- **Urządzenie żyje na interfejsie pętli zwrotnej.** Narzędzie udostępnia je przez cel iSCSI na `127.0.0.1` na czas przebiegu, nigdy pod adresem osiągalnym z innej maszyny. Inny program na tej samej maszynie mógłby się do niego dostać, póki trwa przebieg.
- **Narzędzie zostawia działającą usługę inicjatora iSCSI**, jeśli musiało ją uruchomić, i o tym mówi. Zatrzymanie jej odłączyłoby każdą inną pamięć masową podłączoną przez nią na tej maszynie. Z tego samego powodu inicjator trzyma na swojej liście celów wpis dla urządzenia z przebiegu, dopóki ta usługa się nie uruchomi ponownie. Samego urządzenia już nie ma.
- **Urządzenie trzyma swoje bajty w pamięci**, więc może mieć najwyżej około 2 GB, a przebieg zużywa tyle pamięci, ile wynosi rozmiar urządzenia.
- **Jeden przebieg naraz na maszynie.** Gdy jeden przebieg trzyma urządzenie, drugi niczego nie tworzy i o tym mówi.

## Co Windows robi sam, a narzędzie podaje tak, jak jest

- **Windows sam zapisuje na nowym urządzeniu** - indeksowanie, porządki systemu plików, a na Windows szyfrującym dyski także szyfrowanie. Dlatego raport liczy osobno operacje urządzenia i własne pliki Twojej aplikacji.
- **Windows 11, który szyfruje dyski, może zaszyfrować urządzenie stałe** (`removable: false`) zaraz po jego pojawieniu się, zapisując dziesiątki megabajtów, zanim wystartuje Twoja aplikacja. Próg taki jak `bytesWritten` może wtedy przekroczyć Windows, a nie Twoja aplikacja. Każdy pendrive w bibliotece jest wymienny, a `plain-disk` to jedyne urządzenie stałe.
- **Windows pamięta urządzenie, które już widział** - jego literę dysku albo to, że jej nie miało - i nie zapomina go między przebiegami. Jeśli litera zachowuje się inaczej, niż mówi scenariusz, to pamięć maszyny, a dziennik mówi, co zrobił Windows.
