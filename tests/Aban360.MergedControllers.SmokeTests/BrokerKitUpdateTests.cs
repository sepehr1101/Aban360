using System.Data;
using Aban360.ClaimPool.Persistence.Features.Request.Commands.Implementations;
using Aban360.Common.Exceptions;
using Aban360.Common.Literals;
using Xunit;

public sealed class BrokerKitUpdateTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    [InlineData(2)]
    public async Task UpdateTargetsOneOpenRequestInTheAuthorizedZone(int affectedRows)
    {
        SqlRecording recording = new() { AffectedRows = _ => affectedRows };
        using RecordingConnection connection = recording.Connection;
        connection.Open();
        using IDbTransaction transaction = connection.BeginTransaction();
        MoshtrakCommandService service = new(connection, transaction);

        Task update = service.UpdateBrokerKitAsync("Abfar", 141010, 1234, 5, CancellationToken.None);
        if (affectedRows == 1)
        {
            await update;
        }
        else
        {
            InvalidTrackingException exception = await Assert.ThrowsAsync<InvalidTrackingException>(() => update);
            string expectedMessage = affectedRows == 0
                ? ExceptionLiterals.InvalidStatusId
                : "خطا در ویرایش اطلاعات مشترک";
            Assert.Equal(expectedMessage, exception.Message);
        }

        (string sql, Dictionary<string, object> parameters, bool sameTransaction) = Assert.Single(recording.Commands);
        Assert.Contains("UPDATE [Abfar].dbo.moshtrak", sql);
        Assert.Contains("SET Kit_Code = @kitId", sql);
        Assert.Contains("WHERE TrackingNumber = @trackNumber AND town = @zoneId", sql);
        Assert.Contains("ISNULL(sabt, 0) <> 1", sql);
        Assert.Contains("NULLIF(LTRIM(RTRIM(date_sabt)), '') IS NULL", sql);
        Assert.Equal(141010, parameters["zoneId"]);
        Assert.Equal(1234, parameters["trackNumber"]);
        Assert.Equal(5, parameters["kitId"]);
        Assert.True(sameTransaction);
    }
}
