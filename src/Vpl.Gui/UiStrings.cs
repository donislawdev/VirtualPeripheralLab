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
    public const string WindowTitle = "gui.window.title";
    public const string GalleryHeading = "gui.gallery.heading";
    public const string GalleryExplanation = "gui.gallery.explanation";
    public const string ActionPreview = "gui.action.preview";
    public const string ActionClose = "gui.action.close";
    public const string ActionOverlong = "gui.action.overlong";
    public const string CaptionButtons = "gui.caption.buttons";
    public const string CaptionType = "gui.caption.type";
    public const string CaptionVerdicts = "gui.caption.verdicts";
    public const string CaptionLongest = "gui.caption.longest";
    public const string SampleDisplay = "gui.sample.display";
    public const string SampleTitle = "gui.sample.title";
    public const string SampleBody = "gui.sample.body";
    public const string SampleCaption = "gui.sample.caption";
    public const string SampleDisabled = "gui.sample.disabled";
    public const string SampleLongest = "gui.sample.longest";

    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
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
        [SampleDisplay] = "Display",
        [SampleTitle] = "Title",
        [SampleBody] = "Body text, the step everything else is measured against.",
        [SampleCaption] = "Caption, the floor below which no text size exists.",
        [SampleDisabled] = "Disabled text, dimmed but still legible.",
        [SampleLongest] =
            "A device reported a capacity different from the one it has, so writes past "
            + "the real end were accepted and lost, and the run could not judge the rule "
            + "that depends on them.",
    };

    private static readonly Dictionary<string, string> Polish = new(StringComparer.Ordinal)
    {
        [WindowTitle] = "Virtual Peripheral Lab",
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
        [SampleDisplay] = "Nagłówek",
        [SampleTitle] = "Tytuł",
        [SampleBody] = "Tekst zwykły, stopień, względem którego mierzy się resztę.",
        [SampleCaption] = "Podpis, próg, poniżej którego nie istnieje żaden rozmiar pisma.",
        [SampleDisabled] = "Tekst wyłączony, przygaszony, ale nadal czytelny.",
        [SampleLongest] =
            "Urządzenie zgłosiło pojemność inną niż faktyczna, więc zapisy poza realnym "
            + "końcem zostały przyjęte i utracone, a przebieg nie mógł ocenić reguły, "
            + "która od nich zależy.",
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
    public static string Render(string key, string culture = "en")
    {
        IReadOnlyDictionary<string, string> table =
            Languages.TryGetValue(culture, out var found) ? found : English;

        return table.TryGetValue(key, out string? text) ? text : $"[{key}]";
    }
}
