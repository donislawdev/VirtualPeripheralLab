---
title: Profil uruchomienia
slug: profil-uruchomienia
seoTitle: Profil uruchomienia - jak narzędzie uruchamia Twój program
description: "Profil uruchomienia to Twój własny mały plik YAML, który wskazuje testowany program, jego argumenty, katalog roboczy i folder dla urządzenia."
lead: "Profil uruchomienia to Twój własny mały plik, który mówi, jak uruchomić testowany program. Zostaje na Twojej maszynie, a narzędzie nigdy samo go nie szuka - za każdym razem go wskazujesz."
translatedFrom: "b41ac6214da4"
---

## Plik

{{< readme-code "## Two minutes with it" 2 >}}

| Pole | Co to jest |
|---|---|
| `executable` | Pełna ścieżka do pliku `.exe` programu. Wymagane |
| `arguments` | Lista, każdy argument osobno - nic nie jest dzielone ani sklejane |
| `workingDirectory` | Pełna ścieżka. Bez niej narzędzie żadnego nie wybiera |
| `mountPath` | Folder na dysku z literą, w którym urządzenie też się pojawia |

Program jest wskazany pełną ścieżką, bo samą nazwę Windows szuka po swojemu, nigdy w katalogu roboczym, i mógłby uruchomić coś innego. Każdy argument jest osobnym wpisem, bo przy sklejaniu ich w jeden wiersz i ponownym dzieleniu cudzysłów albo spacja zmienia to, co się uruchomi.

## Gdzie zapisuje Twoja aplikacja

Nowa litera dysku jest wygodna do testów, ale większość programów nigdy na nią nie zapisuje. Zapisują do własnego folderu, do dokumentów użytkownika albo do ścieżki ze swoich ustawień. Dla nich daj urządzeniu oprócz litery **folder**: `mountPath` w profilu uruchomienia albo *Folder dla urządzenia* w oknie.

Urządzenie pojawia się wtedy także w tym folderze, więc to, co Twój program tam zapisze, trafia na psujące się urządzenie. Folder, którego nie ma, jest tworzony i potem usuwany. Jeśli Windows nie zamontuje tam urządzenia, przebieg się zatrzymuje, zamiast pozwolić programowi pisać do folderu na Twoim własnym dysku.

Gdy przebieg kończy się bez niczego, co dotarło do urządzenia, wynik mówi, że aplikacja najpewniej zapisała gdzie indziej.

## Gdy Twój program uruchamia inny

Przebieg kończy się, gdy kończy się wskazany program. Program, który on uruchomił i zostawił włączony - pomocnik w tle albo właściwa aplikacja za małym programem startowym - nie zatrzymuje urządzenia. Przebieg daje mu dwie sekundy na zakończenie, potem zwalnia urządzenie, a dziennik wymienia każdy program, który nadal działa, razem z jego numerem PID.

Jeśli to właśnie ten program chcesz testować, wskaż go w `executable`. Przebieg będzie wtedy trwał tak długo jak on.

## Zgoda, zanim Twój program wystartuje

Przebieg z profilem uruchomienia pokazuje dokładne polecenie, zanim uruchomi Twój program, każdą część osobno, i czeka na „tak”. W oknie to ekran z dwoma przyciskami. W terminalu to pytanie, a każda odpowiedź inna niż yes jest odmową.

W sesji, w której nie ma nikogo, kto by odpowiedział - agent CI, zadanie zaplanowane - nie ma na co czekać, więc przebieg kończy się kodem wyjścia `21`. `--allow-launch` to zgoda dana z góry, tylko na ten przypadek. [CI](/docs/ci/) pokazuje ją w potoku.

## Twój program działa jako administrator

Narzędzie potrzebuje uprawnień administratora, żeby utworzyć urządzenie, a program, który uruchamia, je dziedziczy. To nie jest piaskownica. Testuj programy, którym ufasz na tyle, żeby uruchomić je jako administrator, najlepiej na maszynie testowej albo w maszynie wirtualnej.
