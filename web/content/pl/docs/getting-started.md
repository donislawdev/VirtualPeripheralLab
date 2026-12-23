---
title: Pierwsze kroki
slug: pierwsze-kroki
seoTitle: Pierwsze kroki - pierwszy psujący się wirtualny nośnik
description: "Pobierz Virtual Peripheral Lab, uruchom go jako administrator, puść scenariusz dying-pendrive na swoim programie i przeczytaj, co się stało. Około dwóch minut."
lead: "Od pobrania do pierwszego przebiegu w mniej więcej dwie minuty."
translatedFrom: "63e1d32bef07"
---

## Czego potrzebujesz

Komputera z Windows 11 64-bit, uprawnień administratora na nim i programu, który zapisuje pliki - tego, który chcesz przetestować. [Pobierz](/download/) instalator albo archiwum, które wystarczy rozpakować. Na komputerze, którego używasz też do innych rzeczy, bezpieczniejszy jest instalator - [wyjaśniamy dlaczego](/download/#instalator-czy-archiwum).

Tworzenie urządzenia wymaga uprawnień administratora, bo Windows podłącza je przez swoją usługę inicjatora iSCSI. Uruchom okno albo terminal **jako administrator**. Bez tych uprawnień narzędzie mówi o tym i niczego nie tworzy.

Najlepsze miejsce na to narzędzie to maszyna testowa albo wirtualna: każdy przebieg podłącza do Windows prawdziwy dysk na cały swój czas, a Twój program działa z uprawnieniami narzędzia.

## W oknie

1. Uruchom `vpl-gui.exe` jako administrator. Otwiera się na ekranie *Uruchom scenariusz*.
2. Wybierz scenariusz. `scenarios/dying-pendrive.yaml` jest dobry na początek: pendrive, który zwalnia, potem odrzuca zapisy, a na końcu przechodzi w tryb tylko do odczytu.
3. W polu *Program* wskaż plik `.exe`, który chcesz przetestować.
4. Naciśnij *Uruchom*. Zanim cokolwiek się zacznie, okno pokazuje dokładne polecenie, które za chwilę wykona, każdą część osobno, i czeka na Ciebie.
5. Zgódź się. Pojawia się urządzenie, startuje Twój program, a dziennik pokazuje na bieżąco, co się dzieje.

Gdy Twój program się zakończy, urządzenie znika, a karta wyniku mówi, co zrobiła każda awaria i co zrobił Twój program. *Zapisz raport...* zapisuje go jako JSON albo JUnit XML. [Okno](/docs/the-window/) pokazuje każdą część.

## Z wiersza poleceń

W terminalu otwartym jako administrator:

```
vpl device preview scenarios/dying-pendrive.yaml
vpl device create scenarios/dying-pendrive.yaml
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml
```

Pierwszy wiersz pokazuje urządzenie opisane w scenariuszu i niczego nie tworzy. Drugi je tworzy, sprawdza, że Windows je widzi, i znowu je zwalnia. Trzeci robi całość: urządzenie, Twój program, awarie i raport.

`my-app.yaml` to **profil uruchomienia**, Twój własny mały plik, który mówi, jak uruchomić testowany program:

{{< readme-code "## Two minutes with it" 2 >}}

`mountPath` umieszcza psujące się urządzenie także w tym folderze, więc to, co Twój program tam zapisze, trafia na nie. [Profil uruchomienia](/docs/launch-profile/) opisuje każde pole.

## Co mówi przebieg

Przebieg mówi wiersz po wierszu na standardowym wyjściu błędów, co zrobił. Ten pochodzi z maszyny testowej i jest skrócony tam, gdzie są kropki. Przebieg pisze po angielsku, żeby skrypt czytał go tak samo na każdej maszynie:

{{< readme-code "## Two minutes with it" 3 >}}

Liczby urządzenia obejmują to, co Windows sam zapisał na nowym urządzeniu. Wiersz o własnych procesach aplikacji pomija Windows i każdy inny program, więc to on mówi, co przeszedł Twój program. [Co mówi przebieg](/docs/reports/) omawia resztę.

## Dalej

- Wybierz inną awarię z [biblioteki scenariuszy](/scenarios/) albo zobacz [wszystkie awarie](/faults/).
- Napisz własny scenariusz według [formatu scenariusza](/docs/scenario-format/).
- Włącz go do potoku z pomocą [CI](/docs/ci/).
