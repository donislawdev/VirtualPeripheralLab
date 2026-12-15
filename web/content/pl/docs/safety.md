---
title: Jak chroni Twój komputer
linkTitle: Bezpieczeństwo
slug: bezpieczenstwo
seoTitle: Jak Virtual Peripheral Lab chroni Twoje prawdziwe dyski
description: "Dlaczego narzędzie nigdy nie dotyka Twoich dysków, dlaczego scenariusz nigdy niczego nie uruchomi, o co pyta przed startem programu i co zobaczy EDR."
lead: "Narzędzie, które podłącza dyski do Windows i uruchamia programy z uprawnieniami administratora, musi uważać na całą resztę. Oto zasady, których się trzyma, i jak je sprawdzić."
translatedFrom: "5533ed91cb6c"
---

## Twoje dyski nigdy nie są celem

Awarie, formatowanie i każdy zapis trafiają tylko na urządzenie utworzone przez ten sam przebieg. Zanim narzędzie zadziała na dysku, sprawdza, że to jest to urządzenie, po numerze seryjnym odczytanym przez ten sam uchwyt, przez który zaraz zadziała, a wszystko inne odrzuca z kodem wyjścia `20` - to reguła, nie ostrzeżenie.

Bajty urządzenia żyją w pamięci narzędzia. Na Twoje dyski nie trafia nic poza raportami, o które poprosisz, i folderem, który profil uruchomienia wskazuje dla urządzenia, a który przebieg tworzy tylko wtedy, gdy go nie ma, i potem znowu usuwa.

## Scenariusz niczego nie uruchomi

Scenariusz nie może wskazać programu, jego argumentów, katalogu roboczego ani folderu na Twojej maszynie. Plik, który próbuje, jest odrzucany, zanim cokolwiek powstanie. Scenariusz od obcej osoby może więc opisać awarię, ale nigdy niczego nie uruchomi.

Twój program uruchamia [profil uruchomienia](/docs/launch-profile/): Twój własny plik, którego narzędzie nigdy samo nie szuka. Wskazujesz go za każdym razem.

## Nic nie rusza bez „tak”

Zanim Twój program wystartuje, okno pokazuje dokładne polecenie, które za chwilę wykona, każdą część osobno, z widocznymi znakami ukrytymi i jako bajty, i czeka. W terminalu pyta, a każda odpowiedź inna niż yes jest odmową. W sesji, w której nie ma nikogo, kto by odpowiedział, przebieg, który uruchomiłby program, kończy się kodem wyjścia `21`, chyba że `--allow-launch` dało zgodę z góry.

## Nic z internetu

Bez telemetrii, bez sprawdzania aktualizacji, bez raportów o awariach, bez konta. Jedyne gniazdo, które narzędzie otwiera, to cel iSCSI urządzenia, na `127.0.0.1`, na czas przebiegu.

## Przebieg nie twierdzi więcej, niż zrobił

Awaria, która się nie włączyła, reguła, która nie mogła ocenić, urządzenie, które zostało podłączone - każde z nich jest nazwane na ekranie i w raporcie. Raport, który mówi coś, czego Twoja aplikacja nie zrobiła, to najgorszy błąd, jaki to narzędzie może mieć, a miejscem na niego są [zgłoszenia](https://github.com/donislawdev/VirtualPeripheralLab/issues).

## Antywirus i EDR

Narzędzie robi rzeczy, którym przyglądają się programy ochronne: uruchamia usługę, dodaje dysk do systemu, otwiera port na `127.0.0.1`, uruchamia program z uprawnieniami administratora i obserwuje operacje na plikach tego programu przez sesję zdarzeń jądra. EDR, który oznaczy część z tego, robi swoje.

Czego **nie** robi, żeby dało się to sprawdzić: niczego nie wstrzykuje do żadnego procesu, nie instaluje sterownika, niczego nie pakuje ani nie zaciemnia, nie zostawia po przebiegu żadnego własnego procesu i nie otwiera połączenia z inną maszyną. Ma otwarty kod na licencji GPL-3.0, a [oba programy możesz zbudować samodzielnie](/download/#zbuduj-ze-zrodel).

Jeśli Twoja polityka wymaga wyjątku, wyklucz oba programy po pliku, a nie folder. Na maszynie testowej albo agencie CI - a tam jest miejsce tego narzędzia - zwykle tyle wystarczy.

## Zgłaszanie problemu z bezpieczeństwem

Problemy z bezpieczeństwem zgłasza się przez [politykę bezpieczeństwa](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/SECURITY.md) repozytorium, a nie przez zgłoszenia.
