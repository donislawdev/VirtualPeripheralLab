---
title: Uruchamianie w CI
linkTitle: CI
slug: ci
seoTitle: Testy awarii nośnika w CI na agencie z Windows
description: "Uruchamiaj scenariusz z psującym się pendrive'em albo dyskiem przy każdej kompilacji na agencie z Windows: zgoda z góry, JUnit XML i kody wyjścia."
lead: "Ten sam scenariusz, na którym Twój program padł na Twoim biurku, może go wywrócić przy każdej kompilacji. W potoku przebieg potrzebuje trzech rzeczy: zgody z góry, raportu zrozumiałego dla CI i kodu wyjścia, na który da się zareagować."
translatedFrom: "9bfaf22b30ab"
---

## Polecenie

{{< readme-code "## In CI" 1 >}}

- **`--allow-launch`** to zgoda dla sesji, w której nie ma nikogo, kto by odpowiedział. Bez niej przebieg, który uruchomiłby program w sesji nieinteraktywnej, kończy się kodem wyjścia `21`, zamiast czekać.
- **`--junit results.xml`** zapisuje obok raportu JSON raport JUnit XML dla zakładki testów Twojego systemu CI. Każda reguła to przypadek testowy, awaria, która nie zadziałała, to błąd, a jeden przypadek testowy niesie kod wyjścia przebiegu. `--junit -` wysyła go zamiast tego na standardowe wyjście.
- **`ci-app.yaml`** to [profil uruchomienia](/docs/launch-profile/), który wskazuje wersję Twojego programu zbudowaną przez potok.

## Na czym kompilacja ma padać

Kod wyjścia jest kontraktem, a każde zakończenie ma własny. Potok powinien padać co najmniej na `12` - awaria nie dotarła do urządzenia, więc przebieg niczego nie dowiódł o Twojej aplikacji - i na wszystkim od `20` w górę. [Kody wyjścia](/docs/exit-codes/) mają całą tabelę.

Gdy pasuje więcej niż jedno zakończenie, wygrywa kod, który najmocniej mówi *nie wyciągaj wniosków z tego przebiegu*, a podsumowanie i tak wymienia każdą kategorię.

## Agent

Agent musi być maszyną z Windows 11, na której zadanie działa **jako administrator**, bo utworzenie urządzenia wymaga tych uprawnień. Najlepsza jest maszyna wirtualna trzymana do tego celu: każdy przebieg podłącza do Windows prawdziwy dysk na cały swój czas, a Twój program działa z uprawnieniami zadania.

Agenty udostępniane przez usługi CI to w większości Windows Server, na którym tego narzędzia jeszcze nie próbowano. Zgłoszenie z takiego agenta jest mile widziane w [zgłoszeniach](https://github.com/donislawdev/VirtualPeripheralLab/issues).

## Jeden przebieg naraz

Gdy jeden przebieg trzyma urządzenie, drugi na tej samej maszynie niczego nie tworzy i o tym mówi. Dwa zadania na jednym agencie nie pobiją się o urządzenie, a drugie dostaje informację, że ma poczekać, zamiast zgadywać.

## Zachowaj raport

Raport JSON idzie na standardowe wyjście, więc `vpl run ... > report.json` zapisuje go jako plik, który dołączysz do kompilacji obok `results.xml`. Oba opisują ten sam przebieg, a JSON ma każdą liczbę.

Jeśli krok działa w **Windows PowerShell 5.1**, napisz zamiast tego `vpl run ... | Out-File report.json -Encoding ascii`. Znak `>` zapisuje tam plik w UTF-16, a wiele programów czytających JSON, w tym `jq`, takiego pliku nie przyjmuje. Raport ma wyłącznie znaki ASCII, więc nic nie ginie. `cmd`, PowerShell 7 i Git Bash zapisują go poprawnie znakiem `>`.
