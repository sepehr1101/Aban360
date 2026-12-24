using Aban360.CalculationPool.Domain.Features.Bill.Entities;
using Aban360.CalculationPool.Domain.Features.CollectBills.Inputs;
using Aban360.CalculationPool.Domain.Features.CollectBills.Outputs;
using Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Contracts;
using Aban360.Common.Extensions;
using Aban360.Common.Authentication;
using Aban360.Common.Literals;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Aban360.CalculationPool.Infrastructure.Providers.CollectBills.Implementations
{
    internal sealed class CollectBillsService : ICollectBillsService
    {
        private readonly HttpClient _httpClient;
        private readonly CollectBillsOptions _options;
        private readonly IEsbTokenProvider _tokenProvider;
        public CollectBillsService(
            IHttpClientFactory httpClientFactory,
            IOptions<CollectBillsOptions> options,
            IEsbTokenProvider tokenProvider)
        {
            _httpClient = httpClientFactory.CreateClient(HttpClientNames.CollectBills);
            _httpClient.NotNull(nameof(_httpClient));

            _options = options.Value;
            _options.NotNull(nameof(_options));

            _tokenProvider = tokenProvider;
            _tokenProvider.NotNull(nameof(_tokenProvider));
        }
        private async Task<CollectBillsOutputDto<TResult>> SendAsync<TResult>(HttpMethod method, string endpoint, object? input = null)
        {
            using HttpRequestMessage request = new(method, $"{_options.BaseUrl}{endpoint}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if (input is not null)
                request.Content = new StringContent(JsonSerializer.Serialize(input), Encoding.UTF8, "application/json");
            request.Headers.Authorization = await _tokenProvider.GetAuthenticationHeaderAsync();
            using HttpResponseMessage response = await _httpClient.SendAsync(request);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<CollectBillsOutputDto<TResult>>()
                ?? throw new InvalidOperationException("CollectBills returned an empty JSON response.");
        }

        public Task<CollectBillsOutputDto<object>> SendCustomerInfo(CollectBillsSubscriptionInfoSendInputDto input) =>
            SendAsync<object>(HttpMethod.Post, _options.SubscriptionsInfo, input);
        public Task<CollectBillsOutputDto<CollectBillsUploadOutputDto>> Upload(CollectBillsUploadInputDto input) =>
            SendAsync<CollectBillsUploadOutputDto>(HttpMethod.Post, _options.Upload, input);
        public Task<CollectBillsOutputDto<CollectBillsAssignUploadedFileOutputDto>> AssignUploadedFile(CollectBillsAssignUploadedFileInputDto input) =>
            SendAsync<CollectBillsAssignUploadedFileOutputDto>(HttpMethod.Post, _options.AssingUploadedFile, input);
        public Task<CollectBillsOutputDto<CollectBillsFileDetailOutputDto>> GetFileDetails(CollectBillsFileDetailInputDto input) =>
            SendAsync<CollectBillsFileDetailOutputDto>(HttpMethod.Post, _options.GetFileDetail, input);
        public Task<CollectBillsOutputDto<CollectBillsConfirmFileOutputDto>> ConfirmFileBills(CollectBillsConfirmFileInputDto input) =>
            SendAsync<CollectBillsConfirmFileOutputDto>(HttpMethod.Post, _options.ConfirmFile, input);

        public Task<CollectBillsOutputDto<CollectBillsServerConfigOutputDto>> GetLastSubscriptionInfoByBillId(string billId)
        {
            string encodedBillId = Uri.EscapeDataString(billId);
            string endpoint = _options.SubscriptionByBillId;
            endpoint = endpoint.Contains("{0}", StringComparison.Ordinal)
                ? endpoint.Replace("{0}", encodedBillId, StringComparison.Ordinal)
                : $"{endpoint}{(endpoint.Contains('?') ? '&' : '?')}billId={encodedBillId}";
            return SendAsync<CollectBillsServerConfigOutputDto>(HttpMethod.Get, endpoint);
        }
    }
}
