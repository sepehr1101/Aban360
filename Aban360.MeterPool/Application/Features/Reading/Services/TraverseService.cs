using Aban360.ClaimPool.Persistence.Features.Land.Queries.Contracts;
using Aban360.Common.ApplicationUser;
using Aban360.Common.BaseEntities;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.MeterPool.Domain.Features.Reading.Dtos;
using Dapper;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace Aban360.MeterPool.Application.Features.Reading.Services;

public interface ITraverseService
{
    Task<IEnumerable<TraverseSummaryDto>> GetAllAsync(CancellationToken cancellationToken);
    Task<TraverseDetailDto?> GetAsync(int id, CancellationToken cancellationToken);
    Task<TraverseDetailDto?> GetLastAsync(int zoneId, CancellationToken cancellationToken);
    Task<int> CreateAsync(TraverseSaveDto input, IReadOnlyList<TraverseZoneDto> zones, IAppUser user, CancellationToken cancellationToken);
    Task<bool> UpdateAsync(int id, TraverseSaveDto input, IReadOnlyList<TraverseZoneDto> zones, IAppUser user, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(int id, IAppUser user, CancellationToken cancellationToken);
    Task<IReadOnlyList<TraverseZoneDto>?> ResolveZonesAsync(int[] zoneIds);
}

internal sealed class TraverseService(
    IConfiguration configuration,
    IHttpContextAccessor contextAccessor,
    IT51QueryService zoneService) : AbstractBaseConnection(configuration), ITraverseService
{
    public async Task<IEnumerable<TraverseSummaryDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT Id, Title
            FROM Atlas.Reading.Traverse
            WHERE DeletedAt IS NULL
            ORDER BY Title, Id;
            """;
        await using SqlConnection connection = _sqlReportConnection;
        return await connection.QueryAsync<TraverseSummaryDto>(new CommandDefinition(sql, cancellationToken: cancellationToken));
    }

    public async Task<TraverseDetailDto?> GetAsync(int id, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT t.Id, t.Title, t.Definition, z.ZoneId, z.ZoneTitle
            FROM Atlas.Reading.Traverse AS t
            LEFT JOIN Atlas.Reading.TraverseZone AS z ON z.TraverseId = t.Id
            WHERE t.Id = @Id AND t.DeletedAt IS NULL
            ORDER BY z.ZoneId;
            """;
        await using SqlConnection connection = _sqlReportConnection;
        List<TraverseRow> rows = (await connection.QueryAsync<TraverseRow>(
            new CommandDefinition(sql, new { Id = id }, cancellationToken: cancellationToken))).AsList();
        TraverseRow? first = rows.FirstOrDefault();
        if (first is null)
        {
            return null;
        }

        TraverseZoneDto[] zones = rows.Where(row => row.ZoneId.HasValue)
            .Select(row => new TraverseZoneDto(row.ZoneId.GetValueOrDefault(), row.ZoneTitle!)).ToArray();
        return new TraverseDetailDto(first.Id, first.Title, first.Definition, zones);
    }
    
    public async Task<TraverseDetailDto?> GetLastAsync(int zoneId, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP 1 t.Id, t.Title, t.Definition, z.ZoneId, z.ZoneTitle
            FROM Atlas.Reading.Traverse AS t
            JOIN Atlas.Reading.TraverseZone AS z ON z.TraverseId = t.Id AND z.ZoneId=@zoneId
            WHERE t.DeletedAt IS NULL
            ORDER BY t.CreatedAt DESC
            """;
        await using SqlConnection connection = _sqlReportConnection;
        TraverseRow? row = (await connection.QueryFirstOrDefaultAsync<TraverseRow>(
            new CommandDefinition(sql, new { zoneId = zoneId }, cancellationToken: cancellationToken)));
        if (row is null)
        {
            return null;
        }

        TraverseZoneDto[] zones = [new TraverseZoneDto(row.ZoneId.GetValueOrDefault(), row.ZoneTitle!)];
        return new TraverseDetailDto(row.Id, row.Title, row.Definition, zones);
    }

    public async Task<IReadOnlyList<TraverseZoneDto>?> ResolveZonesAsync(int[] zoneIds)
    {
        if (zoneIds.Length == 0)
        {
            return [];
        }

        HashSet<int> requestedIds = zoneIds.ToHashSet();
        IEnumerable<NumericDictionary> availableZones = await zoneService.Get();
        TraverseZoneDto[] zones = availableZones.Where(zone => requestedIds.Contains(zone.Id) && !string.IsNullOrWhiteSpace(zone.Title))
            .DistinctBy(zone => zone.Id)
            .Select(zone => new TraverseZoneDto(zone.Id, zone.Title)).ToArray();
        return zones.Length == requestedIds.Count ? zones : null;
    }

    public async Task<int> CreateAsync(TraverseSaveDto input, IReadOnlyList<TraverseZoneDto> zones, IAppUser user, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO Atlas.Reading.Traverse (Title, Definition, CreatedBy)
            OUTPUT INSERTED.Id
            VALUES (@Title, @Definition, @UserId);
            """;
        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        int id = await connection.QuerySingleAsync<int>(new CommandDefinition(sql,
            new { Title = input.Title.Trim(), input.Definition, user.UserId }, transaction, cancellationToken: cancellationToken));
        await InsertZonesAsync(connection, transaction, id, zones, cancellationToken);
        await WriteLogAsync(connection, transaction, $"ایجاد پیمایش {id} با عنوان «{input.Title.Trim()}»", user);
        await transaction.CommitAsync(cancellationToken);
        return id;
    }

    public async Task<bool> UpdateAsync(int id, TraverseSaveDto input, IReadOnlyList<TraverseZoneDto> zones, IAppUser user, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE Atlas.Reading.Traverse
            SET Title = @Title, Definition = @Definition
            WHERE Id = @Id AND DeletedAt IS NULL;
            """;
        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        int affected = await connection.ExecuteAsync(new CommandDefinition(sql,
            new { Id = id, Title = input.Title.Trim(), input.Definition }, transaction, cancellationToken: cancellationToken));
        if (affected == 0)
        {
            return false;
        }

        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM Atlas.Reading.TraverseZone WHERE TraverseId = @Id;",
            new { Id = id }, transaction, cancellationToken: cancellationToken));
        await InsertZonesAsync(connection, transaction, id, zones, cancellationToken);
        await WriteLogAsync(connection, transaction, $"ویرایش پیمایش {id} با عنوان «{input.Title.Trim()}»", user);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, IAppUser user, CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE Atlas.Reading.Traverse
            SET DeletedAt = SYSUTCDATETIME(), DeletedBy = @UserId
            OUTPUT INSERTED.Title
            WHERE Id = @Id AND DeletedAt IS NULL;
            """;
        await using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(cancellationToken);
        await using SqlTransaction transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
        string? title = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(sql,
            new { Id = id, user.UserId }, transaction, cancellationToken: cancellationToken));
        if (title is null)
        {
            return false;
        }

        await WriteLogAsync(connection, transaction, $"حذف پیمایش {id} با عنوان «{title}»", user);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static async Task InsertZonesAsync(SqlConnection connection, SqlTransaction transaction, int id,
        IReadOnlyList<TraverseZoneDto> zones, CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO Atlas.Reading.TraverseZone (TraverseId, ZoneId, ZoneTitle)
            VALUES (@TraverseId, @ZoneId, @ZoneTitle);
            """;
        await connection.ExecuteAsync(new CommandDefinition(sql,
            zones.Select(zone => new { TraverseId = id, zone.ZoneId, zone.ZoneTitle }), transaction,
            cancellationToken: cancellationToken));
    }

    private Task WriteLogAsync(SqlConnection connection, SqlTransaction transaction, string description, IAppUser user)
    {
        OpLogWithTransactionCommandService log = new(contextAccessor, connection, transaction);
        return log.Insert(description, user);
    }

    private sealed class TraverseRow
    {
        public int Id { get; init; }
        public string Title { get; init; } = string.Empty;
        public string Definition { get; init; } = string.Empty;
        public int? ZoneId { get; init; }
        public string? ZoneTitle { get; init; }
    }
}
