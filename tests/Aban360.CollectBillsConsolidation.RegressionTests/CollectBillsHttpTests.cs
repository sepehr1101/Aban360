using System.Net;
using System.Net.Http.Headers;
using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Contracts;
using Aban360.Common.Authentication;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class CollectBillsHttpTests
{
    [Theory]
    [InlineData(500, "{\"code\":200,\"result\":{\"fileID\":\"1\"}}")]
    [InlineData(401, "{}")]
    public async Task HttpFailureCannotBecomeSuccessfulUpload(int status, string body)
    {
        using HttpClient client = new(new ResponseHandler((HttpStatusCode)status, body));
        ICollectBillsService service = Create(client);
        await Assert.ThrowsAsync<HttpRequestException>(() => service.Upload(new("data", ".zip", "file", "")));
    }

    [Fact]
    public async Task NullAndMalformedJsonAreRejected()
    {
        using HttpClient empty = new(new ResponseHandler(HttpStatusCode.OK, "null"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Create(empty).Upload(new("data", ".zip", "file", "")));
        using HttpClient bad = new(new ResponseHandler(HttpStatusCode.OK, "not JSON"));
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(() => Create(bad).Upload(new("data", ".zip", "file", "")));
    }

    [Fact]
    public async Task PayloadNamesTokenAndSuccessfulResponseRemainCompatible()
    {
        ResponseHandler handler = new(HttpStatusCode.OK, "{\"code\":200,\"isSuccess\":true,\"result\":{\"fileID\":\"123\"}}");
        using HttpClient client = new(handler);
        Assert.Equal("123", (await Create(client).Upload(new("YWJj", ".zip", "file", ""))).Result!.FileID);
        Assert.Equal("https://example.invalid/upload", handler.Url);
        Assert.Equal("Bearer token", handler.Authorization);
        Assert.Contains("\"Base64String\":\"YWJj\"", handler.Payload);
        Assert.Contains("\"CompressedFileExtension\":\".zip\"", handler.Payload);
    }

    [Fact]
    public async Task SubscriptionUrlUsesConfiguredPlaceholderExactlyOnce()
    {
        ResponseHandler handler = new(HttpStatusCode.OK, "{\"code\":200}");
        using HttpClient client = new(handler);
        await Create(client).GetLastSubscriptionInfoByBillId("1&2");
        Assert.Equal("https://example.invalid/last?billId=1%262", handler.Url);
    }

    private static ICollectBillsService Create(HttpClient client)
    {
        Type implementation = typeof(ICollectBillsService).Assembly.GetType("Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Implementations.CollectBillsService", true)!;
        IEsbTokenProvider tokens = CollectBillsProbe.Make<IEsbTokenProvider>((_, _) => Task.FromResult(new AuthenticationHeaderValue("Bearer", "token")));
        return (ICollectBillsService)Activator.CreateInstance(implementation, new Factory(client), Options.Create(new CollectBillsOptions { BaseUrl = "https://example.invalid", Upload = "/upload", SubscriptionByBillId = "/last?billId={0}" }), tokens)!;
    }
    private sealed class Factory(HttpClient client) : IHttpClientFactory { public HttpClient CreateClient(string name) => client; }
    private sealed class ResponseHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Url, Authorization, Payload;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri?.AbsoluteUri;
            Authorization = request.Headers.Authorization?.ToString();
            Payload = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        }
    }
}
