---
title: Biblioteka scenariuszy
slug: scenariusze
seoTitle: Biblioteka scenariuszy - psujące się pendrive'y i dyski
description: "Gotowe scenariusze dla wirtualnego pendrive'a albo dysku: umierający pendrive, zablokowana karta, pełny i wolny pendrive, utracone zapisy, zdrowe urządzenia."
lead: "Każdy scenariusz odtwarza prawdziwy problem z nośnikiem i każdy jest plikiem w folderze `scenarios` każdego wydania. Uruchom go takim, jaki jest, albo skopiuj i zmień liczby."
translatedFrom: "e6e66213fd25"
---

## Jak go uruchomić

W terminalu otwartym jako administrator, z [profilem uruchomienia](/docs/launch-profile/), który wskazuje Twój program:

```
vpl run scenarios/dying-pendrive.yaml --launch-profile my-app.yaml
```

W oknie wybierz plik w polu *Scenariusz*. Każdy scenariusz tutaj ma system plików i literę dysku, więc program, który zapisuje pliki, znajdzie urządzenie jak każdy inny dysk.

## Napisz własny

Scenariusz to krótki plik YAML. [Format scenariusza](/docs/scenario-format/) opisuje każde pole, a nowy scenariusz dla prawdziwego problemu z nośnikiem to jeden z najbardziej przydatnych [wkładów](https://github.com/donislawdev/VirtualPeripheralLab/blob/main/CONTRIBUTING.md) - dostaje go każdy użytkownik narzędzia.

## Biblioteka
