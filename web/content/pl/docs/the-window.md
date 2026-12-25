---
title: Okno
slug: okno
seoTitle: Okno - scenariusz awarii nośnika bez terminala
description: "vpl-gui.exe: wybierz scenariusz i program, zatwierdź dokładne polecenie, śledź dziennik, zatrzymaj przebieg w każdej chwili i zapisz raport JSON albo JUnit XML."
lead: "`vpl-gui.exe` to ten sam silnik co wiersz poleceń, tylko z oknem. Wszystko, co robi okno, robi też wiersz poleceń."
translatedFrom: "deab73867a8f"
---

## Dwa ekrany

{{< not-in "0.4.5" >}}
**Wersja 0.4.5, czyli ta, którą dziś pobierzesz, ma jeden ekran, *Uruchom scenariusz*.** *Awarie ręcznie* będą w następnym wydaniu.
{{< /not-in >}}

U góry wybierasz, co chcesz zrobić:

- *Uruchom scenariusz* - narzędzie uruchamia Twój program i psuje urządzenie tak, jak mówi plik. O tym ekranie jest ta strona i na nim otwiera się okno.
- *Awarie ręcznie* - sam otwierasz dowolny program, a awarie włączasz i wyłączasz przyciskiem. Jak to zrobić, pokazują [Awarie ręcznie](/docs/faults-by-hand/).

Ekran można zmienić, gdy nie ma żadnego urządzenia. W trakcie przebiegu i dopóki trzymasz urządzenie, drugi ekran czeka.

## Uruchom scenariusz

Ekran prosi o cztery rzeczy:

- **Scenariusz** - plik YAML, który opisuje urządzenie i to, co się psuje. Okno pokazuje jego nazwę i opis zaraz po wybraniu.
- **Program** - plik `.exe`, który chcesz przetestować, albo [profil uruchomienia](/docs/launch-profile/), który go wskazuje razem z argumentami i katalogiem roboczym.
- **Folder dla urządzenia** - opcjonalnie. Urządzenie pojawia się wtedy w tym folderze, a nie tylko pod swoją literą dysku, więc program, który zapisuje do własnego folderu, trafia na psujące się urządzenie. [Gdzie zapisuje Twoja aplikacja](/docs/launch-profile/#gdzie-zapisuje-twoja-aplikacja) mówi, dlaczego to ważne.
- **Uruchom** - główna akcja.

Okno ostrzega przed przebiegiem, gdy urządzenie nie miałoby systemu plików albo nie miałoby ani litery, ani folderu, bo program szukający miejsca na zapis by go nie znalazł.

## Zatwierdź polecenie

Zanim cokolwiek powstanie, okno pokazuje dokładne polecenie, które za chwilę wykona, i czeka. Program, jego katalog roboczy i folder dla urządzenia są pokazane tak, jak je zapisano, z widocznymi znakami ukrytymi i jako bajty, więc nazwa, która tylko wygląda dobrze, nie prześlizgnie się.

{{< screen name="consent.png" alt="Ekran zgody Virtual Peripheral Lab po angielsku, z tytułem Start this program? Mówi, że jeszcze nic nie utworzono, i pokazuje program, jego katalog roboczy i folder, w którym pojawi się też urządzenie, każde tak, jak je zapisano, z widocznymi znakami ukrytymi i jako bajty, a pod spodem dwa przyciski - Start the program i Do not start." >}}

*Nie uruchamiaj* kończy przebieg, zanim cokolwiek powstanie.

## Patrz na przebieg

W trakcie przebiegu okno pokazuje jego dziennik, a pod nim to, co wypisuje Twój program. *Zatrzymaj* kończy Twój program razem z procesami, które uruchomił, i zwalnia urządzenie.

## Przeczytaj wynik

Gdy Twój program się zakończy, urządzenie znika, a karta wyniku mówi, co się stało: kod wyjścia, co zrobiła każda awaria, co Twój program zrobił na urządzeniu, jaką literę dysku miało urządzenie i werdykt każdej reguły z powodem.

{{< screen name="run-result.png" alt="Okno Virtual Peripheral Lab po angielsku, po przebiegu scenariusza dying-pendrive. Karta wyniku ma nagłówek Not judged, reguła nie miała czym ocenić, i pokazuje kod wyjścia 11, trzy zamówione i trzy wstrzyknięte awarie, co zrobiła każda z nich - opóźnione operacje, odrzucone zapisy, nośnik tylko do odczytu - własny kod wyjścia aplikacji, co zrobiły własne procesy aplikacji, literę dysku urządzenia i pierwsze reguły oznaczone jako zablokowane, każda z powodem." >}}

*Zapisz raport...* zapisuje przebieg jako JSON albo JUnit XML, te same raporty, które zapisuje wiersz poleceń. [Co mówi przebieg](/docs/reports/) wyjaśnia oba.

## Język i opcje startu

- `--language=pl` - okno po polsku. Domyślny jest angielski, niezależnie od języka Windows. Nazwy awarii i pola scenariusza zostają angielskie w każdym języku, bo podróżują w plikach scenariuszy.
- `--scenario=<ścieżka>` - otwiera okno z wczytanym już scenariuszem.
- `--screen=manual` - otwiera okno na ekranie *Awarie ręcznie*. Będzie w następnym wydaniu, razem z tym ekranem.
