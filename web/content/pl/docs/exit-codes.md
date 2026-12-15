---
title: Kody wyjścia
slug: kody-wyjscia
seoTitle: Kody wyjścia vpl - co znaczy każde zakończenie przebiegu
description: "Każdy kod wyjścia vpl i jego znaczenie: przebieg z oceną, przebieg, który niczego nie dowiódł, odrzucony scenariusz, niebezpieczny cel, uruchomienie bez zgody."
lead: "Każde zakończenie przebiegu ma własny kod wyjścia, więc potok odróżni przebieg, który ocenił Twoją aplikację, od takiego, który niczego nie dowiódł."
translatedFrom: "de32f195ca9b"
---

## Tabela

Nazwy kodów zostają angielskie, bo tak pojawiają się w wyjściu programu i w skryptach.

{{< exit-codes >}}

## Gdy pasuje więcej niż jeden

Gdy pasuje więcej niż jedno zakończenie, wygrywa kod, który najmocniej mówi *nie wyciągaj wniosków z tego przebiegu*, a podsumowanie i tak wymienia każdą kategorię. Przebieg, w którym awaria nie zadziałała, a reguła nie mogła ocenić, kończy się kodem `12`, bo przebieg, który niczego nie wstrzyknął, nie ma czego oceniać.

## Na czym potok ma padać

Co najmniej na `12` - awaria nie dotarła do urządzenia, więc przebieg niczego nie dowiódł o Twojej aplikacji - i na wszystkim od `20` w górę. [CI](/docs/ci/) pokazuje całe polecenie.

## Kod Twojego programu to nie ten kod

Kod, którym kończy się Twój program, jest dowodem o testowanym programie. Przebieg podaje go osobno, jako `applicationExitCode` w raporcie JSON i jako osobny wiersz w dzienniku, i nigdy nie staje się on kodem wyjścia przebiegu.

## Kody mogą się jeszcze zmienić

Dopóki kody wyjścia nie zostaną ogłoszone jako stabilne, nowa wersja może je zmienić tak, że istniejące potoki przestaną działać. Każda taka zmiana jest wymieniona w [liście zmian](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CHANGELOG.md).
