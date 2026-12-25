using Aban360.ClaimPool.Domain.Features.Request.Dto.Commands;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Dapper;
using System.Data;
using Microsoft.Data.SqlClient;
using Aban360.Common.Extensions;
using Aban360.Common.Exceptions;
using Aban360.ClaimPool.Persistence.Constants.Literals;

namespace Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations
{
    public sealed class TrackingCommandService //: AbstractBaseConnection, ITrackingCommandService
    {
        private readonly IDbConnection _sqlConnection;
        private readonly IDbTransaction _transaction;
        public TrackingCommandService(
            IDbConnection sqlConnection,
            IDbTransaction transaction)
        {
            _sqlConnection = sqlConnection;
            _sqlConnection.NotNull(nameof(sqlConnection));

            _transaction = transaction;
            _transaction.NotNull(nameof(transaction));
        }

        public async Task<Guid> InsertDuplicate(TrackingInsertDuplicateDto inputDto)
        {
            string command = GetInsertDuplicateCommand();
            int recordEffected = await _sqlConnection.ExecuteAsync(command, inputDto, _transaction);
            if (recordEffected <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertTracking);
            }

            return inputDto.TrackId;
        }
        public async Task Insert(TrackingInsertDto inputDto)
        {
            string command = GetInsertCommand();
            int recordCount = await _sqlConnection.ExecuteAsync(command, inputDto, _transaction);
            if (recordCount <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertTracking);
            }
        }
        public async Task UpdateIsConsiderdLatest(int trackNumber, bool isConsiderd)
        {
            string command = GetUpdateIsConsiderdCommand();
            int recordCount = await _sqlConnection.ExecuteAsync(command, new { trackNumber, isConsiderd }, _transaction);
            if (recordCount <= 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertTracking);
            }
        }
        // Acquire the tracking lock before touching any financial rows. All request writers
        // use the same lock order, and a stale caller cannot overwrite a newer workflow step.
        public async Task EnsureLatestAsync(TrackingOutputDto expectedTracking)
        {
            const string sql = """
                WITH LatestTracking AS (
                    SELECT TOP (1) TrackID, Status, IsConsiderd
                    FROM AbAndFazelab.dbo.Tracking WITH (UPDLOCK, HOLDLOCK)
                    WHERE TrackNumber = @TrackNumber
                    ORDER BY DateAndTime DESC, TrackID DESC
                )
                SELECT TrackID FROM LatestTracking
                WHERE Status = @StatusId AND IsConsiderd = 0
                """;
            Guid? current = await _sqlConnection.QueryFirstOrDefaultAsync<Guid?>(sql, expectedTracking, _transaction);
            if (current != expectedTracking.TrackId)
                throw new InvalidTrackingException(Aban360.Common.Literals.ExceptionLiterals.InvalidStatusId);
        }

        public async Task MarkLatestForFinalizationAsync(TrackingOutputDto expectedTracking)
        {
            // Validate the latest row, not just the previously read row, within the write transaction.
            const string command = """
                WITH LatestTracking AS (
                    SELECT TOP (1) TrackID, Status, IsConsiderd
                    FROM AbAndFazelab.dbo.Tracking WITH (UPDLOCK, HOLDLOCK)
                    WHERE TrackNumber = @TrackNumber
                    ORDER BY DateAndTime DESC, TrackID DESC
                )
                UPDATE LatestTracking
                SET IsConsiderd = 1
                WHERE TrackID = @TrackId AND Status = @StatusId AND IsConsiderd = 0;
                """;
            int recordCount = await _sqlConnection.ExecuteAsync(command, expectedTracking, _transaction);
            if (recordCount != 1)
            {
                throw new InvalidTrackingException(Aban360.Common.Literals.ExceptionLiterals.InvalidStatusId);
            }
        }

        public async Task UpdateBillId(TrackingBillIdUpdateDto inputDto)
        {
            string command = GetUpdateBillIdOnLatestCommand();
            int recordCount = await _sqlConnection.ExecuteAsync(command, inputDto, _transaction);
            if (recordCount < 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidInsertBillId);
            }
        }
        public async Task SwapRequestType(TrackingRequestTypeUpdateDto inputDto)
        {
            string command = GetUpdateRequestTypeCommand();
            int recordCount = await _sqlConnection.ExecuteAsync(command, inputDto, _transaction);
            if (recordCount < 0)
            {
                throw new InvalidTrackingException(ExceptionLiterals.InvalidSwapRequestType);
            }
        }

        private string GetInsertCommand()
        {
            return $@"Insert Into AbAndFazelab.dbo.Tracking(
                    	TrackID,TrackNumber,ZoneID,
                    	DateAndTime,DateTimeJalali,BillID,
                    	ServiceGroup_FK,Status,IsConsiderd,
                    	InserrtedBy,Description,NotificationMobile,
                    	NeighbourBillId,RequestOrigin)
                    Values(
                        @TrackId ,@TrackNumber ,@ZoneId ,
                        @CurrentDateGregorian ,@CurrentDateJalali ,@BillId ,
                        @ServiceGroupId ,@StatusId , 0,
                        @InsertByUserId ,@Description ,@NotificationMobile ,
                        @NeighbourBillId ,@RequestOrigin)";
        }
        private string GetInsertDuplicateCommand()
        {
            return $@"Insert [AbAndFazelab].dbo.Tracking
					Select Top 1
						@TrackId TrackId,
						t.TrackNumber,
						t.ZoneId,
						@CurrentDateGregorian DateAndTime,
						@currentDateJalali DateTimeJalali,
						t.BillId,
						t.ServiceGroup_FK,
						@StatusId Status,
						@RequestOrigin,
						@IsConsiderd,
						@UserId InserrtedBy,
						@Description Description,
						t.Caller,
						t.NotificationMobile,
						t.NeighbourBillId,
						t.AbBahaServiceId,
						AbBahaServiceTitle,
						t.C17,
						t.C18,
						@IsSuccess C19,
						t.C20,
						t.C21,
						t.C22,
						t.C23,
						t.C24
					From AbAndFazelab.dbo.Tracking t
					Where t.TrackNumber=@trackNumber
					Order By t.DateAndTime DESC, t.TrackID DESC";
        }
        private string GetUpdateIsConsiderdCommand()//todo : use DateAndTime insteadof DateTimeJalali
        {
            return $@"WITH FirstRecord AS (
                        SELECT TOP 1 IsConsiderd
                        FROM[AbAndFazelab].dbo.Tracking
                        WHERE TrackNumber = @trackNumber
                        ORDER BY DateAndTime DESC
                    )
                    UPDATE FirstRecord
                    SET IsConsiderd = @isConsiderd";
        }
        private string GetUpdateBillIdOnLatestCommand()
        {
            return @"Update AbAndFazelab.dbo.Tracking 
                    Set BillID=@billId
                    Where TrackNumber=@trackNumber AND IsConsiderd=0";
        }
        private string GetUpdateRequestTypeCommand()
        {
            return @"Update AbAndFazelab.dbo.Tracking
                    Set ServiceGroup_FK=@ServiceGroupId , Description=ISNULL(Description,'')+@Description
                    Where TrackNumber=@TrackNumber";
        }
    }
}
