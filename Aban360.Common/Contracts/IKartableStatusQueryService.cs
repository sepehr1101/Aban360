using Aban360.Common.BaseEntities;

namespace Aban360.Common.Contracts;

public interface IKartableStatusQueryService
{
    Task<IEnumerable<SelectionDto>> GetIsKartable();
}
