using System.Buffers.Text;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Vpl.Gui;

/// <summary>A field of the run screen that a restart as administrator carries to the new window.</summary>
public enum FormField
{
    /// <summary>The scenario file.</summary>
    Scenario,

    /// <summary>The program or launch profile to run with the device.</summary>
    Application,

    /// <summary>The folder the device also appears in (ADR-64).</summary>
    MountFolder,
}

/// <summary>
/// The run screen's form, carried to the window that replaces this one when it starts again as
/// administrator.
/// </summary>
/// <remarks>
/// 🔴 READ AS HOSTILE, AND IT ONLY FILLS THE FORM (inviolable rule 2). The text arrives on a
/// command line that any program on the machine can write when it starts this one, and the window
/// it reaches holds administrator rights. So it carries three paths and nothing else - no run
/// starts, no consent is given in advance, nothing is read beyond the text itself. The paths go
/// into the fields exactly as if typed there, and everything after that (reading the scenario,
/// showing the command and asking before it starts) is what a typed path gets.
///
/// ONE ARGUMENT OF LETTERS, DIGITS, '-' AND '_' (Base64Url over JSON), so it crosses the shell's
/// runas verb without any quoting to get wrong. A path with a space, a quote or a trailing
/// backslash would otherwise depend on how two parsers split one command line.
///
/// VERSIONED, and anything this window would have to guess about is refused whole: another
/// version, a member it does not know, a missing one, a control character in a path, a field
/// both carried and left behind. A refused form starts empty and the window says so, because a
/// form filled in half from a text this window does not understand is worse than an empty one.
///
/// IT FITS OR SAYS WHAT IT LEFT BEHIND. A command line holds 32,767 characters and a path can be
/// almost that long, so a text over <see cref="LongestText"/> drops its longest field and names it,
/// until it fits. Real paths are a few hundred characters at most, so this is the edge, not the rule.
/// </remarks>
public sealed record FormHandover(string Scenario, string Application, string MountFolder, IReadOnlyList<FormField> LeftBehind)
{
    /// <summary>The argument that carries the form, followed directly by its text.</summary>
    public const string ArgumentPrefix = "--carry=";

    /// <summary>The longest text written or read, in characters.</summary>
    /// <remarks>Half the command line's limit, so the program's own path and the other arguments always fit beside it.</remarks>
    public const int LongestText = 16_000;

    private const int Version = 1;

    private static readonly JsonSerializerOptions Strict = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        // A member named twice would mean whichever came last - a guess this window does not make.
        AllowDuplicateProperties = false,
        // Letters of every script as they are. The default escapes each non-ASCII letter into six
        // characters, which made a Polish path three times longer than it is.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>
    /// The form as the window shows it, with every path a person typed relative to this window's
    /// folder made full, so it names the same file in the new window.
    /// </summary>
    /// <remarks>
    /// The new window does not start in this one's folder - the shell decides where an elevated
    /// program starts. A path that cannot be made full is carried as it was typed, and the new
    /// window answers it as it would answer the same text typed there.
    /// </remarks>
    public static FormHandover Of(string? scenario, string? application, string? mountFolder, string currentFolder) =>
        new(Full(scenario, currentFolder), Full(application, currentFolder), Full(mountFolder, currentFolder), []);

    /// <summary>The text that carries this form, never longer than <see cref="LongestText"/>.</summary>
    public string Encode()
    {
        FormHandover carried = this;

        while (true)
        {
            string text = Write(carried);

            if (text.Length <= LongestText)
            {
                return text;
            }

            // Ends: each turn empties one more field, and three empty fields are a short text.
            carried = carried.Without(carried.Longest());
        }
    }

    /// <summary>
    /// The form handed over on this command line: none when it carries no form, refused when it
    /// carries one this window does not accept.
    /// </summary>
    public static (FormHandover? Carried, bool Refused) Read(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        string[] texts = [.. arguments.Where(argument => argument.StartsWith(ArgumentPrefix, StringComparison.Ordinal))];

        return texts.Length switch
        {
            0 => (null, false),
            // Two forms on one command line is not something this program writes, and taking
            // either of them would be a guess.
            > 1 => (null, true),
            _ => Parse(texts[0][ArgumentPrefix.Length..]) is { } carried ? (carried, false) : (null, true),
        };
    }

    private static string Full(string? path, string currentFolder)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathFullyQualified(path))
        {
            return path ?? string.Empty;
        }

        try
        {
            return Path.GetFullPath(path, currentFolder);
        }
        catch (ArgumentException)
        {
            return path;
        }
        catch (NotSupportedException)
        {
            return path;
        }
    }

    private FormField Longest()
    {
        FormField longest = FormField.Scenario;

        foreach (FormField field in Enum.GetValues<FormField>())
        {
            if (Value(field).Length > Value(longest).Length)
            {
                longest = field;
            }
        }

        return longest;
    }

    private string Value(FormField field) => field switch
    {
        FormField.Scenario => Scenario,
        FormField.Application => Application,
        _ => MountFolder,
    };

    private FormHandover Without(FormField field) => field switch
    {
        FormField.Scenario => this with { Scenario = string.Empty, LeftBehind = [.. LeftBehind, field] },
        FormField.Application => this with { Application = string.Empty, LeftBehind = [.. LeftBehind, field] },
        _ => this with { MountFolder = string.Empty, LeftBehind = [.. LeftBehind, field] },
    };

    private static string Write(FormHandover form)
    {
        var wire = new Wire(
            Version,
            form.Scenario,
            form.Application,
            form.MountFolder,
            [.. form.LeftBehind.Select(field => WireName(field))]);

        return Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(wire, Strict));
    }

    private static FormHandover? Parse(string text)
    {
        if (text.Length is 0 or > LongestText || !Base64Url.IsValid(text))
        {
            return null;
        }

        Wire? wire;
        try
        {
            wire = JsonSerializer.Deserialize<Wire>(Base64Url.DecodeFromChars(text), Strict);
        }
        catch (JsonException)
        {
            return null;
        }

        if (wire is null
            || wire.V != Version
            || wire.Scenario is null || wire.Application is null || wire.MountFolder is null || wire.Left is null
            || !IsAPath(wire.Scenario) || !IsAPath(wire.Application) || !IsAPath(wire.MountFolder))
        {
            return null;
        }

        var left = new List<FormField>();
        foreach (string? name in wire.Left)
        {
            if (FieldNamed(name) is not { } field || left.Contains(field))
            {
                return null;
            }

            left.Add(field);
        }

        var carried = new FormHandover(wire.Scenario, wire.Application, wire.MountFolder, left);

        // A field left behind was emptied on the way out. One that still holds text was not
        // written by this program.
        return left.Any(field => carried.Value(field).Length > 0) ? null : carried;
    }

    // No path holds a control character, and one in a field would be invisible there.
    private static bool IsAPath(string text) => !text.Any(char.IsControl);

    private static string WireName(FormField field) => field switch
    {
        FormField.Scenario => "scenario",
        FormField.Application => "application",
        _ => "mountFolder",
    };

    private static FormField? FieldNamed(string? name) => name switch
    {
        "scenario" => FormField.Scenario,
        "application" => FormField.Application,
        "mountFolder" => FormField.MountFolder,
        _ => null,
    };

    /// <summary>What crosses the command line. Short names, because every character is paid for twice.</summary>
    private sealed record Wire(
        [property: JsonPropertyName("v")] int V,
        [property: JsonPropertyName("scenario")] string? Scenario,
        [property: JsonPropertyName("application")] string? Application,
        [property: JsonPropertyName("mountFolder")] string? MountFolder,
        [property: JsonPropertyName("left")] string?[]? Left);
}
