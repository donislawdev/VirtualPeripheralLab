---
title: Jak zasymulować pełny dysk w Windows
linkTitle: Pełny dysk
slug: pelny-dysk
seoTitle: Jak zasymulować pełny dysk w Windows
description: "Sprawdź, co zrobi program, gdy zabraknie miejsca, bez zapełniania własnego dysku: mały dysk wirtualny, przydział dysku albo pendrive pełny w połowie zapisu."
lead: "Nie zapełniaj własnego dysku, żeby się o tym przekonać. Razem z Twoim programem miejsca zabrakłoby wszystkiemu innemu na komputerze. Są trzy lepsze sposoby."
translatedFrom: "81c506d0dd37"
---

## Co powinien dostać Twój program

Na pełnym dysku Windows odpowiada na zapis błędem 112, `ERROR_DISK_FULL`: *Za mało miejsca na dysku.* C# przekazuje go jako `IOException`, Python jako `[Errno 28] No space left on device`, a Node.js jako `ENOSPC`. Porównanie jest w poradniku [błędy dysku w kodzie](/guides/disk-errors-in-code/).

Wszystkie trzy sposoby poniżej dają ten prawdziwy błąd, więc na potrzeby testu niczego w programie nie zmieniasz.

## Mały dysk wirtualny

Windows ma wszystko, czego tu trzeba:

1. Otwórz Zarządzanie dyskami jako administrator i wybierz *Akcja*, a potem *Utwórz wirtualny dysk twardy*. Wystarczy mały, 64 MB. [Najmniejszy, jaki Windows przyjmie, ma 3 MB](https://learn.microsoft.com/pl-pl/windows-server/storage/disk-management/manage-virtual-hard-disks).
2. Zainicjuj nowy dysk, utwórz na nim wolumin i nadaj mu literę, na przykład `V:`.
3. Sprawdź w Eksploratorze, ile jest wolnego miejsca, i zajmij większość jednym dużym plikiem. To polecenie tworzy plik 50 MB, w terminalu otwartym jako administrator:

```
fsutil file createnew V:\filler.bin 50000000
```

Tyle wystarczy, gdy dysk ma być pełny albo prawie pełny od początku. Dwie rzeczy są trudniejsze. Żeby miejsce skończyło się w połowie zapisu, musisz sam wyliczyć, ile go zostawić. A dysk zostaje na komputerze, dopóki go nie odłączysz i nie usuniesz jego pliku.

## Przydział dysku

Na dysku z NTFS administrator może ograniczyć, ile miejsca zajmie jeden użytkownik. Po przekroczeniu limitu użytkownik dostaje `ERROR_DISK_FULL`, [ten sam błąd co na pełnym dysku](https://learn.microsoft.com/windows/win32/fileio/user-level-administration-of-disk-quotas).

Limit dotyczy użytkownika, a nie Twojego programu, więc zatrzyma też wszystko inne, co ten użytkownik zapisuje na tym dysku. Użyj osobnego konta albo osobnego dysku.

## Pendrive, który zapełnia się w połowie zapisu

Pliki niszczy właśnie ten zapis, który nie udał się w połowie. [Virtual Peripheral Lab](/) daje Windows 11 [wirtualny pendrive](/guides/virtual-usb-drive/), uruchamia Twój program i zapełnia ten pendrive w wybranej przez Ciebie chwili. Scenariusz [`no-space-after-1mb`](/scenarios/no-space-after-1mb/) robi to po pierwszym megabajcie:

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: no-space
    with:
      freeBytes: 0
```

Uruchom go w terminalu otwartym jako administrator. `my-app.yaml` to [krótki plik, który wskazuje Twój program](/docs/launch-profile/):

```
vpl run scenarios/no-space-after-1mb.yaml --launch-profile my-app.yaml
```

Miejsce kończy się w tym samym punkcie w każdym przebiegu, a po przebiegu pendrive znika. Z `start: true` zamiast `bytesWritten` pendrive jest pełny, zanim Twój program ruszy.

## Niespodzianki na pełnym dysku

- **Niektóre zapisy dalej się udają.** NTFS trzyma pliki o wielkości kilkuset bajtów we własnym indeksie, więc malutki plik zapisze się na dysku bez wolnego miejsca. Test, który zapisuje jedną krótką linijkę, niczego nie dowodzi.
- **exFAT potrafi przyjąć jeszcze do około dwóch megabajtów.** Rezerwuje miejsce dla pliku, który rośnie, i oddaje je dopiero po jego zamknięciu.
- **Windows nie ma `/dev/full`.** W Linuksie [każdy zapis do tego pliku kończy się](https://man7.org/linux/man-pages/man4/full.4.html) takim błędem jak na pełnym dysku. Pokazuje to, jak program reaguje na błąd, ale nie to, co zostawia na dysku.

## Na co patrzeć

- Czy poprzednia wersja pliku dalej jest i czy się otwiera?
- Czy niedokończony plik zniknął, czy został i udaje dobry?
- Czy komunikat mówi, że dysk jest pełny, i który?
- Czy po zwolnieniu miejsca można spróbować ponownie bez utraty pracy?

Strona [`no-space`](/faults/no-space/) opisuje wszystkie ustawienia i ma przykład obsługi tego błędu w C#.
