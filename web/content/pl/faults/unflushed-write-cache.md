---
title: unflushed-write-cache
codeTitle: true
seoTitle: Test utraty danych z zapisów, których nie zrzucono
description: "Wirtualny pendrive trzyma każdy zapis w pamięci podręcznej i traci to, czego nie zrzucono, gdy znika. Znajdź zapis zgłoszony, zanim trafił na nośnik."
lead: "Urządzenie potwierdza każdy zapis i trzyma go w pamięci podręcznej. To, czego nikt nie kazał zrzucić, przepada, gdy urządzenie znika na końcu przebiegu - jakby pendrive wyjęto zaraz po tym, jak Twoja aplikacja skończyła."
effect: "zapisy zostają w pamięci podręcznej, która przepada bez zrzucenia"
translatedFrom: "229d28400886"
---

## Co widzi Twoja aplikacja

Nic, póki działa. Każdy zapis się udaje, każdy odczyt zwraca to, co zapisano. Strata przychodzi potem: gdy urządzenie znika, to, co było jeszcze w pamięci podręcznej, nigdy nie trafia na nośnik.

Żądanie zrzucenia zapisuje pamięć podręczną na nośnik. W Windows to `FlushFileBuffers`, a w .NET `FileStream.Flush(true)`. Zapis, który kończy się bez niego, powiedział *gotowe* o bajtach, które były tylko w pamięci podręcznej.

## Gdzie widać stratę

W tym, co mówi przebieg, nie na ekranie Twojej aplikacji. Reguła `unflushed-completion` jest złamana, gdy Twój program zakończył się normalnie i zostawił pliki, które zapisał, ale nie zrzucił, i podaje ich nazwy. W raporcie `bytesWrittenAfterLastFlush` mówi, ile bajtów każdego pliku to było, `faultUnflushedBytes`, ile potwierdzonych bajtów nigdy nie dotarło na nośnik, a `faultFlushRequests`, ile żądań zrzucenia dostało urządzenie.

{{< not-in "0.4.5" >}}
**Reguły `data-integrity`, opisanej niżej, nie ma w wersji 0.4.5**, czyli tej, którą dziś pobierzesz. Będzie w następnym wydaniu. W niektórych kompilacjach Windows 11 wersja 0.4.5 nie widzi też plików Twojego programu i mówi wtedy, że `unflushed-completion` nie dało się ocenić.
{{< /not-in >}}

Reguła `data-integrity` mówi, ile to kosztowało: których plików nie ma po ponownym włożeniu urządzenia, które są w starszej wersji, a które straciły część treści.

**Zapis przez plik tymczasowy może zgubić zmianę nazwy.** Na exFAT i FAT32 program może zapisać plik tymczasowy, zrzucić go, zmienić jego nazwę na nazwę starego i mimo to zostawić urządzenie bez nowego pliku pod tą nazwą. Zmiana nazwy to własny wpis systemu plików i nikt go nie zrzucił. `unflushed-completion` jest w takim przebiegu zachowana, bo każdy plik został zrzucony, a `data-integrity` jest złamana.

**Użyj urządzenia wymiennego z exFAT albo FAT32.** Przy NTFS i na dysku stałym, który właśnie szyfruje, Windows wysyła własne żądania zrzucenia, więc dane, których aplikacja nie zrzuciła, i tak mogą być bezpieczne, a reguła mówi o tym, zamiast oceniać.

**W Windows Server 2025 użyj dysku stałego.** Od urządzenia wymiennego ten system żąda, żeby każdy zapis od razu trafił na nośnik, więc nic nie czeka w pamięci podręcznej i nic nie przepada. Przy `removable: false` awaria działa tak, jak opisano tutaj.

**Zrzucenie i zamknięcie ratuje plik, nie wolumin.** Plik zrzucony przed zamknięciem jest na nośniku. Własne wpisy systemu plików, zapisane po tym zrzuceniu i przez nikogo niezrzucone, mogą jeszcze być w pamięci podręcznej, więc przebieg, w którym Twoja aplikacja zrzuciła wszystko, może dalej pokazać kilka kilobajtów niezrzuconych.

## W scenariuszu

```yaml
timeline:
  - on: { start: true }
    apply: unflushed-write-cache
```

`unflushed-write-cache` nie ma własnych ustawień. Urządzenie zgłasza pamięć podręczną zapisu od chwili podłączenia, bo Windows wysyła żądanie zrzucenia tylko do urządzenia, które mówi, że ma co zrzucać.

## Co sprawdzić w aplikacji

- Czy zrzuca to, co obiecała zachować, zanim powie użytkownikowi, że zapis jest gotowy?
- Jeśli zapisuje przez plik tymczasowy i zmianę nazwy, czy zrzuca nowy plik, zanim zmiana nazwy zastąpi nim stary?
- Czy po zapisie, który nazywa skończonym, przebieg mówi, że reguły `unflushed-completion` i `data-integrity` zostały zachowane?

## Scenariusze, które jej używają

{{< scenarios-using "unflushed-write-cache" >}}
