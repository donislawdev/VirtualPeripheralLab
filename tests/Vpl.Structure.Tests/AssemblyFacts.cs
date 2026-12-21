using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Vpl.Structure.Tests;

/// <summary>
/// What one built assembly says about itself in its metadata - read from the file, never loaded.
/// </summary>
/// <remarks>
/// 🔴 READ, NOT LOADED, AND THAT IS WHAT LETS THIS SEE A LIBRARY OF SOMEBODY ELSE'S.
/// <see cref="ProjectGraph.Built"/> loads our own assemblies into the test process, which works
/// because they build against this runtime. A library of somebody else's may target another
/// framework and may need dependencies the test host does not carry, and loading it would run
/// its static constructors besides. The metadata tables answer every question asked here
/// without any of that.
///
/// WHAT IT READS, and each is what the compiler recorded rather than what the source says:
///
///   - the assemblies referenced,
///   - every type referenced from another assembly, named Namespace.Outer+Inner,
///   - every member referenced on such a type, named Type::Member, with the parameter types
///     of a method, so that two overloads of one name are two different entries,
///   - every native function declared (a DllImport or a LibraryImport), named module!entry,
///     the module in lower case and with its .dll, because Windows treats both spellings alike,
///   - whether the assembly defines a COM class of its own, which is created without any of
///     the above.
///
/// ⚠️ WHAT IT DOES NOT READ: what a method body does with a string. A library loaded by a name
/// assembled at run time, a type found by reflection from a string, a COM object created from
/// a class identifier held in a string - none of them leaves a reference behind. The registers
/// beside this name the calls that would do it, so the doors are visible even where what walks
/// through them is not.
/// </remarks>
internal sealed record AssemblyFacts(
    string Path,
    string Name,
    IReadOnlyList<string> AssemblyReferences,
    IReadOnlyList<string> TypeReferences,
    IReadOnlyList<string> MemberReferences,
    IReadOnlyList<string> NativeImports)
{
    /// <summary>The types this assembly defines with the import flag - a COM class or interface.</summary>
    public IReadOnlyList<string> ComImports { get; init; } = [];

    /// <summary>Reads the metadata of the file at <paramref name="path"/>.</summary>
    public static AssemblyFacts Read(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        MetadataReader reader = pe.GetMetadataReader();
        var names = new TypeNames(reader);

        return new AssemblyFacts(
            path,
            reader.GetString(reader.GetAssemblyDefinition().Name),
            [.. reader.AssemblyReferences.Select(handle => reader.GetString(reader.GetAssemblyReference(handle).Name))],
            [.. reader.TypeReferences.Select(names.OfReference).Distinct(StringComparer.Ordinal)],
            [.. reader.MemberReferences.Select(handle => MemberName(reader, names, handle)).OfType<string>().Distinct(StringComparer.Ordinal)],
            [.. NativeImportsOf(reader).Distinct(StringComparer.Ordinal)])
        {
            ComImports = [.. reader.TypeDefinitions
                .Select(reader.GetTypeDefinition)
                .Where(type => (type.Attributes & TypeAttributes.Import) != 0)
                .Select(type => reader.GetString(type.Namespace) + "." + reader.GetString(type.Name))],
        };
    }

    /// <summary>A module name the way Windows resolves it: lower case, with its extension.</summary>
    public static string NormaliseModule(string module)
    {
        string lower = module.ToLowerInvariant();
        return lower.EndsWith(".dll", StringComparison.Ordinal) ? lower : lower + ".dll";
    }

    /// <summary>Type::Member, with the parameter types of a method. Null for a parent this does not name.</summary>
    private static string? MemberName(MetadataReader reader, TypeNames names, MemberReferenceHandle handle)
    {
        MemberReference member = reader.GetMemberReference(handle);
        string? owner = member.Parent.Kind switch
        {
            HandleKind.TypeReference => names.OfReference((TypeReferenceHandle)member.Parent),
            HandleKind.TypeSpecification => reader.GetTypeSpecification((TypeSpecificationHandle)member.Parent).DecodeSignature(names, null),
            _ => null,
        };

        if (owner is null)
        {
            return null;
        }

        string name = reader.GetString(member.Name);
        if (member.GetKind() == MemberReferenceKind.Field)
        {
            return $"{owner}::{name}";
        }

        MethodSignature<string> signature = member.DecodeMethodSignature(names, null);
        return $"{owner}::{name}({string.Join(",", signature.ParameterTypes)})";
    }

    private static IEnumerable<string> NativeImportsOf(MetadataReader reader)
    {
        foreach (MethodDefinitionHandle handle in reader.MethodDefinitions)
        {
            MethodDefinition method = reader.GetMethodDefinition(handle);
            MethodImport import = method.GetImport();
            if (import.Module.IsNil)
            {
                continue;
            }

            string module = NormaliseModule(reader.GetString(reader.GetModuleReference(import.Module).Name));
            string entry = import.Name.IsNil ? reader.GetString(method.Name) : reader.GetString(import.Name);
            yield return $"{module}!{entry}";
        }
    }

    /// <summary>
    /// Names a type in a signature the way the registers spell it: Namespace.Outer+Inner, a
    /// generic one with its arguments in angle brackets, an array with brackets after it.
    /// </summary>
    private sealed class TypeNames(MetadataReader reader) : ISignatureTypeProvider<string, object?>
    {
        public string OfReference(TypeReferenceHandle handle)
        {
            TypeReference type = reader.GetTypeReference(handle);
            string name = reader.GetString(type.Name);

            return type.ResolutionScope.Kind == HandleKind.TypeReference
                ? OfReference((TypeReferenceHandle)type.ResolutionScope) + "+" + name
                : Qualified(reader.GetString(type.Namespace), name);
        }

        public string GetTypeFromReference(MetadataReader metadata, TypeReferenceHandle handle, byte rawTypeKind) => OfReference(handle);

        public string GetTypeFromDefinition(MetadataReader metadata, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            string name = metadata.GetString(type.Name);
            TypeDefinitionHandle outer = type.GetDeclaringType();

            return outer.IsNil
                ? Qualified(metadata.GetString(type.Namespace), name)
                : GetTypeFromDefinition(metadata, outer, rawTypeKind) + "+" + name;
        }

        public string GetTypeFromSpecification(MetadataReader metadata, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            metadata.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Boolean => "System.Boolean",
            PrimitiveTypeCode.Byte => "System.Byte",
            PrimitiveTypeCode.SByte => "System.SByte",
            PrimitiveTypeCode.Char => "System.Char",
            PrimitiveTypeCode.Int16 => "System.Int16",
            PrimitiveTypeCode.UInt16 => "System.UInt16",
            PrimitiveTypeCode.Int32 => "System.Int32",
            PrimitiveTypeCode.UInt32 => "System.UInt32",
            PrimitiveTypeCode.Int64 => "System.Int64",
            PrimitiveTypeCode.UInt64 => "System.UInt64",
            PrimitiveTypeCode.Single => "System.Single",
            PrimitiveTypeCode.Double => "System.Double",
            PrimitiveTypeCode.IntPtr => "System.IntPtr",
            PrimitiveTypeCode.UIntPtr => "System.UIntPtr",
            PrimitiveTypeCode.Object => "System.Object",
            PrimitiveTypeCode.String => "System.String",
            PrimitiveTypeCode.TypedReference => "System.TypedReference",
            PrimitiveTypeCode.Void => "System.Void",
            _ => typeCode.ToString(),
        };

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType;

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) =>
            genericType + "<" + string.Join(",", typeArguments) + ">";

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index;

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index;

        public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";

        private static string Qualified(string space, string name) => space.Length == 0 ? name : space + "." + name;
    }
}
