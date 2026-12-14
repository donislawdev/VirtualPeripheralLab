---
title: Awarie
slug: awarie
seoTitle: Awarie nośnika, które wstrzykniesz w wirtualny pendrive
description: "Awarie, które wstrzykniesz w wirtualny pendrive albo dysk: odrzucone zapisy, pełny dysk, ochrona przed zapisem, wolne operacje, utracone zapisy, przekłamania."
lead: "Awaria dzieje się w samym urządzeniu, więc błąd przechodzi przez cały Windows - system plików, pamięć podręczną, ponowienia - a Twoja aplikacja spotyka go tak, jak na zepsutym pendrivie."
translatedFrom: "eab5c518ca2b"
---

## Jak awaria dociera do Twojej aplikacji

Oś czasu scenariusza mówi, która awaria zaczyna się kiedy: od pierwszej operacji albo gdy urządzenie przyjmie określoną liczbę bajtów. Od tej chwili samo urządzenie zachowuje się źle - odpowiada z opóźnieniem, odrzuca zapis, zgłasza się jako tylko do odczytu albo trzyma to, co dostało, w pamięci podręcznej, która znika razem z nim.

Twoja aplikacja nie jest zmieniana i nic w niej nie jest podmieniane. Dostaje to, co Windows zrobi z awarią: ten sam kod błędu, ten sam komunikat w języku Windows, te same ponowienia po drodze. Dlatego awaria nie zawsze do niej dociera - Windows ponawia odrzucony zapis, a ponowienie, które trafi na zapis przyjęty przez urządzenie, ukrywa awarię. Przebieg liczy osobno to, co zrobiło urządzenie, i to, co przeszła Twoja aplikacja, więc widać, kiedy tak się stało.

## Co jeszcze przyjdzie

W planach są jeszcze dwie awarie: `abrupt-disconnect`, pendrive wyrwany w połowie zapisu, i `slow-motion`, każda operacja rozciągnięta tak, żeby dało się obejrzeć pasek postępu i przycisk Anuluj. [Uczciwe ograniczenia](/docs/honest-limits/) mówią, czego jeszcze brakuje.

## Wszystkie awarie
