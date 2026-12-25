using System.ComponentModel;

namespace Vpl.Gui;

/// <summary>One field of a form: its label, what to type in it, and what is typed.</summary>
/// <param name="id">The name a tool finds the field by, the same in every language.</param>
/// <param name="label">What stands beside it.</param>
/// <param name="hint">What to type, as a sentence.</param>
public sealed class SettingField(string id, string label, string hint) : INotifyPropertyChanged
{
    private string text = string.Empty;
    private string problem = string.Empty;

    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The name a tool finds the field by. For a setting of a fault it is the name in a scenario.</summary>
    public string Id { get; } = id;

    /// <summary>What stands beside it.</summary>
    public string Label { get; } = label;

    /// <summary>What to type.</summary>
    public string Hint { get; } = hint;

    /// <summary>What is typed. Empty leaves the setting out.</summary>
    public string Text
    {
        get => text;
        set
        {
            text = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Text)));
        }
    }

    /// <summary>What is wrong with what is typed, as a sentence, or empty.</summary>
    public string Problem
    {
        get => problem;
        set
        {
            problem = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Problem)));
        }
    }
}
