---
title: latency
codeTitle: true
seoTitle: Symulacja wolnego pendrive'a albo dysku z opóźnieniem
description: "Spowolnij każdy odczyt i zapis wirtualnego pendrive'a i zobacz, czy aplikacja się zawiesza, rezygnuje po własnym limicie czasu, czy pozwala anulować."
lead: "Każda operacja obsłużona przez urządzenie wraca z opóźnieniem. Nic się nie psuje i nie ma żadnego błędu - urządzenie jest tylko wolne, jak zużyty pendrive od chwili podłączenia."
effect: "każda operacja jest wolna"
translatedFrom: "b16e64b8f31b"
---

## Co widzi Twoja aplikacja

Żadnego błędu. Każdy odczyt i zapis dalej się udaje, tylko o stałe opóźnienie później. Zmienia się czas: zapis, który trwał mgnienie oka, trwa sekundy, a okno, które czeka na niego w złym wątku, przestaje odpowiadać.

**Opóźnienie dotyczy operacji, nie pliku**, a mały plik kosztuje więcej operacji na bajt niż duży. Zmierzone na exFAT przy ćwierć sekundy: 128 KiB zajęło 7 operacji, około 1,5 s, a 4 KiB zajęły 11. Mały zapis jest wolniejszy, niż wygląda.

## W scenariuszu

```yaml
timeline:
  - on: { start: true }
    apply: latency
    with:
      delayMs: 250
```

- **`delayMs`** - o ile milisekund później wraca każda operacja, najwyżej 20000. Jest wymagane: każda liczba wybrana przez samo narzędzie decydowałaby o skali eksperymentu.
- **`frequency: { oneIn: N }`** - opóźnia jedną operację na N zamiast każdej.

## Co sprawdzić w aplikacji

- Czy okno odpowiada w trakcie zapisu, czy się zawiesza?
- Czy pokazuje postęp i czy da się anulować?
- Czy rezygnuje po własnym limicie czasu, a jeśli tak, czy o tym mówi i zachowuje pracę?
- Czy drugie kliknięcie *Zapisz* zaczyna drugi zapis na pierwszym?

## Scenariusze, które jej używają

{{< scenarios-using "latency" >}}
