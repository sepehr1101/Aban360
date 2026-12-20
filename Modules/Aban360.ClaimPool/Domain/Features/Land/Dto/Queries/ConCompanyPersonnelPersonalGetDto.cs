namespace Aban360.ClaimPool.Domain.Features.Land.Dto.Queries
{
        public record ConCompanyPersonnelPersonalGetDto
        {
            public int Index { get; set; }
            public Guid Id { get; set; }
            public string FullName { get; set; }
            public string MobileNumber { get; set; }
            public string? NationalCode { get; set; }

            public Guid? RemovedBy { get; set; }
            public DateTime? RemovedDateTime { get; set; }
        }
}
