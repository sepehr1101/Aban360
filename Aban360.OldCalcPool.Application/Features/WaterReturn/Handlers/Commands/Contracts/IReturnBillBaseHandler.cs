using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.OldCalcPool.Domain.Constants;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Commands;
using Aban360.OldCalcPool.Domain.Features.Processing.Dto.Queries.Output;
using Aban360.OldCalcPool.Domain.Features.WaterReturn.Dto.Queries;
using Aban360.OldCalcPools.Domain.Features.WaterReturn.Dto.Commands;
using System.Data;

namespace Aban360.OldCalcPool.Application.Features.WaterReturn.Handlers.Commands.Contracts
{
    public interface IReturnBillBaseHandler
    {
        Task<FlatReportOutput<ReturnBillHeaderOutputDto, ReturnBillOutputDto>> GetReturn(AutoBackCreateDto bedBes, AutoBackCreateDto newCalculation, AutoBackCreateDto different, CustomerInfoOutputDto customerInfo, int billCount, bool isConfirm, bool isPartial, IAppUser appUser, string fromDateJalali, string toDateJalali);
        AutoBackCreateDto GetFullNewCalculation(BedBesCreateDto bedBes, int returnCauseId, int bedbesCount, int jalaseNumber, string? description);
        AutoBackCreateDto GetNewCalculation(AbBahaCalculationDetails tariffInfo, BedBesCreateDto bedBes, int returnCauseId, int bedbesCount, float? consumptionHadar, long? abHadarAmount, int jalaseNumber, string? description);
        AutoBackCreateDto GetDifferent(BedBesCreateDto bedBes, AutoBackCreateDto repair, int jalaseNumber, string? description);
        Task<IEnumerable<BedBesCreateDto>> GetBedBesList(CustomerInfoOutputDto customerInfo, string fromDateJalali, string toDateJalali, bool allowRepeatedReturn = false);
        BedBesCreateDto GetBedbes(IEnumerable<BedBesCreateDto> input, CustomerInfoOutputDto customerInfo);
        AutoBackCreateDto GetBedBes(BedBesCreateDto bedBes, int bedBesCount, int jalaseNumber, int returnCauseId, string? description);
        Task<int> GetMinutesNumber(IDbConnection connection, IDbTransaction transaction, CancellationToken cancellationToken = default);
        Task FullValidate(ReturnBillFullInputDto input, CancellationToken cancellationToken);
        Task PartialValidate(ReturnBillPartialInputDto input, CancellationToken cancellationToken);
        void AmountValidate(decimal repairSumItems, decimal previousSumItems);
        Task<CustomerInfoOutputDto> RealDateValidate(IAppUser appUser, string billId, string fromDateJalali, string toDateJalali, bool allowRepeatedReturn = false);
        Task<float> GetConsumptionAverage(string fromDateJalali, string toDateJalali, ReturnedBillCalculationTypeEnum calculationType, float? userInput, CustomerInfoOutputDto customerInfo, int returnCauseId);
        Task ReturnCauseValidate(bool isPartial, int returnCauseId);
        bool IsDomestic(int customerNumber);
    }
}
