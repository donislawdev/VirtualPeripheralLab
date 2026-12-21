using System.Text.RegularExpressions;
using Vpl.Tests;
using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// Nothing that belongs to a person or opens a door is written into a published file.
/// </summary>
/// <remarks>
/// The repository is public, and a later commit that removes a line does not remove it from the
/// history. So this runs before the commit, on files git does not know yet as well.
///
/// It looks for the SHAPE of a private thing. A test that knew one particular machine or account name
/// would have to contain it, and this file is published like any other. So a private name with no
/// shape of its own, such as a machine called after a person, is not seen here.
/// </remarks>
public sealed class PrivateShapeGuards
{
    /// <summary>The floor under the files read - about 550 on 2026-12-21.</summary>
    private const int FewestFiles = 400;

    /// <summary>Names a home folder may carry, because nobody is called that.</summary>
    private const string Nobody = "(?:someone|Example)";

    /// <summary>
    /// The shapes, each one that finds nothing legitimate here. Addresses starting with 10 are left out
    /// on purpose: a .NET version such as 10.0.17763.57 looks the same, and a check with a false alarm in
    /// it is one people learn to switch off.
    /// </summary>
    private static readonly (string What, Regex Shape)[] Shapes =
    [
        ("a home folder with somebody's name", Pattern($@"[A-Za-z]:[\\/]+Users[\\/]+(?!{Nobody}\b)[A-Za-z0-9._-]+")),
        ("a home folder with somebody's name", Pattern($"(?<![A-Za-z0-9.:])/(?:home|Users)/(?!{Nobody}\\b)[A-Za-z0-9._-]+")),
        ("an e-mail address", Pattern(@"[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}\b")),
        ("a private key", Pattern("BEGIN (?:[A-Z]+ )*PRIVATE KEY")),
        ("the file name of a private key", Pattern(@"\bid_(?:rsa|dsa|ecdsa|ed25519)\b")),
        ("an address on somebody's own network", Pattern(@"\b(?:192\.168|169\.254|172\.(?:1[6-9]|2[0-9]|3[01]))\.\d{1,3}\.\d{1,3}\b")),
        ("the name of a machine on somebody's own network", Pattern(@"\b[A-Za-z0-9-]+\.local\b(?!\.\w)")),
        ("an access token", Pattern(@"\b(?:gh[pousr]_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}|oy2[a-z0-9]{43}|AKIA[0-9A-Z]{16})\b")),
    ];

    [Fact]
    public void NothingPrivateIsWrittenIntoAPublishedFile()
    {
        IReadOnlyList<PublishedFile> files = PublishedFiles.All();
        string[] found = [.. files.SelectMany(file => Found(file.Text).Select(what => $"  {file.Name}: {what}"))];

        Assert.True(files.Count >= FewestFiles, $"Only {files.Count} published files were read, so this is reading the wrong place.");
        Assert.True(
            found.Length == 0,
            "This goes out to everybody with the next push, and taking it out later leaves it in the history. Write a made up value "
            + "instead:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    /// <summary>
    /// Every shape is recognised. The samples are put together here from halves, or this file would be
    /// the first to be refused.
    /// </summary>
    [Fact]
    public void EveryShapeIsRecognised()
    {
        string[] samples =
        [
            @"C:\Users" + @"\kowalski\file.txt",
            @"C:\\Users" + @"\\kowalski",
            "C:/Users" + "/kowalski",
            "/home" + "/kowalski/file",
            "kowalski" + "@mail.example.com",
            "-----BEGIN OPENSSH " + "PRIVATE KEY-----",
            "~/.ssh/id" + "_ed25519",
            "192.168" + ".1.20",
            "printer" + ".local",
            "ghp" + "_0123456789abcdefghijABCDEFGHIJ0123456789",
        ];

        Assert.All(samples, sample => Assert.Single(Found($"see {sample} for this")));
    }

    [Theory]
    [InlineData(@"C:\Users\someone\app.exe")]
    [InlineData("runtime 10.0.17763.57 and 127.0.0.1:3260")]
    [InlineData("uses: actions/checkout@0f4a354dd5547a28c70b7853dbd95d5b67886e73")]
    [InlineData("https://learn.microsoft.com/home/index and web/content/home/x")]
    [InlineData("this.local.Value and a local folder")]
    public void WhatIsNobodysIsLeftAlone(string text) => Assert.Empty(Found(text));

    private static IEnumerable<string> Found(string text) =>
        Shapes.SelectMany(shape => shape.Shape.Matches(text).Select(match => $"{shape.What}, {match.Value}"));

    private static Regex Pattern(string shape) => new(shape, RegexOptions.CultureInvariant, RegexLimit.Time);
}
