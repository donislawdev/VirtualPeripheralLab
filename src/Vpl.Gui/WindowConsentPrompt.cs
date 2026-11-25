using System.Windows;
using Vpl.Application.Consent;
using Vpl.Core.Runs;

namespace Vpl.Gui;

/// <summary>The consent prompt of the run screen: the command in a window of its own, the answer from its buttons.</summary>
/// <remarks>
/// 🔴 THE ONE PLACE THE RUN WAITS FOR THE INTERFACE THREAD, and it is safe for a reason that has
/// to stay true. The run asks from its worker thread and the window can only be shown on the
/// interface thread, so the question is put there and the run waits for the answer. That cannot
/// deadlock because the interface thread never waits for the run - the screen awaits it - and
/// because the question comes before anything exists: consent is settled before a device is
/// created (LaunchPreparation), so nothing the interface thread might do while the window is
/// open has a device to wait on.
///
/// It shows and asks, and decides nothing (architecture 4f).
/// </remarks>
internal sealed class WindowConsentPrompt(Window owner, string culture, CancellationToken stopRequested) : IConsentPrompt
{
    private LaunchProfile? shown;

    /// <inheritdoc/>
    /// <remarks>A window always has somebody in front of it - the person who pressed Run.</remarks>
    public bool CanAskAPerson => true;

    /// <inheritdoc/>
    /// <remarks>
    /// Kept for the window rather than shown at once. The window is the showing: the command and
    /// the question are one screen, so nobody can answer without the command in front of them.
    /// </remarks>
    public void ShowTheCommand(LaunchProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        this.shown = profile;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// A run that was asked to stop before the question came is not asked at all. The person
    /// pressed Stop, so a window asking them to start a program would be the screen ignoring
    /// them - and no is the answer they already gave.
    /// </remarks>
    public bool Ask()
    {
        LaunchProfile profile = this.shown ?? throw new InvalidOperationException(
            "Consent was asked for before the command was shown, which the use case never does.");

        if (stopRequested.IsCancellationRequested)
        {
            return false;
        }

        return owner.Dispatcher.Invoke(() =>
        {
            var window = new Views.ConsentWindow(profile, culture) { Owner = owner };
            return window.ShowDialog() == true;
        });
    }
}
