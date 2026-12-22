---
title: no-space
codeTitle: true
seoTitle: "Za mało miejsca na dysku: symulacja błędu 112"
description: "Zapełnij wirtualny pendrive w trakcie pracy aplikacji i zobacz, co zrobi z błędem 112, Za mało miejsca na dysku, na NTFS, exFAT albo FAT32."
lead: "Wolumin się zapełnia. Od początku to pendrive, który był pełny, zanim pojawiła się Twoja aplikacja, a od progu to taki, któremu miejsce kończy się w połowie zapisywania."
effect: "wolumin jest pełny"
translatedFrom: "e5f951f67c8e"
messages:
  - from: "ERROR_DISK_FULL · 112 · 0x80070070"
    text: "Za mało miejsca na dysku."
---

## Co widzi Twoja aplikacja

Zapis, który potrzebuje miejsca, kończy się błędem `ERROR_DISK_FULL` 112 z systemu plików - prawdziwym kodem, tym, który daje pełny pendrive, zmierzonym na NTFS, exFAT i FAT32. Wolumin zostaje pełny do końca przebiegu.

W .NET przychodzi jako `IOException`, którego `HResult` to `0x80070070`, a komunikat to ten, który podaje Windows, ze ścieżką. Na angielskim Windows brzmi on „There is not enough space on the disk.”

## W scenariuszu

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: no-space
    with:
      freeBytes: 0
```

- **`freeBytes`** - ile miejsca zostawić wolnego. Zero, które dostajesz też, gdy pominiesz ten wiersz, znaczy, że nic nie zostaje. Każda inna liczba zostawia tyle wolnego, zaokrąglone przez system plików w górę do całego klastra.

Awaria żyje w systemie plików, więc urządzenie musi go mieć: krok na urządzeniu bez `fileSystem` jest odrzucany. Po `no-space` nic nie może stać na osi czasu, bo pełny wolumin nie przyjmuje już prawie żadnych bajtów, a kolejny próg nigdy nie zostałby osiągnięty.

## Warto wiedzieć

- **Zero wolnego nie znaczy, że każdy zapis się nie uda.** NTFS trzyma pliki o wielkości kilkuset bajtów w swoim własnym indeksie i przyjmuje je na pełnym woluminie.
- **Na exFAT licz się z najwyżej około dwoma megabajtami więcej.** Otwarty i rosnący plik ma klastry zarezerwowane za swoim końcem, a exFAT oddaje je przy zamknięciu pliku. Aplikacja, która zapisuje w tej chwili, może je zużyć, zanim trafi na błąd 112. Wolumin zapełniony w jednej chwili przez dowolny inny program zachowuje się tak samo.
- **Możesz zobaczyć, czym zajęto miejsce.** Narzędzie kładzie w katalogu głównym woluminu ukryty plik systemowy o nazwie `vpl-no-space.ballast` i trzyma go otwartego do końca przebiegu. Zajmuje miejsce, niczego do niego nie zapisując, i jest usuwany na końcu przebiegu. Aplikacja, która listuje katalog główny razem z plikami ukrytymi, go zobaczy.

## Co sprawdzić w aplikacji

- Czy mówi, że dysk jest pełny, i który, zamiast nieznanego błędu?
- Czy zapis, który nie udał się w połowie, zostawia nienaruszoną poprzednią wersję pliku? Chroni ją zapis do pliku tymczasowego i podmiana oryginału dopiero wtedy, gdy zapis się udał.
- Czy sprząta niepełny plik, który zapisywała?
- Czy pozwala użytkownikowi zwolnić miejsce albo wybrać inne i spróbować ponownie?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 112) // ERROR_DISK_FULL
{
    // Keep the original, remove the partial file and say the disk is full.
}
```

## Scenariusze, które jej używają

{{< scenarios-using "no-space" >}}
