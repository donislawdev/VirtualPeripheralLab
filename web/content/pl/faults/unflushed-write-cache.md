---
title: unflushed-write-cache
codeTitle: true
seoTitle: Test utraty danych z zapisów, których nie zrzucono
description: "Wirtualny pendrive trzyma każdy zapis w pamięci podręcznej i traci to, czego nie zrzucono, gdy znika. Znajdź zapis zgłoszony, zanim trafił na nośnik."
lead: "Urządzenie potwierdza każdy zapis i trzyma go w pamięci podręcznej. To, czego nikt nie kazał zrzucić, przepada, gdy urządzenie znika na końcu przebiegu - jakby pendrive wyjęto zaraz po tym, jak Twoja aplikacja skończyła."
effect: "zapisy zostają w pamięci podręcznej, która przepada bez zrzucenia"
translatedFrom: "7a544374aa5f"
---

## Co widzi Twoja aplikacja

Nic, póki działa. Każdy zapis się udaje, każdy odczyt zwraca to, co zapisano. Strata przychodzi potem: gdy urządzenie znika, to, co było jeszcze w pamięci podręcznej, nigdy nie trafia na nośnik.

Żądanie zrzucenia zapisuje pamięć podręczną na nośnik. W Windows to `FlushFileBuffers`, a w .NET `FileStream.Flush(true)`. Zapis, który kończy się bez niego, powiedział *gotowe* o bajtach, które były tylko w pamięci podręcznej.

## Gdzie widać stratę

W tym, co mówi przebieg, nie na ekranie Twojej aplikacji. Reguła `unflushed-completion` jest złamana, gdy Twój program zakończył się normalnie i zostawił pliki, które zapisał, ale nie zrzucił, i podaje ich nazwy. W raporcie `bytesWrittenAfterLastFlush` mówi, ile bajtów każdego pliku to było, `faultUnflushedBytes`, ile potwierdzonych bajtów nigdy nie dotarło na nośnik, a `faultFlushRequests`, ile żądań zrzucenia dostało urządzenie.

**Użyj urządzenia wymiennego z exFAT albo FAT32.** Przy NTFS i na dysku stałym, który właśnie szyfruje, Windows wysyła własne żądania zrzucenia, więc dane, których aplikacja nie zrzuciła, i tak mogą być bezpieczne, a reguła mówi o tym, zamiast oceniać.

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
- Czy po zapisie, który nazywa skończonym, przebieg mówi, że reguła `unflushed-completion` została zachowana?

## Scenariusze, które jej używają

{{< scenarios-using "unflushed-write-cache" >}}
