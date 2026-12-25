---
title: Pytania
slug: pytania
seoTitle: Pytania o Virtual Peripheral Lab
description: "Czy to atrapa? Czy dotyka moich dysków, potrzebuje internetu albo uprawnień administratora? Czy jest darmowy w pracy? Krótkie odpowiedzi na pierwsze pytania."
lead: "O co ludzie pytają najpierw, w skrócie. Reszta dokumentacji idzie głębiej."
translatedFrom: "d0bd021c539f"
layout: faq
faq:
  - question: Czy to atrapa?
    answer: "Nie. Windows widzi dysk, montuje na nim system plików i nadaje mu literę, jeśli scenariusz o nią prosi. Twoja aplikacja dociera do niego tymi samymi wywołaniami, których używa dla każdego dysku, a awarie dzieją się w samym urządzeniu, więc błędy przechodzą przez cały Windows do Twojej aplikacji, tak jak przy prawdziwej awarii. W Twojej aplikacji nic nie musi się zmienić i nic nie jest w niej podmieniane."
  - question: Czy dotyka moich prawdziwych dysków?
    answer: "Nie. Awarie, formatowanie i każdy zapis trafiają tylko na urządzenie utworzone przez ten sam przebieg. Zanim narzędzie zadziała na dysku, sprawdza, że to jest to urządzenie, a wszystko inne odrzuca z kodem wyjścia `20` - to reguła, nie ostrzeżenie. Więcej mówi strona [Jak chroni Twój komputer](/docs/safety/)."
  - question: Czy potrzebuje internetu?
    answer: "Nigdy. Bez telemetrii, bez sprawdzania aktualizacji, bez raportów o awariach, bez konta. Jedyne gniazdo, które otwiera, to cel iSCSI na `127.0.0.1`, na czas przebiegu."
  - question: Czy potrzebuje uprawnień administratora?
    answer: "Do utworzenia urządzenia tak - uruchomienie usługi inicjatora iSCSI i dodanie dysku do Windows ich wymagają. Do podglądu i odczytu scenariusza nie."
  - question: Czy działa na Windows 10 albo Windows Server?
    answer: "W Windows Server 2025 w naszych próbach działało wszystko: urządzenie, awarie, okno i wiersz poleceń. Windows 10 i starszych serwerów jeszcze nie sprawdzaliśmy. O ile strona nie mówi inaczej, to, co na niej jest, zmierzono na Windows 11 64-bit. Zgłoszenie z innego Windows jest mile widziane w [zgłoszeniach](https://github.com/donislawdev/VirtualPeripheralLab/issues)."
  - question: Czy symuluje klawiaturę, mysz albo port szeregowy?
    answer: "Nie w tej wersji. To tylko pamięć masowa: pendrive'y, karty pamięci i dyski stałe."
  - question: Czy jest darmowy? Czy mogę go używać w pracy?
    answer: "Tak i tak. GPL-3.0. Używanie go w Twoim CI nie zmusza Cię do otwarcia kodu Twojej aplikacji: narzędzie działa jako osobny proces, który ją testuje, a Twoja aplikacja nie staje się utworem od niego zależnym. Scenariusz, który napiszesz, to Twój własny plik."
  - question: Czy to produkt Microsoftu?
    answer: "Nie. Virtual Peripheral Lab to niezależny projekt open source, niepowiązany z Microsoftem, przez niego niepopierany ani niesponsorowany. Windows jest znakiem towarowym grupy Microsoft."
  - question: Coś w raporcie jest nie tak. Gdzie to zgłosić?
    answer: "W [zgłoszeniach](https://github.com/donislawdev/VirtualPeripheralLab/issues), razem z raportem przebiegu - to najbardziej przydatna rzecz, jaką możesz tam wkleić. Równie mile widziana jest awaria, która dotarła do Twojej aplikacji jako inny błąd, i usterka spotykana w terenie, której narzędzie nie umie odtworzyć."
---
