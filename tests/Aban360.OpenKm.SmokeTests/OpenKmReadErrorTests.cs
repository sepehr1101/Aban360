using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Aban260.BlobPool.Infrastructure.Providers.OpenKm.Contracts;
using Aban360.BlobPool.Domain.Providers.Dto;
using Aban360.Common.Authentication;
using Aban360.Common.Exceptions;
using Microsoft.Extensions.Options;
using Xunit;

public sealed class OpenKmReadErrorTests
{
    [Theory]
    [InlineData(400, "", "درخواست")]
    [InlineData(201, "", "HTTP 201")]
    [InlineData(401, "", "احراز هویت")]
    [InlineData(403, "PathNotFoundException: Invalid path", "مجوز دسترسی")]
    [InlineData(404, "", "مسیر سرویس")]
    [InlineData(405, "", "روش فراخوانی")]
    [InlineData(409, "", "تداخل")]
    [InlineData(429, "", "تعداد درخواست")]
    [InlineData(500, "", "خطای داخلی")]
    [InlineData(502, "", "درگاه ارتباطی")]
    [InlineData(503, "", "موقتاً")]
    [InlineData(504, "", "مهلت دریافت")]
    [InlineData(500, "com.openkm.core.PathNotFoundException: Invalid path", "فولدر موردنظر")]
    [InlineData(500, "com.openkm.core.AccessDeniedException: secret", "مجوز دسترسی")]
    [InlineData(500, "{\"error\":\"DatabaseException: secret\"}", "پایگاه داده")]
    [InlineData(500, "<error>RepositoryException: secret</error>", "مخزن ذخیره")]
    [InlineData(500, "IOException: secret", "خواندن اطلاعات")]
    [InlineData(500, "LoginException: secret", "احراز هویت")]
    [InlineData(500, "ItemExistsException: secret", "همین نام")]
    [InlineData(500, "LockException: secret", "قفل شده")]
    [InlineData(500, "VersionException: secret", "نسخه مدرک")]
    public async Task ListingErrorsRetainExistingExceptionType(int status, string body, string expected)
    {
        using HttpClient client = CreateClient(status, body);
        IOpenKmQueryService service = CreateService(client);
        InvalidBillIdException error = await Assert.ThrowsAsync<InvalidBillIdException>(() => service.GetFilesByBillId("123"));
        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain("secret", error.Message);
    }

    [Theory]
    [InlineData(200, "PathNotFoundException: Invalid path")]
    [InlineData(404, "PathNotFoundException: Invalid path")]
    [InlineData(500, "PathNotFoundException: Invalid path")]
    [InlineData(403, "PathNotFoundException: Invalid path")]
    public async Task OriginalExactMissingFolderSentinelReturnsFalse(int status, string body)
    {
        using HttpClient client = CreateClient(status, body);
        Assert.False(await CreateService(client).CheckFolderExists("123"));
    }

    [Theory]
    [InlineData(403, "AccessDeniedException", "مجوز دسترسی")]
    [InlineData(404, "", "مسیر سرویس")]
    [InlineData(503, "PathNotFoundException: Invalid path\r\n", "موقتاً")]
    [InlineData(500, "DatabaseException: secret", "پایگاه داده")]
    [InlineData(500, "  com.openkm.core.PathNotFoundException: Invalid path\r\n", "فولدر موردنظر")]
    [InlineData(404, "{\"error\":\"PathNotFoundException: Invalid path\"}", "فولدر موردنظر")]
    [InlineData(500, "AccessDeniedException: PathNotFoundException", "مجوز دسترسی")]
    public async Task OtherFolderFailuresNeverBecomeMissingFolders(int status, string body, string expected)
    {
        using HttpClient client = CreateClient(status, body);
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => CreateService(client).CheckFolderExists("123"));
        Assert.Contains(expected, error.Message);
        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.DoesNotContain("secret", error.Message);
    }

    [Theory]
    [InlineData(200, "true")]
    [InlineData(200, "false")]
    [InlineData(200, "AccessDeniedException: secret")]
    [InlineData(200, "PathNotFoundException: Invalid path\r\n")]
    [InlineData(200, "")]
    [InlineData(200, "legacy-success-response")]
    [InlineData(201, "")]
    [InlineData(204, "")]
    public async Task ExistingFolderRemainsTrue(int status, string body)
    {
        using HttpClient client = CreateClient(status, body);
        Assert.True(await CreateService(client).CheckFolderExists("123"));
    }

    [Theory]
    [InlineData("{}", null)]
    [InlineData("{\"document\":null}", null)]
    [InlineData("{\"error\":\"DatabaseException: secret\"}", null)]
    [InlineData("{\"document\":[]}", 0)]
    [InlineData("{\"document\":{\"uuid\":\"one\"}}", 1)]
    [InlineData("{\"document\":[{\"uuid\":\"one\"},{\"uuid\":\"two\"}]}", 2)]
    [InlineData("{\"document\":[{\"uuid\":\"one\",\"title\":\"DatabaseException\"}]}", 1)]
    public async Task SuccessfulFileListPreservesOriginalOutput(string body, int? count)
    {
        using HttpClient client = CreateClient(200, body);
        FileListResponse result = await CreateService(client).GetFilesByBillId("123");
        Assert.Equal(count, result.Documents?.Count);
        if (count > 0)
            Assert.Equal("one", result.Documents![0].Uuid);
    }

    [Fact]
    public async Task OriginalNullResultsArePreserved()
    {
        using HttpClient nullClient = CreateClient(200, "null");
        Assert.Null(await CreateService(nullClient).GetFilesByBillId("123"));
        using HttpClient nullDocumentClient = CreateClient(200, "{\"document\":[null]}");
        FileListResponse result = await CreateService(nullDocumentClient).GetFilesByBillId("123");
        Assert.Null(Assert.Single(result.Documents));
    }

    [Theory]
    [InlineData("not json", "معتبر نیست")]
    [InlineData("AccessDeniedException: secret", "مجوز دسترسی")]
    [InlineData("{\"document\":123}", "معتبر نیست")]
    public async Task PreviouslyFailingJsonResponsesRetainJsonException(string body, string expected)
    {
        using HttpClient client = CreateClient(200, body);
        JsonException error = await Assert.ThrowsAsync<JsonException>(() => CreateService(client).GetFilesByBillId("123"));
        Assert.Contains(expected, error.Message);
        Assert.DoesNotContain("secret", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NetworkAndTimeoutHaveDifferentMessages(bool timeout)
    {
        using HttpClient client = new(new ResponseHandler(() =>
        {
            if (timeout)
                throw new TaskCanceledException("secret", new TimeoutException("secret"));
            throw new HttpRequestException("secret");
        })) { BaseAddress = new Uri("https://openkm.test/") };
        Exception error = timeout
            ? await Assert.ThrowsAsync<TaskCanceledException>(() => CreateService(client).GetFilesByBillId("123"))
            : await Assert.ThrowsAsync<HttpRequestException>(() => CreateService(client).GetFilesByBillId("123"));
        Assert.Contains(timeout ? "مهلت دریافت" : "ارتباط", error.Message);
        Assert.DoesNotContain("secret", error.Message);
    }

    [Fact]
    public async Task CancellationIsNotConvertedIntoHttpFailure()
    {
        using HttpClient client = new(new ResponseHandler(() => throw new TaskCanceledException("cancelled")))
        { BaseAddress = new Uri("https://openkm.test/") };
        await Assert.ThrowsAsync<TaskCanceledException>(() => CreateService(client).GetFilesByBillId("123"));
    }

    [Fact]
    public async Task UnreadableErrorBodyDoesNotReplaceOriginalHttpError()
    {
        using HttpClient client = new(new ResponseHandler(() => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new FailingContent()
        })) { BaseAddress = new Uri("https://openkm.test/") };
        InvalidBillIdException error = await Assert.ThrowsAsync<InvalidBillIdException>(() => CreateService(client).GetFilesByBillId("123"));
        Assert.Contains("مجوز دسترسی", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SuccessfulRequestsKeepOriginalHeadersAndPath(bool checkFolder)
    {
        int calls = 0;
        using HttpClient client = new(new ResponseHandler(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(checkFolder ? "true" : "{}")
        }, request =>
        {
            calls++;
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer test", request.Headers.Authorization?.ToString());
            Assert.Equal(checkFolder ? "/exists" : "/children", request.RequestUri?.AbsolutePath);
            Assert.Equal("?fldId=/okm:root/Moshtarakin/123", Uri.UnescapeDataString(request.RequestUri!.Query));
            Assert.Equal(checkFolder ? "text/plain" : "application/json", Assert.Single(request.Headers.Accept).MediaType);
            if (checkFolder)
                Assert.Null(request.Headers.CacheControl);
            else
                Assert.True(request.Headers.CacheControl?.NoCache);
        })) { BaseAddress = new Uri("https://openkm.test/") };
        IOpenKmQueryService service = CreateService(client);
        if (checkFolder)
            Assert.True(await service.CheckFolderExists("123"));
        else
            Assert.Null((await service.GetFilesByBillId("123")).Documents);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task TokenFailureHasAuthenticationMessage()
    {
        using HttpClient client = CreateClient(200, "{}");
        IEsbTokenProvider token = Proxy.Create<IEsbTokenProvider>((_, _) => throw new HttpRequestException("secret", null, HttpStatusCode.Unauthorized));
        HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(() => CreateService(client, token).GetFilesByBillId("123"));
        Assert.Contains("احراز هویت", error.Message);
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
        Assert.DoesNotContain("secret", error.Message);
    }

    private static HttpClient CreateClient(int status, string body)
    {
        return new HttpClient(new ResponseHandler(() => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body)
        })) { BaseAddress = new Uri("https://openkm.test/") };
    }

    private static IOpenKmQueryService CreateService(HttpClient client, IEsbTokenProvider? token = null)
    {
        IHttpClientFactory factory = Proxy.Create<IHttpClientFactory>((_, _) => client);
        token ??= Proxy.Create<IEsbTokenProvider>((_, _) => Task.FromResult(new AuthenticationHeaderValue("Bearer", "test")));
        Type serviceType = typeof(IOpenKmQueryService).Assembly.GetType(
            "Aban260.BlobPool.Infrastructure.Features.DmsServices.Implementations.OpenKmQueryService", true)!;
        return (IOpenKmQueryService)Activator.CreateInstance(serviceType, factory, Options.Create(new OpenKmOptions
        {
            BaseUrl = "https://openkm.test/",
            BaseDirectoryPath = "/okm:root/Moshtarakin/",
            GetFilesListEndpoint = "children",
            PathExistsEndpoint = "exists"
        }), token)!;
    }

    private sealed class ResponseHandler(Func<HttpResponseMessage> response, Action<HttpRequestMessage>? inspect = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            inspect?.Invoke(request);
            return Task.FromResult(response());
        }
    }

    private sealed class FailingContent : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            throw new IOException("unreadable error body");
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
