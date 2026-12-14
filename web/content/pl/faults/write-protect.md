---
title: write-protect
codeTitle: true
seoTitle: "Nośnik jest zabezpieczony przed zapisem: test błędu 19"
description: "Przełącz wirtualny pendrive w tryb tylko do odczytu i zobacz, co aplikacja zrobi z błędem 19, Nośnik jest zabezpieczony przed zapisem, od startu albo w trakcie."
lead: "Nośnik przechodzi w tryb tylko do odczytu. Od początku to karta pamięci z przesuniętą blokadą, a w trakcie przebiegu to pendrive, który się poddaje."
effect: "nośnik przechodzi w tryb tylko do odczytu"
translatedFrom: "5e5b6dde92b4"
messages:
  - from: "ERROR_WRITE_PROTECT · 19 · 0x80070013"
    text: "Nośnik jest zabezpieczony przed zapisem."
  - from: "ERROR_NOT_READY · 21 · 0x80070015"
    text: "Urządzenie nie jest gotowe."
  - from: "ERROR_MEDIA_CHANGED · 1110 · 0x80070456"
    text: "Nośnik w stacji mógł się zmienić."
---

## Co widzi Twoja aplikacja

Gdy nośnik jest tylko do odczytu od początku, każdy zapis kończy się błędem `ERROR_WRITE_PROTECT` 19 - tym samym kodem, który daje prawdziwa zablokowana karta. Windows pokazuje swój komunikat w języku systemu, więc na polskim Windows to zdanie wyżej, a na angielskim „The media is write protected.”

**Przejście w tryb tylko do odczytu w trakcie zapisu daje więcej niż jedną odpowiedź.** Gdy `write-protect` włącza się w połowie zapisu, aplikacja dostaje `ERROR_WRITE_PROTECT` 19, `ERROR_NOT_READY` 21 albo `ERROR_MEDIA_CHANGED` 1110, zależnie od chwili, na którą trafi. Prawdziwa karta, której blokadę przesunie się w trakcie kopiowania, zachowuje się tak samo, więc narzędzie tego nie ukrywa.

W .NET każdy z nich przychodzi jako `IOException`, którego `HResult` ma kod Windows w młodszym słowie - `0x80070013` dla 19 - a komunikat to ten, który podaje Windows, ze ścieżką.

## W scenariuszu

```yaml
timeline:
  - on: { start: true }
    apply: write-protect
```

`write-protect` nie ma własnych ustawień. Po nim nic nie może stać na osi czasu, bo nośnik, który nie przyjmuje już bajtów, nigdy nie dojdzie do kolejnego progu.

## Co sprawdzić w aplikacji

- Czy mówi użytkownikowi, że dysk jest zabezpieczony przed zapisem, słowami, z którymi da się coś zrobić, zamiast nieznanego błędu?
- Czy zachowuje pracę - dokument dalej otwarty, możliwość zapisania go gdzie indziej?
- Gdy nośnik przeszedł w tryb tylko do odczytu w połowie, czy mówi, że plik, który zapisywała, jest niepełny, zamiast zostawić go tak, jakby był zapisany?
- Czy przestaje próbować, czy ponawia ten sam zapis bez końca?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 19) // ERROR_WRITE_PROTECT
{
    // Say the drive is locked and offer another place to save.
}
```

## Scenariusze, które jej używają

{{< scenarios-using "write-protect" >}}
