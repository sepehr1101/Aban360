using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.Common.Db.Dapper;
using Dapper;
using Microsoft.Extensions.Configuration;

namespace Aban360.CalculationPool.Persistence.Features.Sale.Queries.Implementations;

internal sealed class NewSaleComparisonQueryService(IConfiguration configuration)
    : AbstractBaseConnection(configuration), INewSaleComparisonQueryService
{
    public async Task<IEnumerable<NewSaleArchivedItemDto>> Get(NewSaleComparisonInputDto input, CancellationToken cancellationToken)
    {
        string dbName = GetDbName(input.ZoneId);
        // Select archived original debit bills only; payments and subsequent corrections are not invoices.
        // Select the tracking number by its calculation date, then include all original debit items.
        string sql = $"""
            WITH Candidates AS (
                SELECT DISTINCT k.par_no
                FROM [{dbName}].dbo.karten75 k
                WHERE k.town = @ZoneId AND k.[type] IN (0, 1)
                    AND k.[date] BETWEEN @FromDate AND @ToDate
                    AND TRIM(k.par_no) NOT IN ('', '00000000000')
                    AND EXISTS (
                        SELECT 1 FROM [{dbName}].dbo.moshtrak m
                        WHERE m.town = @ZoneId AND m.par_no = k.par_no AND m.s0 > 0
                    )
            ),
            BillHeaders AS (
                SELECT k.par_no, MIN(k.radif) CustomerNumber,
                       CASE WHEN COUNT_BIG(*) = COUNT_BIG(k.radif) THEN COUNT(DISTINCT k.radif) ELSE 0 END CustomerCount,
                       CASE WHEN COUNT_BIG(*) = COUNT_BIG(k.[date]) THEN MIN(k.[date]) END FirstDate, MAX(k.[date]) LastDate
                FROM [{dbName}].dbo.karten75 k
                JOIN Candidates c ON c.par_no = k.par_no
                WHERE k.town = @ZoneId AND k.[type] IN (0, 1)
                GROUP BY k.par_no
            ),
            BillItems AS (
                SELECT k.par_no, k.noe_bed ItemId,
                       CASE WHEN COUNT_BIG(*) = COUNT_BIG(k.pard) AND COUNT_BIG(*) = COUNT_BIG(k.takhfif)
                            THEN SUM(CONVERT(bigint, k.pard) - CONVERT(bigint, k.takhfif))
                       END PreviousAmount
                FROM [{dbName}].dbo.karten75 k
                JOIN Candidates c ON c.par_no = k.par_no
                WHERE k.town = @ZoneId AND k.[type] IN (0, 1)
                GROUP BY k.par_no, k.noe_bed
            )
            SELECT TRIM(h.par_no) TrackNumber, h.CustomerNumber, h.CustomerCount,
                   h.FirstDate, h.LastDate, r.MoshtrakId, r.RequestCount, i.ItemId, i.PreviousAmount
            FROM BillHeaders h
            JOIN BillItems i ON i.par_no = h.par_no
            CROSS APPLY (
                SELECT MIN(m.Id) MoshtrakId, COUNT(*) RequestCount
                FROM [{dbName}].dbo.moshtrak m
                WHERE m.town = @ZoneId AND m.par_no = h.par_no
            ) r
            ORDER BY h.par_no, i.ItemId;
            """;
        await using Microsoft.Data.SqlClient.SqlConnection connection = _sqlReportConnection;
        return await connection.QueryAsync<NewSaleArchivedItemDto>(
            new CommandDefinition(sql, input, cancellationToken: cancellationToken));
    }
}
