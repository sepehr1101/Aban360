using Aban360.CalculationPool.Domain.Features.Sale.Dto.Input;
using Aban360.CalculationPool.Domain.Features.Sale.Dto.Output;
using Aban360.CalculationPool.Persistence.Extensions;
using Aban360.CalculationPool.Persistence.Features.Sale.Queries.Contracts;
using Aban360.ClaimPool.Domain.Features.Request.Dto.Queries;
using Aban360.ClaimPool.Persistence.Extensions;
using Aban360.ClaimPool.Persistence.Features.Request.Queries.Contracts;
using Aban360.Common.Exceptions;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

internal static class NewSaleComparisonDockerSqlTests
{
    internal static async Task RunAsync(string database)
    {
        await using SqlConnection connection = new(database);
        await connection.OpenAsync();
        using (SqlTransaction setup = connection.BeginTransaction())
        {
            await connection.ExecuteAsync("""
                CREATE TABLE [101].dbo.moshtrak (Id int, town int, par_no varchar(11), s0 int);
                CREATE TABLE [101].dbo.karten75 (town int, radif int, par_no varchar(11), [date] varchar(10),
                    [type] int, noe_bed int, pard bigint, takhfif bigint, jam_ha bigint);
                CREATE TABLE [101].dbo.mother (town int, par_no varchar(11), tedad_mas int, tedad_tej int, tedad_vahd int, fix_mas int);
                INSERT [101].dbo.mother VALUES
                    (101,'00000000101',1,2,3,20),(102,'00000000101',99,99,99,99),
                    (101,'00000000104',1,0,0,0),(101,'00000000104',2,0,0,0);
                INSERT [101].dbo.moshtrak VALUES
                    (1,101,'00000000101',1),(2,101,'00000000102',0),(3,101,'00000000103',1),
                    (4,102,'00000000101',1),(5,101,'00000000104',1),(6,101,'00000000104',1);
                INSERT [101].dbo.karten75 VALUES
                    (101,1,'00000000101','1405/01/01',1,101,100,10,90),
                    (101,1,'00000000101','1405/01/01',1,101,50,5,45),
                    (101,1,'00000000101','1405/01/01',0,201,200,20,180),
                    (101,1,'00000000101','1405/01/01',2,101,100,0,100),
                    (101,1,'00000000101','1405/01/01',3,101,10,0,-10),
                    (101,2,'00000000102','1405/01/01',1,101,100,0,100),
                    (101,3,'00000000103','1404/12/29',1,101,100,0,100),
                    (102,4,'00000000101','1405/01/01',1,101,999,0,999),
                    (101,5,'00000000104','1405/01/31',1,101,100,NULL,0);
                """, transaction: setup);
            setup.Commit();
        }

        try
        {
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:ReportConnection"] = database }).Build());
            services.AddCalculationPoolPersistenceInjections();
            services.AddClaimPoolPersistenceInjections();
            using ServiceProvider provider = services.BuildServiceProvider();
            using IServiceScope scope = provider.CreateScope();
            INewSaleComparisonQueryService query = scope.ServiceProvider.GetRequiredService<INewSaleComparisonQueryService>();
            NewSaleArchivedItemDto[] rows = (await query.Get(new NewSaleComparisonInputDto
            {
                ZoneId = 101, FromDate = "1405/01/01", ToDate = "1405/01/31"
            }, CancellationToken.None)).ToArray();

            Assert.Equal(3, rows.Length);
            Assert.Equal(135L, rows.Single(row => row.TrackNumber == "00000000101" && row.ItemId == 101).PreviousAmount);
            Assert.Equal(180L, rows.Single(row => row.TrackNumber == "00000000101" && row.ItemId == 201).PreviousAmount);
            NewSaleArchivedItemDto ambiguous = rows.Single(row => row.TrackNumber == "00000000104");
            Assert.Equal(2, ambiguous.RequestCount);
            Assert.Null(ambiguous.PreviousAmount);
            Assert.Equal(9, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [101].dbo.karten75"));
            Assert.Equal(6, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [101].dbo.moshtrak"));
            IMotherQueryService mother = scope.ServiceProvider.GetRequiredService<IMotherQueryService>();
            MotherShareDto? share = await mother.GetInheritedShareAsync("00000000101", 101);
            Assert.NotNull(share);
            Assert.Equal(1, share.DomesticUnit);
            Assert.Equal(2, share.CommercialUnit);
            Assert.Equal(3, share.OtherUnit);
            Assert.Equal(20, share.ContractualCapacity);
            Assert.Null(await mother.GetInheritedShareAsync("00000000103", 101));
            await Assert.ThrowsAsync<InvalidTrackingException>(() => mother.GetInheritedShareAsync("00000000104", 101));
            Assert.Equal(4, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM [101].dbo.mother"));
            await connection.ExecuteAsync("""
                ALTER TABLE [101].dbo.moshtrak ADD radif int, TrackingNumber int, sabt int, date_sabt varchar(10),
                    master_sif int, N_Ted_Mas int, N_Ted_Tej int, N_Ted_Vhd int, N_Fix int,
                    cod_takh int, ted_takh int, s34 int, s35 int;
                """);
            await connection.ExecuteAsync("""
                INSERT [101].dbo.moshtrak
                    (Id,town,radif,TrackingNumber,sabt,date_sabt,master_sif,N_Ted_Mas,N_Ted_Tej,N_Ted_Vhd,N_Fix,cod_takh,ted_takh,s34,s35)
                VALUES
                    (10,101,123,100,1,'1405/01/01',100,2,3,4,50,10,1,1,0),
                    (11,101,123,101,1,'1405/02/01',125,5,6,7,80,15,2,0,1),
                    (12,101,123,102,0,'1405/03/01',125,99,99,99,99,1,99,1,1),
                    (13,102,123,103,1,'1405/04/01',125,99,99,99,99,1,99,1,1),
                    (14,101,124,104,1,'1405/04/01',125,99,99,99,99,1,99,1,1);
                """);
            IMoshtrakQueryService moshtrak = scope.ServiceProvider.GetRequiredService<IMoshtrakQueryService>();
            MoshtrakOutputDto? previous = await moshtrak.GetPreviousFinalizedCalculationAsync(101, 123, 102);
            Assert.NotNull(previous);
            Assert.Equal(5, previous.SewageDomesticUnit);
            Assert.Equal(6, previous.SewageCommercialUnit);
            Assert.Equal(7, previous.SewageOtherUnit);
            Assert.Equal(80, previous.SewageContractualCapacity);
            Assert.Equal(15, previous.DiscountTypeId);
            Assert.Equal(2, previous.DiscountCount);
            Assert.False(previous.HasAdamTakhfifAb);
            Assert.True(previous.HasAdamTakhfifFazelab);
            Assert.Equal(2, (await moshtrak.GetPreviousFinalizedCalculationAsync(101, 123, 101))!.SewageDomesticUnit);
            Assert.Null(await moshtrak.GetPreviousFinalizedCalculationAsync(101, 999, 102));

        }
        finally
        {
            await connection.ExecuteAsync("DROP TABLE [101].dbo.mother; DROP TABLE [101].dbo.karten75; DROP TABLE [101].dbo.moshtrak;");
        }
    }
}
