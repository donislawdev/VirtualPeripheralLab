using System.Windows;
using System.Windows.Controls;
using Vpl.Core.Devices;

namespace Vpl.Gui.Views;

/// <summary>
/// The device plan as both device screens show it.
/// </summary>
/// <remarks>
/// Text is assigned here rather than written in the view, because every string on
/// screen is a translation key. The plan FIELD names are assigned here too, for the
/// opposite reason: they are scenario identifiers rather than prose, so they are not
/// translated at all - the same exception the gallery makes for verdict statuses.
/// </remarks>
public partial class DevicePlanView : UserControl
{
    private readonly string _culture = App.Language;

    public DevicePlanView()
    {
        InitializeComponent();
        PlanHeading.Text = UiStrings.Render(UiStrings.PlanHeading, _culture);
    }

    /// <summary>
    /// Puts a device on screen, or clears everything when there is not one.
    /// </summary>
    /// <remarks>
    /// Every part not in use is hidden again rather than left as it was. A screen that
    /// loads a good scenario after a bad one would otherwise keep showing the old plan
    /// beside the new refusal, and a reader has no way to tell which one is now.
    /// </remarks>
    public void Show(DeviceProperties? device)
    {
        if (device is null)
        {
            PlanCard.Visibility = Visibility.Collapsed;
            HideList(UnspecifiedCaption, UnspecifiedList);
            HideList(MissingCaption, MissingList);
            WriteCachingNote.Text = string.Empty;
            WriteCachingNote.Visibility = Visibility.Collapsed;
            return;
        }

        PlanRows.ItemsSource = DeviceScreenModel.PlanRows(device);
        PlanCard.Visibility = Visibility.Visible;

        ShowList(UnspecifiedCaption, UnspecifiedList, UiStrings.Unspecified, device.UnspecifiedProperties);
        ShowList(MissingCaption, MissingList, UiStrings.MissingForCreation, device.MissingForCreation);

        // Only when the scenario actually said so. Unknown stays silent rather than
        // claiming a dependency the scenario never established - the same rule the
        // command follows on its diagnostic channel.
        bool removable = device.Removable == true;
        WriteCachingNote.Text = removable
            ? UiStrings.Render(UiStrings.WriteCachingNote, _culture)
            : string.Empty;
        WriteCachingNote.Visibility = removable ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Shows a caption and a list of scenario field names, or hides both when empty.
    /// </summary>
    /// <remarks>
    /// The names are joined as they are. They are contract words that travel inside
    /// scenario files, so they are neither translated nor prettified - a reader has to
    /// be able to copy one straight back into their file.
    /// </remarks>
    private void ShowList(TextBlock caption, TextBlock list, string captionKey, IReadOnlyList<string> fields)
    {
        if (fields.Count == 0)
        {
            HideList(caption, list);
            return;
        }

        caption.Text = UiStrings.Render(captionKey, _culture);
        list.Text = string.Join(", ", fields);
        caption.Visibility = Visibility.Visible;
        list.Visibility = Visibility.Visible;
    }

    private static void HideList(TextBlock caption, TextBlock list)
    {
        caption.Text = string.Empty;
        list.Text = string.Empty;
        caption.Visibility = Visibility.Collapsed;
        list.Visibility = Visibility.Collapsed;
    }
}
