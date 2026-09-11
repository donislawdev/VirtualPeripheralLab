using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Vpl.Gui.Tests;

/// <summary>
/// Holds the two culture settings the interface cannot be built without, and holds them
/// apart, because they pull in opposite directions and only one pair of values works.
/// </summary>
/// <remarks>
/// 🔴 WHY THIS GUARD EXISTS AT ALL. Keyboard focus landing on a text box ended the
/// process on every machine whose keyboard layout is not English - measured 2026-09-12,
/// all three screens, with the stack naming the caller: TextSelection.EnsureCaret asks
/// InputLanguageSource for the current input language, which builds a CultureInfo from
/// the layout. Nothing in this suite could see it, because no test here builds a live
/// visual tree - they read .xaml as text. The fault lived in a BUILD SETTING, so a build
/// setting is what has to be watched.
///
/// 🔴 IT READS THE RUNTIME CONFIGURATION RATHER THAN THE PROJECT FILE, and the
/// difference is the whole point. A property can be written in a .csproj and never reach
/// the application - overridden, misspelled, or placed in a condition that does not hold.
/// The generated runtimeconfig.json is what the runtime actually starts with, so it
/// answers "what is true of the program" rather than "what does the source say".
///
/// ⚠️ THE TWO VALUES ARE NOT INTERCHANGEABLE AND NEITHER ALONE IS CORRECT.
/// Invariant true keeps D24: number formatting and text ordering stay the same on every
/// machine. PredefinedCulturesOnly false lets a culture object be CONSTRUCTED - it still
/// carries invariant data, measured - so the caret gets its answer instead of an
/// exception. Turning invariant off would have fixed the crash too, and cost two things
/// at once: 1234,5 instead of 1234.5 on a Polish machine, and a system drawn context
/// menu reading Wytnij / Kopiuj / Wklej inside an English interface, which is inviolable
/// rule 8. Both measured rather than argued. Full reasoning: ADR-53.
/// </remarks>
public sealed class CultureModeTests
{
    private const string InvariantKey = "System.Globalization.Invariant";
    private const string PredefinedOnlyKey = "System.Globalization.PredefinedCulturesOnly";

    [Fact]
    public void TheInterfaceStartsWithInvariantGlobalizationSoDeterminismSurvives()
    {
        foreach ((string path, JsonElement properties) in InterfaceRuntimeConfigurations())
        {
            Assert.True(
                properties.TryGetProperty(InvariantKey, out JsonElement value) && value.GetBoolean(),
                $"{InvariantKey} must be true in {path}. Determinism is a product promise (D24): " +
                "with it off, a number formats differently on a machine whose locale is not English.");
        }
    }

    [Fact]
    public void TheInterfaceCanBuildACultureObjectSoTheCaretDoesNotKillIt()
    {
        foreach ((string path, JsonElement properties) in InterfaceRuntimeConfigurations())
        {
            Assert.True(
                properties.TryGetProperty(PredefinedOnlyKey, out JsonElement value) && !value.GetBoolean(),
                $"{PredefinedOnlyKey} must be false in {path}. With it true, keyboard focus reaching " +
                "any text box ends the process on a machine whose keyboard layout is not English - " +
                "WPF builds a CultureInfo from the layout to draw the caret.");
        }
    }

    [Fact]
    public void TheRelaxationStaysWithTheInterfaceRatherThanSpreadingToEverything()
    {
        // 🔴 THE NARROWNESS IS PART OF THE DECISION, NOT TIDINESS. Only WPF needs a
        // culture object it can construct. The command line and the core keep the
        // stricter setting, where an accidental named culture still throws instead of
        // quietly succeeding with invariant data. Moving this into the shared props file
        // would fix the crash and silently widen what the rest of the product allows,
        // which is why that specific move is the one this reddens on.
        string shared = Path.Combine(ViewScan.RepositoryRoot(), "Directory.Build.props");
        Assert.True(File.Exists(shared), $"The shared build properties were not found at {shared}.");

        string text = File.ReadAllText(shared);

        Assert.False(
            text.Contains("PredefinedCulturesOnly", StringComparison.OrdinalIgnoreCase),
            "PredefinedCulturesOnly must not live in Directory.Build.props. It is set for the " +
            "interface alone, because the interface is the only project WPF runs in. See ADR-53.");
    }

    /// <summary>
    /// Every runtime configuration the interface was built with, and never an empty set.
    /// </summary>
    /// <remarks>
    /// ⚠️ FINDING NOTHING IS A FAILURE HERE RATHER THAN A PASS. A guard that quietly
    /// checks zero files is the exact shape of a guard that has stopped guarding, and
    /// this one would take that shape the moment the output path changed. Every copy
    /// found has to hold, so a stale build left over from a different setting reddens
    /// too - which is the safe direction.
    /// </remarks>
    private static IEnumerable<(string Path, JsonElement Properties)> InterfaceRuntimeConfigurations()
    {
        string output = Path.Combine(ViewScan.RepositoryRoot(), "src", "Vpl.Gui", "bin");

        string[] found = Directory.Exists(output)
            ? Directory.GetFiles(output, "vpl-gui.runtimeconfig.json", SearchOption.AllDirectories)
            : [];

        Assert.True(
            found.Length > 0,
            $"No vpl-gui.runtimeconfig.json under {output}. This guard reads what the interface " +
            "actually starts with, so finding none means it is watching nothing - build the " +
            "interface, or fix the path this looks in.");

        foreach (string path in found.OrderBy(p => p, StringComparer.Ordinal))
        {
            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));

            // Spelled out in steps rather than one condition, because the assertion does
            // not tell the compiler that the out parameter was reached on the way.
            JsonElement properties = default;
            bool reached = document.RootElement.TryGetProperty("runtimeOptions", out JsonElement options)
                && options.TryGetProperty("configProperties", out properties);

            Assert.True(
                reached,
                $"{path} carries no configProperties, so neither culture setting reached the runtime.");

            yield return (path, properties);
        }
    }
}
