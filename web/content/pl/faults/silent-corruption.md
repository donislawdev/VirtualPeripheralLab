---
title: silent-corruption
codeTitle: true
seoTitle: Symulacja cichego przekłamania danych na dysku
description: "Wirtualny dysk, który przy odczycie zwraca inne bajty, niż zapisano, bez żadnego błędu. Test dla aplikacji, która sprawdza, co czyta, i dla takiej, która nie."
lead: "Odczyty z jednej części urządzenia zwracają inne bajty, niż zapisano, bez żadnego błędu. Zapis jest przyjęty, odczyt się kończy, a zła jest tylko treść."
effect: "odczyty zwracają inne bajty, niż zapisano"
translatedFrom: "45c6106d28cc"
---

## Co widzi Twoja aplikacja

Żadnego błędu. Każda operacja się udaje. Bajty, które wracają z jednego obszaru urządzenia, nie są tymi, które tam trafiły, a jedyny sposób, żeby się o tym dowiedzieć, to je sprawdzić - suma kontrolna, skrót, format, który sam się weryfikuje.

## W scenariuszu

```yaml
timeline:
  - on: { start: true }
    apply: silent-corruption
```

Format nie ma jeszcze ustawienia, które wybiera zmieniane bajty. Urządzenie zmienia ustalony przez siebie obszar, a raport podaje jego przesunięcie i długość, więc przebieg nigdy nie udaje, że ktoś go wybrał.

## Których plików sięga

Ten obszar to jeden sektor na samym końcu urządzenia, więc większość plików nigdy na niego nie trafia. Na exFAT należy do pliku, który zapełnia dysk do końca: na dysku zapełnionym 80 plikami jeden wrócił zmieniony. Na FAT32 i NTFS nie leżał tam żaden plik.

Twoja aplikacja spotka więc tę awarię, gdy zapełni dysk z exFAT do ostatniego bajtu albo gdy czyta samo urządzenie, tak jak program, który tworzy lub sprawdza obrazy dysków.

## Skąd przebieg to wie

Awarii, w której nic się nie psuje, można dowieść tylko treścią, więc narzędzie samo czyta urządzenie i porównuje. Ten odczyt omija pamięć podręczną systemu, bo musi: ta sama treść czytana z tego samego urządzenia dała zero różnych bajtów przez system plików i osiem przy odczycie surowego sektora. Pamięć podręczna ukryła awarię wstrzykniętą na własnym urządzeniu narzędzia.

To samo dotyczy Twojej aplikacji. Odczytanie pliku przez system plików zaraz po jego zapisaniu może przeczytać tylko pamięć podręczną i niczego nie dowieść o nośniku.

## Co sprawdzić w aplikacji

- Czy sprawdza to, co czyta, tam, gdzie zły bajt ma znaczenie - archiwum, baza danych, kopia zapasowa?
- Gdy sprawdzenie się nie uda, czy mówi, że plik jest uszkodzony, zamiast się wywrócić albo pracować na nim dalej?
- Czy trzyma dobrą kopię albo wskazuje ją użytkownikowi?

## Scenariusze, które jej używają

{{< scenarios-using "silent-corruption" >}}
