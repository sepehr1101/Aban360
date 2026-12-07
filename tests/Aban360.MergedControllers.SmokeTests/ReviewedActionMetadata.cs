using System.Reflection;
using Microsoft.AspNetCore.Mvc;

internal static class ReviewedActionMetadata
{
    internal static IEnumerable<CustomAttributeData> ExpectedFor(MethodInfo baseline, Type controller)
    {
        // The API cleanup removed GET from these body-bound actions in commit 354e64d0f.
        bool postOnly = (controller.FullName, baseline.Name) switch
        {
            ("Aban360.Api.Controllers.V1.CalculationPool.Sale.TankerWaterDistanceTariffController", "GetAllFromTankerWaterDistanceTariffGet") => true,
            ("Aban360.Api.Controllers.V1.CalculationPool.MeterReading.Queries.MeterReadingExcludedController", "GetExcluded" or "GetStiExcluded") => true,
            ("Aban360.Api.Controllers.V1.CalculationPool.MeterReading.Queries.MeterReadingUpdatedController", "GetUpdated") => true,
            ("Aban360.Api.Controllers.V1.CalculationPool.Sale.Queries.TankerGetController", "GetRaw" or "GetExcel") => true,
            ("Aban360.Api.Controllers.V1.TaxPool.MaaherTSP.TaxController", "GetExcel") => true,
            ("Aban360.Api.Controllers.V1.OldCalcPool.WaterReturn.Queries.WaterReturnGetController", "Get") => true,
            ("Aban360.Api.Controllers.V1.OldCalcPool.WaterReturn.Queries.WaterReturnGetByBillIdController", "GetByBillId") => true,
            ("Aban360.Api.Controllers.V1.OldCalcPool.WaterReturn.Queries.WaterReturnedController", "RemoveReturned") => true,
            ("Aban360.Api.Controllers.V1.OldCalcPool.WaterReturn.Queries.BillToReturnedGetController", "BillsToReturnedGet") => true,
            ("Aban360.BrdigeApi.Controllers.V1.CalculationPool.BillToReturnedGetController", "BillsToReturnedGet") => true,
            ("Aban360.Api.Controllers.V1.ClaimPool.Land.UsageController", "GetRaw" or "GetExcel") => true,
            ("Aban360.Api.Controllers.V1.ClaimPool.AssessmentController", "GetExcel") => true,
            ("Aban360.Api.Controllers.V1.CalculationPool.MeterReading.Queries.MeterReadingUploadedToRegisteredController", "GetRaw" or "GetExcel") => true,
            _ => false,
        };

        return baseline.GetCustomAttributesData().Where(attribute => !postOnly || attribute.AttributeType != typeof(HttpGetAttribute));
    }
}
