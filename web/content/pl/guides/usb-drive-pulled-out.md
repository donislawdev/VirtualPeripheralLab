---
title: Co się stanie, gdy wyjmiesz pendrive w trakcie zapisu
linkTitle: Pendrive wyjęty w trakcie zapisu
slug: wyjecie-pendrive-w-trakcie-zapisu
seoTitle: Co się stanie, gdy wyjmiesz pendrive w trakcie zapisu
description: "Zapisywany plik wraca ucięty albo pusty. Kiedy przepadają też pliki zapisane wcześniej, co widzi wtedy program i jak sprawdzić swój."
lead: "Plik zapisywany w tej chwili wraca ucięty albo pusty. Pliki zapisane wcześniej na pendrivie zwykle są na miejscu, a na dysku, który Windows uważa za stały, mogą przepaść wszystkie."
translatedFrom: "4b79902a71d4"
---

## Co przepada

Zmierzyliśmy to w Windows 11 na wirtualnym dysku, który znika, gdy program zapisuje plik za plikiem. Plik zapisywany w tej chwili wracał ucięty albo pusty. A tak było z plikami, które program zdążył już zamknąć, bez żadnego błędu:

| Dysk | Pliki zamknięte wcześniej |
|---|---|
| wymienny, exFAT albo FAT32 | wszystkie na miejscu |
| wymienny, NTFS | przepadł najwyżej ostatni |
| stały, NTFS | przepadły wszystkie, 34 z 34 |

Rozstrzygało to, czy Windows widział dysk wymienny, czy stały. Pliki dla dysku stałego trzymał w pamięci, żeby zapisać je później, i zniknęły razem z dyskiem. Odczekanie chwili nie zawsze pomaga: w Windows Server 2025, na stałym dysku z exFAT, przepadł też plik zamknięty 15 sekund wcześniej.

**Kiedy więc trzeba użyć *Bezpiecznego usuwania sprzętu*?** Dla dysków zewnętrznych Windows ma [dwie zasady usuwania](https://learn.microsoft.com/windows/client-management/client-tools/change-default-removal-policy-external-storage-media). Przy *Szybkim usuwaniu*, które jest domyślne od Windows 10 w wersji 1809, według Microsoftu można się bez niego obejść. Przy *Lepszej wydajności* ryzykujesz utratę danych. W obu przypadkach poczekaj, aż zapis się skończy.

## Co widzi program

Windows potrzebuje do około dwóch sekund, żeby zauważyć, że dysku nie ma, a błędy po drodze się zmieniają. Najpierw przychodzą błędy urządzenia, najczęściej 1117 albo 433. Potem przestaje istnieć sama ścieżka i to jest błąd 3, *System nie może odnaleźć określonej ścieżki*. Jedno wywołanie w tym czasie może trwać całe dwie sekundy, a okno, które na nie czeka, przestaje odpowiadać.

Program, który obsługuje tylko pierwszy błąd, chwilę później trafia na drugi. Pełną listę ma strona [`abrupt-disconnect`](/faults/abrupt-disconnect/).

## Jak sprawdzić swój program

**Ręcznie.** Zacznij zapis i wyjmij pendrive. To prawdziwa sytuacja i nic nie kosztuje, ale za każdym razem trafiasz w inny moment i ktoś musi przy tym być.

**Na wirtualnym pendrivie, za każdym razem tak samo.** [Virtual Peripheral Lab](/) daje Windows 11 [wirtualny pendrive](/guides/virtual-usb-drive/), uruchamia Twój program i zabiera pendrive przy zapisie, który wybierzesz. W każdym przebiegu to ten sam moment. Gdy Twój program się zakończy, narzędzie podłącza pendrive z powrotem i wymienia pliki, których brakuje.

{{< not-in "0.4.5" >}}
**Wyrywania pendrive'a nie ma w wersji 0.4.5**, czyli tej, którą dziś pobierzesz. Będzie w następnym wydaniu.
{{< /not-in >}}

Scenariusz [`pulled-out-mid-write`](/scenarios/pulled-out-mid-write/) zabiera pendrive po pierwszym megabajcie:

```yaml
timeline:
  - on: { bytesWritten: 1048576 }
    apply: abrupt-disconnect
```

**Na wirtualnym pendrivie, przyciskiem.** Ten sam pendrive możesz wyrwać ręcznie, gdy używasz swojego programu, a potem włożyć z powrotem: [Awarie ręcznie](/docs/faults-by-hand/).

## Co program może z tym zrobić

- **Nie nadpisywać jedynej kopii.** Zapisz nowy plik obok starego i podmień je na końcu. Wtedy po przerwanym zapisie stara wersja dalej jest. Jak to zrobić, mówi [osobny poradnik](/guides/saved-file-on-disk/#zapis-który-przetrwa).
- **Zatrzymać się przy pierwszym błędzie.** Pozostałe pliki na tym dysku też się nie zapiszą, jeden po drugim.
- **Zachować pracę w pamięci**, powiedzieć, że dysku nie ma, i pozwolić podłączyć go z powrotem i zapisać jeszcze raz.
- **Nigdy nie czekać na dysk w tej części programu, która rysuje okno.**
