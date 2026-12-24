---
title: Format scenariusza
linkTitle: Napisz scenariusz
slug: format-scenariusza
seoTitle: Napisz scenariusz - awaria nośnika jako plik YAML
description: "Scenariusz to plik YAML z trzema częściami: jakie jest urządzenie, co się psuje i kiedy. Każde pole, co robi i czego scenariusz nigdy nie może zawierać."
lead: "Scenariusz to plik YAML z trzema częściami: jakie jest urządzenie, co się psuje i kiedy. Tester pisze go raz, a każdy może uruchomić go ponownie - na następnej wersji, na innej maszynie, w CI."
translatedFrom: "04b376688f6f"
---

## Cały scenariusz

To jest `scenarios/dying-pendrive.yaml` z biblioteki, taki jak w repozytorium:

{{< scenario-file "dying-pendrive.yaml" >}}

`scenarioSchema: 1` mówi, w której wersji formatu zapisano plik. Program, który zna tylko starszą wersję, odrzuca nowszy plik z kodem wyjścia `6`, zamiast go źle odczytać.

## Urządzenie

| Pole | Co to jest |
|---|---|
| `sizeBytes` | Ile bajtów mieści urządzenie. Trzyma je w pamięci, więc może mieć najwyżej około 2 GB |
| `sectorSize` | `512`, `512e` albo `4Kn` |
| `fileSystem` | `exFAT`, `NTFS`, `FAT32`, `FAT16`, `FAT12` albo `RAW`, gdy ma nie być żadnego |
| `removable` | `true` dla pendrive'a albo karty pamięci, `false` dla dysku stałego |
| `driveLetter` | `auto`, `none` albo litera |
| `volumeLabel` | Nazwa, którą Windows pokazuje dla woluminu |
| `declaredSizeBytes` | Urządzenie podaje inny rozmiar niż ten, który mieści - większy, jak podrabiany pendrive o wielkiej pojemności, albo mniejszy |

Urządzenia bez systemu plików albo bez litery i bez folderu program szukający miejsca na zapis by nie znalazł. Okno i wiersz poleceń ostrzegają przed tym przed przebiegiem.

## Oś czasu

Oś czasu to lista kroków, po kolei. Każdy mówi, kiedy się zaczyna i którą awarię włącza:

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

- **`on`** - `{ start: true }` dla awarii od pierwszej operacji albo `{ bytesWritten: N }` dla takiej, która zaczyna się, gdy urządzenie przyjmie N bajtów.
- **`apply`** - nazwa [awarii](/faults/).
- **`with`** - ustawienia samej awarii, na przykład `delayMs` dla `latency` albo `freeBytes` dla `no-space`. Strona każdej awarii je wymienia.
- **`modifiers`** - `frequency: { oneIn: N }` sprawia, że awaria trafia jedną operację na N, a nie każdą.

Po `write-protect`, `no-space` i `abrupt-disconnect` nie może stać nic, bo nośnik, który nie przyjmuje już bajtów, nigdy nie dojdzie do kolejnego progu. Scenariusz bez żadnych kroków to zdrowe urządzenie, punkt odniesienia, z którym porównasz przebieg z awarią.

## Blok meta

- **`name`** - pod tą nazwą scenariusz występuje wszędzie indziej.
- **`description`** - który prawdziwy problem odtwarza. To dzięki temu scenariusz jest wart zachowania, gdy jego autor zajmie się czymś innym.
- **`seed`** - liczba całkowita, wymagana nawet tam, gdzie nic nie jest losowe, żeby nic losowego w scenariuszu nigdy nie było nie do powtórzenia.

## Czego scenariusz nigdy nie może zawierać

Scenariusz nie może wskazać programu, jego argumentów, katalogu roboczego ani folderu na Twojej maszynie. Plik, który próbuje, jest odrzucany, zanim cokolwiek powstanie. Scenariusz od obcej osoby może więc opisać awarię, ale nigdy niczego nie uruchomi. Twój program uruchamia [profil uruchomienia](/docs/launch-profile/), Twój własny plik, którego narzędzie nigdy samo nie szuka.

Plik jest też odrzucany przed odczytem, z kodem wyjścia `22`, gdy jest za duży albo używa konstrukcji YAML, której scenariusz nie może zawierać.

## Gdy plik zostaje odrzucony

| Kod wyjścia | Co poszło nie tak |
|---|---|
| `3` | Plik jest wadliwy: zła składnia, pole w złym miejscu, nieznana nazwa awarii |
| `4` | Plik jest poprawny, ale tego, o co prosi, nie da się wykonać |
| `6` | Plik pochodzi z nowszej wersji formatu, niż rozumie ten program |
| `22` | Plik odrzucono przed odczytem |

Komunikat podaje pole i mówi, co wpisać zamiast. `vpl device preview <plik>` czyta scenariusz i pokazuje jego urządzenie, niczego nie tworząc, więc to najszybszy sposób na sprawdzenie pliku, który piszesz.

## Format może się jeszcze zmienić

Dopóki format nie zostanie ogłoszony jako stabilny, nowa wersja może go zmienić tak, że istniejące pliki przestaną działać. Każda taka zmiana jest wymieniona w [liście zmian](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md) i podnosi `scenarioSchema`, więc stary program odrzuca nowszy plik, zamiast go źle odczytać.
