---
title: dm-flakey, dm-delay i LazyFS w Windows
linkTitle: dm-flakey w Windows
slug: dm-flakey-w-windows
seoTitle: "dm-flakey i dm-delay w Windows: czego użyć zamiast nich"
description: "dm-flakey, dm-delay i LazyFS psują dysk w Linuksie i nie działają w Windows. Co robi to samo programowi dla Windows, funkcja po funkcji, i czego brakuje."
lead: "W Linuksie od lat są narzędzia, którymi zepsujesz dysk, spowolnisz go albo zgubisz zapisy. Żadne z nich nie zrobi tego programowi dla Windows. Oto, co zrobi, i czego jeszcze nie umie."
translatedFrom: "1756c3ab104f"
---

## Funkcja po funkcji

[Virtual Peripheral Lab](/) to darmowy, otwarty program dla Windows 11. Tworzy wirtualny dysk, uruchamia na nim Twój program i psuje dysk tak, jak opisano w pliku.

| W Linuksie | Co robi | W Windows, tym narzędziem |
|---|---|---|
| [dm-flakey](https://docs.kernel.org/admin-guide/device-mapper/dm-flakey.html), `error_writes` | zapisy się nie udają | [`write-error`](/faults/write-error/), każdy zapis albo jeden na N |
| dm-flakey, `error_reads` | odczyty się nie udają | jeszcze nie ma |
| dm-flakey, `drop_writes` | zapisy są pomijane bez błędu | najbliżej jest [`unflushed-write-cache`](/faults/unflushed-write-cache/), która gubi tylko to, czego nie zrzucono |
| dm-flakey, `corrupt_bio_byte` | zmienia się wybrany bajt | [`silent-corruption`](/faults/silent-corruption/), w miejscu, które wybiera narzędzie |
| [dm-delay](https://docs.kernel.org/admin-guide/device-mapper/delay.html) | odczyty, zapisy i zrzuty czekają | [`latency`](/faults/latency/), to samo opóźnienie dla odczytów i zapisów |
| [LazyFS](https://github.com/dsrhaslab/lazyfs) | przepadają zapisy, których nie zrzucono | [`unflushed-write-cache`](/faults/unflushed-write-cache/) |
| `/dev/full` | dysk jest zawsze pełny | [`no-space`](/faults/no-space/), od początku albo po podanej liczbie bajtów |

## Co działa inaczej

- **Kiedy zaczyna się awaria.** dm-flakey przełącza się między dobrym i złym dyskiem co podaną liczbę sekund. Tutaj awaria zaczyna się od pierwszej operacji albo po podanej liczbie zapisanych bajtów, więc w każdym przebiegu trafia w to samo miejsce, nawet na wolniejszym komputerze.
- **Co jest pod spodem.** dm-flakey i dm-delay działają na dysku, który już masz. Tutaj dysk jest nowy, mieszka w pamięci i ma najwyżej około 2 GB. Twoje dyski zostają nietknięte.
- **Co dostajesz na końcu.** Narzędzia z Linuksa psują dysk, a resztę zostawiają Tobie. To uruchamia też Twój program, liczy, co zrobił dysk i co przeszedł Twój program, i kończy się [kodem wyjścia dla CI](/docs/exit-codes/).

## Dlaczego nie z Linuksa ani z WSL

Narzędzia z Linuksa działają wewnątrz jądra Linuksa. Program dla Windows zapisuje przez Windows, więc jego zapisy nigdy przez nie nie przechodzą. Zepsuty dysk z Linuksa można udostępnić przez sieć, ale wtedy Twój program rozmawia z dyskiem sieciowym. Windows traktuje go inaczej niż zwykły dysk i Twój program być może też.

## Co ma sam Windows

Application Verifier od Microsoftu potrafi sprawić, że wywołania plikowe jednego programu [losowo się nie udają](https://learn.microsoft.com/windows-hardware/drivers/devtest/application-verifier-tests-within-application-verifier#low-resource-simulation). Nie potrzebuje wirtualnego dysku i znajduje kod, który w ogóle nie sprawdza błędów. Nie spowolni jednak dysku, nie zapełni go i nie zgubi zapisu, który wyglądał na udany.

## Pierwszy przebieg

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

To dysk, który przyjmuje pierwsze cztery megabajty, a potem odrzuca co piąty zapis. [Pierwsze kroki](/docs/getting-started/) prowadzą od pobrania do pierwszego wyniku, a [format scenariusza](/docs/scenario-format/) opisuje każde pole.

Brakuje czegoś, czego używasz w Linuksie? [Napisz nam](https://github.com/donislawdev/VirtualPeripheralLab/issues), co tym testujesz.
