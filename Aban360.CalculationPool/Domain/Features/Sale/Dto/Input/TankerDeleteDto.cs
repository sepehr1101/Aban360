using DNTPersianUtils.Core;
using Aban360.Common.BaseEntities;

namespace Aban360.CalculationPool.Domain.Features.Sale.Dto.Input
{
    public record TankerDeleteDto : TankerSaleKey
    {
        public string RegisterDateJalali { get; set; } = null!;
        public int UserCode { get; set; }
        public string CurrentDateJalali { get; set; } = DateTime.Now.ToShortPersianDateString();
        public TankerDeleteDto(TankerSaleKey key, string registerDateJalali, int userCode)
        {
            ZoneId = key.ZoneId;
            CustomerNumber = key.CustomerNumber;
            Barge = key.Barge;
            RegisterDateJalali = registerDateJalali;
            UserCode = userCode;
        }
        public TankerDeleteDto()
        {
        }
    }
}
