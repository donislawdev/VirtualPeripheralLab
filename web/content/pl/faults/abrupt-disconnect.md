---
title: abrupt-disconnect
codeTitle: true
notIn: "0.4.5"
seoTitle: "Symulacja pendrive'a wyrwanego w połowie zapisu"
description: "Wyrwij wirtualny pendrive, gdy aplikacja na nim zapisuje. Zobacz, co zrobi z błędami 1117 i 3, których plików potem brakuje i czy o tym powie."
lead: "Ktoś wyrywa pendrive, gdy Twoja aplikacja jeszcze na nim zapisuje. Przy zapisie, który przekracza próg, urządzenia już nie ma, a chwilę później Windows usuwa dysk razem z jego literą."
effect: "urządzenie znika w połowie zapisu"
translatedFrom: "3b07e83159ec"
messages:
  - from: "ERROR_IO_DEVICE · 1117 · 0x8007045D"
    text: "Nie można wykonać żądania z powodu błędu urządzenia We/Wy."
  - from: "ERROR_PATH_NOT_FOUND · 3 · 0x80070003"
    text: "System nie może odnaleźć określonej ścieżki."
---

## Co widzi Twoja aplikacja

Nie jeden błąd, tylko kilka po kolei, bo Windows potrzebuje do około dwóch sekund, żeby zabrać dysk:

| Kiedy | Co robi aplikacja | Co dostaje |
|---|---|---|
| W pierwszej chwili | zapisuje, czyta, zrzuca dane albo tworzy plik | `ERROR_IO_DEVICE` 1117 albo `ERROR_NO_SUCH_DEVICE` 433 |
| Mniej więcej wtedy, gdy dysk znika | otwiera plik, który tam jest | 1117 albo 433, a samo wywołanie może trwać około dwóch sekund |
| Później | używa pliku, który nadal ma otwarty | `ERROR_FILE_INVALID` 1006 |
| Później | używa dowolnej ścieżki na tym dysku | `ERROR_PATH_NOT_FOUND` 3 |

W .NET wszystkie przychodzą jako `IOException`, a ostatni jako jego podklasa `DirectoryNotFoundException`. Aplikacja, która obsługuje tylko pierwszy kod, sekundę później trafia na pozostałe. Czasem przychodzi kod pokrewny, na przykład `ERROR_DEV_NOT_EXIST` 55, `ERROR_NOT_READY` 21 albo `ERROR_MEDIA_CHANGED` 1110, więc każdy błąd dysku, którego już nie ma, traktuj tak samo.

## W scenariuszu

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: abrupt-disconnect
```

Żeby wyrwać pendrive przyciskiem i włożyć go z powrotem, użyj trybu [Awarie ręcznie](/docs/faults-by-hand/).

`abrupt-disconnect` nie ma własnych ustawień. Nic nie może po niej stać na osi czasu, bo nie ma już urządzenia, któremu mogłoby się coś przydarzyć.

## Co przebieg sprawdza potem

Gdy Twoja aplikacja się zakończy, przebieg na chwilę podłącza urządzenie z powrotem i patrzy, które z plików zapisanych przez aplikację na nim są. Plik, którego brakuje, jest wymieniony z nazwy w dzienniku, w oknie i w raporcie JSON.

Reguła `data-integrity` jest złamana, gdy takiego pliku nie ma, żaden błąd nie powiedział o tym aplikacji, a ona mimo to zakończyła się kodem 0.

**Zawartość plików nie jest porównywana.** Plik, który jest na miejscu, może być krótszy, niż powinien, albo pusty. Dlatego gdy niczego nie brakuje, reguła mówi, że nie mogła orzec, a nie że została zachowana.

## Warto wiedzieć

- **Windows najpierw formatuje urządzenie i to się liczy.** `bytesWritten` liczy każdy bajt, który przyjęło urządzenie. Na urządzeniu 64 MB formatowanie zajmuje około 55 KB na exFAT, kilka megabajtów na FAT32 i około 9 MB na NTFS. Przy niższym progu urządzenie zniknie, zanim ruszy Twoja aplikacja.
- **Najwięcej może stracić dysk stały z NTFS.** Zapisy na taki dysk Windows trzyma w pamięci i wysyła później. Przy `removable: false` i NTFS w jednym zmierzonym przebiegu przepadły wszystkie 34 pliki, które aplikacja zapisała i zamknęła bez błędu. Na wymiennym pendrivie z exFAT zamknięte pliki zostały na miejscu. Stały dysk z exFAT też gubi pliki: w Windows Server 2025 przepadł plik zamknięty 15 sekund przed zniknięciem dysku.
- **Plik zapisywany w tej chwili wraca ucięty albo pusty.** Dokładnie to zostawia po sobie prawdziwy wyrwany pendrive.
- **To nie to samo co `pulled-out-too-early`.** W tamtym scenariuszu aplikacja kończy pracę bez błędu, a to, czego nie zrzuciła, przepada później. Tutaj pendrive znika, gdy ona pracuje. Za tamtym scenariuszem stoi awaria [`unflushed-write-cache`](/faults/unflushed-write-cache/).

## Co sprawdzić w aplikacji

- Czy mówi, że dysku już nie ma, zamiast pokazać numer albo nic?
- Czy przerywa pracę, czy idzie po kolei przez resztę plików i na każdym dostaje błąd?
- Czy jej okno odpowiada podczas wywołania, które trwa dwie sekundy?
- Czy użytkownik może podłączyć dysk z powrotem i pracować dalej bez uruchamiania aplikacji od nowa?
- Czy nie nazywa ukończonym zapisu, którego nie mogła dokończyć?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) is 1117 or 433 or 1006 or 55 or 21 or 3)
{
    // The drive is gone. Stop, keep what is still in memory and ask for the drive.
}
```

## Scenariusze, które jej używają

{{< scenarios-using "abrupt-disconnect" >}}
