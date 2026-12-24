---
title: Jak sprawdzić program na wolnym pendrivie albo dysku
linkTitle: Wolny pendrive
slug: wolny-pendrive
seoTitle: Jak zasymulować wolny dysk albo pendrive w Windows
description: "Cztery sposoby na wolny dysk w Windows: stary pendrive, limit prędkości w VirtualBox i Hyper-V oraz wirtualny pendrive, który odpowiada z opóźnieniem."
lead: "Na dysku SSD programisty zapis kończy się, zanim go zobaczysz. Na zużytym pendrivie ten sam zapis trwa kilka sekund i właśnie wtedy okno przestaje odpowiadać, mija limit czasu albo ktoś klika Zapisz drugi raz."
translatedFrom: "b0ab03a2ff2f"
---

## Cztery sposoby w porównaniu

Nie znaleźliśmy w Windows ustawienia, które spowalnia dysk. Można to obejść tak:

| Sposób | Co spowalnia | Do czego się nadaje |
|---|---|---|
| Stary pendrive | wszystko, w stopniu, na który nie masz wpływu | pierwsze sprawdzenie |
| VirtualBox | dysk maszyny wirtualnej, do podanej liczby megabajtów na sekundę | pasek postępu, szacowany czas do końca |
| Hyper-V | dysk maszyny wirtualnej, do podanej liczby operacji na sekundę | to samo, gdy i tak używasz Hyper-V |
| Virtual Peripheral Lab | każdy odczyt i zapis o tyle samo | zawieszone okno, limit czasu, przycisk Anuluj, test do powtarzania w CI |

Stary pendrive to prawdziwy sprzęt i na tym polega też jego słabość. Nikt inny nie ma takiego samego, nikt nie powie, jak wolny był w danym teście, i nie da się go włożyć do serwera, na którym budujesz program.

## Limit w megabajtach na sekundę

Do tego potrzebujesz maszyny wirtualnej z Twoim programem w środku. Dodaj jej drugi dysk i ogranicz właśnie jego. Limit na dysku, z którego startuje Windows, spowolni cały system, a nie tylko Twój program.

**VirtualBox** ogranicza dysk przez grupę przepustowości. Ta pozwala na 5 MB na sekundę:

```
VBoxManage bandwidthctl "Test machine" add Slow --type disk --limit 5M
VBoxManage storageattach "Test machine" --storagectl "SATA" --port 1 --device 0 --type hdd --medium slow.vdi --bandwidthgroup Slow
```

Limit możesz zmieniać, gdy maszyna działa. Obejmuje tylko asynchroniczne operacje wejścia-wyjścia, więc opcję *Use Host I/O Cache* przy tym kontrolerze zostaw wyłączoną. Szczegóły ma [podręcznik VirtualBox](https://www.virtualbox.org/manual/ch05.html#storage-bandwidth-limit) (po angielsku).

**Hyper-V** liczy operacje po 8 KB, a nie megabajty. 640 takich operacji na sekundę to 5 MB na sekundę:

```
Set-VMHardDiskDrive -VMName "Test machine" -ControllerType SCSI -ControllerNumber 0 -ControllerLocation 1 -MaximumIOPS 640
```

Operacja mniejsza niż 8 KB liczy się jak cała, więc program, który zapisuje małymi kawałkami, dostanie mniej niż 5 MB na sekundę. [Microsoft wyjaśnia, jak to liczy](https://learn.microsoft.com/windows-server/administration/performance-tuning/role/hyper-v-server/storage-io-performance#storage-quality-of-service-qos).

## Pendrive, który odpowiada z opóźnieniem

[Virtual Peripheral Lab](/) daje Windows 11 [wirtualny pendrive](/guides/virtual-usb-drive/), uruchamia Twój program i każe czekać każdemu odczytowi i zapisowi na tym pendrivie. Maszyna wirtualna nie jest potrzebna. W scenariuszu [`slow-pendrive`](/scenarios/slow-pendrive/) każda operacja czeka ćwierć sekundy:

```yaml
timeline:
  - on: { start: true }
    apply: latency
    with:
      delayMs: 250
```

Uruchom go w terminalu otwartym jako administrator. `my-app.yaml` to [krótki plik, który wskazuje Twój program](/docs/launch-profile/):

```
vpl run scenarios/slow-pendrive.yaml --launch-profile my-app.yaml
```

**Czeka każda operacja, a nie każdy plik.** Na pendrivie z exFAT zapis 128 KB zajął w tym scenariuszu 7 operacji i około 1,5 sekundy. Zapis 4 KB zajął 11 operacji, więc mały plik wcale nie zapisuje się szybko. Zmień `delayMs`, żeby pendrive był szybszy albo wolniejszy.

Jeśli pendrive ma zacząć normalnie i zwolnić później, zamiast `start: true` wpisz `bytesWritten: 1000000`. Opóźnienie zacznie się wtedy po pierwszym megabajcie.

Limitu w megabajtach na sekundę jeszcze nie ma. Jeśli tego potrzebujesz, na razie użyj maszyny wirtualnej.

## Na co patrzeć

- Czy okno odpowiada, gdy program zapisuje?
- Czy pasek postępu się rusza, a czas do końca ma sens?
- Czy Anuluj działa i co po sobie zostawia?
- Czy drugie kliknięcie Zapisz uruchamia drugi zapis?
- Jeśli program po jakimś czasie rezygnuje, to czy o tym mówi i czy zachowuje pracę użytkownika?

Strona [`latency`](/faults/latency/) opisuje wszystkie ustawienia, a [uruchamianie w CI](/docs/ci/) pokazuje, jak powtarzać ten test przy każdej wersji.
