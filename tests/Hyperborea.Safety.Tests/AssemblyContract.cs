using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// Read metadata only: never load the plugin, instantiate it, or install hooks.
internal static class AssemblyContract
{
    public static (string HookDelegate, string ReturnType, int ParameterCount) ReadFlightHook(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var memory = reader.TypeDefinitions.Select(reader.GetTypeDefinition)
            .Single(x => reader.GetString(x.Namespace) == "Hyperborea" && reader.GetString(x.Name) == "Memory");
        var field = memory.GetFields().Select(reader.GetFieldDefinition)
            .Single(x => reader.GetString(x.Name) == "IsFlightProhibitedHook");
        var fieldSignature = reader.GetBlobReader(field.Signature);
        fieldSignature.ReadSignatureHeader();
        if (fieldSignature.ReadByte() != 0x15 || fieldSignature.ReadByte() != 0x12)
            throw new InvalidDataException("Expected a generic hook class.");
        fieldSignature.ReadTypeHandle();
        if (fieldSignature.ReadCompressedInteger() != 1 || fieldSignature.ReadByte() != 0x12)
            throw new InvalidDataException("Expected a single delegate type argument.");
        var hookDelegate = GetTypeName(reader, fieldSignature.ReadTypeHandle());

        var method = memory.GetMethods().Select(reader.GetMethodDefinition)
            .Single(x => reader.GetString(x.Name) == "IsFlightProhibitedDetour");
        var methodSignature = reader.GetBlobReader(method.Signature);
        methodSignature.ReadSignatureHeader();
        var parameterCount = methodSignature.ReadCompressedInteger();
        if (methodSignature.ReadByte() != 0x11)
            throw new InvalidDataException("Flight detour must return the client enum, not a pointer.");
        return (hookDelegate, GetTypeName(reader, methodSignature.ReadTypeHandle()), parameterCount);
    }

    private static string GetTypeName(MetadataReader reader, EntityHandle handle)
    {
        if (handle.Kind != HandleKind.TypeReference) throw new InvalidDataException("Expected an external client type.");
        var type = reader.GetTypeReference((TypeReferenceHandle)handle);
        var name = reader.GetString(type.Name);
        return type.ResolutionScope.Kind == HandleKind.TypeReference
            ? GetTypeName(reader, type.ResolutionScope) + "+" + name
            : reader.GetString(type.Namespace) + "." + name;
    }
}
