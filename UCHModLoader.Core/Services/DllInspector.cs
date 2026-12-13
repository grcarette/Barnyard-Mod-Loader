using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace UCHModLoader.Core.Services;

/// <param name="CompUch">The plugin class also carries CompUCH's [CompUchMod]: a CompUCH
/// framework mod, which loads only in the CompUCH client (never in a regular install).</param>
public sealed record PluginInfo(string Guid, string Name, string Version, bool CompUch = false);

/// <summary>
/// Reads the [BepInPlugin(guid, name, version)] attribute from a DLL
/// without loading or executing it, and whether the same class carries
/// CompUCH's [CompUchMod] (CompUCH.Framework.CompUchModAttribute).
/// </summary>
public static class DllInspector
{
    public static PluginInfo? Inspect(Stream dllStream)
    {
        try
        {
            using var pe = new PEReader(dllStream, PEStreamOptions.PrefetchEntireImage);
            if (!pe.HasMetadata) return null;
            var md = pe.GetMetadataReader();

            foreach (var typeHandle in md.TypeDefinitions)
            {
                var type = md.GetTypeDefinition(typeHandle);
                PluginInfo? found = null;
                var compUch = false;
                foreach (var caHandle in type.GetCustomAttributes())
                {
                    var ca = md.GetCustomAttribute(caHandle);
                    var (ns, typeName) = AttributeType(md, ca);
                    if (ns == "CompUCH.Framework" && typeName == "CompUchModAttribute")
                    {
                        compUch = true;
                        continue;
                    }
                    if (found is not null || typeName is not ("BepInPlugin" or "BepInPluginAttribute"))
                        continue;

                    var blob = md.GetBlobReader(ca.Value);
                    if (blob.ReadUInt16() != 0x0001) continue;
                    var guid = blob.ReadSerializedString() ?? "";
                    var name = blob.ReadSerializedString() ?? "";
                    var version = blob.ReadSerializedString() ?? "";
                    if (guid.Length > 0 && version.Length > 0)
                        found = new PluginInfo(guid, name, version);
                }
                if (found is not null) return found with { CompUch = compUch };
            }
        }
        catch
        {
            // Not a valid .NET assembly — caller treats null as rejection.
        }
        return null;
    }

    /// <summary>The attribute's type, as (namespace, name); empty strings when unreadable.</summary>
    private static (string Namespace, string Name) AttributeType(MetadataReader md, CustomAttribute ca)
    {
        if (ca.Constructor.Kind == HandleKind.MemberReference)
        {
            var memberRef = md.GetMemberReference((MemberReferenceHandle)ca.Constructor);
            if (memberRef.Parent.Kind != HandleKind.TypeReference) return ("", "");
            var typeRef = md.GetTypeReference((TypeReferenceHandle)memberRef.Parent);
            return (md.GetString(typeRef.Namespace), md.GetString(typeRef.Name));
        }
        if (ca.Constructor.Kind == HandleKind.MethodDefinition)
        {
            var methodDef = md.GetMethodDefinition((MethodDefinitionHandle)ca.Constructor);
            var typeDef = md.GetTypeDefinition(methodDef.GetDeclaringType());
            return (md.GetString(typeDef.Namespace), md.GetString(typeDef.Name));
        }
        return ("", "");
    }
}