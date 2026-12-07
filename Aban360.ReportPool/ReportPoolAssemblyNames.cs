using System.Text.RegularExpressions;

namespace Aban360.ReportPool;

public static partial class ReportPoolAssemblyNames
{
    // Persisted report jobs can contain the old assembly names in parameters and generic type arguments.
    public static string MapLegacyTypeName(string typeName) =>
        LegacyAssemblyName().Replace(typeName, ", Aban360.ReportPool");

    [GeneratedRegex(@",\s*Aban360\.ReportPool\.(?:Application|Domain|Infrastructure|Persistence|GatewayAdhoc)(?=\s*(?:[,\]]|$))")]
    private static partial Regex LegacyAssemblyName();
}
