using System.ComponentModel.DataAnnotations;

namespace Aban360.Common.BaseEntities
{
    public record TankerSaleKey
    {
        public int ZoneId { get; set; }
        public int CustomerNumber { get; set; }

        [Range(1, int.MaxValue)]
        public int Barge { get; set; }
    }
}
