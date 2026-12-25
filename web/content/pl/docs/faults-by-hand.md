---
title: Awarie ręcznie
slug: awarie-recznie
notIn: "0.4.5"
seoTitle: "Awarie ręcznie - wirtualny pendrive, który sam psujesz"
description: "Utwórz wirtualny pendrive, otwórz na nim dowolny program i włączaj awarie w trakcie pracy. Zobacz, który program dostał jaki błąd i których plików brakuje."
lead: "Utwórz wirtualny dysk, używaj go w dowolnym programie i zepsuj go w chwili, którą wybierzesz. Niczego nie trzeba wcześniej opisywać w pliku."
translatedFrom: "5968d46e11e5"
---

## Ręcznie czy ze scenariuszem

W obu przypadkach działa to samo wirtualne urządzenie i te same awarie. Odpowiadają jednak na różne pytania.

| | Awarie ręcznie | [Scenariusz](/docs/scenario-format/) |
|---|---|---|
| Kto uruchamia program | Ty, w dowolny sposób | narzędzie |
| Kto decyduje, kiedy nastąpi awaria | Ty, przyciskiem | plik, po podanej liczbie bajtów |
| Co dostajesz | które programy używały dysku, jakie błędy dostały i których plików brakuje | to samo o Twoim programie i werdykt każdej reguły |
| Do czego się nadaje | sprawdzanie na próbę, pokaz, szukanie błędu | ta sama kontrola przy każdej wersji programu |

To, co znajdziesz ręcznie, możesz [zapisać jako scenariusz](#zapisz-to-jako-scenariusz) i uruchamiać już bez siebie.

## W oknie

1. Uruchom `vpl-gui.exe` jako administrator i wybierz u góry *Awarie ręcznie*.
2. Wybierz urządzenie: pendrive albo dysk stały, jego rozmiar, system plików i nazwę. Może to być też urządzenie z pliku scenariusza.
3. Naciśnij *Utwórz urządzenie*. Po kilku sekundach Windows pokaże nowy dysk.
4. Otwórz swoją aplikację i zapisz coś na tym dysku.
5. Wybierz awarię i naciśnij *Włącz awarię*. Wróć do aplikacji i zobacz, co zrobi.

{{< screen name="by-hand.png" alt="Ekran Faults by hand programu Virtual Peripheral Lab po angielsku, z wirtualnym pendrive'em w użyciu. Po lewej stan urządzenia mówi, że działa awaria write-error, obok są przyciski Repair the device i Release the device, a niżej wybór następnej awarii i chwili jej startu. Po prawej zdanie mówi, którego pliku program nie mógł zapisać, a wykres pokazuje, ile zapisano na urządzenie i ile z niego odczytano w ostatniej minucie." >}}

Naraz działa jedna awaria. Nowa zastępuje poprzednią.

## Kiedy awaria się zaczyna

- **Od razu** - działa od chwili naciśnięcia przycisku.
- **Za kilka sekund** - żeby starczyło czasu na powrót do aplikacji i naciśnięcie *Zapisz*.
- **Po zapisaniu danych** - w środku zapisywania, gdy na urządzenie trafi jeszcze tyle danych, ile podasz. To wybór dla dysku, który zawodzi w połowie pliku.

Awarię, która jeszcze czeka, można odwołać.

## Napraw urządzenie

*Napraw urządzenie* sprawia, że znowu działa ono prawidłowo. Przyjmuje zapisy, odzyskuje wolne miejsce i nie jest już zabezpieczone przed zapisem. Pliki uszkodzone wcześniej pozostają uszkodzone, tak jak na prawdziwym dysku.

Po awarii [`abrupt-disconnect`](/faults/abrupt-disconnect/) przycisk nazywa się *Włóż z powrotem*. Gdy dysk wróci, okno mówi, czy brakuje na nim plików zapisanych przez programy, i wymienia te, których nie ma. Nie sprawdza, czy dane w pozostałych plikach są całe.

## Zobacz, co się stało

Sekcja *Co się dzieje na urządzeniu* ma trzy widoki:

- **Zapisy i odczyty** - ile zapisano i odczytano w ostatniej minucie oraz ile operacji awarie odrzuciły, opóźniły albo zmieniły. Zapisuje i czyta tu też sam Windows, nie tylko Twoja aplikacja.
- **Programy i błędy** - każdy program, który używał urządzenia, ile zapisał i odczytał oraz jakie dostał błędy, z nazwą pliku i kodem błędu. Na liście mogą być też antywirus i Eksplorator plików.
- **Dziennik** - wszystko, co się wydarzyło, wiersz po wierszu.

**Szukaj błędu, o którym nikt się nie dowiedział.** Program może zakończyć zapis bez żadnego błędu, gdy dane są jeszcze w pamięci Windows. Jeśli potem Windows nie zdoła zapisać ich na urządzeniu, program nigdy się o tym nie dowie. Okno mówi o tym wprost: program *dostał potwierdzenie, że plik jest zapisany, ale potem Windows nie zdołał umieścić go na urządzeniu*. To zapis, który wygląda na udany, a pliku brakuje.

## Zapisz to jako scenariusz

*Zapisz jako scenariusz...* zapisuje urządzenie i włączone przez Ciebie awarie do pliku YAML, każdą przy takiej liczbie bajtów, przy jakiej naprawdę się zaczęła:

```yaml
timeline:
  - on: { bytesWritten: 4263936 }
    apply: abrupt-disconnect
```

Uruchom ten plik ze swoim programem na ekranie *Uruchom scenariusz* albo [w CI](/docs/ci/), a ta sama awaria nastąpi za każdym razem po tej samej liczbie bajtów.

Scenariusz nie potrafi naprawić urządzenia w trakcie. Jeśli w międzyczasie je naprawiasz, w pliku są ostatnie awarie, a okno mówi, ile wcześniejszych pominęło.

## Z wiersza poleceń

```
vpl device hold
```

Polecenie tworzy ten sam pendrive, który okno proponuje na początku, 512 MB z systemem plików exFAT, i czeka na to, co wpiszesz. Z plikiem scenariusza, `vpl device hold scenarios/plain-disk.yaml`, tworzy urządzenie z tego pliku, a awarie zostawia Tobie.

| Wpisujesz | Co się dzieje |
|---|---|
| `write-error` | awaria działa od razu |
| `write-error oneIn=5` | nie udaje się jeden zapis na pięć |
| `latency delayMs=500` | każda operacja trwa o pół sekundy dłużej |
| `no-space freeBytes=5MB` | dysk jest pełny, zostaje na nim 5 MB |
| `abrupt-disconnect bytesWritten=3MB` | dysk zostaje wyrwany po zapisaniu jeszcze 3 MB |
| `write-protect seconds=10` | za dziesięć sekund dysk będzie tylko do odczytu |
| `healthy` | urządzenie znowu działa prawidłowo, a wyrwane wraca na miejsce |
| `cancel` | czekająca awaria się nie zacznie |
| `status` | co działa, co czeka, ile zapisano i odczytano |
| `programs` | które programy używały urządzenia i jakie dostały błędy |
| `save my-scenario.yaml` | urządzenie i jego awarie jako scenariusz |
| `release` | urządzenie znika, a polecenie się kończy |

Polecenia są czytane ze standardowego wejścia, więc może je wpisywać także skrypt. Kod wyjścia to `0` tylko wtedy, gdy udało się wszystko, o co prosisz, i urządzenie zostało zwolnione.

## Warto wiedzieć

- **Potrzebne są uprawnienia administratora**, jak do każdego urządzenia, które tworzy to narzędzie. Gdy okno ich nie ma, proponuje ponowne uruchomienie z nimi i pamięta wybrane urządzenie.
- **Urządzenie jest, dopóki go nie zwolnisz.** Zwalnia je też zamknięcie okna i Ctrl+C. Zapisane na nim pliki wtedy przepadają, a okno najpierw o to pyta.
- **Mieszka w pamięci.** Pendrive 512 MB zajmuje do 512 MB pamięci, tym więcej, im jest pełniejszy, dopóki go nie zwolnisz.
- **Jedno urządzenie naraz.** Dopóki je trzymasz, przebieg na tym samym komputerze się nie zacznie i powie dlaczego.
- **Nie ma werdyktu.** Narzędzie nie wie, który program testujesz, więc mówi, co się stało, a ocenę zostawia Tobie.
