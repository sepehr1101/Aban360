using System.Reflection;

internal static class ProductionAssembly
{
    internal static Assembly Load(string name) => Assembly.Load(name switch
    {
        "Aban360.BlobPool.Application" or "Aban360.BlobPool.GatewayAddHoc" => "Aban360.BlobPool",
        "Aban360.CalculationPool.Application" or "Aban360.CalculationPool.Domain" or "Aban360.CalculationPool.GatewayAdhoc" or "Aban360.CalculationPool.Infrastructure" or "Aban360.CalculationPool.Persistence" => "Aban360.CalculationPool",
        "Aban360.ClaimPool.Application" or "Aban360.ClaimPool.Domain" or "Aban360.ClaimPool.GatewayAdhoc" or "Aban360.ClaimPool.Persistence" => "Aban360.ClaimPool",
        "Aban360.CommunicationPool.Application" => "Aban360.CommunicationPool",
        "Aban360.InstallationPool.Application" => "Aban360.InstallationPool",
        "Aban360.LocationPool.Application" or "Aban360.LocationPool.GatewayAdhoc" => "Aban360.LocationPool",
        "Aban360.MeterPool.Application" => "Aban360.MeterPool",
        "Aban360.OldCalcPool.Application" or "Aban360.OldCalcPool.Domain" or "Aban360.OldCalcPool.Persistence" => "Aban360.OldCalcPool",
        "Aban360.PaymentPool.Application" => "Aban360.PaymentPool",
        "Aban360.ReportPool.Application" => "Aban360.ReportPool",
        "Aban360.SystemPool.Application" => "Aban360.SystemPool",
        "Aban360.TaxPool.Application" => "Aban360.TaxPool",
        "Aban360.UserPool.Application" or "Aban360.UserPool.Domain" or "Aban360.UserPool.Persistence" => "Aban360.UserPool",
        "Aban360.WorkflowPool.Application" => "Aban360.WorkflowPool",
        _ => name,
    });
}
