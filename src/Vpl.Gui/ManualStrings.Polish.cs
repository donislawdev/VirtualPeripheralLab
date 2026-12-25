using Vpl.Core.Devices;

namespace Vpl.Gui;

/// <content>The sentences in Polish.</content>
public static partial class ManualStrings
{
    private static readonly Dictionary<string, string> Polish = new(StringComparer.Ordinal)
    {
        [Heading] = "Awarie ręcznie",
        [Explanation] =
            "Utwórz wirtualne urządzenie, zapisuj na nim pliki swoją aplikacją i w trakcie jej pracy włączaj "
            + "oraz wyłączaj awarie. Działają tylko na wirtualnym urządzeniu, nigdy na Twoich prawdziwych "
            + "dyskach.",
        [ScreenSwitch] = "Ekran",
        [ScreenHeldByDevice] = "Do drugiego ekranu przejdziesz po zwolnieniu urządzenia.",
        [ScreenHeldByRun] = "Do drugiego ekranu przejdziesz po zakończeniu przebiegu.",
        [DeviceSection] = "Urządzenie",
        [KindLabel] = "Rodzaj",
        [KindUsb] = "Pendrive",
        [KindUsbNote] = "Można go wysunąć, tak jak pendrive z portu USB.",
        [KindFixed] = "Dysk stały",
        [KindFixedNote] =
            "Zostaje w komputerze, tak jak dysk wewnętrzny. Windows 11 może od razu zacząć go szyfrować i "
            + "wtedy zapisuje na nim, zanim zrobi to którykolwiek z Twoich programów.",
        [KindFromScenario] = "Z pliku scenariusza",
        [KindFromScenarioNote] =
            "Urządzenie powstanie tak, jak opisuje je plik. Awarie z pliku są pomijane, bo włączasz je "
            + "samodzielnie.",
        [SizeLabel] = "Rozmiar",
        [SizeNote] = "Całe urządzenie jest trzymane w pamięci komputera i zajmuje jej tyle, dopóki go nie zwolnisz.",
        [FileSystemLabel] = "System plików",
        [NameLabel] = "Nazwa dysku",
        [NameNote] = "Widać ją w Eksploratorze plików obok litery dysku. Puste pole to dysk bez nazwy.",
        [LabelTooLong] = "Przy {0} nazwa może mieć najwyżej {1} znaków.",
        [LabelHasASign] = "Nazwa nie może zawierać żadnego z tych znaków: {0}",
        [CreateNote] =
            "W ciągu kilku sekund pojawi się w Windows jako nowy dysk. Zostanie do chwili, gdy je zwolnisz "
            + "albo zamkniesz to okno.",
        [ElevationNeeded] =
            "Utworzenie wirtualnego urządzenia wymaga praw administratora, których to okno nie ma. Uruchom "
            + "okno ponownie jako administrator. Windows zapyta o zgodę, a wybrane tu urządzenie będzie "
            + "wybrane także w nowym oknie.",
        [StateCreating] = "Trwa tworzenie urządzenia",
        [StateCreatingNote] = "Gdy będzie gotowe, w Windows pojawi się nowy dysk.",
        [StateHealthy] = "Urządzenie działa prawidłowo",
        [StateHealthyNote] = "Otwórz swoją aplikację, zapisz coś na tym dysku i włącz poniżej awarię.",
        [StateWaitingNote] = "Pracuj dalej w swojej aplikacji. Awaria włączy się sama.",
        [StateActing] = "Działa awaria {0}",
        [StateOut] = "Urządzenie jest wyjęte",
        [StateOutNote] = "Jego dysk zniknął z Windows, tak jakby ktoś wyrwał pendrive z portu.",
        [StateReleasing] = "Trwa zwalnianie urządzenia",
        [StateReleasingNote] = "Za chwilę jego dysk zniknie z Windows.",
        [DriveIs] = "Dysk {0}:",
        [DriveWithoutLetter] = "Bez litery dysku",
        [WaitsForBytes] = "Czeka na włączenie: {0}, po zapisaniu jeszcze {1}.",
        [ActionRepair] = "Napraw urządzenie",
        [ActionPlugIn] = "Włóż z powrotem",
        [ActionCancelWaiting] = "Odwołaj czekającą awarię",
        [ActionRelease] = "Zwolnij urządzenie",
        [ReleaseQuestion] = "Zwolnić urządzenie? Jego dysk zniknie z Windows, a zapisane na nim pliki przepadną.",
        [CloseQuestion] = "Zamknąć okno? Najpierw zostanie zwolnione urządzenie, a zapisane na nim pliki przepadną.",
        [NotSavedYet] = "Włączone przez Ciebie awarie nie są jeszcze zapisane jako scenariusz.",
        [ActionConfirmRelease] = "Tak, zwolnij",
        [ActionKeepDevice] = "Zostaw urządzenie",
        [SessionOver] = "Urządzenie jest zwolnione. Możesz utworzyć kolejne.",
        [SessionOverWithTrouble] =
            "Sesja się zakończyła, ale nie wszystko się udało. Co się stało, mówi dziennik poniżej.",
        [SessionNeverBegan] = "Urządzenie nie powstało. Dlaczego, mówi dziennik poniżej.",
        [SessionThrew] = "Program napotkał błąd, którego się nie spodziewał, i sesja się zakończyła: {0}",
        [FaultSection] = "Następna awaria",
        [FaultLabel] = "Awaria",
        [StartLabel] = "Początek",
        [StartNow] = "Od razu",
        [StartNowNote] = "Działa od chwili naciśnięcia przycisku.",
        [StartInSeconds] = "Za kilka sekund",
        [StartInSecondsNote] = "Daje czas na powrót do Twojej aplikacji.",
        [StartAfterBytes] = "Po zapisaniu danych",
        [StartAfterBytesNote] = "Uderza w środku zapisywania, gdy na urządzenie trafi jeszcze tyle danych.",
        [SecondsHint] = "Ile sekund, najwyżej {0}.",
        [AmountHint] = "Na przykład 500 KB albo 5 MB.",
        [DelayHint] = "O ile dłużej trwa każda operacja, w milisekundach, od {0} do {1}. 1000 to jedna sekunda.",
        [FreeBytesHint] = "Ile miejsca zostaje wolnego, na przykład 500 KB albo 5 MB. Puste pole: ani trochę.",
        [OneInHint] = "5 oznacza, że awaria trafia jedną operację na pięć. Puste pole: każdą.",
        [ActionSwitchOn] = "Włącz awarię",
        [OneAtATime] = "Naraz działa jedna awaria. Nowa zastępuje poprzednią.",
        [WhilePulledOut] = "Urządzenie jest wyjęte. Włóż je z powrotem, żeby włączyć kolejną awarię.",
        [TrafficSection] = "Co się dzieje na urządzeniu",
        [PaneLabel] = "Pokaż",
        [PaneTraffic] = "Zapisy i odczyty",
        [PanePrograms] = "Programy i błędy",
        [ColumnProgram] = "Program",
        [ColumnWritten] = "Zapisał",
        [ColumnRead] = "Odczytał",
        [ColumnErrors] = "Błędy",
        [ErrorRepeated] = "{0} Zdarzyło się to {1} razy.",
        [TrafficWritten] = "Zapisano: łącznie {0}, w ostatniej sekundzie {1}",
        [TrafficRead] = "Odczytano: łącznie {0}, w ostatniej sekundzie {1}",
        [TrafficScale] = "Ostatnie 60 sekund. Górna linia to {0} na sekundę.",
        [TrafficAt] = "{0} s temu: zapisano {1}, odczytano {2}.",
        [TrafficNote] = "Zapisuje i czyta tu także Windows, nie tylko Twoja aplikacja.",
        [EffectRefused] = "Odmówione operacje",
        [EffectDelayed] = "Opóźnione operacje",
        [EffectChanged] = "Zmienione przy odczycie",
        [EffectHeldBack] = "Przyjęte, niezapisane",
        [EffectsNote] = "Liczone od chwili, gdy urządzenie było gotowe.",
        [JournalSection] = "Dziennik",
        [JournalEmpty] = "Tu pojawi się, linia po linii, to, co dzieje się z urządzeniem.",
        [ActionSave] = "Zapisz jako scenariusz...",
        [SaveNote] =
            "Plik powtórzy to urządzenie i jego awarie bez Twojego udziału, przy tej samej ilości zapisanych "
            + "danych. Uruchomisz go na drugim ekranie albo w swoim CI.",
        [ScenarioSaveFilter] = "Scenariusze (*.yaml)|*.yaml|Wszystkie pliki (*.*)|*.*",
        [ScenarioFileName] = "moj-scenariusz",
        [StayOnTop] = "Trzymaj to okno nad innymi",
        [GalleryChoices] = "Wybory i pola do zaznaczenia",
        [GalleryForm] = "Wiersze formularza",
        [GallerySwitch] = "Przejście między ekranami, wolne i wstrzymane",
        [GalleryCard] = "Urządzenie w trybie ręcznym, w każdym stanie",
        [GalleryQuestion] = "Pytanie przed czymś, czego nie da się cofnąć",
        [DecimalSign] = ",",
        [EffectOf(FaultNames.WriteError)] =
            "Każdy zapis jest odrzucany z błędem wejścia-wyjścia (kod 1117). Odczyt działa dalej.",
        [EffectOf(FaultNames.NoSpace)] =
            "Dysk jest pełny. Programy dostają błąd „Za mało miejsca na dysku” (kod 112).",
        [EffectOf(FaultNames.WriteProtect)] =
            "Dysk staje się tylko do odczytu. Programy dostają błąd „Nośnik jest zabezpieczony przed "
            + "zapisem” (kod 19).",
        [EffectOf(FaultNames.AbruptDisconnect)] =
            "Dysk znika, tak jakby ktoś wyrwał pendrive z portu. Otwarte pliki przestają działać, a ostatnie "
            + "zmiany mogą przepaść.",
        [EffectOf(FaultNames.UnflushedWriteCache)] =
            "Każdy zapis się udaje, ale nowe dane zostają w pamięci urządzenia, dopóki program nie poprosi o "
            + "ich utrwalenie. Żeby zobaczyć, co przepada, włącz potem abrupt-disconnect.",
        [EffectOf(FaultNames.Latency)] =
            "Każdy odczyt i zapis trwa dłużej. Programy mogą wyglądać na zawieszone.",
        [EffectOf(FaultNames.SilentCorruption)] =
            "Odczyt samego końca urządzenia zwraca inne dane, niż zapisano, i nie pojawia się żaden błąd. Na "
            + "exFAT leży tam plik, który zapełnił dysk do końca. Na FAT32 i NTFS nie ma tam żadnego pliku.",
    };
}
