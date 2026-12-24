---
title: Virtual Peripheral Lab
seoTitle: "Virtual Peripheral Lab - symulacja psującego się pendrive'a"
description: "Wirtualny pendrive albo dysk, który psuje się na zawołanie - zwalnia, zapełnia się, blokuje zapis albo odrzuca zapisy - i to, co zrobi wtedy Twoja aplikacja."
translatedFrom: "d68ff5068f2e"
hero:
  eyebrow: "Okno i wiersz poleceń · Windows 11"
  title: Twoja aplikacja zapisuje bez problemu.
  turn: Dopóki nośnik nie padnie.
  lead: "**Virtual Peripheral Lab** daje Windowsowi wirtualny pendrive albo dysk, który psuje się na zawołanie - zwalnia, zapełnia się, przechodzi w tryb tylko do odczytu albo odrzuca zapisy - i pokazuje, co Twoja aplikacja wtedy zrobiła. Ta sama awaria przy tym samym bajcie, w każdym przebiegu."
  facts:
    - Darmowy i otwarty, GPL-3.0
    - Działa bez internetu, bez telemetrii
    - Nigdy nie dotyka Twoich dysków
run:
  eyebrow: Prawdziwy przebieg
  title: Co zrobiło urządzenie i co przeszła Twoja aplikacja
  text: "Scenariusz `dying-pendrive` na programie, który zapisuje jeden duży plik, na maszynie testowej. Pendrive zwolnił po pierwszym megabajcie, po czterech odrzucał co piąty zapis, a po ośmiu przeszedł w tryb tylko do odczytu. To, co zrobiło urządzenie, i to, co zrobiły procesy Twojego programu, jest liczone osobno, bo Windows sam też zapisuje na nowym urządzeniu."
  caption: Windows 11 na maszynie testowej, skrócone tam, gdzie są kropki
  link:
    text: Co mówi przebieg
    page: /docs/reports
steps:
  eyebrow: Jak to działa
  title: Opisz awarię raz, uruchamiaj ją przy każdej wersji
  items:
    - title: Opisz awarię
      text: "Scenariusz to krótki plik YAML: urządzenie, co się psuje i po ilu bajtach. Zacznij od gotowego z biblioteki albo skopiuj jeden i zmień liczby."
    - title: Wskaż swój program
      text: "Profil uruchomienia wskazuje Twój plik `.exe`. Narzędzie pokazuje dokładne polecenie i czeka na Twoje „tak”, a potem tworzy urządzenie i uruchamia na nim program."
    - title: Przeczytaj, co się stało
      text: "Co zrobiła każda awaria, co Twój program zapisał i na czym mu się nie udało, oraz kod wyjścia, na który zareaguje potok CI. Zapisane jako JSON albo JUnit XML."
faults:
  eyebrow: Awarie
  title: Awarie, na które trafiają Twoi użytkownicy, na zawołanie
  text: "Każda awaria dzieje się w samym urządzeniu, więc błąd przechodzi przez cały Windows i Twoja aplikacja dostaje go tak, jak dostałaby go od zepsutego pendrive'a."
  more: Każda awaria dokładnie
scenarios:
  eyebrow: Biblioteka
  title: Scenariusze gotowe do uruchomienia
  text: "Każdy odtwarza prawdziwy problem z nośnikiem. Uruchom go takim, jaki jest, albo skopiuj i zmień liczby."
  more: Cała biblioteka
guides:
  eyebrow: Poradniki
  title: Jak to sprawdzić?
  text: "Wszystkie znane nam sposoby na wolny, pełny albo wyjęty pendrive w Windows, z tym narzędziem włącznie, i co który z nich pokazuje."
  more: Wszystkie poradniki
pipeline:
  eyebrow: W CI
  title: Własny kod wyjścia dla każdego zakończenia
  text: "`--allow-launch` daje zgodę z góry, gdy na agencie nie ma nikogo, kto by odpowiedział, a `--junit` zapisuje raport dla zakładki testów Twojego CI. Potok powinien padać co najmniej na `12` - awaria nie dotarła do urządzenia, więc przebieg niczego nie dowiódł - i na wszystkim od `20` w górę."
  caption: polecenie i kody, które potok widzi najczęściej
  link:
    text: Uruchamianie w CI
    page: /docs/ci
promises:
  eyebrow: Co obiecuje
  title: Zrobiony dla maszyn z prawdziwymi danymi
  text: "Narzędzie, które podłącza dyski i uruchamia programy, musi uważać na całą resztę. Oto zasady, których się trzyma."
  items:
    - title: Nigdy Twoje dyski
      text: "Awarie, formatowanie i każdy zapis trafiają tylko na urządzenie utworzone przez ten sam przebieg. Każdy inny cel jest odrzucany z kodem wyjścia `20` - to reguła, nie ostrzeżenie."
    - title: Nic nie rusza bez Twojego „tak”
      text: "Zanim Twój program wystartuje, narzędzie pokazuje dokładne polecenie, każdą część osobno, i czeka. Scenariusz w ogóle nie może wskazać programu."
    - title: Przebieg nie twierdzi więcej, niż zrobił
      text: "Awaria, która nie zadziałała, reguła, która nie mogła ocenić, urządzenie, które zostało podłączone - każde z nich jest nazwane na ekranie i w raporcie."
    - title: Nic z internetu
      text: "Bez telemetrii, bez sprawdzania aktualizacji, bez konta. Jedyne gniazdo to gniazdo samego urządzenia, na `127.0.0.1`, na czas przebiegu."
    - title: Prawdziwe błędy, nie atrapa
      text: "Windows widzi prawdziwy dysk z prawdziwym systemem plików. W Twojej aplikacji nic się nie zmienia, a błędy są tymi, które Windows naprawdę wysyła."
    - title: Otwarty kod
      text: "GPL-3.0. Używanie go w Twoim CI nie zmusza Cię do otwarcia kodu Twojej aplikacji."
  link:
    text: Jak chroni Twój komputer
    page: /docs/safety
cta:
  title: Zepsuj nośnik celowo
  text: "Pobierz, uruchom jako administrator, wybierz dying-pendrive i wskaż swój program. Pierwszy przebieg zajmuje około dwóch minut."
---
