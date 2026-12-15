---
title: Wiersz poleceń
slug: wiersz-polecen
seoTitle: Wiersz poleceń vpl - run, device preview, device create
description: "Każde polecenie vpl, wiersza poleceń Virtual Peripheral Lab: uruchomienie scenariusza, podgląd i tworzenie urządzenia, JUnit XML i co trafia na który kanał."
lead: "`vpl.exe` robi wszystko, co robi okno. Mówi tylko po angielsku, żeby skrypt czytał go tak samo na każdej maszynie."
translatedFrom: "e43d0f628882"
---

## Co wypisuje --help

{{< cli-help >}}

## Polecenia

- **`vpl run <plik-scenariusza>`** - uruchamia scenariusz. Z `--launch-profile` tworzy urządzenie, pyta, zanim uruchomi Twój program, wstrzykuje awarie w trakcie jego pracy i zwalnia urządzenie, gdy program się zakończy. Bez profilu tylko czyta scenariusz i niczego nie tworzy.
- **`--launch-profile <ścieżka>`** - [profil uruchomienia](/docs/launch-profile/), który wskazuje Twój program.
- **`--allow-launch`** - zgoda dana z góry, dla sesji, w której nikt nie może odpowiedzieć.
- **`--junit <ścieżka>`** - zapisuje przebieg także jako raport JUnit XML. `--junit -` wysyła go na standardowe wyjście zamiast raportu JSON.
- **`vpl device preview <plik-scenariusza>`** - urządzenie opisane w scenariuszu, jako JSON, bez tworzenia czegokolwiek.
- **`vpl device create <plik-scenariusza>`** - tworzy urządzenie, sprawdza, że Windows je widzi, i znowu je zwalnia.

Urządzenie powstaje tylko wtedy, gdy polecenie o nie prosi: `vpl device create` albo `vpl run` z profilem uruchomienia. Podgląd i odczyt scenariusza nie wymagają uprawnień administratora i niczego na maszynie nie zmieniają.

## Kanały

Raport JSON idzie na standardowe wyjście, a wszystko, co czyta człowiek, na standardowe wyjście błędów, więc `vpl run ... > report.json` trzyma te dwa osobno. To, co wypisuje Twój program, pojawia się na standardowym wyjściu błędów razem z dziennikiem przebiegu i nigdy w raporcie.

## Kody wyjścia

Każde zakończenie ma własny kod. [Kody wyjścia](/docs/exit-codes/) mają tabelę z tym, co każdy znaczy.
