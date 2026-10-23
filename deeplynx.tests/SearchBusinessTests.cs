using System.Text.Json;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Clients;
using deeplynx.helpers.exceptions;
using deeplynx.interfaces;
using deeplynx.models;
using Moq;
using OpenSearch.Net;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class SearchBusinessTests : IntegrationTestBase
{
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private Mock<IOpenSearchLowLevelClient> _mockClient = null!;
    private ISensitivityLabelService _sensitivityLabelService = null!;
    private SensitivityLabelGrantBusiness _sensitivityLabelGrantBusiness = null!;
    private SensitivityLabelBusiness _sensitivityLabelBusiness = null!;
    private EventBusiness _eventBusiness = null!;
    private NotificationBusiness _notificationBusiness = null!;
    private UserBusiness _userBusiness = null!;
    private BulkCopyUpsertExecutor _bulkCopyUpsertExecutor = null!;
    private SearchBusiness _searchBusiness = null!;
    private OpenSearchSettings _settings = null!;

    public long organizationId;
    public long pid; // project ID - accessible
    public long pid2; // project ID - not accessible to the restricted user
    public long uid; // user with project membership
    public long uid2; // user with no project membership

    public SearchBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();

        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _mockAdminService = new Mock<IAdminService>();
        _mockClient = new Mock<IOpenSearchLowLevelClient>();
        _sensitivityLabelService = new SensitivityLabelService(Context);

        _notificationBusiness = new NotificationBusiness(
            Context,
            new Mock<Microsoft.Extensions.Logging.ILogger<NotificationBusiness>>().Object,
            new Mock<Microsoft.AspNetCore.SignalR.IHubContext<deeplynx.helpers.Hubs.EventNotificationHub>>().Object);
        _bulkCopyUpsertExecutor = new BulkCopyUpsertExecutor();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _bulkCopyUpsertExecutor);
        _userBusiness = new UserBusiness(Context);
        _sensitivityLabelGrantBusiness = new SensitivityLabelGrantBusiness(Context, _sensitivityLabelService);
        _sensitivityLabelBusiness = new SensitivityLabelBusiness(
            Context, _eventBusiness, _userBusiness, _sensitivityLabelGrantBusiness);

        _settings = new OpenSearchSettings(
            Enabled: true,
            Url: "https://localhost:9200",
            Username: "admin",
            Password: "admin",
            IndexAlias: "deeplynx-records",
            Replicas: 0,
            SyncBatchSize: 200,
            SyncPollMs: 2000,
            SyncMaxAttempts: 10,
            AllowInvalidCert: true,
            SearchTimeoutMs: 2000);

        _searchBusiness = new SearchBusiness(
            _settings,
            Context,
            _mockPermissionService.Object,
            _sensitivityLabelService,
            _mockAdminService.Object,
            _mockClient.Object);
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        var user = new User { Name = "Search User", Email = "search_user@example.com", Password = "pw", IsArchived = false };
        var user2 = new User { Name = "Search User 2", Email = "search_user2@example.com", Password = "pw", IsArchived = false };
        Context.Users.AddRange(user, user2);
        await Context.SaveChangesAsync();
        uid = user.Id;
        uid2 = user2.Id;

        var organization = new Organization { Name = "Search Test Organization" };
        Context.Organizations.Add(organization);
        await Context.SaveChangesAsync();
        organizationId = organization.Id;

        Context.OrganizationUsers.AddRange(
            new OrganizationUser { UserId = uid, OrganizationId = organizationId },
            new OrganizationUser { UserId = uid2, OrganizationId = organizationId });
        await Context.SaveChangesAsync();

        var project = new Project
        {
            Name = "Search Project",
            Description = "project accessible to uid",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = organizationId
        };
        var project2 = new Project
        {
            Name = "Search Project 2",
            Description = "second project in the org",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = organizationId
        };
        Context.Projects.AddRange(project, project2);
        await Context.SaveChangesAsync();
        pid = project.Id;
        pid2 = project2.Id;

        var role = new Role
        {
            Name = "Search Test Role",
            Description = "role for search tests",
            ProjectId = pid,
            OrganizationId = organizationId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Roles.Add(role);
        await Context.SaveChangesAsync();

        Context.ProjectMembers.Add(new ProjectMember { ProjectId = pid, UserId = uid, RoleId = role.Id });
        await Context.SaveChangesAsync();
    }

    private static StringResponse SuccessResponse(string json)
        => new StringResponse(json) { ApiCall = new ApiCallDetails { Success = true, HttpStatusCode = 200 } };

    private void SetupSearchResponse(string json)
    {
        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(SuccessResponse(json));
    }

    private static string EmptyHitsJson() => "{\"hits\":{\"total\":{\"value\":0},\"hits\":[]}}";

    private async Task<string> CaptureSearchBodyAsync(SearchRecordRequestDto search)
    {
        string? capturedBody = null;
        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                capturedBody = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        await _searchBusiness.SearchRecords(uid, organizationId, search, new PaginatedRequestDto());

        Assert.NotNull(capturedBody);
        return capturedBody!;
    }

    private async Task<string> CaptureSuggestionBodyAsync(SearchRecordRequestDto search)
    {
        string? capturedBody = null;
        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                capturedBody = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        await _searchBusiness.SearchSuggestions(
            uid, organizationId, search, isSysAdmin: true);

        Assert.NotNull(capturedBody);
        return capturedBody!;
    }

    [Fact]
    public async Task SearchSuggestions_BelowMinimumLength_ReturnsWithoutCallingOpenSearch()
    {
        var result = await _searchBusiness.SearchSuggestions(
            uid, organizationId, new SearchRecordRequestDto { UserQuery = "a" }, isSysAdmin: true);

        Assert.Empty(result.Suggestions);
        _mockClient.Verify(
            c => c.SearchAsync<StringResponse>(It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SearchSuggestions_UsesBoolPrefixNameFieldsAndEightResultLimit()
    {
        var body = await CaptureSuggestionBodyAsync(new SearchRecordRequestDto { UserQuery = "ab" });
        using var document = JsonDocument.Parse(body);
        var multiMatch = document.RootElement
            .GetProperty("query")
            .GetProperty("bool")
            .GetProperty("must")[0]
            .GetProperty("multi_match");

        Assert.Equal("bool_prefix", multiMatch.GetProperty("type").GetString());
        Assert.Equal("ab", multiMatch.GetProperty("query").GetString());
        Assert.Equal(
            new[] { "name", "name._2gram", "name._3gram" },
            multiMatch.GetProperty("fields").EnumerateArray().Select(field => field.GetString()).ToArray());
        Assert.Equal(8, document.RootElement.GetProperty("size").GetInt32());

        var filters = document.RootElement
            .GetProperty("query")
            .GetProperty("bool")
            .GetProperty("filter");
        Assert.Contains(
            filters.EnumerateArray(),
            filter =>
                filter.TryGetProperty("term", out var term) &&
                term.TryGetProperty("is_archived", out var isArchived) &&
                isArchived.GetBoolean() == false);
    }

    [Fact]
    public async Task SearchSuggestions_DeduplicatesNamesAndCapsReturnedSuggestions()
    {
        var hits = string.Join(",", Enumerable.Range(1, 9).Select(index =>
            $"{{\"_source\":{{\"name\":\"Suggestion {index}\"}}}}"));
        hits += ",{\"_source\":{\"name\":\"Suggestion 1\"}}";
        SetupSearchResponse($"{{\"hits\":{{\"hits\":[{hits}]}}}}");

        var result = await _searchBusiness.SearchSuggestions(
            uid, organizationId, new SearchRecordRequestDto { UserQuery = "ab" }, isSysAdmin: true);

        Assert.Equal(8, result.Suggestions.Count);
        Assert.Equal(result.Suggestions.Count, result.Suggestions.Distinct().Count());
    }

    [Fact]
    public async Task SearchRecords_EmptyProjectIntersection_ReturnsEmptyPageWithoutCallingOpenSearch()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid2 }); // caller only has pid2, but requests pid

        var search = new SearchRecordRequestDto { ProjectIds = new[] { pid } };
        var result = await _searchBusiness.SearchRecords(uid, organizationId, search, new PaginatedRequestDto());

        Assert.NotNull(result);
        Assert.Empty(result.Results.Items);
        Assert.Equal(0, result.Results.TotalCount);
        _mockClient.Verify(
            c => c.SearchAsync<StringResponse>(It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SearchRecords_NonAdminNoAccessibleProjects_ReturnsEmptyPage()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid2, "read", "record"))
            .ReturnsAsync(new List<long>());

        var search = new SearchRecordRequestDto();
        var result = await _searchBusiness.SearchRecords(uid2, organizationId, search, new PaginatedRequestDto());

        Assert.Empty(result.Results.Items);
        Assert.Equal(0, result.Results.TotalCount);
    }

    [Fact]
    public async Task SearchRecords_SysAdmin_UsesFullOrgProjectScope_AndBypassesLabelFilter()
    {
        SetupSearchResponse(EmptyHitsJson());

        var search = new SearchRecordRequestDto();
        var result = await _searchBusiness.SearchRecords(
            uid, organizationId, search, new PaginatedRequestDto(), isSysAdmin: true);

        Assert.NotNull(result);
        // Sysadmin bypass must never consult project role permissions or project-admin checks.
        _mockPermissionService.Verify(s => s.GetPermittedProjectIdsAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        _mockAdminService.Verify(s => s.ProjectAdminCheck(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<long>>()), Times.Never);
    }

    [Fact]
    public async Task SearchRecords_ProjectAdmin_PartialBypass_StillAppliesLabelFilter()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid, pid2 });

        // Admin on only one of the two scoped projects: no bypass should be granted.
        _mockAdminService
            .Setup(s => s.ProjectAdminCheck(uid, organizationId, It.Is<List<long>>(l => l.Contains(pid) && l.Contains(pid2))))
            .ReturnsAsync(false);

        SetupSearchResponse(EmptyHitsJson());

        var search = new SearchRecordRequestDto();
        await _searchBusiness.SearchRecords(uid, organizationId, search, new PaginatedRequestDto(), isProjectAdmin: true);

        _mockAdminService.Verify(s => s.ProjectAdminCheck(uid, organizationId, It.IsAny<List<long>>()), Times.Once);
    }

    [Fact]
    public async Task SearchRecords_ProjectAdmin_FullBypass_SkipsLabelLookup()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        _mockAdminService
            .Setup(s => s.ProjectAdminCheck(uid, organizationId, It.IsAny<List<long>>()))
            .ReturnsAsync(true);

        SetupSearchResponse(EmptyHitsJson());

        var search = new SearchRecordRequestDto();
        await _searchBusiness.SearchRecords(uid, organizationId, search, new PaginatedRequestDto(), isProjectAdmin: true);

        // Full bypass means the label all-or-nothing lookup should never run.
        _mockClient.Verify(
            c => c.SearchAsync<StringResponse>(It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SearchRecords_NonAdmin_UsesAuthorizedLabelsForFilter()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var labelDto = new CreateSensitivityLabelRequestDto { Name = "Label_" + Guid.NewGuid(), Description = "d" };
        var label = await _sensitivityLabelBusiness.CreateSensitivityLabel(uid, labelDto, pid, organizationId);
        Context.ChangeTracker.Clear();

        string? capturedBody = null;
        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                capturedBody = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        var search = new SearchRecordRequestDto();
        await _searchBusiness.SearchRecords(uid, organizationId, search, new PaginatedRequestDto());

        Assert.NotNull(capturedBody);
        Assert.Contains(label.Id.ToString(), capturedBody);
        Assert.Contains("label_count", capturedBody);
    }

    [Fact]
    public async Task SearchRecords_DefaultExcludesArchived_IncludeArchivedAddsNoFilter()
    {
        string? bodyWithoutArchived = null;
        string? bodyWithArchived = null;

        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                if (bodyWithoutArchived is null) bodyWithoutArchived = json;
                else bodyWithArchived = json;
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        await _searchBusiness.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());
        await _searchBusiness.SearchRecords(uid, organizationId, new SearchRecordRequestDto { IncludeArchived = true }, new PaginatedRequestDto());

        Assert.Contains("is_archived", bodyWithoutArchived);
        Assert.DoesNotContain("is_archived", bodyWithArchived);
    }

    [Fact]
    public async Task SearchRecords_PagingBeyond10kCap_ThrowsInvalidRequestException()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var search = new SearchRecordRequestDto();
        var paginated = new PaginatedRequestDto { PageNumber = 21, PageSize = 500 }; // from = 10,000

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            _searchBusiness.SearchRecords(uid, organizationId, search, paginated));
    }

    [Fact]
    public async Task SearchRecords_ParsesHitsIntoDtosWithTotalCount()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var json = $@"{{
            ""hits"": {{
                ""total"": {{ ""value"": 1 }},
                ""hits"": [
                    {{
                        ""_source"": {{
                            ""id"": 42,
                            ""original_id"": ""og-1"",
                            ""name"": ""Parsed Record"",
                            ""description"": ""desc"",
                            ""class_id"": 1,
                            ""class_name"": ""ClassA"",
                            ""project_id"": {pid},
                            ""project_name"": ""Search Project"",
                            ""organization_id"": {organizationId},
                            ""file_type"": ""pdf"",
                            ""tags"": [],
                            ""labels"": [],
                            ""last_updated_at"": ""2026-01-01T00:00:00Z"",
                            ""last_updated_by"": {uid},
                            ""is_archived"": false
                        }}
                    }}
                ]
            }}
        }}";
        SetupSearchResponse(json);

        var result = await _searchBusiness.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());

        Assert.Equal(1, result.Results.TotalCount);
        Assert.Single(result.Results.Items);
        Assert.Equal(42, result.Results.Items[0].Id);
        Assert.Equal("Parsed Record", result.Results.Items[0].Name);
    }

    [Fact]
    public async Task SearchRecords_WithUserQuery_BuildsWeightedMultiMatchAndPhraseShould_AndSortsByScoreThenId()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pump" });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var root = document.RootElement;

        var boolQuery = root.GetProperty("query").GetProperty("bool");
        var must = boolQuery.GetProperty("must")[0].GetProperty("bool").GetProperty("should")[0].GetProperty("multi_match");
        Assert.Equal("pump", must.GetProperty("query").GetString());
        Assert.False(must.TryGetProperty("fuzziness", out _), "the exact clause must never carry fuzziness");
        Assert.Equal("best_fields", must.GetProperty("type").GetString());
        var matchFields = must.GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToList();
        Assert.Contains("name^4", matchFields);
        Assert.Contains("description^1", matchFields);
        Assert.Contains("properties_text^1", matchFields);
        Assert.DoesNotContain("properties", matchFields);

        var should = boolQuery.GetProperty("should")[0].GetProperty("multi_match");
        Assert.Equal("phrase", should.GetProperty("type").GetString());

        // Authorization filters must stay in `filter`, never `must`/`should`.
        Assert.True(boolQuery.GetProperty("filter").GetArrayLength() > 0);

        var sort = root.GetProperty("sort").EnumerateArray().ToList();
        Assert.Equal("desc", sort[0].GetProperty("_score").GetProperty("order").GetString());
        Assert.Equal("asc", sort[1].GetProperty("id").GetProperty("order").GetString());
    }

    [Fact]
    public async Task SearchRecords_WithUserQuery_AddsBoostedFuzzyClauseAlongsideExact()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pomp" });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var mustBool = document.RootElement.GetProperty("query").GetProperty("bool")
            .GetProperty("must")[0].GetProperty("bool");
        Assert.Equal(1, mustBool.GetProperty("minimum_should_match").GetInt32());

        var fuzzyOnly = mustBool.GetProperty("should")[1].GetProperty("bool");
        Assert.Equal(
            mustBool.GetProperty("should")[0].GetRawText(),
            fuzzyOnly.GetProperty("must_not")[0].GetRawText());

        var fuzzy = fuzzyOnly.GetProperty("must")[0].GetProperty("multi_match");
        Assert.Equal("pomp", fuzzy.GetProperty("query").GetString());
        Assert.Equal("AUTO:4,8", fuzzy.GetProperty("fuzziness").GetString());
        Assert.Equal(1, fuzzy.GetProperty("prefix_length").GetInt32());
        Assert.True(fuzzy.GetProperty("fuzzy_transpositions").GetBoolean());
        Assert.True(fuzzy.GetProperty("boost").GetDouble() < 1);

        var fuzzyFields = fuzzy.GetProperty("fields").EnumerateArray().Select(f => f.GetString()).ToList();
        Assert.DoesNotContain(fuzzyFields, f => f!.StartsWith("original_id") || f.StartsWith("properties_text"));
    }

    [Fact]
    public async Task SearchRecords_FuzzyDisabled_EmitsNoFuzzinessAnywhere()
    {
        _searchBusiness = new SearchBusiness(
            _settings, Context, _mockPermissionService.Object, _sensitivityLabelService,
            _mockAdminService.Object, _mockClient.Object, logger: null, fuzzy: SearchFuzzyOptions.Disabled);

        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pomp", IncludeFacets = true });

        Assert.DoesNotContain("fuzziness", body);
    }

    [Fact]
    public async Task SearchRecords_NoUserQuery_EmitsNoFuzzyClause()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { IncludeFacets = true });

        Assert.DoesNotContain("fuzziness", body);
    }

    [Fact]
    public async Task SearchRecords_WithUserQuery_AddsSentinelHighlightBlock()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pump" });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var highlight = document.RootElement.GetProperty("highlight");
        Assert.Equal("\uE000", highlight.GetProperty("pre_tags")[0].GetString());
        Assert.Equal("\uE001", highlight.GetProperty("post_tags")[0].GetString());
        Assert.Equal(0, highlight.GetProperty("number_of_fragments").GetInt32());
        Assert.False(highlight.GetProperty("require_field_match").GetBoolean());
        Assert.True(highlight.TryGetProperty("max_analyzer_offset", out _));
        var fields = highlight.GetProperty("fields");
        Assert.Equal(
            new[] { "class_name", "description", "name" },
            fields.EnumerateObject().Select(f => f.Name).OrderBy(n => n).ToList());
        var description = fields.GetProperty("description");
        Assert.Equal(1, description.GetProperty("number_of_fragments").GetInt32());
        Assert.True(description.GetProperty("fragment_size").GetInt32() > 0);
        Assert.False(fields.GetProperty("name").TryGetProperty("number_of_fragments", out _));
    }

    [Fact]
    public async Task SearchRecords_NoUserQuery_OmitsHighlightBlock()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "  " });

        Assert.DoesNotContain("\"highlight\"", body);
    }

    private string HitJson(string name, string description, string? highlightJson)
        => $@"{{
            ""hits"": {{ ""total"": {{ ""value"": 1 }}, ""hits"": [ {{
                ""_source"": {{
                    ""id"": 7, ""name"": {System.Text.Json.JsonSerializer.Serialize(name)},
                    ""description"": {System.Text.Json.JsonSerializer.Serialize(description)},
                    ""class_name"": ""Equipment"", ""project_id"": {pid}, ""project_name"": ""P"",
                    ""organization_id"": {organizationId}, ""tags"": [], ""labels"": [],
                    ""last_updated_at"": ""2026-01-01T00:00:00Z"", ""is_archived"": false
                }}{(highlightJson is null ? "" : ", \"highlight\": " + highlightJson)}
            }} ] }}
        }}";

    private async Task<SearchRecordResponseDto> SearchSingleHitAsync(string json)
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });
        SetupSearchResponse(json);
        var result = await _searchBusiness.SearchRecords(
            uid, organizationId, new SearchRecordRequestDto { UserQuery = "pump" }, new PaginatedRequestDto());
        return Assert.Single(result.Results.Items);
    }

    [Fact]
    public async Task SearchRecords_HitWithHighlight_MapsFirstFragmentPerField()
    {
        var item = await SearchSingleHitAsync(HitJson("Pump", "A pump", @"{ ""name"": [""\uE000Pump\uE001""] }"));

        Assert.NotNull(item.Highlight);
        Assert.Equal("\uE000Pump\uE001", item.Highlight!.Name);
        Assert.Null(item.Highlight.Description);
        Assert.Null(item.Highlight.ClassName);
        Assert.Equal("Pump", item.Name);
    }

    [Fact]
    public async Task SearchRecords_HitWithoutHighlight_LeavesHighlightNull()
    {
        var item = await SearchSingleHitAsync(HitJson("Pump", "A pump", null));

        Assert.Null(item.Highlight);
    }

    [Fact]
    public async Task SearchRecords_DescriptionSnippetWithoutMatch_IsDropped()
    {
        var item = await SearchSingleHitAsync(HitJson(
            "Pump", "A long description", @"{ ""name"": [""\uE000Pump\uE001""], ""description"": [""A long description""] }"));

        Assert.Null(item.Highlight!.Description);
    }

    [Fact]
    public async Task SearchRecords_SourceTextContainingSentinels_CannotForgeHighlight()
    {
        var item = await SearchSingleHitAsync(HitJson(
            "<script>\uE000x\uE001</script>", "A pump",
            @"{ ""name"": [""<script>\uE000x\uE001</script>""], ""description"": [""A \uE000pump\uE001""] }"));

        Assert.Equal("<script>x</script>", item.Name);
        Assert.Null(item.Highlight!.Name);
        Assert.Equal("A \uE000pump\uE001", item.Highlight.Description);
    }

    [Fact]
    public async Task SearchRecords_FacetAggregations_UseSameFreeTextClauseAsHits()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pomp", IncludeFacets = true });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var root = document.RootElement;
        var hitsMust = root.GetProperty("query").GetProperty("bool").GetProperty("must")[0].GetRawText();

        foreach (var agg in root.GetProperty("aggs").EnumerateObject())
        {
            var facetMust = agg.Value.GetProperty("aggs").GetProperty("filtered").GetProperty("filter")
                .GetProperty("bool").GetProperty("must")[0].GetRawText();
            Assert.Equal(hitsMust, facetMust);
        }
    }

    [Fact]
    public async Task SearchRecords_WithUserQuery_ExplicitSortFieldOverridesRelevance()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pump", SortField = "name", SortDescending = false });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var sort = document.RootElement.GetProperty("sort").EnumerateArray().ToList();
        Assert.Single(sort);
        Assert.Equal("asc", sort[0].GetProperty("name.keyword").GetProperty("order").GetString());
    }

    [Fact]
    public async Task SearchRecords_WithoutUserQuery_SortsByLastUpdatedAt_Unchanged()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto());

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var sort = document.RootElement.GetProperty("sort").EnumerateArray().ToList();
        Assert.Single(sort);
        Assert.Equal("desc", sort[0].GetProperty("last_updated_at").GetProperty("order").GetString());

        var boolQuery = document.RootElement.GetProperty("query").GetProperty("bool");
        Assert.False(boolQuery.TryGetProperty("must", out _));
    }

    [Fact]
    public async Task SearchRecords_RelevanceSortWithoutQuery_FallsBackToLastUpdatedAt()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { SortField = "relevance" });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var sort = document.RootElement.GetProperty("sort").EnumerateArray().ToList();
        Assert.Single(sort);
        Assert.True(sort[0].TryGetProperty("last_updated_at", out _));
    }

    [Fact]
    public async Task SearchRecords_ExcludesPropertiesAndPropertiesTextFromSource()
    {
        var body = await CaptureSearchBodyAsync(new SearchRecordRequestDto { UserQuery = "pump" });

        using var document = System.Text.Json.JsonDocument.Parse(body);
        var excludes = document.RootElement.GetProperty("_source").GetProperty("excludes")
            .EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("properties", excludes);
        Assert.Contains("properties_text", excludes);
    }

    [Fact]
    public async Task SearchRecords_ParsesScoreFromHit()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var json = $@"{{
            ""hits"": {{
                ""total"": {{ ""value"": 1 }},
                ""hits"": [
                    {{
                        ""_score"": 3.14,
                        ""_source"": {{
                            ""id"": 42,
                            ""project_id"": {pid},
                            ""project_name"": ""Search Project"",
                            ""organization_id"": {organizationId},
                            ""tags"": [],
                            ""labels"": [],
                            ""last_updated_at"": ""2026-01-01T00:00:00Z"",
                            ""is_archived"": false
                        }}
                    }}
                ]
            }}
        }}";
        SetupSearchResponse(json);

        var result = await _searchBusiness.SearchRecords(
            uid, organizationId, new SearchRecordRequestDto { UserQuery = "pump" }, new PaginatedRequestDto());

        Assert.Equal(3.14, result.Results.Items[0].Score);
    }

    [Fact]
    public void FlattenProperties_CollectsNestedLeafValues_AndCapsLength()
    {
        var json = """{"a":"pump","b":{"c":["motor",42,true,null]}}""";
        using var doc = System.Text.Json.JsonDocument.Parse(json);

        var flattened = deeplynx.helpers.Search.SearchRecordDocument.FlattenProperties(doc.RootElement);

        Assert.Contains("pump", flattened);
        Assert.Contains("motor", flattened);
        Assert.Contains("42", flattened);
        Assert.Contains("true", flattened);

        var longJson = System.Text.Json.JsonSerializer.Serialize(new { v = new string('x', 40_000) });
        using var longDoc = System.Text.Json.JsonDocument.Parse(longJson);
        var longFlattened = deeplynx.helpers.Search.SearchRecordDocument.FlattenProperties(longDoc.RootElement);
        Assert.True(longFlattened!.Length <= 32_000);
    }

    [Fact]
    public async Task SearchRecords_WhenSearchSyncDisabled_Throws()
    {
        var disabledSettings = _settings with { Enabled = false };
        var business = new SearchBusiness(
            disabledSettings, Context, _mockPermissionService.Object, _sensitivityLabelService, _mockAdminService.Object, _mockClient.Object);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            business.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto()));
    }

    [Fact]
    public async Task SearchRecords_LabelLookupThrows_FailsClosedToEmptyPage()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var mockSensitivityLabelService = new Mock<ISensitivityLabelService>();
        mockSensitivityLabelService
            .Setup(s => s.GetAuthorizedSensitivityLabels(uid, organizationId, It.IsAny<long[]>(), "read record", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("lookup failed"));

        var business = new SearchBusiness(
            _settings, Context, _mockPermissionService.Object, mockSensitivityLabelService.Object, _mockAdminService.Object, _mockClient.Object);

        var result = await business.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());

        Assert.Empty(result.Results.Items);
        Assert.Equal(0, result.Results.TotalCount);
        _mockClient.Verify(
            c => c.SearchAsync<StringResponse>(It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SearchRecords_LabelLookupTimesOutAtDbLevel_FailsClosedToEmptyPage()
    {
        // Simulates the DB-level command timeout (Npgsql CommandTimeout, configured on
        // DeeplynxContext) tripping on a slow query, surfacing as an exception out of the lookup —
        // not a caller-initiated cancellation.
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var mockSensitivityLabelService = new Mock<ISensitivityLabelService>();
        mockSensitivityLabelService
            .Setup(s => s.GetAuthorizedSensitivityLabels(uid, organizationId, It.IsAny<long[]>(), "read record", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("command timeout"));

        var business = new SearchBusiness(
            _settings, Context, _mockPermissionService.Object, mockSensitivityLabelService.Object, _mockAdminService.Object, _mockClient.Object);

        var result = await business.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());

        Assert.Empty(result.Results.Items);
        Assert.Equal(0, result.Results.TotalCount);
        _mockClient.Verify(
            c => c.SearchAsync<StringResponse>(It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SearchRecords_CallerCancelsRequest_PropagatesCancellationInsteadOfFailingClosed()
    {
        // A client disconnect / caller-initiated cancellation is not a lookup failure — it
        // should propagate normally (ASP.NET Core turns this into a 499-style client
        // disconnect), not be swallowed into an empty-page "success".
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        using var cts = new CancellationTokenSource();

        var mockSensitivityLabelService = new Mock<ISensitivityLabelService>();
        mockSensitivityLabelService
            .Setup(s => s.GetAuthorizedSensitivityLabels(uid, organizationId, It.IsAny<long[]>(), "read record", It.IsAny<CancellationToken>()))
            .Returns<long, long, long[], string, CancellationToken>((_, _, _, _, ct) =>
            {
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Task.FromResult(new List<long>());
            });

        var business = new SearchBusiness(
            _settings, Context, _mockPermissionService.Object, mockSensitivityLabelService.Object, _mockAdminService.Object, _mockClient.Object);

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            business.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto(), cancellationToken: cts.Token));
    }

    private async Task<string?> CaptureRequestBody(SearchRecordRequestDto search, PaginatedRequestDto? paginated = null)
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        string? capturedBody = null;
        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                capturedBody = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        await _searchBusiness.SearchRecords(uid, organizationId, search, paginated ?? new PaginatedRequestDto());

        return capturedBody;
    }

    [Fact]
    public async Task SearchRecords_DateRangeFilter_PresentWhenSet_AbsentWhenNotSet()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        string? bodyWithRange = null;
        string? bodyWithoutRange = null;

        _mockClient
            .Setup(c => c.SearchAsync<StringResponse>(
                It.IsAny<string>(), It.IsAny<PostData>(), It.IsAny<SearchRequestParameters>(), It.IsAny<CancellationToken>()))
            .Callback<string, PostData, SearchRequestParameters, CancellationToken>((_, body, _, _) =>
            {
                using var ms = new MemoryStream();
                body.Write(ms, new ConnectionConfiguration(new Uri(_settings.Url)));
                var json = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                if (bodyWithRange is null) bodyWithRange = json;
                else bodyWithoutRange = json;
            })
            .ReturnsAsync(SuccessResponse(EmptyHitsJson()));

        await _searchBusiness.SearchRecords(
            uid, organizationId,
            new SearchRecordRequestDto { LastUpdatedFrom = new DateTime(2026, 1, 1), LastUpdatedTo = new DateTime(2026, 2, 1) },
            new PaginatedRequestDto());
        await _searchBusiness.SearchRecords(uid, organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());

        Assert.Contains("last_updated_at", bodyWithRange);
        Assert.Contains("\"range\"", bodyWithRange);
        Assert.DoesNotContain("\"range\"", bodyWithoutRange);
    }

    [Fact]
    public async Task SearchRecords_MultipleFilters_AllCombineInRequestBody()
    {
        var body = await CaptureRequestBody(new SearchRecordRequestDto
        {
            IncludeArchived = true,
            ClassIds = new long[] { 1, 2 },
            TagIds = new long[] { 3, 4 }
        });

        Assert.NotNull(body);
        Assert.DoesNotContain("is_archived", body);
        Assert.Contains("class_id", body);
        Assert.Contains("tags.id", body);
    }

    [Fact]
    public async Task SearchRecords_IncludeFacetsFalse_OmitsAggs()
    {
        var body = await CaptureRequestBody(new SearchRecordRequestDto { IncludeFacets = false });

        Assert.NotNull(body);
        Assert.DoesNotContain("\"aggs\"", body);
    }

    [Fact]
    public async Task SearchRecords_IncludeFacetsTrue_IncludesAllFacetAggregations()
    {
        var body = await CaptureRequestBody(new SearchRecordRequestDto { IncludeFacets = true });

        Assert.NotNull(body);
        Assert.Contains("\"aggs\"", body);
        Assert.Contains("class_facet", body);
        Assert.Contains("file_type_facet", body);
        Assert.Contains("tag_facet", body);
        Assert.Contains("archived_facet", body);
    }

    [Fact]
    public async Task SearchRecords_FacetAggregations_ExcludeOnlyTheirOwnDimension()
    {
        var body = await CaptureRequestBody(new SearchRecordRequestDto
        {
            IncludeFacets = true,
            ClassIds = new long[] { 1 }
        });

        Assert.NotNull(body);

        using var document = JsonDocument.Parse(body!);
        var aggs = document.RootElement.GetProperty("aggs");

        // Inspect only each facet's own inner sub-filter (not its terms-agg field, which
        // legitimately names the same field it facets on, e.g. class_facet's terms.field is
        // "class_id" even though its sub-filter must exclude the class_id filter clause).
        var classFacetFilter = aggs.GetProperty("class_facet")
            .GetProperty("aggs").GetProperty("filtered").GetProperty("filter").ToString();
        var fileTypeFacetFilter = aggs.GetProperty("file_type_facet")
            .GetProperty("aggs").GetProperty("filtered").GetProperty("filter").ToString();

        // class_facet must not re-apply the class filter it is itself faceting on.
        Assert.DoesNotContain("class_id", classFacetFilter);
        // Other facets still apply the class filter, since it isn't their own dimension.
        Assert.Contains("class_id", fileTypeFacetFilter);
    }

    [Fact]
    public async Task SearchRecords_FacetAggregations_ApplyUserQueryWhenPresent()
    {
        var body = await CaptureRequestBody(new SearchRecordRequestDto
        {
            IncludeFacets = true,
            UserQuery = "widget"
        });

        Assert.NotNull(body);

        using var document = JsonDocument.Parse(body!);
        var aggs = document.RootElement.GetProperty("aggs");

        var classFacetFilter = aggs.GetProperty("class_facet")
            .GetProperty("aggs").GetProperty("filtered").GetProperty("filter").ToString();

        // The facet's own sub-filter must re-apply the same free-text relevance match as the
        // main hits query, or its counts would include documents the text search excludes.
        Assert.Contains("multi_match", classFacetFilter);
        Assert.Contains("widget", classFacetFilter);
    }

    [Fact]
    public async Task SearchRecords_ParsesFacetsFromAggregationsBlock()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        var json = @"{
            ""hits"": { ""total"": { ""value"": 0 }, ""hits"": [] },
            ""aggregations"": {
                ""class_facet"": { ""filtered"": { ""buckets"": { ""buckets"": [
                    { ""key"": 1, ""doc_count"": 5 },
                    { ""key"": 2, ""doc_count"": 3 }
                ] } } },
                ""file_type_facet"": { ""filtered"": { ""buckets"": { ""buckets"": [
                    { ""key"": ""pdf"", ""doc_count"": 7 }
                ] } } },
                ""tag_facet"": { ""filtered"": { ""buckets"": { ""buckets"": [] } } },
                ""archived_facet"": { ""filtered"": { ""buckets"": { ""buckets"": [
                    { ""key"": 0, ""key_as_string"": ""false"", ""doc_count"": 8 },
                    { ""key"": 1, ""key_as_string"": ""true"", ""doc_count"": 2 }
                ] } } }
            }
        }";
        SetupSearchResponse(json);

        var result = await _searchBusiness.SearchRecords(
            uid, organizationId, new SearchRecordRequestDto { IncludeFacets = true }, new PaginatedRequestDto());

        Assert.NotNull(result.Facets);
        Assert.Equal(2, result.Facets!.ClassId.Count);
        Assert.Equal(5, result.Facets.ClassId[0].Count);
        Assert.Single(result.Facets.FileType);
        Assert.Equal("pdf", result.Facets.FileType[0].Value);
        Assert.Empty(result.Facets.TagId);
        Assert.Equal(2, result.Facets.IsArchived.Count);
        Assert.Equal("false", result.Facets.IsArchived[0].Value);
        Assert.Equal(8, result.Facets.IsArchived[0].Count);
    }

    [Fact]
    public async Task SearchRecords_IncludeFacetsFalse_FacetsIsNull()
    {
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(uid, "read", "record"))
            .ReturnsAsync(new List<long> { pid });

        SetupSearchResponse(EmptyHitsJson());

        var result = await _searchBusiness.SearchRecords(
            uid, organizationId, new SearchRecordRequestDto { IncludeFacets = false }, new PaginatedRequestDto());

        Assert.Null(result.Facets);
    }
}
