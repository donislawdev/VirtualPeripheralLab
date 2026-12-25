using System.Windows;
using System.Windows.Controls;
using Vpl.Application.Sessions;

namespace Vpl.Gui.Views;

/// <summary>Shows a <see cref="ManualUse"/>.</summary>
public partial class ProgramsView : UserControl
{
    private readonly string _culture = App.Language;

    /// <summary>A view with its headings and nothing in it.</summary>
    public ProgramsView()
    {
        InitializeComponent();
        Heading.Content = new ProgramRow(
            Text(ManualStrings.ColumnProgram),
            Text(ManualStrings.ColumnWritten),
            Text(ManualStrings.ColumnRead),
            Text(ManualStrings.ColumnErrors),
            IsHeading: true);
        ErrorsHeading.Text = Text(SessionMessageKeys.TroublesHeading);
    }

    /// <summary>Shows who used the device.</summary>
    /// <param name="state">How the session is.</param>
    public void Show(SessionState state)
    {
        var use = ManualUse.Of(state, _culture);
        Put(Notes, use.Notes);
        Put(Programs, use.Programs);
        Put(Errors, use.Errors);
        ProgramList.Visibility = ShownWhen(use.Programs.Count > 0);
        ErrorList.Visibility = ShownWhen(use.Errors.Count > 0);
        Lost.Text = use.Lost;
    }

    /// <summary>Told four times a second, so a list that says the same is left alone, with what a person selected or was read.</summary>
    private static void Put<T>(ItemsControl list, IReadOnlyList<T> rows)
    {
        if (list.ItemsSource is not IReadOnlyList<T> shown || !shown.SequenceEqual(rows))
        {
            list.ItemsSource = rows;
        }
    }

    private static Visibility ShownWhen(bool something) => something ? Visibility.Visible : Visibility.Collapsed;

    private string Text(string key) => UiStrings.Render(key, _culture);
}
