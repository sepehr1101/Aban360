using Aban360.Common.Db.Dapper;
using Aban360.MeterPool.Domain.Features.Reading.Dtos.Queries;
using Aban360.MeterPool.Persistence.Features.Reading.Queries.Contracts;
using Dapper;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Configuration;

namespace Aban360.MeterPool.Persistence.Features.Reading.Queries.Implementations
{
    internal sealed class BoundQueryService : AbstractBaseConnection, IBoundQueryService
    {
        public BoundQueryService(IConfiguration configuration)
                : base(configuration)
        {
        }

        public async Task<IEnumerable<BoundGetDto>> Get()
        {
            string query = GetQuery();
            IEnumerable<BoundGetDto> result = await _sqlReportConnection.QueryAsync<BoundGetDto>(query);
            return result;
        }
        public async Task<IEnumerable<BoundGetDto>> Get(Guid id)
        {
            string query = GetByIdQuery();
            IEnumerable<BoundGetDto> result = await _sqlReportConnection.QueryAsync<BoundGetDto>(query, new { id });
            return result;
        }
        public async Task<IEnumerable<BoundGetDto>> Get(BoundByConditionGetDto inputDto)
        {
            string query = GetByPeriodTypeIdQuery();
            IEnumerable<BoundGetDto> result = await _sqlReportConnection.QueryAsync<BoundGetDto>(query, inputDto);
            return result;
        }
        public async Task<IEnumerable<MeterReadingToBeGeneratedDataOutputDto>> GetCartable(int zoneId)
        {
            string query = GetCartableByZoneIdQuery();
            IEnumerable<MeterReadingToBeGeneratedDataOutputDto> result = await _sqlReportConnection.QueryAsync<MeterReadingToBeGeneratedDataOutputDto>(query, new{ zoneId });
            return result;
        }

        private string GetQuery()
        {
            return $@"Select 
                    	Id,
                    	ReadingBoundId ,
                    	ReadingBoundTitle ,
                    	ZoneId ,
                    	ZoneTitle ,
                    	FromReadingNumber ,
                    	ToReadingNumber ,
                    	IsValidated ,
                    	BlockCount ,
                    	CustomerCount ,
                    	Year ,
                    	ReadingPeriodTypeId ,
                    	ReadingPeriodId ,
                    	InsertBy ,
                    	InsertDateTime 
                    From [Atlas].Reading.Bound
                    Where RemoveBy IS NULL ";
        }
        private string GetByIdQuery()
        {
            return $@"Select 
                    	Id,
                    	ReadingBoundId ,
                    	ReadingBoundTitle ,
                    	ZoneId ,
                    	ZoneTitle ,
                    	FromReadingNumber ,
                    	ToReadingNumber ,
                    	IsValidated ,
                    	BlockCount ,
                    	CustomerCount ,
                    	Year ,
                    	ReadingPeriodTypeId ,
                    	ReadingPeriodId ,
                    	InsertBy ,
                    	InsertDateTime 
                    From [Atlas].Reading.Bound
                    Where 
                    	RemoveBy IS NULL AND
                    	Id = @Id";
        }
        private string GetByPeriodTypeIdQuery()
        {
            return $@"Select 
                    	Id,
                    	ReadingBoundId ,
                    	ReadingBoundTitle ,
                    	ZoneId ,
                    	ZoneTitle ,
                    	FromReadingNumber ,
                    	ToReadingNumber ,
                    	IsValidated ,
                    	BlockCount ,
                    	CustomerCount ,
                    	Year ,
                    	ReadingPeriodTypeId ,
                    	ReadingPeriodId ,
                    	InsertBy ,
                    	InsertDateTime 
                    From [Atlas].Reading.Bound
                    Where 
                        ZoneId = @zoneId AND
                    	ReadingPeriodTypeId = @readingPeriodTypeId AND
	                    ReadingPeriodId = @readingPeriodId AND
                        Year = @year AND
	                    RemoveBy IS NULL";
        }
        private string GetCartableByZoneIdQuery()
        {
            return $@"SELECT
                        bn.Id AS BoundId,
                        bn.ReadingBoundId,
                        bn.ReadingBoundTitle,
                        bn.FromReadingNumber,
                        bn.ToReadingNumber,
                        bn.ReadingPeriodTypeId,
                    	bn.ReadingPeriodId,
                        COUNT(1) AS BlockCount,
                        COUNT(CASE WHEN t.FlowStepId = 4 THEN 1 END) AS FinishedCount,
                        COUNT(CASE WHEN t.FlowStepId NOT IN (4,5,10) THEN 1 END) AS NotFinishedCount,
                    	IIF(COUNT(CASE WHEN t.FlowStepId NOT IN (4,5,10) THEN 1 END) > 0 ,0 ,1  ) IsFinished
                    FROM Atlas.reading.Bound bn
                    JOIN Atlas.reading.Block bl
                        ON bn.Id = bl.BoundId
                    JOIN Atlas.reading.Tracking t
                        ON bl.Id = t.BlockId AND t.Seen = 0
                    WHERE 
                        bn.ZoneId = @ZoneId AND
						bn.RemoveBy IS NULL AND
						bl.RemoveBy Is NULL
                    GROUP BY
                        bn.Id,
                        bn.ReadingBoundId,
                        bn.ReadingBoundTitle,
                        bn.FromReadingNumber,
                        bn.ToReadingNumber,
                        bn.ReadingPeriodTypeId,
                    	bn.ReadingPeriodId
                    ORDER BY bn.ReadingBoundId";
        }
    }
}
