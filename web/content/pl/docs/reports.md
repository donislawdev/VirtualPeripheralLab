---
title: Co mówi przebieg
linkTitle: Raporty
slug: raporty
seoTitle: Co mówi przebieg - raport JSON i JUnit XML
description: "Co zrobiła każda awaria, co własne procesy Twojego programu zrobiły na urządzeniu i dlaczego reguła mogła albo nie mogła ocenić: dziennik, JSON i JUnit XML."
lead: "Przebieg podaje osobno trzy rzeczy: co każda awaria zrobiła na urządzeniu, co zrobił Twój program i czego to dowodzi. Mówi to na ekranie, w raporcie JSON i w JUnit XML."
translatedFrom: "cc16aae417d4"
---

## Dwa kanały

Wszystko, co czyta człowiek, idzie na standardowe wyjście błędów, a raport JSON na standardowe wyjście. `vpl run ... > report.json` trzyma więc te dwa osobno, a potok czyta raport bez parsowania prozy. To, co wypisuje Twój program, pojawia się razem z dziennikiem przebiegu, na standardowym wyjściu błędów, i nigdy nie trafia do raportu.

## Co zrobiła każda awaria

Dla każdego kroku osi czasu przebieg mówi, czy awaria zadziałała i co zrobiła: ile operacji opóźniła, ile odrzuciła, ile bajtów zmieniła albo zatrzymała niezrzuconych. Krok, którego próg nigdy nie został osiągnięty, też to mówi. Awaria, która się nie włączyła, niczego nie sprawdziła, a przebieg nigdy nie liczy jej jako takiej, która zadziałała.

Gdy żadna awaria nie zadziałała, przebieg kończy się kodem wyjścia `12`: awaria nie dotarła do urządzenia, więc przebieg niczego nie dowiódł o Twojej aplikacji.

## Co zrobił Twój program

Urządzenie liczy każdą operację, którą obsłużyło. Windows sam też czyta i zapisuje na nowym urządzeniu - indeksowanie, porządki systemu plików, czasem szyfrowanie - więc same te liczby nie pokazują, że Twój program go użył.

Dlatego przebieg śledzi też pliki, które własne procesy Twojego programu otworzyły na urządzeniu, przez sesję zdarzeń jądra trwającą od chwili, gdy wolumin jest gotowy, aż do zwolnienia. Ten wiersz - zapisane bajty, pliki, odczytane bajty i nieudane operacje - pomija Windows i każdy inny program. Gdy urządzenie odrzuciło więcej zapisów, niż nie udało się Twojemu programowi, Windows ponowił je i wchłonął różnicę, a Twój program dostał mniejsze pytanie, niż sugeruje scenariusz. Raport pokazuje obie liczby, więc widać, kiedy tak się stało.

## Co zostało na urządzeniu

{{< not-in "0.4.5" >}}
**Tego sprawdzenia nie ma w wersji 0.4.5**, czyli tej, którą dziś pobierzesz. Będzie w następnym wydaniu, razem z regułą `data-integrity` i polem `medium`, o których mowa niżej.
{{< /not-in >}}

Program może powiedzieć *zapisane*, a pliku i tak nie ma na urządzeniu. Windows to ukrywa, bo dopóki urządzenie jest włożone, odpowiada z własnej pamięci.

Dlatego po zakończeniu Twojego programu przebieg każe Windows puścić wolumin i odczytać go z urządzenia jeszcze raz, jak po wyjęciu pendrive'a i ponownym włożeniu, i porównuje pliki. Plik, którego nie ma, który jest w starszej wersji, stracił część treści albo wrócił po usunięciu, jest wymieniony w dzienniku, w oknie i w raporcie JSON, razem z tym, czy Twój program dostał przy nim błąd. Gdy urządzenie zachowało wszystko, co dostało, nie ma czego szukać i przebieg ten krok pomija.

## Reguły

Raport ma dziewięć reguł: zignorowany błąd, burza ponowień, porzucony niepełny plik, wyciek uchwytu, brak komunikatu dla użytkownika, pozostawione pliki tymczasowe, zapis zgłoszony przed zrzuceniem, dane odczytane bez sprawdzenia i dane, które zmieniły się na nośniku.

Dwie z nich oceniają dziś Twoją aplikację:

- **`data-integrity`**, w każdym przebiegu, który uruchamia Twój program. Jest złamana, gdy Twój program zakończył się normalnie, plik, który zapisał, nie przetrwał, a żaden błąd mu o tym nie powiedział. Gdy przy każdym straconym pliku dostał błąd, reguła go nie dotyczy: miał szansę zareagować.
- **`unflushed-completion`**, w przebiegu z [`unflushed-write-cache`](/faults/unflushed-write-cache/). Jest złamana, gdy Twój program zakończył się normalnie i zostawił pliki, które zapisał, ale nie zrzucił, i podaje ich nazwy.

Pozostałe siedem mówi, że nie mogło ocenić, i dlaczego - większość potrzebuje progu, którego nikt jeszcze nie zmierzył, a zgadnięty dawałby fałszywe alarmy.

Złamana reguła jest ostrzeżeniem: przebieg z awariami i tak kończy się kodem wyjścia `11`, bo innych reguł nie dało się ocenić. Żeby oznaczała niezaliczony przebieg z kodem `10`, wymień ją w `assertions` w scenariuszu. Przebieg na zdrowym urządzeniu, takim jak `plain-pendrive`, nie ma innej reguły do oceny, więc kończy się kodem `0`. [Uczciwe ograniczenia](/docs/honest-limits/) mówią, czego brakuje.

## Raport JSON

Raport to jeden obiekt JSON. Wśród jego pól:

| Pole | Co mówi |
|---|---|
| `exitCode` | Kod wyjścia przebiegu, ten sam, którym kończy się proces |
| `faultsRequested`, `faultsInjected` | O ile awarii prosił scenariusz i ile zadziałało |
| `launchPerformed`, `applicationExitCode` | Czy Twój program został uruchomiony i jakim kodem się zakończył |
| `anythingUnexamined` | `true`, gdy coś, na co przebieg powinien był spojrzeć, zostało niesprawdzone |
| `medium` | Czy pliki sprawdzono jeszcze raz po zakończeniu Twojego programu i które z nich nie przetrwały |
| `verdicts` | Każda reguła ze swoim stanem i powodem |

Format raportu może się jeszcze zmienić, dopóki nie zostanie ogłoszony jako stabilny. Każda taka zmiana jest wymieniona w [liście zmian](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md).

## JUnit XML

`--junit results.xml` zapisuje przebieg także jako raport JUnit XML, dla zakładki testów systemu CI. Każda reguła to przypadek testowy, awaria, która nie zadziałała, to błąd, a jeden przypadek testowy niesie kod wyjścia przebiegu. `--junit -` wysyła JUnit XML na standardowe wyjście zamiast raportu JSON. W oknie *Zapisz raport...* oferuje oba formaty.
