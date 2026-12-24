---
title: Czy zapisany plik naprawdę jest na dysku?
linkTitle: Zapisany, ale czy na dysku?
slug: czy-plik-jest-na-dysku
seoTitle: "FlushFileBuffers, Flush(true), fsync: czy plik jest na dysku"
description: "Zamknięcie pliku w Windows nie zapisuje go na dysk. Które wywołanie to robi w C, C#, Pythonie, Node.js, Javie, Go i Ruście i jak sprawdzić, że program go używa."
lead: "Zamknięcie pliku nie kładzie go na dysku. Windows może trzymać go w pamięci i zapisać później. Jeśli wcześniej zabraknie prądu albo ktoś wyjmie pendrive, program powiedział *Zapisano* o pliku, którego nie ma."
translatedFrom: "e2229f3eeac3"
---

## Gdzie czeka zapis

To, co zapisuje program, zatrzymuje się po drodze w najwyżej trzech miejscach:

1. **W samym programie**, który zbiera małe zapisy w większe.
2. **W Windows**, który zapisuje na dysk [wtedy, gdy mu wygodnie](https://learn.microsoft.com/windows/win32/fileio/flushing-system-buffered-i-o-data-to-disk). Zamknięcie pliku go nie pogania.
3. **W samym dysku**, jeśli ma własną pamięć podręczną zapisu.

Zwykłe opróżnienie bufora przenosi dane z pierwszego miejsca do drugiego. Żeby trafiły na dysk, program musi poprosić Windows dokładnie o to.

## Wywołanie, które to robi

| Język | Wywołanie |
|---|---|
| Windows API | `FlushFileBuffers(handle)` |
| C i C++ | `fflush(file)`, potem `_commit(_fileno(file))` |
| C#, .NET | `stream.Flush(flushToDisk: true)` |
| Python | `f.flush()`, potem `os.fsync(f.fileno())` |
| Node.js | `fs.fsyncSync(fd)` albo `await handle.sync()` |
| Java | `channel.force(true)` |
| Go | `file.Sync()` |
| Rust | `file.sync_all()` |

**Wywołania, które wyglądają dobrze, a nie wystarczą.** W C# `Flush()` i `FlushAsync()` zatrzymują się na Windows, a o drugim [Microsoft mówi to wprost](https://learn.microsoft.com/dotnet/api/system.io.filestream.flushasync). `File.WriteAllText` w ogóle nie pozwala poprosić o więcej. W C samo `fflush` też zatrzymuje się na Windows.

Zrób to raz, na końcu zapisu. Proszenie po każdym kawałku [spowalnia program](https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-flushfilebuffers#remarks).

## Zapis, który przetrwa

Dwie zasady naraz: nie ruszaj starego pliku, dopóki nowy nie jest kompletny, i upewnij się, że jest kompletny na dysku. W C#:

```csharp
string temporary = path + ".tmp";
using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write))
{
    file.Write(content);
    file.Flush(flushToDisk: true);   // the new file is on the disk
}
File.Move(temporary, path, overwrite: true);   // and only now it replaces the old one
```

Jeśli coś zawiedzie przed ostatnią linią, stary plik jest nietknięty.

**Na pendrivie to jeszcze nie wszystko.** Większość pendrive'ów używa exFAT albo FAT32. Tam nowa nazwa może przepaść, gdy ktoś wyjmie pendrive zaraz po zapisie, bo nazwa to osobny wpis, którego nikt nie zrzucił na dysk. Zmierzyliśmy to na exFAT. Dlatego program nie powinien mówić, że pendrive można już wyjąć. Od tego jest *Bezpieczne usuwanie sprzętu*.

## Jak to sprawdzić

Ponowne otwarcie pliku niczego nie pokaże. Windows odpowiada z pamięci i wszystko wygląda dobrze.

[Virtual Peripheral Lab](/) daje Windows 11 [wirtualny pendrive](/guides/virtual-usb-drive/), który potwierdza każdy zapis i trzyma go we własnej pamięci podręcznej. Gdy Twój program się zakończy, wszystko, czego nie zrzucił, przepada, jakby ktoś wyjął pendrive zaraz po słowie *Zapisano*. Ten scenariusz to [`pulled-out-too-early`](/scenarios/pulled-out-too-early/). Uruchom go w terminalu otwartym jako administrator, z [krótkim plikiem, który wskazuje Twój program](/docs/launch-profile/):

```
vpl run scenarios/pulled-out-too-early.yaml --launch-profile my-app.yaml
```

Wynik wymienia każdy plik, który Twój program zapisał, a nie zrzucił, i każdy, który nie przetrwał.

{{< not-in "0.4.5" >}}
**Wersja 0.4.5, czyli ta, którą dziś pobierzesz, robi tylko część tego.** Wymienia pliki, które nie zostały zrzucone, ale nie sprawdza, które przetrwały, a w niektórych kompilacjach Windows 11 nie widzi plików Twojego programu. Jedno i drugie będzie w następnym wydaniu.
{{< /not-in >}}

Jak robi to pendrive i jak czytać wynik, wyjaśnia strona [`unflushed-write-cache`](/faults/unflushed-write-cache/).
