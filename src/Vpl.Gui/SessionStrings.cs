using Vpl.Adapters.Iscsi;
using Vpl.Application.Sessions;
using Vpl.Core.Sessions;

namespace Vpl.Gui;

/// <summary>What a manual session says in the window, kept beside the tables it is a part of.</summary>
/// <remarks>
/// The same events as on the command line, worded for somebody who has buttons and not a prompt. The names of
/// faults and of their settings stay English in every language, because that is how a scenario spells them.
/// </remarks>
internal static class SessionStrings
{
    /// <summary>Adds the English sentences to a table.</summary>
    public static Dictionary<string, string> InEnglish(Dictionary<string, string> table) =>
        Added(Added(table, English), SessionUseStrings.English);

    /// <summary>Adds the Polish sentences to a table.</summary>
    public static Dictionary<string, string> InPolish(Dictionary<string, string> table) =>
        Added(Added(table, Polish), SessionUseStrings.Polish);

    /// <summary>Adds the sentences of one part of the program to the table of its language.</summary>
    public static Dictionary<string, string> Added(Dictionary<string, string> table, Dictionary<string, string> sentences)
    {
        foreach ((string key, string sentence) in sentences)
        {
            table.Add(key, sentence);
        }

        return table;
    }

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        [SessionMessageKeys.DeviceReady] =
            "The device is ready: drive {0}:. It works properly until you switch a fault on.",
        [SessionMessageKeys.DeviceReadyWithoutLetter] =
            "The device is ready, but it has no drive letter, so most programs cannot save files on it.",
        [SessionMessageKeys.InputEnded] =
            "The device is released now.",
        [SessionMessageKeys.FaultActs] =
            "{0} is on.",
        [SessionMessageKeys.FaultActsSinceBytes] =
            "{0} is on. It started once {1} bytes had been written since the device was ready.",
        [SessionMessageKeys.CorruptionIsAtTheEnd] =
            "Only the very end of the device gives back other data. On exFAT that is the file that fills the drive "
            + "completely. On FAT32 and NTFS no file lies there.",
        [SessionMessageKeys.DeviceIsOut] =
            "The device is pulled out ({0}), and its drive is gone from Windows. Plug it back in with the button "
            + "above.",
        [SessionMessageKeys.FaultWaitsForBytes] =
            "{0} starts after {1} more bytes are written to the device.",
        [SessionMessageKeys.FaultWaitsForSeconds] =
            "{0} starts in {1} seconds.",
        [SessionMessageKeys.FaultTakenBackFirst] =
            "{0} was switched off first, because nothing can be written to the device while it is on.",
        [SessionMessageKeys.FaultNotSwitchedOn] =
            "{0} could not be switched on.",
        [SessionMessageKeys.NothingActs] =
            "The fault that was on before is off now as well.",
        [SessionMessageKeys.FaultCalledOff] =
            "{0} will not start.",
        [SessionMessageKeys.NothingWaits] =
            "No fault is waiting to start, so there is nothing to cancel.",
        [SessionMessageKeys.DeviceHealthy] =
            "The device works properly again. Files that were damaged before stay damaged.",
        [SessionMessageKeys.DeviceBack] =
            "The device is plugged in again: drive {0}:. It works properly.",
        [SessionMessageKeys.DeviceBackWithoutLetter] =
            "The device is plugged in again, but Windows gave it no drive letter.",
        [SessionMessageKeys.AlreadyHealthy] =
            "The device already works properly. No fault is on and none is waiting to start.",
        [SessionMessageKeys.RequestFailed] =
            "This could not be done.",
        [SessionMessageKeys.StatusActing] =
            "On now: {0}.",
        [SessionMessageKeys.StatusOut] =
            "The device is pulled out.",
        [SessionMessageKeys.StatusHealthy] =
            "No fault is on, so the device works properly.",
        [SessionMessageKeys.StatusWaitsForBytes] =
            "Waiting to start: {0}, after {1} more bytes are written.",
        [SessionMessageKeys.StatusWaitsForSeconds] =
            "Waiting to start: {0}, in {1} seconds.",
        [SessionMessageKeys.StatusTraffic] =
            "Since the device was ready, {0} bytes were written to it and {1} bytes were read from it, by Windows "
            + "and by programs together.",
        [SessionMessageKeys.StatusEffects] =
            "What the faults did in that time: {0} operations refused, {1} operations delayed, {2} bytes changed, "
            + "{3} bytes accepted but not stored.",
        [SessionMessageKeys.Saved] =
            "Saved as a scenario: {1}. Faults in it: {0}.",
        [SessionMessageKeys.SavedWithoutFaults] =
            "Saved as a scenario: {0}. It holds the device and no fault, because none has started yet.",
        [SessionMessageKeys.SavedWithoutTheRepair] =
            "The repair is not in the file. In a run the last fault stays on until the program under test ends.",
        [SessionMessageKeys.SavedWithoutEarlier] =
            "Earlier faults left out of the file: {0}. The device was repaired after them, and a scenario cannot "
            + "repair a device halfway through.",
        [SessionMessageKeys.NotSaved] =
            "The scenario was not saved as {0}. {1}",
        [SessionMessageKeys.NotSavedOnTheDevice] =
            "The scenario was not saved as {0}. The file would be on the virtual device and disappear with it. "
            + "Choose another drive.",
        [SessionMessageKeys.HelpFaults] =
            "Faults you can switch on:",
        [SessionMessageKeys.HelpMoments] =
            "A fault can start at once, in up to {0} seconds, or after up to {1} bytes are written.",
        [SessionMessageKeys.HelpRequests] =
            "You can also repair the device, cancel a waiting fault, save a scenario and release the device.",
        [SessionMessageKeys.StillWaiting] =
            "{0} never started, because the session ended first.",
        [SessionMessageKeys.DeviceReleased] =
            "The device is released and gone from Windows.",
        [SessionRefusalKeys.UnknownWord] =
            "'{0}' is not the name of a fault.",
        [SessionRefusalKeys.NeedsAFileSystem] =
            "{0} needs a device with a file system, and this one has none.",
        [SessionRefusalKeys.SettingUnknown] =
            "{0} has no setting called '{1}'. Its settings are: {2}.",
        [SessionRefusalKeys.SettingOutOfRange] =
            "{0} has to be a whole number from {1} to {2}.",
        [SessionRefusalKeys.AmountOutOfRange] =
            "{0} has to be from {1} to {2} bytes. Write a whole number, with KB, MB or GB after it if you like, "
            + "for example 5 MB.",
        [SessionRefusalKeys.SettingTwice] =
            "{0} is given twice. Give it once.",
        [SessionRefusalKeys.SettingMissing] =
            "{0} needs {1}.",
        [SessionRefusalKeys.TwoMoments] =
            "Give {0} or {1}, not both. A fault can wait for one of them only.",
        [SessionRefusalKeys.SettingWithoutValue] =
            "'{0}' has no value.",
        [SessionRefusalKeys.TakesNothing] =
            "{0} has no settings.",
        [SessionRefusalKeys.SaveNeedsAPath] =
            "Choose a file for the scenario.",
        [SessionRefusalKeys.LineTooLong] =
            "This text has more than {0} characters.",
        [AdapterMessageKeys.DeviceIsPulledOut] =
            "The device is pulled out. Plug it back in first.",
        [AdapterMessageKeys.DeviceDidNotComeBack] =
            "The device was plugged back in, but Windows did not show its drive again. Try once more, or release "
            + "the device and create a new one.",
        [AdapterMessageKeys.LastChangeStillUnderWay] =
            "Windows is still busy with the previous change to the device. Wait a moment and try again.",
        [AdapterMessageKeys.MediumStayedProtected] =
            "Windows still treats the device as read-only, although the fault is off. Release the device and "
            + "create a new one.",
    };

    private static readonly Dictionary<string, string> Polish = new(StringComparer.Ordinal)
    {
        [SessionMessageKeys.DeviceReady] =
            "Urządzenie jest gotowe: dysk {0}:. Działa prawidłowo, dopóki nie włączysz awarii.",
        [SessionMessageKeys.DeviceReadyWithoutLetter] =
            "Urządzenie jest gotowe, ale nie ma litery dysku, więc większość programów nie zapisze na nim plików.",
        [SessionMessageKeys.InputEnded] =
            "Urządzenie jest teraz zwalniane.",
        [SessionMessageKeys.FaultActs] =
            "Awaria {0} jest włączona.",
        [SessionMessageKeys.FaultActsSinceBytes] =
            "Awaria {0} jest włączona. Zaczęła działać, gdy na gotowe urządzenie zapisano {1} bajtów.",
        [SessionMessageKeys.CorruptionIsAtTheEnd] =
            "Inne dane zwraca tylko sam koniec urządzenia. Na exFAT leży tam plik, który zapełnił dysk do końca. "
            + "Na FAT32 i NTFS nie ma tam żadnego pliku.",
        [SessionMessageKeys.DeviceIsOut] =
            "Urządzenie jest wyjęte ({0}), a jego dysk zniknął z Windows. Włożysz je z powrotem przyciskiem "
            + "powyżej.",
        [SessionMessageKeys.FaultWaitsForBytes] =
            "Awaria {0} zacznie działać po zapisaniu na urządzenie kolejnych {1} bajtów.",
        [SessionMessageKeys.FaultWaitsForSeconds] =
            "Awaria {0} zacznie działać za {1} s.",
        [SessionMessageKeys.FaultTakenBackFirst] =
            "Awaria {0} została najpierw wyłączona, bo gdy działa, na urządzenie nie da się nic zapisać.",
        [SessionMessageKeys.FaultNotSwitchedOn] =
            "Nie udało się włączyć awarii {0}.",
        [SessionMessageKeys.NothingActs] =
            "Awaria, która działała wcześniej, też jest już wyłączona.",
        [SessionMessageKeys.FaultCalledOff] =
            "Awaria {0} nie zacznie działać.",
        [SessionMessageKeys.NothingWaits] =
            "Żadna awaria nie czeka na włączenie, więc nie ma czego odwoływać.",
        [SessionMessageKeys.DeviceHealthy] =
            "Urządzenie znowu działa prawidłowo. Pliki uszkodzone wcześniej pozostają uszkodzone.",
        [SessionMessageKeys.DeviceBack] =
            "Urządzenie jest znowu włożone: dysk {0}:. Działa prawidłowo.",
        [SessionMessageKeys.DeviceBackWithoutLetter] =
            "Urządzenie jest znowu włożone, ale Windows nie nadał mu litery dysku.",
        [SessionMessageKeys.AlreadyHealthy] =
            "Urządzenie już działa prawidłowo. Żadna awaria nie jest włączona ani nie czeka na włączenie.",
        [SessionMessageKeys.RequestFailed] =
            "Nie udało się tego zrobić.",
        [SessionMessageKeys.StatusActing] =
            "Teraz włączone: {0}.",
        [SessionMessageKeys.StatusOut] =
            "Urządzenie jest wyjęte.",
        [SessionMessageKeys.StatusHealthy] =
            "Żadna awaria nie jest włączona, więc urządzenie działa prawidłowo.",
        [SessionMessageKeys.StatusWaitsForBytes] =
            "Czeka na włączenie: {0}, po zapisaniu kolejnych {1} bajtów.",
        [SessionMessageKeys.StatusWaitsForSeconds] =
            "Czeka na włączenie: {0}, za {1} s.",
        [SessionMessageKeys.StatusTraffic] =
            "Odkąd urządzenie jest gotowe, Windows i programy razem zapisały na nim {0} bajtów i odczytały z "
            + "niego {1} bajtów.",
        [SessionMessageKeys.StatusEffects] =
            "Skutki awarii w tym czasie: odmówione operacje: {0}, opóźnione operacje: {1}, zmienione bajty: {2}, "
            + "bajty przyjęte, ale niezapisane na stałe: {3}.",
        [SessionMessageKeys.Saved] =
            "Zapisano jako scenariusz: {1}. Liczba awarii w pliku: {0}.",
        [SessionMessageKeys.SavedWithoutFaults] =
            "Zapisano jako scenariusz: {0}. Zawiera samo urządzenie, bez awarii, bo żadna jeszcze nie "
            + "zadziałała.",
        [SessionMessageKeys.SavedWithoutTheRepair] =
            "Naprawy nie ma w pliku. Po uruchomieniu scenariusza ostatnia awaria działa, dopóki testowany program "
            + "się nie zakończy.",
        [SessionMessageKeys.SavedWithoutEarlier] =
            "Liczba wcześniejszych awarii pominiętych w pliku: {0}. Po nich urządzenie zostało naprawione, a "
            + "scenariusz nie potrafi naprawić urządzenia w trakcie.",
        [SessionMessageKeys.NotSaved] =
            "Nie zapisano scenariusza w pliku {0}. {1}",
        [SessionMessageKeys.NotSavedOnTheDevice] =
            "Nie zapisano scenariusza w pliku {0}. Plik byłby na wirtualnym urządzeniu i zniknąłby razem z nim. "
            + "Wybierz inny dysk.",
        [SessionMessageKeys.HelpFaults] =
            "Awarie, które możesz włączyć:",
        [SessionMessageKeys.HelpMoments] =
            "Awaria może zacząć działać od razu, po najwyżej {0} s albo po zapisaniu najwyżej {1} bajtów.",
        [SessionMessageKeys.HelpRequests] =
            "Możesz też naprawić urządzenie, odwołać czekającą awarię, zapisać scenariusz i zwolnić urządzenie.",
        [SessionMessageKeys.StillWaiting] =
            "Awaria {0} nie zdążyła zadziałać przed końcem sesji.",
        [SessionMessageKeys.DeviceReleased] =
            "Urządzenie jest zwolnione i zniknęło z Windows.",
        [SessionRefusalKeys.UnknownWord] =
            "'{0}' nie jest nazwą awarii.",
        [SessionRefusalKeys.NeedsAFileSystem] =
            "Awaria {0} wymaga urządzenia z systemem plików, a to go nie ma.",
        [SessionRefusalKeys.SettingUnknown] =
            "Awaria {0} nie ma ustawienia '{1}'. Jej ustawienia to: {2}.",
        [SessionRefusalKeys.SettingOutOfRange] =
            "{0} musi być liczbą całkowitą od {1} do {2}.",
        [SessionRefusalKeys.AmountOutOfRange] =
            "{0} musi mieścić się między {1} a {2} bajtów. Wpisz liczbę całkowitą, a po niej, jeśli chcesz, KB, "
            + "MB albo GB, na przykład 5 MB.",
        [SessionRefusalKeys.SettingTwice] =
            "Ustawienie {0} jest podane dwa razy. Podaj je raz.",
        [SessionRefusalKeys.SettingMissing] =
            "Awaria {0} wymaga ustawienia {1}.",
        [SessionRefusalKeys.TwoMoments] =
            "Podaj {0} albo {1}, nie oba naraz. Awaria może czekać tylko na jedno z nich.",
        [SessionRefusalKeys.SettingWithoutValue] =
            "Ustawienie '{0}' nie ma wartości.",
        [SessionRefusalKeys.TakesNothing] =
            "{0} nie ma ustawień.",
        [SessionRefusalKeys.SaveNeedsAPath] =
            "Wybierz plik na scenariusz.",
        [SessionRefusalKeys.LineTooLong] =
            "Ten tekst ma więcej niż {0} znaków.",
        [AdapterMessageKeys.DeviceIsPulledOut] =
            "Urządzenie jest wyjęte. Najpierw włóż je z powrotem.",
        [AdapterMessageKeys.DeviceDidNotComeBack] =
            "Urządzenie zostało włożone z powrotem, ale Windows nie pokazał jego dysku. Spróbuj jeszcze raz albo "
            + "zwolnij urządzenie i utwórz nowe.",
        [AdapterMessageKeys.LastChangeStillUnderWay] =
            "Windows jest jeszcze zajęty poprzednią zmianą urządzenia. Odczekaj chwilę i spróbuj ponownie.",
        [AdapterMessageKeys.MediumStayedProtected] =
            "Windows nadal traktuje urządzenie jako tylko do odczytu, choć awaria jest wyłączona. Zwolnij "
            + "urządzenie i utwórz nowe.",
    };
}
