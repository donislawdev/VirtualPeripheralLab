---
title: "Błędy dysku w Windows w C#, Pythonie i Node.js"
linkTitle: Błędy dysku w kodzie
slug: bledy-dysku-w-kodzie
seoTitle: "Errno 22, EIO, błąd 1117: zepsuty dysk w Twoim kodzie"
description: "Ten sam zepsuty dysk to błąd 1117 w C#, [Errno 22] Invalid argument w Pythonie i EIO w Node.js. Czym staje się każdy błąd dysku z Windows i jak to przetestować."
lead: "Ten sam zepsuty dysk wygląda inaczej w każdym języku. C# przekazuje to, co powiedział Windows, Node.js mówi *i/o error*, a Python *Invalid argument*, jakby błąd był po Twojej stronie."
translatedFrom: "f6bc852b7b56"
---

## Jedna awaria, trzy nazwy

W C# każda awaria z tej tabeli to `IOException`, a numer, który podał Windows, jest w środku: `e.HResult & 0xFFFF`. Pełny dysk, czyli 112, to `HResult` `0x80070070`, a dysk, który zawiódł, czyli 1117, to `0x8007045D`. Python i Node.js mają własne nazwy:

| Co się stało | Windows | Python | Node.js |
|---|---|---|---|
| Dysk zawiódł | 1117 `ERROR_IO_DEVICE` | `Errno 22` Invalid argument | `EIO` |
| Dysk jest pełny | 112 `ERROR_DISK_FULL` | `Errno 28` No space left on device | `ENOSPC` |
| Dysk jest chroniony przed zapisem | 19 `ERROR_WRITE_PROTECT` | `Errno 13` Permission denied | `EROFS` |
| Dysk nie jest gotowy | 21 `ERROR_NOT_READY` | `Errno 13` Permission denied | `UNKNOWN` |
| Dysk się zmienił albo zniknął | 433, 1006 albo 1110 | `Errno 22` Invalid argument | `UNKNOWN` |

Gdy Windows usunie już dysk, otwarcie dowolnego pliku na nim daje błąd 3: `DirectoryNotFoundException` w C#, `FileNotFoundError` w Pythonie i `ENOENT` w Node.js.

## Python: numer przepada

Python zapisuje pliki przez bibliotekę C z Windows, a ta umie nazwać tylko kilka błędów. Każdy inny zamienia w `Invalid argument`. Dlatego gdy `write` w Windows kończy się `[Errno 22]`, sprawdź najpierw dysk, a dopiero potem swoje argumenty. `e.winerror` nie pomoże, bo przy nieudanym `write` ma wartość `None`.

**Z `os.fsync` jest gorzej.** Cokolwiek się stało, mówi `[Errno 9] Bad file descriptor`, choć z deskryptorem wszystko jest w porządku. To samo dotyczy programów w C i C++, które wołają `_write` i `_commit`. One mogą odczytać prawdziwy numer z `_doserrno`.

Wynika to z kodu źródłowego tej biblioteki, który Microsoft dołącza do Windows SDK, a oba przypadki sprawdziliśmy w Pythonie 3.14.

## Node.js: cztery nazwy i UNKNOWN

Spośród błędów z tabeli Node.js ma własne nazwy dla dysku, który zawiódł, jest pełny albo chroniony przed zapisem, i dla ścieżki, której już nie ma. Reszta to `UNKNOWN`. Nazwy pochodzą z [listy w libuv](https://github.com/libuv/libuv/blob/v1.x/src/win/error.c), bibliotece, przez którą Node.js czyta i zapisuje pliki. Program, który sprawdza tylko `EIO`, przegapi wyjęty pendrive.

## C#: błąd może przyjść później

`FileStream` zbiera małe zapisy. Zapis 100 bajtów, które nie mogą trafić na dysk, i tak się udaje, a wyjątek przychodzi z `Flush` albo z końca bloku `using`. Sprawdziliśmy to na .NET 10. Dlatego `try` musi obejmować cały blok `using`, a nie samo `Write`:

```csharp
try
{
    using var file = new FileStream(path, FileMode.Create);
    file.Write(content);
}
catch (IOException e) when ((e.HResult & 0xFFFF) == 112) // ERROR_DISK_FULL
{
    // The disk is full. This also catches an error from closing the file.
}
```

## Test z atrapą albo z prawdziwym błędem

**Atrapa jest szybka i jej miejsce jest w każdym zestawie testów.** Niech tylko będzie uczciwa: wyjątek bez numeru z Windows sprawdza przypadek, który nigdy się nie zdarza.

```csharp
throw new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));
```

Atrapa nie pokaże tego, co dzieje się wokół błędu: że przychodzi z `Dispose`, a nie z `Write`, że Windows ponowił zapis i ukrył awarię, że chwilę później przyszedł inny numer i co na końcu zostało na dysku.

**Application Verifier**, darmowe narzędzie Microsoftu, sprawia, że wywołania programu losowo się nie udają. Tu nie uda się 2% wywołań dotyczących plików:

```
appverif -enable lowres -for my-app.exe -with file=20000
```

Dobrze znajduje kod, który w ogóle nie sprawdza błędów. Nie wybierasz jednak, [które wywołanie zawiedzie](https://learn.microsoft.com/windows-hardware/drivers/devtest/application-verifier-testing-applications), i nie stoi za tym żaden zepsuty dysk.

**Wirtualny dysk** daje prawdziwy błąd w wybranej przez Ciebie chwili. [Virtual Peripheral Lab](/) podłącza taki dysk do Windows 11 i uruchamia na nim Twój program:

| Żeby dostać | Uruchom scenariusz |
|---|---|
| 1117, dysk zawiódł | [`write-error-after-1mb`](/scenarios/write-error-after-1mb/) |
| 112, dysk jest pełny | [`no-space-after-1mb`](/scenarios/no-space-after-1mb/) |
| 19, ochrona przed zapisem | [`locked-memory-card`](/scenarios/locked-memory-card/) |
| 1117, a potem 3, dysk zniknął | [`pulled-out-mid-write`](/scenarios/pulled-out-mid-write/) |

{{< not-in "0.4.5" >}}
**Ostatniego nie ma w wersji 0.4.5**, czyli tej, którą dziś pobierzesz. Będzie w następnym wydaniu.
{{< /not-in >}}

Uruchamiany program może być Twoją aplikacją albo małym programem, który woła tylko kod zapisujący. Jak uzależnić od wyniku budowanie programu, pokazuje [uruchamianie w CI](/docs/ci/).
