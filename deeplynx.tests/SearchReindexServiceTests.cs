using System.Text;
using deeplynx.helpers.Search;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OpenSearch.Net;
using Xunit;

namespace deeplynx.tests;

public class SearchReindexServiceTests
{
    private static SearchReindexService NewService()
        => new(Mock.Of<IServiceScopeFactory>(), Mock.Of<ILogger<SearchReindexService>>());

    private static SearchRecordDocument Doc(long id) => new()
    {
        Id = id,
        Properties = System.Text.Json.JsonDocument.Parse("{}").RootElement
    };

    private static DynamicResponse BulkResponse(params (int Status, string? ErrorType)[] items)
    {
        var itemList = items.Select(item =>
        {
            var indexResult = new Dictionary<string, object> { ["status"] = item.Status };
            if (item.ErrorType is not null)
            {
                indexResult["error"] = new Dictionary<string, object> { ["type"] = item.ErrorType };
            }
            return (object)new Dictionary<string, object> { ["index"] = indexResult };
        }).ToList();

        var body = DynamicDictionary.Create(new Dictionary<string, object> { ["items"] = itemList });
        return new DynamicResponse(body) { ApiCall = new ApiCallDetails { Success = true, HttpStatusCode = 200 } };
    }

    [Fact]
    public void ParseBulkFailures_AllItemsSucceed_ReturnsEmpty()
    {
        var pending = new List<SearchRecordDocument> { Doc(1), Doc(2) };
        var response = BulkResponse((201, null), (201, null));

        var failures = SearchReindexService.ParseBulkFailures(response, pending);

        Assert.Empty(failures);
    }

    [Fact]
    public void ParseBulkFailures_RejectedExecution_IsMarkedRetryable()
    {
        var pending = new List<SearchRecordDocument> { Doc(1), Doc(2) };
        var response = BulkResponse((201, null), (429, "es_rejected_execution_exception"));

        var failures = SearchReindexService.ParseBulkFailures(response, pending);

        var failure = Assert.Single(failures);
        Assert.Equal(2, failure.Document.Id);
        Assert.True(failure.Retryable);
    }

    [Fact]
    public void ParseBulkFailures_MappingError_IsMarkedNonRetryable()
    {
        var pending = new List<SearchRecordDocument> { Doc(1) };
        var response = BulkResponse((400, "mapper_parsing_exception"));

        var failures = SearchReindexService.ParseBulkFailures(response, pending);

        var failure = Assert.Single(failures);
        Assert.Equal(1, failure.Document.Id);
        Assert.False(failure.Retryable);
    }

    [Fact]
    public void ParseBulkFailures_CircuitBreaker502_IsMarkedRetryableByStatus()
    {
        var pending = new List<SearchRecordDocument> { Doc(1) };
        var response = BulkResponse((502, null));

        var failures = SearchReindexService.ParseBulkFailures(response, pending);

        var failure = Assert.Single(failures);
        Assert.True(failure.Retryable);
    }

    [Fact]
    public async Task BulkIndexPageAsync_TransientHttpFailureThenSuccess_RetriesAndSucceeds()
    {
        var mockClient = new Mock<IOpenSearchLowLevelClient>();
        var callCount = 0;
        mockClient
            .Setup(c => c.BulkAsync<DynamicResponse>(It.IsAny<string>(), It.IsAny<PostData>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return callCount == 1
                    ? new DynamicResponse(DynamicDictionary.Create(new Dictionary<string, object>()))
                        { ApiCall = new ApiCallDetails { Success = false, HttpStatusCode = 503 } }
                    : BulkResponse((201, null));
            });

        var service = NewService();
        await service.BulkIndexPageAsync(mockClient.Object, "deeplynx-records-20261013120000",
            new List<SearchRecordDocument> { Doc(1) }, version: 1, CancellationToken.None);

        Assert.Equal(2, callCount);
    }

    private static readonly ConnectionConfiguration BodyReadConfig =
        new(new SingleNodeConnectionPool(new Uri("https://localhost:9200")));

    private static int CountNdjsonLines(PostData body)
    {
        using var ms = new MemoryStream();
        body.Write(ms, BodyReadConfig);
        var text = Encoding.UTF8.GetString(ms.ToArray());
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    [Fact]
    public async Task BulkIndexPageAsync_RetryableRejectionThenSuccess_OnlyResendsFailedDocuments()
    {
        var mockClient = new Mock<IOpenSearchLowLevelClient>();
        var seenPageSizes = new List<int>();
        var callCount = 0;
        mockClient
            .Setup(c => c.BulkAsync<DynamicResponse>(It.IsAny<string>(), It.IsAny<PostData>(), null, It.IsAny<CancellationToken>()))
            .Returns((string _, PostData body, CountRequestParameters? _, CancellationToken _) =>
            {
                callCount++;
                seenPageSizes.Add(CountNdjsonLines(body) / 2); // one action line + one source line per document
                return Task.FromResult(callCount == 1
                    ? BulkResponse((201, null), (429, "es_rejected_execution_exception"))
                    : BulkResponse((201, null)));
            });

        var service = NewService();
        await service.BulkIndexPageAsync(mockClient.Object, "deeplynx-records-20261013120000",
            new List<SearchRecordDocument> { Doc(1), Doc(2) }, version: 1, CancellationToken.None);

        Assert.Equal(2, callCount);
        Assert.Equal(new[] { 2, 1 }, seenPageSizes); // first call sends both docs, retry sends only the failed one
    }

    [Fact]
    public async Task BulkIndexPageAsync_NonRetryableMappingError_ThrowsImmediatelyWithoutRetrying()
    {
        var mockClient = new Mock<IOpenSearchLowLevelClient>();
        var callCount = 0;
        mockClient
            .Setup(c => c.BulkAsync<DynamicResponse>(It.IsAny<string>(), It.IsAny<PostData>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return BulkResponse((400, "mapper_parsing_exception"));
            });

        var service = NewService();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.BulkIndexPageAsync(mockClient.Object, "deeplynx-records-20261013120000",
                new List<SearchRecordDocument> { Doc(1) }, version: 1, CancellationToken.None));

        Assert.Equal(1, callCount);
    }

    [Fact]
    public async Task BulkIndexPageAsync_ExhaustsRetriesOnPersistentRejection_ThrowsAfterMaxAttempts()
    {
        var mockClient = new Mock<IOpenSearchLowLevelClient>();
        var callCount = 0;
        mockClient
            .Setup(c => c.BulkAsync<DynamicResponse>(It.IsAny<string>(), It.IsAny<PostData>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                callCount++;
                return BulkResponse((429, "es_rejected_execution_exception"));
            });

        var service = NewService();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.BulkIndexPageAsync(mockClient.Object, "deeplynx-records-20261013120000",
                new List<SearchRecordDocument> { Doc(1) }, version: 1, CancellationToken.None));

        Assert.Equal(5, callCount); // BulkMaxAttempts
    }
}
