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

    protected override void OnStartup(StartupEventArgs e)
    {
        foreach (string argument in e.Args)
        {
            const string Switch = "--language=";
            if (argument.StartsWith(Switch, StringComparison.Ordinal) && argument.Length > Switch.Length)
            {
                Language = argument[Switch.Length..];
            }
        }

        base.OnStartup(e);
    }
}
