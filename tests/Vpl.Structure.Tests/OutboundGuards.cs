using Xunit;

namespace Vpl.Structure.Tests;

/// <summary>
/// The product never talks to the network: the promise in README ("Does it need the internet?
/// Never.") and docs/zasady/14-BEZPIECZENSTWO.md section 3, held against what the compiler built.
/// </summary>
/// <remarks>
/// 🔴 THAT SECTION ASKED FOR THIS GUARD IN SO MANY WORDS AND IT DID NOT EXIST UNTIL 2026-12-21.
/// "It has to be a guard, not a sentence in the README" - and for four months it was a sentence
/// in the README. Modelled on the owner's Better Windows Services, whose OutboundGuards reads
/// the metadata of every shipped assembly. The method transfers, the registers do not: this
/// product LISTENS, on loopback, for as long as a device lives (W7), so it cannot refuse
/// System.Net outright the way a product with no socket can.
///
/// WHAT IT READS: every assembly built from src/, and every library of somebody else's in the
/// build output of both programs - see <see cref="AssemblyFacts"/>. What is allowed and why is
/// in <see cref="OutboundRegisters"/>, so this file holds only how the lists are applied.
///
/// 🔴 WHAT IT FOUND THE DAY IT WAS WRITTEN, measured on the build of commit eaeae62. The iSCSI
/// library ships a client that connects out, and a listener whose two shortest start methods
/// bind to every address. Neither is used, and both are held below. Measured the same day with
/// one-off mutations of the adapter: Start(new IPEndPoint(IPAddress.Loopback, PortalPort).Port) -
/// bound to every address, with the loopback endpoint still in the text - passed every test of
/// LoopbackBindingTests, and two here went red.
///
/// ⚠️ WHAT IT DOES NOT PROVE, said before anybody leans on it, as section 3 requires. A test of
/// references is not a measurement of traffic. It does not see:
///
///   - a path to another machine handed to a file call (\\server\share). A path from outside is
///     the surface of docs/model-zagrozen.md section 5a and is held where paths are read. A literal
///     one in the product is held by OutboundSourceGuards,
///   - what the .NET runtime and WPF themselves do, which are Microsoft's and are not read here,
///   - a program the product starts, or WMI pointed at another machine, which goes through COM
///     rather than through any of this. Both are facts of the source, not of the metadata, and
///     OutboundSourceGuards holds them there. What the launcher starts is the application under
///     test, chosen by the person running it.
///
/// A run on the measurement machine watching the connections the process actually makes is the
/// full proof, and it does not exist yet. Until it does this guard is PARTIAL, and is described
/// as partial wherever it is described.
/// </remarks>
public sealed class OutboundGuards
{
    [Fact]
    public void OurAssembliesNameNoNetworkTypeAndCallNoNativeFunctionBeyondTheRegister()
    {
        var problems = OwnAssemblies().SelectMany(own => OwnProblems(own.Project, own.Facts)).ToList();

        Assert.True(
            problems.Count == 0,
            "A shipped assembly of ours reaches past what docs/zasady/14-BEZPIECZENSTWO.md section 3 allows. "
            + "Remove the use - or, if it is local and needed, add it to OutboundRegisters with its reason, "
            + "which is a change to the product's promise and the owner's to make:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void NoShippedLibraryReachesTheNetworkBeyondTheRegister()
    {
        var problems = Libraries().SelectMany(library => LibraryProblems(library.File, library.Facts)).ToList();

        Assert.True(
            problems.Count == 0,
            "A library that ships inside the programs imports a networking module or names a network type "
            + "nobody allowed. A version bump is the usual cause - read what changed in it before anything here:"
            + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void TheRegistersAllowNothingTheBuildStoppedUsing()
    {
        var own = OwnAssemblies().ToDictionary(item => item.Project, item => item.Facts, StringComparer.Ordinal);
        var libraries = Libraries().GroupBy(item => item.File, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().Facts, StringComparer.OrdinalIgnoreCase);

        var stale = Stale(OutboundRegisters.OwnNetworkTypes, project => own.GetValueOrDefault(project)?.TypeReferences)
            .Concat(Stale(OutboundRegisters.OwnNetworkMembers, project => own.GetValueOrDefault(project)?.MemberReferences))
            .Concat(Stale(OutboundRegisters.OwnNativeImports, project => own.GetValueOrDefault(project)?.NativeImports))
            .Concat(Stale(OutboundRegisters.LibraryNetworkTypes, file => libraries.GetValueOrDefault(file)?.TypeReferences))
            .ToList();

        Assert.True(
            stale.Count == 0,
            "These allowances name something the build no longer uses. Take them off, so the registers keep "
            + "saying what the product does today rather than what it once did:"
            + Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    [Fact]
    public void AnotherBuildKeptUnderneathIsNotReadAsPartOfThisOne()
    {
        string output = Directory.CreateTempSubdirectory("vpl-built-into-").FullName;

        try
        {
            foreach (string file in (string[])["vpl.dll", "Library.dll", "runtimes/win/Library.Native.dll", "win-x64/vpl.dll", "win-x64/Framework.dll", "win-x64/pl/Words.dll"])
            {
                string path = Path.Combine(output, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, []);
            }

            Assert.Equal(
                ["Library.dll", "Library.Native.dll", "vpl.dll"],
                BuiltInto(Path.Combine(output, "vpl.dll")).Select(path => Path.GetFileName(path)).Order(StringComparer.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    [Fact]
    public void AReleaseBuildIsNotTakenForTheOrdinaryOneHoweverNewItIs()
    {
        string output = Directory.CreateTempSubdirectory("vpl-built-into-").FullName;

        try
        {
            var written = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            string[] builds = [.. ((string[])["Debug/vpl.dll", "Release/vpl.dll", "Release/win-x64/vpl.dll"]).Select(file => Path.GetFullPath(file, output))];

            foreach (string build in builds)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(build)!);
                File.WriteAllBytes(build, []);
                File.SetLastWriteTimeUtc(build, written);
                written = written.AddHours(1);
            }

            Assert.Equal(builds[1], ProjectGraph.NewestOrdinary(builds));
            Assert.Equal(builds[2], ProjectGraph.NewestOrdinary(builds[2..]));
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    /// <summary>
    /// 🔴 THE CANARY. A reader that reads nothing finds nothing, in the same green as a clean build.
    /// </summary>
    /// <remarks>
    /// Named items rather than counts, because a count survives the reader going wrong in a way
    /// that keeps the number: these are things the code is KNOWN to hold, one of each kind the
    /// guard reads, so the reader is proved able to see each kind on every run.
    /// </remarks>
    [Fact]
    public void TheReaderSeesWhatTheBuildIsKnownToHold()
    {
        var own = OwnAssemblies().ToDictionary(item => item.Project, item => item.Facts, StringComparer.Ordinal);
        AssemblyFacts adapter = own["Vpl.Adapters.Iscsi"];
        AssemblyFacts library = Libraries().First(item => string.Equals(item.File, "ISCSI.dll", StringComparison.OrdinalIgnoreCase)).Facts;

        Assert.Contains("System.Net.IPEndPoint", adapter.TypeReferences);
        Assert.Contains("ISCSI.Server.ISCSIServer::AddTarget(ISCSI.Server.ISCSITarget)", adapter.MemberReferences);
        Assert.Contains("kernel32.dll!CreateFileW", adapter.NativeImports);
        Assert.Contains("tdh.dll!TdhGetEventInformation", own["Vpl.Adapters.Observation"].NativeImports);
        Assert.Contains("System.Net.Sockets.Socket", library.TypeReferences);
        Assert.Contains(library.MemberReferences, member => member.StartsWith("System.Net.Sockets.Socket::Connect(", StringComparison.Ordinal));
        Assert.Contains("kernel32.dll", library.NativeImports.Select(import => import.Split('!')[0]));
    }

    /// <summary>
    /// The other canary: every library the release register says ships was found and read, in
    /// the build output of every program it ships in.
    /// </summary>
    [Fact]
    public void EveryLibraryTheReleaseRegisterNamesWasRead()
    {
        ReleaseRegisterTests.Register register = ReleaseRegisterTests.Register.Read(ProjectGraph.RepositoryRoot());
        var read = Libraries().Select(library => (library.Program, library.File)).ToHashSet();

        var missing = register.Components
            .Where(component => component.Kind == "nuget")
            .SelectMany(component => component.In.Select(program => (Program: program, File: component.Notice)))
            .Where(expected => !read.Any(item => item.Program == expected.Program
                && string.Equals(item.File, expected.File, StringComparison.OrdinalIgnoreCase)))
            .Select(expected => $"  {expected.File} in the {expected.Program} program")
            .ToList();

        Assert.True(
            missing.Count == 0,
            "packaging/components.json names these as shipping and the outbound guard did not read them, so it "
            + "cannot say what they reach:" + Environment.NewLine + string.Join(Environment.NewLine, missing));
        Assert.True(OwnAssemblies().Count() >= 8, "The outbound guard read fewer of our own assemblies than src/ holds.");
    }

    /// <summary>
    /// The verdicts below are pure functions, and this hands each of them the shape it exists to
    /// catch. A register that stopped catching one would otherwise read exactly like a clean build.
    /// </summary>
    [Fact]
    public void TheVerdictsCatchEveryShapeTheyExistToCatch()
    {
        AssemblyFacts clean = Facts("Vpl.Adapters.Iscsi");
        Assert.Empty(OwnProblems("Vpl.Adapters.Iscsi", clean with
        {
            TypeReferences = ["System.Net.IPEndPoint", "ISCSI.Server.ISCSIServer"],
            MemberReferences = ["System.Net.IPAddress::Loopback", "System.Net.Sockets.Socket::Accept()"],
            NativeImports = ["kernel32.dll!CreateFileW"],
        }));

        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { TypeReferences = ["System.Net.Http.HttpClient"] }));
        Assert.Single(OwnProblems("Vpl.Core", clean with { TypeReferences = ["System.Net.IPAddress"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { MemberReferences = ["System.Net.IPAddress::Any"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { NativeImports = ["ws2_32.dll!connect"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Observation", clean with { NativeImports = ["advapi32.dll!RegConnectRegistryW"] }));
        Assert.Single(OwnProblems("Vpl.Core", clean with { MemberReferences = ["System.Runtime.InteropServices.NativeLibrary::Load(System.String)"] }));
        Assert.Single(OwnProblems("Vpl.Core", clean with { MemberReferences = ["System.Type::GetTypeFromProgID(System.String)"] }));
        Assert.Single(OwnProblems("Vpl.Core", clean with { ComImports = ["Vpl.Core.Hidden"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { TypeReferences = ["ISCSI.Client.ISCSIClient"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { MemberReferences = ["ISCSI.Server.ISCSIServer::Start(System.Int32)"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { MemberReferences = ["ISCSI.Server.ISCSIServer::Start()"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { MemberReferences = ["ISCSI.Server.ISCSIServer::Start(System.Net.IPEndPoint)"] }));
        Assert.Single(OwnProblems("Vpl.Adapters.Iscsi", clean with { MemberReferences = ["System.Net.Sockets.Socket::Connect(System.Net.EndPoint)"] }));

        AssemblyFacts library = Facts("Some.Library");
        Assert.Empty(LibraryProblems("ISCSI.dll", library with { TypeReferences = ["System.Net.Sockets.Socket"], NativeImports = ["kernel32.dll!CloseHandle"] }));
        Assert.Single(LibraryProblems("Some.Library.dll", library with { TypeReferences = ["System.Net.Sockets.Socket"] }));
        Assert.Single(LibraryProblems("ISCSI.dll", library with { TypeReferences = ["System.Net.Dns"] }));
        Assert.Single(LibraryProblems("Some.Library.dll", library with { NativeImports = ["WinHttp.dll!WinHttpOpen"] }));

        Assert.Equal(["  Vpl.Gui: user32.dll!Gone"], Stale(
            new Dictionary<string, string[]>(StringComparer.Ordinal) { ["Vpl.Gui"] = ["user32.dll!Gone", "user32.dll!Kept"] },
            _ => ["user32.dll!Kept"]));
    }

    /// <summary>Everything one of our assemblies reaches that the registers do not allow it.</summary>
    internal static IEnumerable<string> OwnProblems(string project, AssemblyFacts facts)
    {
        string[] types = OutboundRegisters.OwnNetworkTypes.GetValueOrDefault(project) ?? [];
        string[] members = OutboundRegisters.OwnNetworkMembers.GetValueOrDefault(project) ?? [];
        string[] natives = OutboundRegisters.OwnNativeImports.GetValueOrDefault(project) ?? [];

        foreach (string type in facts.TypeReferences.Where(OutboundRegisters.IsNetworkType).Except(types, StringComparer.Ordinal))
        {
            yield return $"  {project} names the network type {type}";
        }

        foreach (string member in facts.MemberReferences.Where(member => OutboundRegisters.IsNetworkType(member)).Except(members, StringComparer.Ordinal))
        {
            yield return $"  {project} uses the network member {member}";
        }

        foreach (string import in facts.NativeImports.Except(natives, StringComparer.OrdinalIgnoreCase))
        {
            yield return $"  {project} declares the native function {import}, which is not on its list";
        }

        foreach (string member in facts.MemberReferences.Where(member => OutboundRegisters.Doors.Any(door => member.StartsWith(door, StringComparison.Ordinal))))
        {
            yield return $"  {project} calls {member}, which reaches code no reference names";
        }

        foreach (string type in facts.ComImports)
        {
            yield return $"  {project} defines the COM type {type}, which Windows creates without any reference here";
        }

        foreach (string type in facts.TypeReferences.Where(type => type.StartsWith(OutboundRegisters.LibraryClientNamespace + ".", StringComparison.Ordinal)))
        {
            yield return $"  {project} names {type}, the iSCSI library's client, which connects out";
        }

        foreach (string member in facts.MemberReferences.Where(member =>
            member.StartsWith(OutboundRegisters.LibraryStartPrefix, StringComparison.Ordinal)))
        {
            yield return $"  {project} lets the iSCSI library listen with {member}, and then the library reads messages on its own";
        }
    }

    /// <summary>Everything a shipped library of somebody else's reaches that the registers do not allow.</summary>
    internal static IEnumerable<string> LibraryProblems(string file, AssemblyFacts facts)
    {
        string[] types = OutboundRegisters.LibraryNetworkTypes.GetValueOrDefault(file) ?? [];

        foreach (string type in facts.TypeReferences.Where(OutboundRegisters.IsNetworkType).Except(types, StringComparer.Ordinal))
        {
            yield return $"  {file} names the network type {type}";
        }

        foreach (string import in facts.NativeImports)
        {
            string module = import.Split('!')[0];
            if (OutboundRegisters.NetworkingModules.TryGetValue(AssemblyFacts.NormaliseModule(module), out string? what))
            {
                yield return $"  {file} imports {import} - {what}";
            }
        }
    }

    /// <summary>Every allowance in a register that the thing it names no longer uses.</summary>
    internal static IEnumerable<string> Stale(IReadOnlyDictionary<string, string[]> register, Func<string, IReadOnlyList<string>?> used)
    {
        foreach ((string owner, string[] allowed) in register)
        {
            IReadOnlyList<string>? present = used(owner);
            foreach (string entry in allowed.Where(entry => present is null || !present.Contains(entry, StringComparer.OrdinalIgnoreCase)))
            {
                yield return $"  {owner}: {entry}";
            }
        }
    }

    /// <summary>Every project under src/, read from its newest build.</summary>
    private static IEnumerable<(string Project, AssemblyFacts Facts)> OwnAssemblies() =>
        ProjectGraph.OnDisk()
            .Where(unit => unit.Location.StartsWith("src/", StringComparison.Ordinal))
            .Select(unit => (unit.Name, AssemblyFacts.Read(ProjectGraph.BuiltPath(unit.Name))));

    /// <summary>
    /// Every library of somebody else's in the build output of each program the release register
    /// names, with the program it was found beside. A runtime-specific copy under runtimes/ is
    /// read too: on Windows it is the copy that runs, and the one beside it only refuses to.
    /// </summary>
    private static IEnumerable<(string Program, string File, AssemblyFacts Facts)> Libraries()
    {
        ReleaseRegisterTests.Register register = ReleaseRegisterTests.Register.Read(ProjectGraph.RepositoryRoot());
        var ours = OwnAssemblies().Select(own => Path.GetFileName(own.Facts.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach ((string program, ReleaseRegisterTests.ReleaseProgram entry) in register.Programs)
        {
            foreach (string path in BuiltInto(ProjectGraph.BuiltPath(Path.GetFileNameWithoutExtension(entry.Project))))
            {
                string file = Path.GetFileName(path);
                if (!ours.Contains(file) && HasMetadata(path))
                {
                    yield return (program, file, AssemblyFacts.Read(path));
                }
            }
        }
    }

    /// <summary>The libraries one build put beside a program, without those of another build kept underneath it.</summary>
    /// <remarks>
    /// Building a release leaves its output in a folder named after the runtime, inside the output of
    /// the ordinary Release build, and that one carries all of .NET. Measured 2026-12-21: with both on
    /// disk this guard read the framework as our libraries and refused its network types. A
    /// folder that holds the same program again is another build.
    /// </remarks>
    private static IEnumerable<string> BuiltInto(string program)
    {
        string output = Path.GetDirectoryName(program)!;
        string[] otherBuilds =
        [
            .. Directory.GetFiles(output, Path.GetFileName(program), SearchOption.AllDirectories)
                .Select(path => Path.GetDirectoryName(path) + Path.DirectorySeparatorChar)
                .Where(folder => folder.Length > output.Length + 1),
        ];

        return Directory.GetFiles(output, "*.dll", SearchOption.AllDirectories)
            .Where(path => !otherBuilds.Any(folder => path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal);
    }

    private static bool HasMetadata(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using var pe = new System.Reflection.PortableExecutable.PEReader(stream);
        return pe.HasMetadata;
    }

    private static AssemblyFacts Facts(string name) => new(name + ".dll", name, [], [], [], []);
}
