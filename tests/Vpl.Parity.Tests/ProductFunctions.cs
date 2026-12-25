namespace Vpl.Parity.Tests;

/// <summary>
/// Whether a function is reachable from one of the two surfaces, and if not, why not.
/// </summary>
/// <remarks>
/// Three values rather than two, and collapsing the last two would be a mistake
/// rather than a simplification. A side that is missing because nobody has built it
/// yet is a debt somebody owes. A side that is missing because the shape of the
/// function says so is a decision somebody made. Reporting them the same way either
/// hides a debt or invents a permanent false one.
///
/// This is the same shape as verdictStatus blocked against notApplicable, one floor
/// up: "could not be done" against "there was nothing to do". The project arrived at
/// the distinction twice, independently, in two different layers.
/// </remarks>
internal enum SideState
{
    /// <summary>The side exists, and this guard proves it against the real thing.</summary>
    Present,

    /// <summary>
    /// A debt, and nobody's decision. The function lives on one surface
    /// only because the other has not been built. The list of these may only shrink.
    /// </summary>
    Owed,

    /// <summary>
    /// A written decision. Never a debt, and it
    /// carries its reason so that a later session cannot mistake it for one.
    /// </summary>
    ByDesign,
}

/// <summary>One product function and the state of each of its two surfaces.</summary>
/// <remarks>
/// Every property is required, so an entry cannot be half written. That is the rule
/// from the architecture note on registries - an incomplete entry is refused rather
/// than filled in with a default - enforced here by the language instead of by a
/// test, because a registry that tolerates a half entry tolerates a half variant.
///
/// Both names are carried even when the side is absent. That is what lets the guard
/// check the ABSENCE as well as the presence: a view file appearing for a function
/// whose screen side is owed means the debt was paid and nobody said so.
/// </remarks>
internal sealed record ProductFunction
{
    /// <summary>Stable name for this function inside the guard. Not a public contract.</summary>
    public required string Id { get; init; }

    /// <summary>The document that requires this function to exist at all.</summary>
    public required string Origin { get; init; }

    /// <summary>The words that invoke it, in order. Carried even when absent.</summary>
    public required string[] Command { get; init; }

    public required SideState CommandSide { get; init; }

    /// <summary>The view file under src/Vpl.Gui/Views. Carried even when absent.</summary>
    public required string View { get; init; }

    public required SideState ViewSide { get; init; }

    /// <summary>
    /// Why a side is absent, and since when. Required for every entry that is not
    /// present on both surfaces, because an undated debt is indistinguishable from
    /// a decision after two sessions.
    /// </summary>
    public required string Note { get; init; }
}

/// <summary>
/// Every function the product offers, with the state of both of its surfaces.
/// </summary>
/// <remarks>
/// This is a second copy of what the architecture note states in prose, and that is
/// stated plainly rather than glossed over: the note lives outside the repository,
/// so no test in the repository is allowed to depend on it. Nothing guards the two
/// against drifting apart.
///
/// WHAT IS DELIBERATELY NOT HERE. Asking for help is not a product function - it is
/// how a person asks about the tool, it needs no counterpart on a screen whose whole
/// surface is self describing, and it already carries five assertions of its own in
/// the command line suite. It is written down here rather than left out silently,
/// because a registry with an unexplained hole reads as a complete registry.
/// </remarks>
internal static class ProductFunctions
{
    public static readonly ProductFunction[] All =
    [
        new()
        {
            Id = "run-scenario",
            Origin = "product-spec 8.4",
            Command = ["run"],
            CommandSide = SideState.Present,
            View = "RunScenarioWindow.xaml",
            ViewSide = SideState.Present,
            Note = "Owed from 2026-08-18, when a screen first existed and this was not on it, to "
                 + "2026-11-25, paid by the run screen. Both surfaces compose the same ScenarioRun "
                 + "use case, ask the same consent before anything is created, and write the report "
                 + "through the same writer - the screen to a file the person chooses.",
        },
        new()
        {
            Id = "preview-device",
            Origin = "product-spec 8.4",
            Command = ["device", "preview"],
            CommandSide = SideState.Present,
            View = "PreviewDeviceWindow.xaml",
            ViewSide = SideState.Present,
            Note = "Owed from 2026-08-18 to 2026-08-23, paid together with create-device "
                 + "because both screens show the same core record and one piece of screen "
                 + "work settles both. The debt outlived two slices that were each recorded "
                 + "as the one that would carry it - OBS-15.",
        },
        new()
        {
            Id = "create-device",
            Origin = "product-spec 8.1",
            Command = ["device", "create"],
            CommandSide = SideState.Present,
            View = "CreateDeviceWindow.xaml",
            ViewSide = SideState.Present,
            Note = "Owed from 2026-08-22 to 2026-08-23, one day, because the slice that paid "
                 + "OBS-15 covered both device screens at once. The screen takes a scenario "
                 + "path and no property flags, which is exactly what the command takes - a "
                 + "form of editable properties would have made the screen WIDER than the "
                 + "command and turned this debt round to face the other way.",
        },
        new()
        {
            Id = "manual-session",
            Origin = "product-spec 8.1, ADR-78",
            Command = ["device", "hold"],
            CommandSide = SideState.Present,
            View = "ManualSessionWindow.xaml",
            ViewSide = SideState.Present,
            Note = "The same session behind both. The window draws the traffic, and the command takes its lines from another program as well.",
        },
        new()
        {
            Id = "control-gallery",
            Origin = "rule 13 section 3",
            Command = ["gallery"],
            CommandSide = SideState.ByDesign,
            View = "GalleryWindow.xaml",
            ViewSide = SideState.Present,
            Note = "No command by design. The gallery is the screen that shows every control in "
                 + "every state so that drift shows up on one picture. It is an instrument for "
                 + "looking at the interface, so a surface with nothing to look at cannot carry "
                 + "it. A future session reaching for parity here would be answering the letter "
                 + "of the rule against its point.",
        },
    ];
}
