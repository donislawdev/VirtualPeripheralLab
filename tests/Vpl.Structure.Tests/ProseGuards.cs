using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Two rules for everything written here for a person: English, and no semicolon in a sentence.
/// </summary>
/// <remarks>
/// Both were rules before they were tests. Measured 2026-12-21, before anything was changed: 160 lines
/// of comments held a semicolon and four quoted Polish. All were rewritten that day, so both tests ask
/// for none at all. The website and the window speak Polish on purpose, in files of their own, and no
/// comment has a reason to.
/// </remarks>
public sealed partial class ProseGuards
{
    /// <summary>The floor under the lines read - about 30 000 on 2026-12-21. A scan that reads nothing finds nothing.</summary>
    private const int FewestLines = 15000;

    /// <summary>The parts of the website written in Polish.</summary>
    private static readonly string[] SpeaksPolish = ["web/content/pl/", "web/i18n/pl.toml"];

    /// <summary>
    /// Polish words that stay readable without their accents, which is how they pass for English in a
    /// quick look. Only words that are not English as well: "to" and "pole" are Polish too, and a list that
    /// refused English prose would soon be switched off.
    /// </summary>
    private static readonly HashSet<string> PolishWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "nie", "jest", "oraz", "tylko", "przez", "zeby", "czyli", "albo", "wiec", "dlatego", "poniewaz", "zamiast", "wylacznie",
        "kiedy", "gdzie", "ktory", "ktora", "ktore", "tego", "sie", "kolejnosc", "plasterek", "plasterka", "straznik", "straznika",
        "wlasciciel", "wlasciciela", "zmierzone", "pomiar", "sonda", "bramka", "cisza", "wiersz", "wiersza", "okno", "urzadzenie",
        "urzadzenia", "przebieg", "przebiegu", "awaria", "awarie", "zapis", "odczyt", "nosnik", "nosnika", "brak",
    };

    private static readonly Lazy<ProseLine[][]> Read = new(() =>
        [.. PublishedFiles.All().AsParallel().AsOrdered().SelectMany(Prose.In)]);

    [Fact]
    public void NoSentenceHoldsASemicolon()
    {
        ProseLine[][] prose = Everything();

        Report(
            "A sentence here ends with a full stop or goes on after a hyphen, never a semicolon. Code, a quotation, an entity and an "
            + "address are left out already:",
            prose.SelectMany(Prose.WithoutQuotations).Where(HoldsASemicolon));
    }

    [Fact]
    public void NothingIsWrittenInPolishOutsideThePolishWebsite() => Report(
        "Everything in this repository is in English, a quotation in a comment included. The Polish of the website and the window has "
        + "files of its own:",
        Everything().SelectMany(lines => lines)
            .Where(line => !SpeaksPolish.Any(place => line.File.StartsWith(place, StringComparison.Ordinal)))
            .Where(IsPolish));

    [Theory]
    [InlineData("A.cs", "class C { /* reads; writes */ }", 1)]
    [InlineData("A.cs", "// Reads the file; then writes it.\nclass C { }", 1)]
    [InlineData("A.cs", "// Reads \"one\n// thing\" first; \"another\n// thing\" second.\nclass C { }", 1)]
    [InlineData("A.cs", "// Ends with `return;`, says \"denied; try again\", see https://a.example/b;c\nclass C { string s = \"// a; b\"; }", 0)]
    [InlineData("A.cs", "/// <summary>Like <c>a;</c> or &lt;b&gt;.\n/// <code>\n/// var x = 1;\n/// </code></summary>\nclass C { }", 0)]
    [InlineData("A.xaml", "<Grid>\n<!-- one;\n two --></Grid>", 1)]
    [InlineData("A.yaml.in", "key: a;b\n# one; two", 1)]
    [InlineData("A.ps1", "<#\n one; two\n#>\n$a = 1; $b = 2", 1)]
    [InlineData("Dockerfile", "# one; two\nRUN a; b", 1)]
    [InlineData("A.md", "One; two.\n````md\n```\na; b\n```\n````\n~~~\na; b\n~~~\nThree; four.", 2)]
    public void ASemicolonCountsOnlyInTheSentenceItself(string name, string text, int expected) =>
        Assert.Equal(expected, Prose.In(new PublishedFile(name, text)).SelectMany(Prose.WithoutQuotations).Count(HoldsASemicolon));

    [Theory]
    [InlineData("the owner said nie", true)]
    [InlineData("the SONDA reads it", true)]
    [InlineData("says \"urz\u0105dzenie\" there", true)]
    [InlineData("a Nieuwland probe and a sondage", false)]
    [InlineData("Copyright B\u00e4umlisberger", false)]
    public void APolishWordIsFoundWholeAndWithItsAccents(string text, bool expected) =>
        Assert.Equal(expected, IsPolish(new ProseLine("A.cs", 1, text)));

    [Fact]
    public void ALineIsNamedWhereItStands() =>
        Assert.Equal([2, 5], Prose.In(new PublishedFile("A.cs", "class C\n{ // one\n\n    int x;\n    // two\n}")).SelectMany(lines => lines).Select(line => line.Line));

    private static ProseLine[][] Everything()
    {
        ProseLine[][] prose = Read.Value;
        int lines = prose.Sum(comment => comment.Length);

        Assert.True(lines >= FewestLines, $"Only {lines} lines of prose were read, so this is reading the wrong place.");
        return prose;
    }

    private static bool HoldsASemicolon(ProseLine line) => line.Text.Contains(';', StringComparison.Ordinal);

    private static bool IsPolish(ProseLine line) =>
        PolishLetter().IsMatch(line.Text) || Word().Matches(line.Text).Any(word => PolishWords.Contains(word.Value));

    private static void Report(string what, IEnumerable<ProseLine> lines)
    {
        string[] found = [.. lines.Select(line => $"  {line.File}:{line.Line}: {line.Text.Trim()}")];
        Assert.True(found.Length == 0, what + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [GeneratedRegex("[\u0105\u0107\u0119\u0142\u0144\u015b\u017a\u017c\u0104\u0106\u0118\u0141\u0143\u015a\u0179\u017b]", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex PolishLetter();

    [GeneratedRegex(@"\p{L}+", RegexOptions.None, RegexLimit.Milliseconds)]
    private static partial Regex Word();
}
