using System.Text.RegularExpressions;

namespace Aban360.CalculationPool;

public static partial class CalculationPoolAssemblyNames
{
    // Hangfire can persist the old assembly name for jobs and their parameter types.
    public static string MapLegacyTypeName(string typeName) =>
        LegacyAssemblyName().Replace(typeName, ", Aban360.CalculationPool");

    [GeneratedRegex(@",\s*Aban360\.CalculationPool\.(?:Application|Domain|Infrastructure|Persistence|GatewayAdhoc)(?=\s*(?:[,\]]|$))")]
    private static partial Regex LegacyAssemblyName();
}
