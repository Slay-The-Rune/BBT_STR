using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text.RegularExpressions;

if (args.Length is < 3 or > 4)
{
    Console.Error.WriteLine("Usage: CheckSts2Reference <sts2.dll> <release_info.json> <mod_manifest.json> [expected version]");
    return 1;
}

try
{
    using var release = JsonDocument.Parse(File.ReadAllText(args[1]));
    using var manifest = JsonDocument.Parse(File.ReadAllText(args[2]));
    var version = ParseVersion(release.RootElement, "version");
    var minimum = ParseVersion(manifest.RootElement, "min_game_version");
    if (version < minimum)
        throw new InvalidDataException($"Game version {version} is below the mod minimum {minimum}.");
    if (args.Length == 4 && args[3].Length > 0 && version != Version.Parse(args[3].TrimStart('v', 'V')))
        throw new InvalidDataException($"Expected game version {args[3]}, found {version}.");

    var commit = release.RootElement.GetProperty("commit").GetString()
        ?? throw new InvalidDataException("release_info.json has no commit.");
    if (!Regex.IsMatch(commit, @"\A[0-9a-fA-F]{7,40}\z"))
        throw new InvalidDataException($"Invalid release commit in {args[1]}.");

    using var assembly = new PEReader(File.OpenRead(args[0]));
    var assemblyCommit = ReadCommit(assembly.GetMetadataReader());
    if (assemblyCommit == null || (!assemblyCommit.StartsWith(commit, StringComparison.OrdinalIgnoreCase)
        && !commit.StartsWith(assemblyCommit, StringComparison.OrdinalIgnoreCase)))
        throw new InvalidDataException($"The commit in {args[0]} does not match {args[1]}.");

    Console.WriteLine($"Slay the Spire 2 reference: v{version} ({commit})");
    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"Unable to validate the Slay the Spire 2 reference. {exception.Message}");
    return 1;
}

static Version ParseVersion(JsonElement input, string property) =>
    Version.Parse(input.GetProperty(property).GetString()!.TrimStart('v', 'V'));

static string? ReadCommit(MetadataReader metadata)
{
    foreach (var handle in metadata.GetAssemblyDefinition().GetCustomAttributes())
    {
        var attribute = metadata.GetCustomAttribute(handle);
        if (attribute.Constructor.Kind != HandleKind.MemberReference)
            continue;
        var constructor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
        if (constructor.Parent.Kind != HandleKind.TypeReference)
            continue;
        var type = metadata.GetTypeReference((TypeReferenceHandle)constructor.Parent);
        if (!metadata.StringComparer.Equals(type.Namespace, "System.Reflection")
            || !metadata.StringComparer.Equals(type.Name, "AssemblyInformationalVersionAttribute"))
            continue;

        var reader = metadata.GetBlobReader(attribute.Value);
        if (reader.ReadUInt16() != 1)
            return null;
        var value = reader.ReadSerializedString() ?? "";
        var commit = Regex.Match(value, @"(?:\+|\.)([0-9a-fA-F]{7,40})\z");
        return commit.Success ? commit.Groups[1].Value : null;
    }
    return null;
}
