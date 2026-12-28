using Aban360.ClaimPool.Persistence.Features.Land.Commands.Implementations;
using Aban360.Common.ApplicationUser;
using Aban360.Common.Db.Dapper;
using Aban360.Common.Db.Services;
using Aban360.Common.Exceptions;
using Dapper;
using DNTPersianUtils.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Data;
using System.Text.Json.Serialization;

namespace Aban360.ClaimPool.Application.Features.Land.Services;

public sealed record CustomerVillageUpdateDto(int Id, int VillageId);
public sealed class CustomerVillageDto
{
    public int Id { get; set; }
    public int ZoneId { get; set; }
    public string? ZoneTitle { get; set; }
    public int? VillageId { get; set; }
    public string? VillageName { get; set; }
    public string? FirstName { get; set; }
    public string? SureName { get; set; }
    [JsonIgnore] public int CustomerNumber { get; set; }
    [JsonIgnore] public string BillId { get; set; } = "";
    [JsonIgnore] public bool IsVillage { get; set; }
}

public interface ICustomerVillageService
{
    Task<CustomerVillageDto> GetAsync(string billId, IAppUser user, CancellationToken token);
    Task UpdateAsync(CustomerVillageUpdateDto input, IAppUser user, CancellationToken token);
}

internal sealed class CustomerVillageService(IConfiguration configuration, ICommonZoneService zones,
    IHttpContextAccessor context) : AbstractBaseConnection(configuration), ICustomerVillageService
{
    private const string CurrentClient = """
        SELECT TOP (2) Id, ZoneId, ZoneTitle, VillageId, VillageName, FirstName, SureName,
                       CustomerNumber, BillId, IsVillage
        FROM CustomerWarehouse.dbo.Clients
        WHERE ToDayJalali IS NULL AND
        """;

    public async Task<CustomerVillageDto> GetAsync(string billId, IAppUser user, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(billId))
            throw new InvalidCustomerCommandException("شناسه قبض را وارد کنید.");

        using SqlConnection connection = _sqlReportConnection;
        CommandDefinition query = new(CurrentClient + " BillId = @BillId", new { BillId = billId.Trim() }, cancellationToken: token);
        return await ValidateAsync(await connection.QueryAsync<CustomerVillageDto>(query), user);
    }

    private async Task<CustomerVillageDto> ValidateAsync(IEnumerable<CustomerVillageDto> rows, IAppUser user)
    {
        CustomerVillageDto[] clients = rows.ToArray();
        if (clients.Length != 1)
            throw new InvalidCustomerCommandException("رکورد فعال و یکتای مشترک یافت نشد. اطلاعات را دوباره دریافت کنید.");
        CustomerVillageDto client = clients[0];
        await zones.IsUserInZone(user, client.ZoneId);
        if (!client.IsVillage || client.ZoneId <= 140000)
            throw new InvalidCustomerCommandException("ویرایش روستا فقط برای مشترکین روستایی امکان‌پذیر است.");
        return client;
    }

    public async Task UpdateAsync(CustomerVillageUpdateDto input, IAppUser user, CancellationToken token)
    {
        if (input is null || input.Id <= 0 || input.VillageId <= 0)
            throw new InvalidCustomerCommandException("شناسه مشترک یا کد روستا نامعتبر است.");

        using SqlConnection connection = _sqlReportConnection;
        await connection.OpenAsync(token);
        using IDbTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        CommandDefinition query = new(CurrentClient + " Id = @Id", new { input.Id }, transaction, cancellationToken: token);
        CustomerVillageDto client = await ValidateAsync(await connection.QueryAsync<CustomerVillageDto>(query), user);
        if (client.VillageId == input.VillageId)
            throw new InvalidCustomerCommandException("روستای انتخابی با روستای فعلی مشترک یکسان است.");

        string dbName = GetDbName(client.ZoneId);
        string today = DateTime.Now.ToShortPersianDateString();
        var values = new { client.Id, client.ZoneId, client.CustomerNumber, client.BillId,
            OldVillageId = client.VillageId, input.VillageId, ToDayDateJalali = today };
        const string villageQuery = """
            SELECT TOP (2) TRIM(VillageName) FROM Db70.dbo.village WITH (HOLDLOCK)
            WHERE ZoneId = @ZoneId AND VillageId = @VillageId
            """;
        string[] names = (await connection.QueryAsync<string>(villageQuery, values, transaction)).ToArray();
        if (names.Length != 1 || string.IsNullOrWhiteSpace(names[0]))
            throw new InvalidCustomerCommandException("کد روستا در ناحیه فعلی مشترک معتبر نیست.");

        string update = $"""
            UPDATE [{dbName}].dbo.members SET VillageId = @VillageId, VillageName = @VillageName
            WHERE town = @ZoneId AND radif = @CustomerNumber AND bill_id = @BillId
              AND (VillageId = @OldVillageId OR (VillageId IS NULL AND @OldVillageId IS NULL))
            """;
        DynamicParameters parameters = new(values);
        parameters.Add("VillageName", names[0]);
        if (await connection.ExecuteAsync(update, parameters, transaction) != 1)
            throw new InvalidCustomerCommandException("اطلاعات مشترک با اطلاعات ناحیه مطابقت ندارد.");

        ArchMemCommandService archive = new(connection, transaction);
        int archiveId = await archive.InsertVillageAsync(dbName, client.ZoneId, client.CustomerNumber, input.VillageId, today);
        const string close = """
            UPDATE CustomerWarehouse.dbo.Clients SET ToDayJalali = @ToDayDateJalali
            WHERE Id = @Id AND ToDayJalali IS NULL AND ZoneId = @ZoneId AND CustomerNumber = @CustomerNumber
              AND (VillageId = @OldVillageId OR (VillageId IS NULL AND @OldVillageId IS NULL))
            """;
        if (await connection.ExecuteAsync(close, values, transaction) != 1)
            throw new InvalidCustomerCommandException("اطلاعات مشترک تغییر کرده است. دوباره استعلام بگیرید.");

        ClientsCommandService clients = new(connection, transaction);
        await clients.InsertByArchMemId(archiveId, dbName);
        OpLogWithTransactionCommandService log = new(context, connection, transaction);
        await log.Insert($"ویرایش روستای مشترک با شناسه قبض {client.BillId}، ناحیه {client.ZoneId}، شناسه رکورد {client.Id} از {client.VillageName} ({client.VillageId}) به {names[0]} ({input.VillageId})", user);
        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }
}
