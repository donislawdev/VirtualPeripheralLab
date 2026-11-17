using Vpl.Adapters.Iscsi;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>
/// The single place where a translation key becomes text a person reads on screen.
/// </summary>
/// <remarks>
/// The same shape as the command line catalogue and for the same reason: user facing
/// text is never a literal anywhere else, so there is exactly one place to look when
/// the wording is wrong and exactly one place to translate.
///
/// This is the half the command line does not have. The command line is English only
/// by rule, so its catalogue is the whole thing rather than one language of several.
/// The interface IS translated, which is why the lookup below takes a culture and why
/// a second language is a new table rather than a change to any view.
///
/// Fault names and scenario field names stay English in every language. They are
/// identifiers that travel inside scenario files and other people's repositories, not
/// prose, and translating them would break the files rather than help the reader.
/// </remarks>
public static class UiStrings
{
    /// <summary>The product's own name, which every title ends with.</summary>
    public const string WindowTitle = "gui.window.title";

    /// <summary>
    /// How a screen name and the product name make a title bar.
    /// </summary>
    /// <remarks>
    /// A key rather than punctuation in the code, because the order of the two halves is
    /// a translation decision. It is also the first sentence in this catalogue to take an
    /// argument at all, which is what made the missing formatting in Render reachable.
    /// </remarks>
    public const string WindowTitleFormat = "gui.window.titleFormat";
    public const string GalleryHeading = "gui.gallery.heading";
    public const string GalleryExplanation = "gui.gallery.explanation";
    public const string ActionPreview = "gui.action.preview";
    public const string ActionClose = "gui.action.close";
    public const string ActionOverlong = "gui.action.overlong";
    public const string CaptionButtons = "gui.caption.buttons";
    public const string CaptionType = "gui.caption.type";
    public const string CaptionVerdicts = "gui.caption.verdicts";
    public const string CaptionLongest = "gui.caption.longest";
    public const string CaptionInputs = "gui.caption.inputs";
    public const string CaptionStates = "gui.caption.states";
    public const string CaptionResidue = "gui.caption.residue";
    public const string CaptionPathRow = "gui.caption.pathRow";
    public const string SampleScenarioPath = "gui.sample.scenarioPath";
    public const string SampleOverlongPath = "gui.sample.overlongPath";
    public const string SampleDisplay = "gui.sample.display";
    public const string SampleTitle = "gui.sample.title";
    public const string SampleBody = "gui.sample.body";
    public const string SampleCaption = "gui.sample.caption";
    public const string SampleDisabled = "gui.sample.disabled";
    public const string SampleLongest = "gui.sample.longest";

    // ----- the two device screens ------------------------------------------
    //
    // WHAT IS DELIBERATELY NOT HERE: the names of the plan fields. sizeBytes,
    // sectorSize, removable and the rest are scenario field names - identifiers
    // that travel inside other people's files - so they stay English in every
    // language, exactly as fault names and verdict statuses do. Translating them
    // would teach a Polish reader a vocabulary their scenario file cannot use.
    public const string ScenarioFileLabel = "gui.device.scenarioFile";
    public const string ActionLoad = "gui.action.load";
    public const string PlanHeading = "gui.device.planHeading";
    public const string Unspecified = "gui.device.unspecified";
    public const string MissingForCreation = "gui.device.missingForCreation";
    public const string NothingLoadedYet = "gui.device.nothingLoadedYet";

    /// <summary>W18, R11: the file is being read off the interface thread.</summary>
    public const string ReadingScenario = "gui.device.readingScenario";

    public const string PreviewHeading = "gui.preview.heading";
    public const string PreviewExplanation = "gui.preview.explanation";

    public const string CreateHeading = "gui.create.heading";
    public const string CreateExplanation = "gui.create.explanation";
    public const string ActionCreate = "gui.action.create";
    public const string VirtualDeviceBadge = "gui.create.virtualBadge";
    public const string CreateReady = "gui.create.ready";
    public const string CreateBlocked = "gui.create.blocked";
    public const string CreateSucceeded = "gui.create.succeeded";
    public const string CreateFailed = "gui.create.failed";
    public const string FileSystemNotCreated = "gui.create.fileSystemNotCreated";
    public const string FileSystemDiffers = "gui.create.fileSystemDiffers";

    /// <summary>
    /// The states creating and releasing pass through, which used to be invisible.
    /// </summary>
    /// <remarks>
    /// Creating a device reaches the storage layer and the waits on that path add up to
    /// tens of seconds. The window used to spend them frozen, with nothing on screen
    /// saying why, because the call was made on the interface thread. These are the
    /// sentences that say what is happening while it happens.
    /// </remarks>
    public const string CreateWorking = "gui.create.working";
    public const string CreateThrew = "gui.create.threw";
    public const string ReleaseWorking = "gui.create.releaseWorking";
    public const string ReleaseSucceeded = "gui.create.releaseSucceeded";
    public const string ReleaseFailed = "gui.create.releaseFailed";
    public const string ReleaseHasSomethingToRead = "gui.create.releaseHasSomethingToRead";

    /// <summary>The status line while the window holds its device, and after it let go.</summary>
    /// <remarks>
    /// Until W12 the status line kept whatever the last wait had put there, so a device
    /// already made sat under "Creating the device... can take up to a minute" (OBS-83).
    /// Every phase of the window's custody now names its own sentence.
    /// </remarks>
    public const string CreateHolding = "gui.create.holding";
    public const string CreateSpent = "gui.create.spent";
    public const string UnhandledFailureTitle = "gui.app.unhandledFailureTitle";
    public const string UnhandledFailure = "gui.app.unhandledFailure";

    // Why loading stopped. One key per case rather than one general apology,
    // because inviolable rule 1 is about saying what actually happened.
    public const string ScenarioNotFound = "gui.scenario.notFound";
    public const string ScenarioUnreadable = "gui.scenario.unreadable";
    public const string ScenarioTooLarge = "gui.scenario.tooLarge";
    public const string ScenarioTooDeep = "gui.scenario.tooDeep";
    public const string ScenarioUsesAnchor = "gui.scenario.usesAnchor";
    public const string ScenarioUsesAlias = "gui.scenario.usesAlias";
    public const string ScenarioUsesTypeTag = "gui.scenario.usesTypeTag";
    public const string ScenarioNotParseable = "gui.scenario.notParseable";
    public const string ScenarioForbiddenField = "gui.scenario.forbiddenField";
    public const string ScenarioSectionWrongNodeKind = "gui.scenario.sectionWrongNodeKind";
    public const string DeviceSectionMissing = "gui.scenario.deviceSectionMissing";
    public const string DeviceFieldNotUnderstood = "gui.scenario.deviceFieldNotUnderstood";

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
        [WindowTitleFormat] = "{0} - {1}",
        [GalleryHeading] = "Control gallery",
        [GalleryExplanation] =
            "Every control in every state, on one screen. Drift becomes visible here "
            + "instead of being discovered after five screens.",
        [ActionPreview] = "Preview device",
        [ActionClose] = "Close",
        [ActionOverlong] = "A caption far longer than any button should ever be given",
        [CaptionButtons] = "Buttons: normal, disabled, empty, overlong",
        [CaptionType] = "Typography: every step of the closed scale",
        [CaptionVerdicts] = "Verdicts: shape and label, never colour alone",
        [CaptionLongest] = "The longest translation this project allows",
        [CaptionInputs] = "Inputs: normal, disabled",
        [CaptionStates] = "In progress, then the two endings a run can have",
        [CaptionResidue] = "What a run could not tidy up",
        [CaptionPathRow] = "Scenario path row: normal, disabled, empty, overlong path",
        [SampleScenarioPath] = "scenarios/dying-pendrive.yaml",
        [SampleOverlongPath] =
            "scenarios/library/removable/a-scenario-name-far-longer-than-any-field-"
            + "can-show-at-once-so-the-row-has-to-give-way-without-pushing-the-button.yaml",
        [SampleDisplay] = "Display",
        [SampleTitle] = "Title",
        [SampleBody] = "Body text, the step everything else is measured against.",
        [SampleCaption] = "Caption, the floor below which no text size exists.",
        [SampleDisabled] = "Disabled text, dimmed but still legible.",
        [SampleLongest] =
            "A device reported a capacity different from the one it has, so writes past "
            + "the real end were accepted and lost, and the run could not judge the rule "
            + "that depends on them.",

        [ScenarioFileLabel] = "Scenario file",
        [ActionLoad] = "Load",
        [PlanHeading] = "Device plan",
        [Unspecified] = "The scenario does not say:",
        [MissingForCreation] = "Creating a device needs these stated:",
        [NothingLoadedYet] = "No scenario loaded yet.",
        [ReadingScenario] =
            "Reading the scenario. A file on a slow or remote drive can take a while, and "
            + "this window stays usable while it happens.",

        [PreviewHeading] = "Device preview",
        [PreviewExplanation] =
            "Reads a scenario and shows the device it describes. Nothing is created and "
            + "nothing is written.",

        [CreateHeading] = "Create device",
        [CreateExplanation] =
            "Reads a scenario and builds the device it describes. This one does create a "
            + "device, and it is released when the window closes.",
        [ActionCreate] = "Create device",
        [VirtualDeviceBadge] = "VIRTUAL DEVICE",
        [CreateReady] = "Ready to create. Nothing has been created yet.",
        [CreateBlocked] = "Cannot create until the scenario states every property below.",
        [CreateSucceeded] = "Device created.",
        [CreateFailed] = "The device was not created.",
        [FileSystemNotCreated] =
            "The device was created and the file system was not, so it is not the device the "
            + "scenario describes.",
        [FileSystemDiffers] =
            "The file system created is not the one the scenario named. FAT12 and FAT16 share "
            + "one name in the formatting API, so asking for one can produce the other.",
        [CreateWorking] =
            "Creating the device. This reaches the storage layer and can take up to a "
            + "minute. This window stays usable while it happens.",
        [CreateThrew] =
            "The storage layer ended with an error rather than an answer, so this window "
            + "cannot say whether a device exists. What it does know is below.",
        [ReleaseWorking] = "Releasing the device before this window closes.",
        [ReleaseSucceeded] = "Device released.",
        [ReleaseFailed] =
            "The device was not fully released. It may still be attached to this machine.",
        [ReleaseHasSomethingToRead] =
            "This window stayed open because there is something above to read. Close it "
            + "again to leave.",
        [CreateHolding] =
            "The device is attached and stays attached while this window is open. Closing "
            + "the window releases it.",
        [CreateSpent] = "This window has released its device and does not create a second one.",
        [RunMessageKeys.ReleaseThrew] =
            "The release stopped with an error partway through, so the device may still be "
            + "attached. The error follows.",
        [UnhandledFailureTitle] = "Virtual Peripheral Lab stopped unexpectedly",
        [UnhandledFailure] =
            "The interface stopped with a failure it could not handle. Because a device "
            + "may have been attached, releasing it was attempted before this message. "
            + "What that attempt found is listed below.",

        [ScenarioNotFound] = "There is no file at that path.",
        [ScenarioUnreadable] = "The file is there and could not be read.",
        [ScenarioTooLarge] = "Larger than this tool will read at all.",
        [ScenarioTooDeep] = "Nested deeper than this tool will walk.",
        [ScenarioUsesAnchor] = "The file carries an anchor, which a scenario may not.",
        [ScenarioUsesAlias] = "The file carries an alias, which a scenario may not.",
        [ScenarioUsesTypeTag] = "The file carries an explicit type tag, which a scenario may not.",
        [ScenarioNotParseable] = "The file could not be turned into a document.",
        [ScenarioForbiddenField] = "The scenario carries a field it may not have.",
        [ScenarioSectionWrongNodeKind] =
            "A section of the scenario is written in a form this version does not read: "
            + "meta and device are blocks of fields, timeline and assertions are lists.",
        [DeviceSectionMissing] = "The scenario has no device section.",
        [DeviceFieldNotUnderstood] = "A device field carries a value outside its vocabulary.",

        // The executor's own keys. It emits keys and never sentences, so every surface
        // renders them in its own words - the command line in English by rule, this one
        // in whichever language is on.
        [AdapterMessageKeys.AdministratorRequired] =
            "Creating a device needs administrator rights. Without them Windows reports that "
            + "the iSCSI service does not exist, which is not true.",
        [Vpl.Core.Scenarios.DeviceRefusalKeys.PropertiesMissingForCreation] =
            "The scenario leaves properties unsaid that a device cannot be built without.",
        [AdapterMessageKeys.InitiatorServiceUnavailable] =
            "The iSCSI initiator service could not be started, so nothing could be attached.",
        [AdapterMessageKeys.PortUnavailable] =
            "Port 3260 on 127.0.0.1 is already in use. An interrupted run may still hold it.",
        [AdapterMessageKeys.DeviceNeverAppeared] =
            "No disk carrying this run's serial number appeared, so the device cannot be "
            + "identified and nothing was written to it.",
        [AdapterMessageKeys.CreationThrew] =
            "Creating the device ended with an error rather than an answer, so what it had "
            + "built was taken down again. Anything still on this machine is named separately.",
        [AdapterMessageKeys.CreationCleanupIncomplete] =
            "Taking the device down after that error did not finish, so it may still be "
            + "attached to this machine.",
        [AdapterMessageKeys.DeviceNotHeld] = "That device is not held by this run.",
        [AdapterMessageKeys.DeviceStillAttached] =
            "The device was asked to go away and is still attached. It will show as a disk "
            + "with no media until the iSCSI service restarts.",
        [AdapterMessageKeys.WriteFailed] = "Writing to the device failed.",
        [AdapterMessageKeys.FileSystemNotCreated] =
            "The file system could not be created on the new device.",
        [AdapterMessageKeys.FileSystemDiffers] =
            "The file system created is not the one the scenario named.",
        [AdapterMessageKeys.LayoutNotAdopted] =
            "The system did not adopt the partition layout written to this device.",
        [AdapterMessageKeys.DeviceTooLargeForThisMachine] =
            "This machine could not spare the memory for a device that size.",
        [AdapterMessageKeys.LeftoverDeviceFound] =
            "A disk carrying this tool's serial prefix was already attached before this run "
            + "started. It was left alone, not adopted.",
        [AdapterMessageKeys.InitiatorServiceLeftRunning] =
            "The iSCSI initiator service was started for this run and is left running. "
            + "Stopping it would disconnect other storage attached through it.",
        [AdapterMessageKeys.MediumLeftProtected] =
            "The read only attribute could not be taken back off this run's disk. Windows "
            + "remembers it, so every device created afterwards will come up read only "
            + "until it is cleared.",
        [AdapterMessageKeys.TargetEntryRemains] =
            "The target entry stays in the initiator's list until the iSCSI service restarts. "
            + "This tool will not restart a service other people share.",
        [AdapterMessageKeys.ExecutorAlreadyHolds] =
            "This run already holds a device. Release it before asking for another.",
        [AdapterMessageKeys.ReadFailed] = "Reading back from the device failed.",

        // The drive letter family. Five keys rather than one, because the repair differs
        // every time: a letter in use is the scenario's problem, an invalid one is a typing
        // mistake, and access denied is the machine's.
        [AdapterMessageKeys.DriveLetterAlreadyInUse] =
            "The drive letter the scenario named is already taken. Nothing was created.",
        [AdapterMessageKeys.DriveLetterNotValid] =
            "Windows does not accept that as a drive letter.",
        [AdapterMessageKeys.DriveLetterAccessDenied] =
            "This run may not assign drive letters. That needs administrator rights.",
        [AdapterMessageKeys.DriveLetterPartitionMissing] =
            "There is no partition to attach a drive letter to.",
        [AdapterMessageKeys.DriveLetterNotAssigned] =
            "The drive letter could not be assigned and the storage layer did not say why.",
        [AdapterMessageKeys.DriveLetterNotRemoved] =
            "Windows gave the device a drive letter of its own and it could not be taken away.",

        // The fault family. All three say the run proved nothing, and they say it
        // differently on purpose - rule 1 forbids a run that did less than it promised
        // from being quiet about which of these happened.
        [AdapterMessageKeys.FaultNotSupported] =
            "This version cannot inject the fault the scenario asked for. Nothing was injected.",
        [AdapterMessageKeys.NoDeviceToFault] =
            "A fault was asked for before any device existed, so there was nothing to act on.",
        [AdapterMessageKeys.FaultHasNowhereToBite] =
            "This device is too small to hold the range the fault would touch.",
        [AdapterMessageKeys.MediumCouldNotBeProtected] =
            "Windows would not hold this device as read only, so write-protect is not armed.",
        [AdapterMessageKeys.WriteBackCacheNotAllocatable] =
            "This machine could not give unflushed-write-cache a write cache the size of the device. Nothing was injected.",
        [AdapterMessageKeys.FlushFailed] =
            "The flush request sent to the device failed, so the second half of the proof was not taken.",
    };

    private static readonly Dictionary<string, string> Polish = new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
        [WindowTitleFormat] = "{0} - {1}",
        [GalleryHeading] = "Galeria kontrolek",
        [GalleryExplanation] =
            "Każda kontrolka w każdym stanie, na jednym ekranie. Rozjazd widać tutaj, "
            + "zamiast odkrywać go po pięciu ekranach.",
        [ActionPreview] = "Podejrzyj urządzenie",
        [ActionClose] = "Zamknij",
        [ActionOverlong] = "Podpis znacznie dłuższy, niż jakikolwiek przycisk powinien dostać",
        [CaptionButtons] = "Przyciski: zwykły, wyłączony, pusty, za długi",
        [CaptionType] = "Typografia: każdy stopień zamkniętej skali",
        [CaptionVerdicts] = "Werdykty: kształt i etykieta, nigdy sam kolor",
        [CaptionLongest] = "Najdłuższe tłumaczenie, jakie ten projekt dopuszcza",
        [CaptionInputs] = "Pola tekstowe: zwykłe, wyłączone",
        [CaptionStates] = "Praca w toku, a potem dwa zakończenia, jakie przebieg może mieć",
        [CaptionResidue] = "Czego przebieg nie umiał posprzątać",
        [CaptionPathRow] = "Wiersz ścieżki scenariusza: zwykły, wyłączony, pusty, za długa ścieżka",
        // A path is not prose and is not translated, exactly as fault names and
        // scenario field names are not: it is a value a person types into a file.
        [SampleScenarioPath] = "scenarios/dying-pendrive.yaml",
        [SampleOverlongPath] =
            "scenarios/library/removable/a-scenario-name-far-longer-than-any-field-"
            + "can-show-at-once-so-the-row-has-to-give-way-without-pushing-the-button.yaml",
        [SampleDisplay] = "Nagłówek",
        [SampleTitle] = "Tytuł",
        [SampleBody] = "Tekst zwykły, stopień, względem którego mierzy się resztę.",
        [SampleCaption] = "Podpis, próg, poniżej którego nie istnieje żaden rozmiar pisma.",
        [SampleDisabled] = "Tekst wyłączony, przygaszony, ale nadal czytelny.",
        [SampleLongest] =
            "Urządzenie zgłosiło pojemność inną niż faktyczna, więc zapisy poza realnym "
            + "końcem zostały przyjęte i utracone, a przebieg nie mógł ocenić reguły, "
            + "która od nich zależy.",

        [ScenarioFileLabel] = "Plik scenariusza",
        [ActionLoad] = "Wczytaj",
        [PlanHeading] = "Plan urządzenia",
        [Unspecified] = "Scenariusz nie mówi o:",
        [MissingForCreation] = "Utworzenie urządzenia wymaga podania:",
        [NothingLoadedYet] = "Nie wczytano jeszcze żadnego scenariusza.",
        [ReadingScenario] =
            "Wczytuję scenariusz. Plik na wolnym albo zdalnym dysku może czytać się dłużej, "
            + "a to okno pozostaje w tym czasie używalne.",

        [PreviewHeading] = "Podgląd urządzenia",
        [PreviewExplanation] =
            "Czyta scenariusz i pokazuje urządzenie, które on opisuje. Nic nie powstaje "
            + "i nic nie jest zapisywane.",

        [CreateHeading] = "Utwórz urządzenie",
        [CreateExplanation] =
            "Czyta scenariusz i buduje urządzenie, które on opisuje. To okno naprawdę "
            + "tworzy urządzenie, a zwalnia je przy zamknięciu.",
        [ActionCreate] = "Utwórz urządzenie",
        [VirtualDeviceBadge] = "URZĄDZENIE WIRTUALNE",
        [CreateReady] = "Gotowe do utworzenia. Nic jeszcze nie powstało.",
        [CreateBlocked] = "Nie można tworzyć, dopóki scenariusz nie poda każdej właściwości poniżej.",
        [CreateSucceeded] = "Urządzenie utworzone.",
        [CreateFailed] = "Urządzenie nie powstało.",
        [FileSystemNotCreated] =
            "Urządzenie powstało, a system plików nie, więc nie jest to urządzenie, które "
            + "opisuje scenariusz.",
        [FileSystemDiffers] =
            "Powstał inny system plików niż ten, który nazwał scenariusz. FAT12 i FAT16 dzielą "
            + "jedną nazwę w API formatowania, więc prośba o jeden może dać drugi.",
        [CreateWorking] =
            "Tworzę urządzenie. Ta ścieżka schodzi do warstwy magazynowej i może zająć "
            + "do minuty. To okno pozostaje w tym czasie używalne.",
        [CreateThrew] =
            "Warstwa magazynowa skończyła błędem, a nie odpowiedzią, więc to okno nie umie "
            + "powiedzieć, czy urządzenie istnieje. To, co wie, stoi niżej.",
        [ReleaseWorking] = "Zwalniam urządzenie, zanim to okno się zamknie.",
        [ReleaseSucceeded] = "Urządzenie zwolnione.",
        [ReleaseFailed] =
            "Urządzenie nie zostało zwolnione w całości. Może być nadal podpięte do tej maszyny.",
        [ReleaseHasSomethingToRead] =
            "To okno zostało otwarte, bo wyżej jest coś do przeczytania. Zamknij je ponownie, "
            + "żeby wyjść.",
        [CreateHolding] =
            "Urządzenie jest podpięte i zostaje podpięte, dopóki to okno jest otwarte. "
            + "Zamknięcie okna je zwalnia.",
        [CreateSpent] = "To okno zwolniło swoje urządzenie i nie tworzy drugiego.",
        [RunMessageKeys.ReleaseThrew] =
            "Zwalnianie zatrzymało się w połowie na błędzie, więc urządzenie może być nadal "
            + "podpięte. Treść błędu stoi niżej.",
        [UnhandledFailureTitle] = "Virtual Peripheral Lab zatrzymał się nieoczekiwanie",
        [UnhandledFailure] =
            "Interfejs zatrzymał się na błędzie, którego nie umiał obsłużyć. Ponieważ mogło "
            + "być podpięte urządzenie, przed tym komunikatem podjęto próbę jego zwolnienia. "
            + "To, co ta próba znalazła, stoi niżej.",

        [ScenarioNotFound] = "Pod tą ścieżką nie ma pliku.",
        [ScenarioUnreadable] = "Plik jest na miejscu i nie dało się go odczytać.",
        [ScenarioTooLarge] = "Większy, niż to narzędzie w ogóle czyta.",
        [ScenarioTooDeep] = "Zagnieżdżony głębiej, niż to narzędzie przechodzi.",
        [ScenarioUsesAnchor] = "Plik niesie kotwicę, której scenariusz mieć nie może.",
        [ScenarioUsesAlias] = "Plik niesie alias, którego scenariusz mieć nie może.",
        [ScenarioUsesTypeTag] = "Plik niesie jawny znacznik typu, którego scenariusz mieć nie może.",
        [ScenarioNotParseable] = "Nie dało się zamienić pliku na dokument.",
        [ScenarioForbiddenField] = "Scenariusz niesie pole, którego mieć nie może.",
        [ScenarioSectionWrongNodeKind] =
            "Sekcja scenariusza jest zapisana w postaci, której ta wersja nie czyta: "
            + "meta i device to bloki pól, timeline i assertions to listy.",
        [DeviceSectionMissing] = "Scenariusz nie ma sekcji urządzenia.",
        [DeviceFieldNotUnderstood] = "Pole urządzenia niesie wartość spoza swojego słownika.",

        [AdapterMessageKeys.AdministratorRequired] =
            "Utworzenie urządzenia wymaga praw administratora. Bez nich Windows zgłasza, "
            + "że usługa iSCSI nie istnieje, co nie jest prawdą.",
        [Vpl.Core.Scenarios.DeviceRefusalKeys.PropertiesMissingForCreation] =
            "Scenariusz przemilcza właściwości, bez których urządzenia zbudować się nie da.",
        [AdapterMessageKeys.InitiatorServiceUnavailable] =
            "Nie dało się uruchomić usługi inicjatora iSCSI, więc nic nie zostało podpięte.",
        [AdapterMessageKeys.PortUnavailable] =
            "Port 3260 na 127.0.0.1 jest już zajęty. Może go nadal trzymać przerwany przebieg.",
        [AdapterMessageKeys.DeviceNeverAppeared] =
            "Nie pojawił się żaden dysk z numerem seryjnym tego przebiegu, więc urządzenia "
            + "nie da się rozpoznać i nic nie zostało na nim zapisane.",
        [AdapterMessageKeys.CreationThrew] =
            "Tworzenie urządzenia skończyło się błędem zamiast odpowiedzią, więc to, co zdążyło "
            + "powstać, zostało zdjęte. To, co zostało na tej maszynie, ma osobny komunikat.",
        [AdapterMessageKeys.CreationCleanupIncomplete] =
            "Zdejmowanie urządzenia po tym błędzie nie skończyło się, więc może ono nadal być "
            + "podpięte do tej maszyny.",
        [AdapterMessageKeys.DeviceNotHeld] = "To urządzenie nie należy do tego przebiegu.",
        [AdapterMessageKeys.DeviceStillAttached] =
            "Urządzenie dostało polecenie odejścia i nadal jest podpięte. Będzie widoczne "
            + "jako dysk bez nośnika, dopóki usługa iSCSI się nie zrestartuje.",
        [AdapterMessageKeys.WriteFailed] = "Zapis na urządzenie nie powiódł się.",
        [AdapterMessageKeys.FileSystemNotCreated] =
            "Nie udało się utworzyć systemu plików na nowym urządzeniu.",
        [AdapterMessageKeys.FileSystemDiffers] =
            "Powstał inny system plików niż ten, który nazwał scenariusz.",
        [AdapterMessageKeys.LayoutNotAdopted] =
            "System nie przyjął układu partycji zapisanego na tym urządzeniu.",
        [AdapterMessageKeys.DeviceTooLargeForThisMachine] =
            "Ta maszyna nie ma tyle wolnej pamięci, żeby zbudować urządzenie tej wielkości.",
        [AdapterMessageKeys.LeftoverDeviceFound] =
            "Dysk z przedrostkiem seryjnym tego narzędzia był podpięty już przed startem "
            + "tego przebiegu. Został zostawiony w spokoju, nie przejęty.",
        [AdapterMessageKeys.InitiatorServiceLeftRunning] =
            "Usługa inicjatora iSCSI została uruchomiona na potrzeby tego przebiegu i zostaje "
            + "uruchomiona. Zatrzymanie odcięłoby inny magazyn podpięty przez nią.",
        [AdapterMessageKeys.MediumLeftProtected] =
            "Nie udało się zdjąć atrybutu tylko do odczytu z dysku tego przebiegu. Windows "
            + "go pamięta, więc każde utworzone później urządzenie wstanie jako tylko do "
            + "odczytu, dopóki atrybut nie zostanie wyczyszczony.",
        [AdapterMessageKeys.TargetEntryRemains] =
            "Wpis celu zostaje na liście inicjatora, dopóki usługa iSCSI się nie zrestartuje. "
            + "To narzędzie nie restartuje usługi współdzielonej z innymi.",
        [AdapterMessageKeys.ExecutorAlreadyHolds] =
            "Ten przebieg trzyma już urządzenie. Zwolnij je, zanim poprosisz o kolejne.",
        [AdapterMessageKeys.ReadFailed] = "Odczyt z urządzenia nie powiódł się.",
        [AdapterMessageKeys.DriveLetterAlreadyInUse] =
            "Litera dysku, którą nazwał scenariusz, jest już zajęta. Nic nie powstało.",
        [AdapterMessageKeys.DriveLetterNotValid] =
            "Windows nie przyjmuje tego jako litery dysku.",
        [AdapterMessageKeys.DriveLetterAccessDenied] =
            "Ten przebieg nie może przypisywać liter dysku. Wymaga to praw administratora.",
        [AdapterMessageKeys.DriveLetterPartitionMissing] =
            "Nie ma partycji, do której dałoby się przypiąć literę dysku.",
        [AdapterMessageKeys.DriveLetterNotAssigned] =
            "Nie udało się przypisać litery dysku, a warstwa magazynu nie podała powodu.",
        [AdapterMessageKeys.DriveLetterNotRemoved] =
            "Windows nadał urządzeniu własną literę dysku i nie udało się jej zdjąć.",
        [AdapterMessageKeys.FaultNotSupported] =
            "Ta wersja nie umie wstrzyknąć awarii, o którą prosi scenariusz. Nic nie zostało wstrzyknięte.",
        [AdapterMessageKeys.NoDeviceToFault] =
            "Awaria została zamówiona, zanim powstało jakiekolwiek urządzenie, więc nie było na czym jej wykonać.",
        [AdapterMessageKeys.FaultHasNowhereToBite] =
            "To urządzenie jest za małe, żeby pomieścić zakres, którego dotknęłaby awaria.",
        [AdapterMessageKeys.MediumCouldNotBeProtected] =
            "Windows nie przyjął tego urządzenia jako tylko do odczytu, więc write-protect nie została uzbrojona.",
        [AdapterMessageKeys.WriteBackCacheNotAllocatable] =
            "Ta maszyna nie dała awarii unflushed-write-cache bufora zapisu wielkości urządzenia. Nic nie zostało wstrzyknięte.",
        [AdapterMessageKeys.FlushFailed] =
            "Żądanie zrzutu wysłane do urządzenia nie powiodło się, więc druga połowa dowodu nie została wykonana.",
    };

    /// <summary>Every language the interface carries, keyed by culture name.</summary>
    /// <remarks>
    /// A list rather than a switch, so adding a language is adding a table and never
    /// touching a view. The key sets are compared by a guard rather than by care.
    /// </remarks>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Languages { get; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = English,
            ["pl"] = Polish,
        };

    /// <summary>
    /// Renders a key. An unknown key is reported as itself rather than silently
    /// swallowed, because a missing translation must be visible rather than blank.
    /// </summary>
    /// <remarks>
    /// 🔴 IT FORMATS, ALWAYS, AND IT DID NOT UNTIL 2026-09-05. The command line half of
    /// this catalogue had the same hole and the audit named it S-15: a sentence carrying
    /// a placeholder came back with the placeholder still in it, because the rendering
    /// path never called Format. W3 repaired that side and left this one, for the honest
    /// reason that no interface sentence took an argument yet.
    ///
    /// ⚠️ THAT IS EXACTLY THE SHAPE OF A LATENT DEFECT: harmless while nobody uses the
    /// feature, and waiting for the first person who does. The window title became the
    /// first, so the repair travels with it rather than after it.
    ///
    /// A sentence whose braces are not a placeholder throws rather than formatting, and
    /// the raw text is the right answer there - it is what the catalogue says, and a
    /// crash over punctuation would be worse than the literal brace.
    /// </remarks>
    public static string Render(string key, string culture = "en", params object[] arguments)
    {
        IReadOnlyDictionary<string, string> table =
            Languages.TryGetValue(culture, out var found) ? found : English;

        if (!table.TryGetValue(key, out string? text))
        {
            return $"[{key}]";
        }

        try
        {
            // Null provider on purpose. The whole solution builds with invariant
            // globalization, so asking for a culture here would throw - the same reason
            // the language is a plain string rather than a CultureInfo.
            return string.Format(null, text, arguments);
        }
        catch (FormatException)
        {
            return text;
        }
    }

    /// <summary>
    /// The title bar for one screen, naming which screen it is.
    /// </summary>
    /// <remarks>
    /// 🔴 EVERY WINDOW USED TO CARRY THE SAME TITLE, and that was not a cosmetic
    /// shortcoming. The screenshot tool prints the captured window's title AS PROOF OF
    /// WHICH WINDOW IT CAUGHT, and a proof that reads the same for all three proves
    /// nothing. Measured on 2026-08-23: a run photographed the gallery while asking for
    /// the preview screen and reported full success - handle, title and size all correct.
    /// The only thing that differed was the window's SIZE, which nobody checks.
    ///
    /// DERIVED FROM THE HEADING RATHER THAN WRITTEN OUT THREE TIMES. Three separate
    /// title keys would be three more sentences able to drift from the screens they name,
    /// and two of them could quietly become identical again - which is the very fault
    /// this repairs. Composed here, a title cannot disagree with the screen it belongs to.
    ///
    /// The separator is part of the catalogue rather than punctuation in the code,
    /// because a translation may want the two halves the other way round.
    /// </remarks>
    public static string WindowTitleFor(string headingKey, string culture) =>
        Render(WindowTitleFormat, culture, Render(headingKey, culture), Render(WindowTitle, culture));
}
