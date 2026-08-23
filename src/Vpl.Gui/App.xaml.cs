using System.Windows;

namespace Vpl.Gui;

/// <summary>Application entry point. Holds the appearance dictionary and the language.</summary>
/// <remarks>
/// The language is a plain string and never a CultureInfo, and that is forced rather
/// than preferred. The whole solution builds with invariant globalization on purpose:
/// determinism is a product promise, and number formatting or text sorting taken from
/// the machine would break it silently on somebody else's computer. Under that setting
/// asking the runtime for a named culture THROWS - measured 2026-08-18, the window died
/// on startup with an unhandled exception before anything was drawn.
///
/// So the catalogue is keyed by a short language name of our own, the switch passes one
/// through, and the runtime's culture machinery is never involved. The cost is stated
/// plainly: the interface cannot follow the system language by itself, because under
/// invariant globalization there is no system language to read.
/// </remarks>
public partial class App : Application
{
    /// <summary>The language the interface renders in. English until told otherwise.</summary>
    public static string Language { get; private set; } = "en";

    /// <summary>
    /// Which screen to open, named the way its command is.
    /// </summary>
    /// <remarks>
    /// The names match the command words with a hyphen where the space is - device
    /// preview becomes device-preview - so that somebody who knows one surface can guess
    /// the other. The parity registry keeps the two lists honest about which functions
    /// have both sides, and this is the wording that makes the pairing readable.
    ///
    /// The gallery stays the default because it is the screen with nothing to ask for:
    /// it needs no scenario, so it is the one that always has something to show.
    /// </remarks>
    private const string GalleryScreen = "gallery";
    private const string PreviewScreen = "device-preview";
    private const string CreateScreen = "device-create";

    /// <summary>
    /// Opens the screen the arguments asked for.
    /// </summary>
    /// <remarks>
    /// StartupUri used to do this and could not any more: it names one view file, and
    /// there are three. Doing it here also means the scenario path can be handed to the
    /// window that needs it rather than fished out of the arguments by the window.
    ///
    /// An unknown screen name opens the gallery rather than failing. This is not the
    /// command line - there is no exit code to carry a complaint and no pipeline to read
    /// one - and a window that refuses to appear is indistinguishable from a tool that
    /// crashed on startup.
    /// </remarks>
    protected override void OnStartup(StartupEventArgs e)
    {
        string screen = GalleryScreen;
        string scenario = string.Empty;

        foreach (string argument in e.Args)
        {
            Take(argument, "--language=", value => Language = value);
            Take(argument, "--screen=", value => screen = value);
            Take(argument, "--scenario=", value => scenario = value);
        }

        base.OnStartup(e);

        Window window = screen switch
        {
            PreviewScreen => new Views.PreviewDeviceWindow(scenario),
            CreateScreen => new Views.CreateDeviceWindow(scenario),
            _ => new Views.GalleryWindow(),
        };

        MainWindow = window;
        window.Show();

        static void Take(string argument, string prefix, Action<string> set)
        {
            if (argument.StartsWith(prefix, StringComparison.Ordinal) && argument.Length > prefix.Length)
            {
                set(argument[prefix.Length..]);
            }
        }
    }
}
