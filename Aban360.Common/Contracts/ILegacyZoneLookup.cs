using Aban360.Common.BaseEntities;

namespace Aban360.Common.Contracts;

public interface ILegacyZoneLookup
{
    Task<IEnumerable<NumericDictionary>> Get();
}
