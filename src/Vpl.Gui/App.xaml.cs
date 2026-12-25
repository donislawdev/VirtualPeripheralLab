using System.Windows;
using Vpl.Core.Runs;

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
///
/// The base type is named in full because Vpl.Application, the layer of use cases, is a
/// sibling namespace, and inside Vpl.Gui the bare name means that namespace first.
/// </remarks>
public partial class App : System.Windows.Application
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
    /// The run screen is the default because it is the product: the path a first run takes
    /// (product-spec 8.6) starts there, with nothing to know beforehand. It asks for nothing
    /// before it opens - an empty scenario row is an ordinary state, not a failure. The
    /// gallery is a tool for whoever builds the interface and opens with --screen=gallery.
    /// </remarks>
    private const string GalleryScreen = "gallery";
    private const string PreviewScreen = "device-preview";
    private const string CreateScreen = "device-create";
    private const string RunScreen = "run";

    private const string ManualScreen = "manual";
    private const string ScreenPrefix = "--screen=";

    /// <summary>Opens the program on the manual screen.</summary>
    internal const string ManualScreenArgument = ScreenPrefix + ManualScreen;

    private const string LanguagePrefix = "--language=";

    /// <summary>
    /// The arguments a window started again carries over besides its form: the language, when it
    /// is one this program speaks.
    /// </summary>
    /// <remarks>
    /// Checked against the languages there are rather than passed on as typed, so a window started
    /// with administrator rights is never handed a word this one was given but did not use.
    /// </remarks>
    internal static IReadOnlyList<string> CarriedArguments() =>
        UiStrings.Languages.ContainsKey(Language) ? [LanguagePrefix + Language] : [];

    /// <summary>
    /// Opens the screen the arguments asked for.
    /// </summary>
    /// <remarks>
    /// StartupUri used to do this and could not any more: it names one view file, and
    /// there are four. Doing it here also means the scenario path can be handed to the
    /// window that needs it rather than fished out of the arguments by the window.
    ///
    /// An unknown screen name opens the run screen rather than failing. This is not the
    /// command line - there is no exit code to carry a complaint and no pipeline to read
    /// one - and a window that refuses to appear is indistinguishable from a tool that
    /// crashed on startup.
    /// </remarks>
    protected override void OnStartup(StartupEventArgs e)
    {
        CatchWhatNothingElseDoes();

        string screen = RunScreen;
        string scenario = string.Empty;
        ManualDeviceChoice device = ManualDeviceChoice.Usual;

        foreach (string argument in e.Args)
        {
            Take(argument, LanguagePrefix, value => Language = value);
            Take(argument, ScreenPrefix, value => screen = value);
            Take(argument, ManualDeviceChoice.ArgumentPrefix, value => device = ManualDeviceChoice.Read(value));
            Take(argument, "--scenario=", value => scenario = value);
        }

        // The run and the manual screen take a carried form: they are the windows that offer the restart.
        (FormHandover? carried, bool handoverRefused) = FormHandover.Read(e.Args);

        base.OnStartup(e);

        Window window = screen switch
        {
            GalleryScreen => new Views.GalleryWindow(),
            PreviewScreen => new Views.PreviewDeviceWindow(scenario),
            CreateScreen => new Views.CreateDeviceWindow(scenario),
            ManualScreen => new Views.ManualSessionWindow(
                device,
                carried?.Scenario ?? scenario,
                RunScreenModel.HandoverNotice(handoverRefused, carried?.LeftBehind ?? [], Language)),
            _ => new Views.RunScenarioWindow(scenario, carried, handoverRefused),
        };

        // Closing the screen in sight ends the program, with the other one hidden behind it.
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        ScreenNavigator.Begin(screen == ManualScreen ? ToolScreen.FaultsByHand : ToolScreen.RunScenario, window);

        static void Take(string argument, string prefix, Action<string> set)
        {
            if (argument.StartsWith(prefix, StringComparison.Ordinal) && argument.Length > prefix.Length)
            {
                set(argument[prefix.Length..]);
            }
        }
    }

    /// <summary>What happens when a failure reaches the program itself, or Windows ends the session.</summary>
    private void CatchWhatNothingElseDoes()
    {
        // 🔴 WIRED BEFORE ANYTHING ELSE, INCLUDING BUILDING A WINDOW. A failure while a
        // screen is being constructed is exactly as capable of ending this process as one
        // later on, and until these are attached there is nothing to catch it.
        DispatcherUnhandledException += (_, failure) =>
        {
            ReportAFailureNothingElseCaught(failure.Exception);

            // Handled so that this application, rather than the runtime, decides what
            // happens next - and what happens next is ending, not carrying on. The state
            // after an unhandled exception is unknown by definition, and a window that
            // keeps taking clicks in an unknown state can make a second device.
            failure.Handled = true;
            Shutdown(1);
        };

        // The dispatcher handler only sees the interface thread. Creating a device runs
        // on another one, so a failure escaping there arrives here instead.
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
            ReportAFailureNothingElseCaught(failure.ExceptionObject as Exception);

        // 🔴 LOGGING OFF OR SHUTTING DOWN CLOSES NO WINDOW THE ORDINARY WAY - W12, OBS-83.
        // Window.Closing is not raised when the session ends (WPF documentation, read
        // 2026-10-27), so the create screen's release on close never runs, and until W12 a
        // person who logged off with a device held left it attached. The last resort reaches
        // the screen's own single release. Its sentences go nowhere on purpose: the session is
        // ending, nobody will read a dialog, and the next run names whatever was left.
        SessionEnding += (_, _) => _ = LastResort.Release();
    }

    /// <summary>
    /// Lets go of any device, then says so, for a failure nothing else caught.
    /// </summary>
    /// <remarks>
    /// 🔴 THE RELEASE COMES FIRST AND THE MESSAGE SECOND. A real disk attached to
    /// somebody's machine outlives this process. A message does not. So the device is
    /// dealt with while there is still a thread to do it on, and what the attempt found
    /// travels into the sentence a person reads.
    ///
    /// 🔴 A SYSTEM DIALOG, WHICH IS NOT THIS APPLICATION'S THEME, and that cost is
    /// accepted rather than hidden. Three other carriers were considered and each fails
    /// on this path specifically. The screen is gone or untrustworthy - it is what just
    /// failed. The diagnostic channel is the defect this replaces: the project builds as
    /// WinExe and a copy started from the file manager has no console. A log file would
    /// mean inventing a path and a retention rule, and nobody reads one after a crash
    /// they can see. A dialog in the wrong colours that a person actually reads beats a
    /// correctly themed message in a place nobody looks.
    ///
    /// ⚠️ EVERYTHING HERE IS GUARDED, because this runs while a failure is already being
    /// reported. An exception from the reporting path would replace a message about the
    /// real problem with a crash about the messenger, and the device would still be
    /// attached.
    /// </remarks>
    private static void ReportAFailureNothingElseCaught(Exception? failure)
    {
        try
        {
            IReadOnlyList<string> release = LastResort.Release();

            var lines = new List<string>
            {
                UiStrings.Render(UiStrings.UnhandledFailure, Language),
                string.Empty,
                failure?.Message ?? string.Empty,
            };

            if (release.Count > 0)
            {
                lines.Add(string.Empty);
                lines.AddRange(release);
            }

            MessageBox.Show(
                string.Join(Environment.NewLine, lines),
                UiStrings.Render(UiStrings.UnhandledFailureTitle, Language),
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
#pragma warning disable CA1031 // everything: a throw here would replace the original failure
        catch (Exception)
#pragma warning restore CA1031
        {
            // Nothing left to try and nowhere left to say so. Swallowed rather than
            // rethrown, because a rethrow here loses the original failure as well.
        }
    }
}
