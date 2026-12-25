---
title: write-error
codeTitle: true
seoTitle: "Błąd urządzenia We/Wy: symulacja nieudanego zapisu (1117)"
description: "Wirtualny pendrive odrzuca zapisy, a Ty widzisz, co aplikacja zrobi z błędem urządzenia We/Wy 1117 - każdy zapis albo jeden na N, od startu albo po progu."
lead: "Urządzenie odrzuca zapisy: każdy albo jeden na N. To pendrive na wykończeniu, który część tego, co dostaje, jeszcze przyjmuje."
effect: "zapisy są odrzucane"
translatedFrom: "3e865ec9812a"
messages:
  - from: "ERROR_IO_DEVICE · 1117 · 0x8007045D"
    text: "Nie można wykonać żądania z powodu błędu urządzenia We/Wy."
---

## Co widzi Twoja aplikacja

Zapis odrzucony przez urządzenie dociera do Twojej aplikacji jako `ERROR_IO_DEVICE` 1117. Windows składa ten kod z awarii urządzenia po drodze w górę, więc cokolwiek powie urządzenie, aplikacja dostaje właśnie ten.

Czasem Windows odpowiada na jeden z nieudanych zapisów kodem `ERROR_FILE_INVALID` 1006, na angielskim Windows „The volume for a file has been externally altered so that the opened file is no longer valid”, a na następny znowu 1117. Zmierzone na maszynie testowej, na wymiennym urządzeniu z exFAT, które odrzuca każdy zapis: 4 przebiegi z 24. Aplikacja, która rozpoznaje tylko 1117, przegapi ten jeden, więc traktuj każdy nieudany zapis jako zapis, którego nie było.

W .NET przychodzi jako `IOException`, którego `HResult` to `0x8007045D`, a komunikat to ten, który podaje Windows, ze ścieżką. Na angielskim Windows brzmi on „The request could not be performed because of an I/O device error.”

## W scenariuszu

```yaml
timeline:
  - on: { bytesWritten: 4000000 }
    apply: write-error
    modifiers:
      frequency: { oneIn: 5 }
```

- **`frequency: { oneIn: N }`** - odrzuca jeden zapis na N. Bez tego odrzucany jest każdy zapis.

Próg taki jak `bytesWritten` liczy bajty przyjęte przez nośnik, a nie bajty zapisane przez Twoją aplikację. System plików zapisuje więcej, niż prosi aplikacja - własne wpisy dla każdego pliku - więc przełączenie następuje trochę wcześniej, niż wynika z liczenia aplikacji, a raport mówi, przy ilu bajtach naprawdę się stało.

## Odrzucony zapis może nigdy nie dotrzeć do aplikacji

Windows ponawia odrzucony zapis, a przy `frequency: { oneIn: 5 }` ponowienie prawie zawsze trafia na zapis, który urządzenie przyjmie. Zmierzone na maszynie testowej: 68 odrzuconych zapisów, a aplikacja nie zobaczyła żadnego błędu. Jeden na dwa przepuścił 3 błędy, każdy zapis 51.

Dlatego raport liczy osobno to, co odrzuciło urządzenie, i to, na czym nie powiodło się własnym procesom Twojej aplikacji. Przebieg, w którym te liczby się różnią, zadał Twojej aplikacji mniejsze pytanie, niż sugeruje scenariusz. Żeby mieć pewność, że błąd do niej dotrze, odrzucaj każdy zapis.

## Zapis, który wygląda na udany

Na dysku stałym Windows przyjmuje dane, mówi aplikacji, że zapis jest gotowy, a na urządzenie wysyła je chwilę później. Gdy urządzenie wtedy je odrzuci, aplikacja się o tym nie dowie. Zmierzone na stałym dysku z NTFS przy kopiowaniu programem `robocopy`: zgłosił 54 pliki, których nie skopiował, a o 6 kolejnych nie wiedział.

Program dowie się tylko wtedy, gdy zapyta: `FlushFileBuffers`, a w .NET `FileStream.Flush(true)`, wraca z kodem 1117. Ekran [Awarie ręcznie](/docs/faults-by-hand/) wymienia pliki, które program uważa za zapisane, choć ich nie ma.

**NTFS może wyjść z tego uszkodzony.** Jeśli odrzucony zapis był jego własnym wpisem, szkoda może się ujawnić dopiero później. Gdy takie urządzenie znowu działało, a potem zostało wyrwane, w jednej próbie przepadły prawie wszystkie pliki, a w innej Windows w ogóle nie mógł otworzyć dysku i zwracał `ERROR_FILE_CORRUPT` 1392. Tak samo zachowuje się prawdziwy psujący się dysk.

## Co sprawdzić w aplikacji

- Czy zgłasza, że zapis się nie udał, zamiast mówić, że gotowe?
- Czy nieudany zapis zostawia nienaruszoną poprzednią wersję pliku?
- Czy ponawia kilka razy i przestaje, czy kręci się na tym samym zapisie bez końca?
- Czy praca użytkownika przetrwa - dalej otwarta albo zapisana gdzie indziej?

```csharp
catch (IOException e) when ((e.HResult & 0xFFFF) == 1117) // ERROR_IO_DEVICE
{
    // The device failed: keep the work and say the save did not happen.
}
```

## Scenariusze, które jej używają

{{< scenarios-using "write-error" >}}
