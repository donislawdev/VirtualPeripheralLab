using Vpl.Application.Sessions;
using Vpl.Core.Observation;

namespace Vpl.Gui;

/// <summary>What a manual session says about the programs on its device, in the window.</summary>
/// <remarks>
/// The journal shows these as sentences and <see cref="ManualUse"/> puts the same ones into its lists, so a thing
/// is called one name wherever a person meets it.
/// </remarks>
internal static class SessionUseStrings
{
    /// <summary>The English sentences.</summary>
    public static Dictionary<string, string> English { get; } = new(StringComparer.Ordinal)
    {
        [SessionMessageKeys.FilesAllThere] =
            "Every file that programs wrote in this session is still on the device ({0} in all). Whether the data "
            + "in them is whole was not checked.",
        [SessionMessageKeys.FilesGone] =
            "Files lost: {0} of the {1} that programs wrote in this session are not on the device any more: {2}",
        [SessionMessageKeys.FilesNotChecked] =
            "It could not be checked whether any files were lost. Look at the drive yourself.",
        [SessionMessageKeys.NotWatched] =
            "This session cannot show which programs use the device and which errors they get. Faults work as "
            + "usual. {0}",
        [SessionMessageKeys.WatchedInPart] =
            "Some of what programs did was missed, because too much happened at once. The numbers below may be too "
            + "small.",
        [SessionMessageKeys.NobodyUsedIt] =
            "No program has written to the device or read from it yet. Save a file on the drive with the "
            + "application you are testing, and it appears here.",
        [SessionMessageKeys.ProgramsHeading] = "Programs that used the device since it was ready",
        [SessionMessageKeys.ProgramLine] = "{0}: wrote {1} bytes, read {2} bytes, errors: {3}",
        [SessionMessageKeys.SomeProgram] = "An unknown program",
        [SessionMessageKeys.RootFolder] = "the root folder of the device",
        [SessionMessageKeys.TroublesHeading] = "What went wrong for them, the newest first",
        [SessionMessageKeys.TroubleLine] = "{0}",
        [SessionMessageKeys.NotAllListed] = "Not listed, because there were too many: {0}.",
        [SessionMessageKeys.LostHeading] = "Files that were gone when the device was plugged in again: {0}",
        [SessionMessageKeys.CouldNotOpen] = "{0} could not open or create {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotRead] = "{0} could not read {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotWrite] = "{0} could not write to {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotFlush] = "{0} could not finish saving {1}: {2} (error {3}).",
        [SessionMessageKeys.CouldNotChange] = "{0} could not change {1}: {2} (error {3}).",
        [SessionMessageKeys.LostBehindItsBack] =
            "{0} was told that {1} is saved, but Windows could not store it on the device afterwards: {2} (error "
            + "{3}). {0} got no error.",
        [SessionMessageKeys.DeviceError(DeviceErrors.Refused)] = "the device reported an error",
        [SessionMessageKeys.DeviceError(DeviceErrors.Full)] = "the device is full",
        [SessionMessageKeys.DeviceError(DeviceErrors.WriteProtected)] = "the device is write-protected",
        [SessionMessageKeys.DeviceError(DeviceErrors.Gone)] = "the device is gone",
        [SessionMessageKeys.DeviceError(DeviceErrors.NoLongerThere)] = "the device is gone",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotConnected)] = "the device is not connected",
        [SessionMessageKeys.DeviceError(DeviceErrors.FileNoLongerValid)] = "the device went away while the file was open",
        [SessionMessageKeys.DeviceError(DeviceErrors.Changed)] = "the device was changed while the file was open",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotReady)] = "the device is not ready",
    };

    /// <summary>The Polish sentences.</summary>
    public static Dictionary<string, string> Polish { get; } = new(StringComparer.Ordinal)
    {
        [SessionMessageKeys.FilesAllThere] =
            "Wszystkie pliki zapisane przez programy w tej sesji nadal są na urządzeniu (razem {0}). Nie "
            + "sprawdzono, czy dane w nich są całe.",
        [SessionMessageKeys.FilesGone] =
            "Utracone pliki: {0} z {1} zapisanych przez programy w tej sesji. Na urządzeniu nie ma już: {2}",
        [SessionMessageKeys.FilesNotChecked] =
            "Nie udało się sprawdzić, czy przepadły jakieś pliki. Zajrzyj na dysk.",
        [SessionMessageKeys.NotWatched] =
            "Ta sesja nie może pokazać, które programy używają urządzenia i jakie błędy dostają. Awarie działają "
            + "normalnie. {0}",
        [SessionMessageKeys.WatchedInPart] =
            "Część operacji programów umknęła, bo naraz działo się zbyt wiele. Liczby poniżej mogą być za małe.",
        [SessionMessageKeys.NobodyUsedIt] =
            "Żaden program nie zapisał jeszcze niczego na urządzeniu ani z niego nie odczytał. Zapisz plik na "
            + "dysku w aplikacji, którą testujesz, a pojawi się tutaj.",
        [SessionMessageKeys.ProgramsHeading] = "Programy, które używały urządzenia, odkąd jest gotowe",
        [SessionMessageKeys.ProgramLine] = "{0}: zapisane bajty: {1}, odczytane bajty: {2}, błędy: {3}",
        [SessionMessageKeys.SomeProgram] = "Nieznany program",
        [SessionMessageKeys.RootFolder] = "głównego folderu urządzenia",
        [SessionMessageKeys.TroublesHeading] = "Co poszło nie tak, od najnowszego",
        [SessionMessageKeys.TroubleLine] = "{0}",
        [SessionMessageKeys.NotAllListed] = "Pominięte na liście, bo było ich zbyt wiele: {0}.",
        [SessionMessageKeys.LostHeading] = "Pliki, których zabrakło po ponownym włożeniu urządzenia: {0}",
        [SessionMessageKeys.CouldNotOpen] = "{0} nie mógł otworzyć ani utworzyć {1}: {2} (błąd {3}).",
        [SessionMessageKeys.CouldNotRead] = "{0} nie mógł odczytać {1}: {2} (błąd {3}).",
        [SessionMessageKeys.CouldNotWrite] = "{0} nie mógł zapisać danych w {1}: {2} (błąd {3}).",
        [SessionMessageKeys.CouldNotFlush] = "{0} nie mógł dokończyć zapisu {1}: {2} (błąd {3}).",
        [SessionMessageKeys.CouldNotChange] = "{0} nie mógł zmienić {1}: {2} (błąd {3}).",
        [SessionMessageKeys.LostBehindItsBack] =
            "{0} dostał potwierdzenie, że plik {1} jest zapisany, ale potem Windows nie zdołał umieścić go na "
            + "urządzeniu: {2} (błąd {3}). {0} nie dostał żadnego błędu.",
        [SessionMessageKeys.DeviceError(DeviceErrors.Refused)] = "urządzenie zgłosiło błąd",
        [SessionMessageKeys.DeviceError(DeviceErrors.Full)] = "urządzenie jest pełne",
        [SessionMessageKeys.DeviceError(DeviceErrors.WriteProtected)] = "urządzenie jest zabezpieczone przed zapisem",
        [SessionMessageKeys.DeviceError(DeviceErrors.Gone)] = "urządzenia już nie ma",
        [SessionMessageKeys.DeviceError(DeviceErrors.NoLongerThere)] = "urządzenia już nie ma",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotConnected)] = "urządzenie nie jest podłączone",
        [SessionMessageKeys.DeviceError(DeviceErrors.FileNoLongerValid)] = "urządzenie zniknęło, gdy plik był otwarty",
        [SessionMessageKeys.DeviceError(DeviceErrors.Changed)] = "urządzenie zmieniło się, gdy plik był otwarty",
        [SessionMessageKeys.DeviceError(DeviceErrors.NotReady)] = "urządzenie nie jest gotowe",
    };
}
