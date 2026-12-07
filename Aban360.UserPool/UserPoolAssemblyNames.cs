using System.Text.RegularExpressions;

namespace Aban360.UserPool;

public static partial class UserPoolAssemblyNames
{
    // Queued Hangfire jobs can still contain the original assembly name, including in generic arguments.
    public static string MapLegacyTypeName(string typeName) =>
        LegacyAssemblyName().Replace(typeName, ", Aban360.UserPool");

    [GeneratedRegex(@",\s*Aban360\.UserPool\.(?:Application|Domain|Persistence)(?=\s*(?:[,\]]|$))")]
    private static partial Regex LegacyAssemblyName();
}
