---
title: Jak zrobić wirtualny pendrive w Windows 11
linkTitle: Wirtualny pendrive
slug: wirtualny-pendrive
seoTitle: Jak zrobić wirtualny pendrive w Windows 11 do testów
description: "Dysk wymienny w Windows 11 bez prawdziwego pendrive'a: co potrafi plik VHD, a czego nie, i wirtualny pendrive, który umie też zwolnić, zapełnić się i zawieść."
lead: "Potrzebujesz pendrive'a do testu, a nie masz go pod ręką, albo chcesz mieć taki sam na każdym komputerze. Windows sam potrafi utworzyć wirtualny dysk, ale nie wymienny."
translatedFrom: "eb4b0e046264"
---

## Co Windows potrafi sam

Zarządzanie dyskami tworzy wirtualny dysk twardy, czyli VHD: menu *Akcja*, a w nim *Utwórz wirtualny dysk twardy*. To jeden plik na Twoim dysku, który Windows pokazuje jako dysk z własną literą. [Kroki opisuje Microsoft](https://learn.microsoft.com/pl-pl/windows-server/storage/disk-management/manage-virtual-hard-disks).

**Windows traktuje go jak dysk stały, nie wymienny.** Zmierzyliśmy to w Windows 11. Programowi, który potrzebuje tylko kolejnej litery dysku, to nie przeszkodzi. Program, który szuka dysków wymiennych albo traktuje je inaczej, pendrive'a tam nie zobaczy.

Niektóre programy do otwierania obrazów dysków potrafią pokazać obraz jako dysk wymienny. OSFMount ma na przykład opcję *Mount as removable media*. Dostajesz wtedy zdrowy dysk.

## Wirtualny pendrive

[Virtual Peripheral Lab](/) to darmowy, otwarty program, który daje Windows 11 wirtualny pendrive na czas pracy Twojego programu. Pendrive ma system plików i literę, a Windows nazywa go wymiennym wszędzie, gdzie pytaliśmy: w `Get-Volume`, w `DriveInfo.DriveType` w .NET, w `Win32_DiskDrive` i w `Win32_LogicalDisk`.

Urządzenie opisuje krótki plik. To jest zdrowy pendrive 64 MB:

```yaml
device:
  sizeBytes: 67108864
  sectorSize: 512
  fileSystem: exFAT
  removable: true
  driveLetter: auto
```

To fragment scenariusza [`plain-pendrive`](/scenarios/plain-pendrive/), który dostajesz razem z programem. Żeby go uruchomić, otwórz terminal jako administrator:

```
vpl run scenarios/plain-pendrive.yaml --launch-profile my-app.yaml
```

Plik `my-app.yaml` mówi, który program uruchomić, a [profil uruchomienia](/docs/launch-profile/) pokazuje, jak go napisać. To samo zrobisz w oknie, bez terminala: [pierwsze kroki](/docs/getting-started/) prowadzą przez jedno i drugie.

`fileSystem` może też mieć wartość `FAT32` albo `NTFS`, a `removable: false` daje dysk stały.

## Czym ten pendrive nie jest

- **To nie jest urządzenie USB.** Windows podłącza go jako dysk przez iSCSI, wewnątrz Twojego komputera. Program, który zapisuje pliki, nie zauważy różnicy, ale program, który szuka sprzętu USB, na przykład po numerze producenta i produktu, go nie znajdzie.
- **Istnieje tylko wtedy, gdy działa Twój program.** Nie da się go jeszcze podłączyć i poklikać ręcznie.
- **Mieszka w pamięci**, więc może mieć najwyżej około 2 GB, a jego zawartość znika na końcu przebiegu.
- **Wymaga uprawnień administratora**, bo dodaje dysk do Windows.

## A teraz go zepsuj

Zdrowy wirtualny dysk to dopiero początek. Ten sam pendrive może też być:

- [wolny](/guides/slow-usb-drive/),
- [pełny](/guides/full-disk/),
- [zablokowany przełącznikiem](/scenarios/locked-memory-card/),
- [taki, który odrzuca zapisy](/faults/write-error/),
- [wyjęty w połowie zapisu](/guides/usb-drive-pulled-out/).
