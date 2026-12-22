namespace Vpl.Structure.Tests;

/// <summary>
/// The numbers the shape guards hold, and why each stands where it does. Every number is what the
/// tree measured on 2026-12-21 when <see cref="CodeShapeGuards"/> was added, set by running the
/// guards with zeros and reading back what they said - so nothing had to be rewritten to pass.
///
/// <b>Down is routine, up is the owner's decision.</b> Each number is pinned to the measurement
/// exactly: shrink the largest method and the guard asks for the ceiling to come down with it, in
/// the same change, and says to what. That is the routine door and it is meant to be one line.
/// Raising a number to get a build green is the thing this file exists to prevent.
///
/// <b>History of a number belongs beside it</b>, because the next session reads it at the moment
/// it is blocked, which is the only moment it matters.
/// </summary>
internal static class ShapeCeilings
{
    internal const string ShippedLength = "shipped method length";
    internal const string ShippedBranching = "shipped method complexity";
    internal const string ShippedDepth = "shipped method depth";
    internal const string ShippedWidth = "shipped signature width";
    internal const string ShippedTypeMethods = "shipped type methods";
    internal const string ShippedTypeState = "shipped type state";
    internal const string TestLength = "test method length";
    internal const string TestBranching = "test method complexity";
    internal const string TestDepth = "test method depth";
    internal const string TestWidth = "test signature width";

    /// <summary>
    /// What "close to the ceiling" means on the axes with a wide range: 70%, the band the projects
    /// these guards come from settled on. Depth and width use a fixed number instead, see
    /// <see cref="DepthNear"/>.
    /// </summary>
    internal const double NearShare = 0.7;

    /// <summary>
    /// 155 lines of code, ScenarioRun.UseTheDevice - the run from a device that exists to the
    /// device released. GalleryWindow..ctor is next at 140, IscsiDeviceExecutor.CreateOnAFreshAttempt
    /// at 127.
    /// </summary>
    internal const int LongestMethod = 155;

    /// <summary>Four at 112 lines of code or more.</summary>
    internal const int MethodsNearLongest = 4;

    /// <summary>
    /// 29 forks, shared by IscsiDeviceExecutor.CreateOnAFreshAttempt and VplScsiTarget.ExecuteCommand
    /// (one case per SCSI command), with ScenarioFileReading.ReadScenario and Timeline.ReadStep at 28.
    /// </summary>
    internal const int MostComplexMethod = 29;

    /// <summary>Nine at 21 forks or more.</summary>
    internal const int MethodsNearMostComplex = 9;

    /// <summary>
    /// 6 levels, CreateDeviceWindow.OnCreate. ScenarioIntakeReader.Measure is next at 5.
    /// </summary>
    internal const int DeepestMethod = 6;

    /// <summary>
    /// A fixed band rather than a share, one level under the ceiling on the day. A share of a range
    /// as short as 0 to 6 reshapes itself every time the ceiling moves by one, and a band that
    /// moves under the thing it is watching says nothing about that thing.
    /// </summary>
    internal const int DepthNear = 5;

    /// <summary>Two at 5 levels or more.</summary>
    internal const int MethodsNearDeepest = 2;

    /// <summary>
    /// 10 parameters, CreateProcessW declared for a native call - Windows decides its width, and it
    /// is the only documented way to start a process inside a job (ADR-70). Of the signatures this
    /// project writes itself the widest have 9: ScenarioRun.UseTheDevice and the two FaultProof
    /// factories for a refused and a withheld write.
    /// </summary>
    internal const int WidestSignature = 10;

    /// <summary>Fixed, for the reason written at <see cref="DepthNear"/>.</summary>
    internal const int WidthNear = 8;

    /// <summary>Eleven at 8 parameters or more.</summary>
    internal const int SignaturesNearWidest = 11;

    /// <summary>
    /// 51 methods, IscsiDeviceExecutor - creating, arming and releasing the device. WindowsStorage
    /// is next at 44, VplScsiTarget at 33.
    /// </summary>
    internal const int MostMethodsInType = 51;

    /// <summary>Two at 36 methods or more: IscsiDeviceExecutor and WindowsStorage.</summary>
    internal const int TypesNearMostMethods = 2;

    /// <summary>
    /// 31 fields, IscsiDeviceExecutor. EtwIoMonitorSession and DeviceHold are next at 30. The
    /// native structures of EtwNative count here too, field by field, because their layout is
    /// Windows' and the measure does not know that.
    /// </summary>
    internal const int MostStateInType = 31;

    /// <summary>Three at 23 fields or more: IscsiDeviceExecutor, EtwIoMonitorSession and DeviceHold.</summary>
    internal const int TypesNearMostState = 3;

    /// <summary>
    /// 64 lines of code, RunReportMonitorTests.EveryKeyCarriesWhatTheEvidenceSays - one test reading
    /// every key of the monitor's part of the report. VerdictRulesTests.Inputs is next at 45.
    /// </summary>
    internal const int LongestTestMethod = 64;

    /// <summary>Two at 45 lines of code or more.</summary>
    internal const int TestMethodsNearLongest = 2;

    /// <summary>
    /// 21 forks, JUnitReportWriterTests.HasShape - the check that a written report has the shape
    /// JUnit readers expect. AssemblyFacts.TypeNames.GetPrimitiveType, one case per primitive type,
    /// is next at 19.
    /// </summary>
    internal const int MostComplexTestMethod = 21;

    /// <summary>Two at 15 forks or more.</summary>
    internal const int TestMethodsNearMostComplex = 2;

    /// <summary>
    /// 5 levels, shared by LiteralAppearanceTests.NoViewSpellsOutADesignValue and
    /// UserTextTests.NoViewSpellsOutTextAPersonReads - both walk every view, every element and every
    /// attribute.
    /// </summary>
    internal const int DeepestTestMethod = 5;

    /// <summary>Fixed, one under the ceiling, for the reason written at <see cref="DepthNear"/>.</summary>
    internal const int TestDepthNear = 4;

    /// <summary>Eight at 4 levels or more.</summary>
    internal const int TestMethodsNearDeepest = 8;

    /// <summary>
    /// 7 parameters, shared by three helpers that build a test's input in one call:
    /// MountFoldersTests.Local, MonitorEvidenceBuilderTests.On and ExitCodePrecedenceTests.Outcome.
    /// </summary>
    internal const int WidestTestSignature = 7;

    /// <summary>Fixed, one under the ceiling, for the reason written at <see cref="DepthNear"/>.</summary>
    internal const int TestWidthNear = 6;

    /// <summary>Nine at 6 parameters or more.</summary>
    internal const int TestSignaturesNearWidest = 9;

    /// <summary>
    /// The floor under a scan, well below the tree on purpose: 190 files and 1067 units under src/,
    /// 168 and 1835 under tests/ on the day. It exists to catch a scan that read nothing, not to
    /// track the tree, so it does not follow it down.
    /// </summary>
    internal const int FewestFilesRead = 100;

    internal const int FewestUnitsRead = 500;

    /// <summary>
    /// Named exceptions, and the rule that admits one: a unit grows by design with something the
    /// product is meant to keep adding, so pinning the ceiling on it would make every addition the
    /// owner's decision and say nothing about the code around it. It is taken out by name, with its
    /// reason, and the guard refuses the entry the day it stops being needed.
    /// </summary>
    internal static readonly ShapeExemption[] Exemptions =
    [
        new("src/Vpl.Gui/UiStrings.cs", SizeCeilings.ShippedFileLength,
            "1762 lines of code on 2026-12-21, twice the next file. The one place a translation key becomes text on " +
            "screen, in both languages, so every sentence the window gains adds a line here in each - by design, and " +
            "held by the catalogue guards in Vpl.Gui.Tests rather than by length."),
        new("src/Vpl.Cli/Messages.cs", SizeCeilings.ShippedFileLength,
            "916 lines of code on 2026-12-21. The command line's catalogue of sentences, the same kind of table as " +
            "UiStrings.cs for the English-only surface, growing with every message for the same reason."),
    ];
}
