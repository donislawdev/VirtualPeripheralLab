using System.Buffers.Text;
using System.Text;
using CsCheck;
using Vpl.Gui;
using Xunit;

namespace Vpl.Fuzz.Tests;

/// <summary>The form one window hands to the next one, which starts with more rights than the first.</summary>
[Trait(Fuzzing.Trait, Fuzzing.Property)]
public sealed class FormHandoverFuzzTests
{
    private const string Written = """{"v":1,"scenario":"C:\\a.yaml","application":"C:\\b.exe","mountFolder":"","left":["mountFolder"]}""";

    [Fact]
    public void AFormArrivesAsItWasSentOrIsRefusedWhole() =>
        Inputs.WholeText(30).Array[3].Holds(
            3_000,
            fields =>
            {
                var sent = new FormHandover(fields[0], fields[1], fields[2], []);
                (FormHandover? carried, bool refused) = Arrives(sent.Encode());

                Assert.Equal(fields.Any(field => field.Any(char.IsControl)), refused);
                Assert.True(refused || (sent.Scenario, sent.Application, sent.MountFolder) == (carried!.Scenario, carried.Application, carried.MountFolder));
            },
            fields => string.Join(' ', fields.Select(Inputs.Show)));

    [Fact]
    public void ADamagedFormIsRefusedOrCarriesNothingButPaths() =>
        Inputs.Damaged([Written]).Holds(
            3_000,
            text =>
            {
                (FormHandover? carried, bool refused) = Arrives(Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text)));

                Assert.Equal(refused, carried is null);
                Assert.True(carried is null || !(carried.Scenario + carried.Application + carried.MountFolder).Any(char.IsControl));
            },
            Inputs.Show);

    private static (FormHandover? Carried, bool Refused) Arrives(string encoded) =>
        FormHandover.Read([FormHandover.ArgumentPrefix + encoded]);
}
