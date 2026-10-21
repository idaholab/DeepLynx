using System.Text;
using System.Text.Json;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Search;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Moq;
using OpenSearch.Net;
using Record = deeplynx.datalayer.Models.Record;

namespace deeplynx.tests.Search.Permissions;

/// <summary>
/// Verifies the search permission filter end-to-end against a real OpenSearch index, so the
/// actual set of records returned to a user is asserted directly - not just the shape of the
/// outgoing OpenSearch query, which is what the mocked-client unit tests in
/// <see cref="SearchBusinessTests"/> cover. 
/// </summary>
[Collection("Search Permission Collection")]
public class SearchPermissionFilteringTests : IAsyncLifetime
{
    private const string ReadRecordAction = "read record";

    private readonly SearchPermissionFixture _fixture;
    private SensitivityLabelService _sensitivityLabelService = null!;
    private SensitivityLabelGrantBusiness _labelGrantBusiness = null!;
    private SensitivityLabelBusiness _labelBusiness = null!;
    private EventBusiness _eventBusiness = null!;
    private NotificationBusiness _notificationBusiness = null!;
    private UserBusiness _userBusiness = null!;
    private BulkCopyUpsertExecutor _bulkCopyUpsertExecutor = null!;
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private SearchBusiness _searchBusiness = null!;

    private long _organizationId;
    private long _projectId;
    private long _roleId;
    private long _adminUserId;

    public SearchPermissionFilteringTests(SearchPermissionFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        await CleanDatabaseAsync();

        _sensitivityLabelService = new SensitivityLabelService(_fixture.Context);
        _notificationBusiness = new NotificationBusiness(
            _fixture.Context,
            new Mock<Microsoft.Extensions.Logging.ILogger<NotificationBusiness>>().Object,
            new Mock<Microsoft.AspNetCore.SignalR.IHubContext<deeplynx.helpers.Hubs.EventNotificationHub>>().Object);
        _bulkCopyUpsertExecutor = new BulkCopyUpsertExecutor();
        _eventBusiness = new EventBusiness(_fixture.Context, _notificationBusiness, _bulkCopyUpsertExecutor);
        _userBusiness = new UserBusiness(_fixture.Context);
        _labelGrantBusiness = new SensitivityLabelGrantBusiness(_fixture.Context, _sensitivityLabelService);
        _labelBusiness = new SensitivityLabelBusiness(
            _fixture.Context, _eventBusiness, _userBusiness, _labelGrantBusiness);

        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _mockAdminService = new Mock<IAdminService>();

        var organization = new Organization { Name = "Search Permission Test Org" };
        _fixture.Context.Organizations.Add(organization);
        await _fixture.Context.SaveChangesAsync();
        _organizationId = organization.Id;

        var now = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        var project = new Project
        {
            Name = "Search Permission Test Project",
            Description = "project for search permission filtering tests",
            LastUpdatedAt = now,
            OrganizationId = _organizationId
        };
        _fixture.Context.Projects.Add(project);
        await _fixture.Context.SaveChangesAsync();
        _projectId = project.Id;

        var dataSource = new DataSource
        {
            Name = "Search Permission Test Data Source",
            Description = "data source for search permission filtering tests",
            ProjectId = _projectId,
            LastUpdatedAt = now,
            OrganizationId = _organizationId
        };
        _fixture.Context.DataSources.Add(dataSource);
        await _fixture.Context.SaveChangesAsync();
        _dataSourceId = dataSource.Id;

        var role = new Role
        {
            Name = "Search Permission Test Role",
            Description = "role for search permission filtering tests",
            ProjectId = _projectId,
            OrganizationId = _organizationId,
            LastUpdatedAt = now
        };
        _fixture.Context.Roles.Add(role);
        await _fixture.Context.SaveChangesAsync();
        _roleId = role.Id;

        _adminUserId = await CreateUserAsync("Label Admin");

        // Every non-admin test user still needs project read-record access resolved; the
        // permission filter under test is the sensitivity-label filter, not the project-role
        // check, so every project-scoped lookup is given the single seeded project.
        _mockPermissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(It.IsAny<long>(), "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        _searchBusiness = new SearchBusiness(
            _fixture.Settings,
            _fixture.Context,
            _mockPermissionService.Object,
            _sensitivityLabelService,
            _mockAdminService.Object,
            _fixture.Client);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private long _dataSourceId;

    private async Task CleanDatabaseAsync()
    {
        await _fixture.Context.SensitivityLabelGrants.ExecuteDeleteAsync();
        await _fixture.Context.SensitivityLabels.ExecuteDeleteAsync();
        await _fixture.Context.Records.ExecuteDeleteAsync();
        await _fixture.Context.DataSources.ExecuteDeleteAsync();
        await _fixture.Context.ProjectMembers.ExecuteDeleteAsync();
        await _fixture.Context.Roles.ExecuteDeleteAsync();
        await _fixture.Context.Projects.ExecuteDeleteAsync();
        await _fixture.Context.OrganizationUsers.ExecuteDeleteAsync();
        await _fixture.Context.Users.ExecuteDeleteAsync();
        await _fixture.Context.Organizations.ExecuteDeleteAsync();
    }

    /// <summary>
    /// Creates a user and makes them a member of the seeded organization and project -
    /// <see cref="SensitivityLabelGrantBusiness.SetAccessForLabel"/> requires project membership
    /// before it will grant a label permission to a user.
    /// </summary>
    private async Task<long> CreateUserAsync(string name)
    {
        var user = new User { Name = name, Email = $"{name.ToLowerInvariant()}_{Guid.NewGuid():N}@example.com", Password = "pw", IsArchived = false };
        _fixture.Context.Users.Add(user);
        await _fixture.Context.SaveChangesAsync();

        _fixture.Context.OrganizationUsers.Add(new OrganizationUser { UserId = user.Id, OrganizationId = _organizationId });
        _fixture.Context.ProjectMembers.Add(new ProjectMember { ProjectId = _projectId, UserId = user.Id, RoleId = _roleId });
        await _fixture.Context.SaveChangesAsync();

        return user.Id;
    }

    /// <summary>
    /// Creates a label as the admin test user (who is auto-granted every permission action on
    /// creation - see <see cref="SensitivityLabelBusiness.CreateSensitivityLabel"/>), then
    /// grants "read record" on it to each of <paramref name="authorizedUserIds"/>.
    /// </summary>
    private async Task<long> CreateLabelAsync(string name, params long[] authorizedUserIds)
    {
        var label = await _labelBusiness.CreateSensitivityLabel(
            _adminUserId,
            new CreateSensitivityLabelRequestDto { Name = name + "_" + Guid.NewGuid().ToString("N")[..8], Description = "d" },
            _projectId,
            _organizationId);
        _fixture.Context.ChangeTracker.Clear();

        if (authorizedUserIds.Length > 0)
        {
            var readAction = await _fixture.Context.SensitivityLabelPermissionActions
                .FirstAsync(a => a.Name == ReadRecordAction);

            await _labelGrantBusiness.SetAccessForLabel(
                _adminUserId, label.Id, _organizationId, _projectId,
                new GrantLabelAccessDto { UserIds = authorizedUserIds, LabelPermissionIds = new[] { readAction.Id } });
        }

        return label.Id;
    }

    private async Task<Record> CreateRecordAsync(string name, params long[] labelIds)
    {
        var now = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        var record = new Record
        {
            OriginalId = Guid.NewGuid().ToString("N"),
            Name = name,
            Description = name,
            Properties = "{}",
            DataSourceId = _dataSourceId,
            ProjectId = _projectId,
            OrganizationId = _organizationId,
            LastUpdatedAt = now,
            IsArchived = false
        };
        _fixture.Context.Records.Add(record);
        await _fixture.Context.SaveChangesAsync();

        if (labelIds.Length > 0)
        {
            var labels = await _fixture.Context.SensitivityLabels
                .Where(l => labelIds.Contains(l.Id))
                .ToListAsync();
            foreach (var label in labels)
            {
                record.Labels.Add(label);
            }
            await _fixture.Context.SaveChangesAsync();
        }

        return record;
    }

    /// <summary>
    /// Reads the seeded records back through the same `deeplynx.search_records` view the
    /// production sync path uses (so `label_ids`/`label_count` are computed correctly from the
    /// `record_labels` join table, not hand-constructed) and bulk-indexes them.
    /// </summary>
    private async Task IndexRecordsAsync(IEnumerable<long> recordIds)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.PostgresConnectionString);
        await connection.OpenAsync();
        var documents = await SearchRecordReader.ReadAsync(connection, recordIds.ToList());

        var sb = new StringBuilder();
        foreach (var doc in documents)
        {
            sb.Append(JsonSerializer.Serialize(new { index = new { _index = _fixture.Settings.IndexAlias, _id = doc.Id } }));
            sb.Append('\n');
            sb.Append(JsonSerializer.Serialize(doc));
            sb.Append('\n');
        }

        var bulkResponse = await _fixture.Client.BulkAsync<StringResponse>(PostData.String(sb.ToString()));
        if (!bulkResponse.Success || (bulkResponse.Body?.Contains("\"errors\":true") ?? false))
        {
            throw new InvalidOperationException($"Bulk indexing failed: {bulkResponse.Body}");
        }

        await _fixture.Client.Indices.RefreshAsync<StringResponse>(_fixture.Settings.IndexAlias);
    }

    private async Task<List<long>> SearchAsNonAdminAsync(long userId)
    {
        var result = await _searchBusiness.SearchRecords(
            userId, _organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());
        return result.Results.Items.Select(i => i.Id).OrderBy(id => id).ToList();
    }

    [Fact]
    public async Task SearchRecords_UserWithNoPermittedLabels_SeesOnlyUnlabeledRecords()
    {
        var restrictedUserId = await CreateUserAsync("NoLabelsUser");
        var labelId = await CreateLabelAsync("Secret"); // nobody but the admin is granted this

        var unlabeled = await CreateRecordAsync("Unlabeled Record");
        var labeled = await CreateRecordAsync("Labeled Record", labelId);
        await IndexRecordsAsync(new[] { unlabeled.Id, labeled.Id });

        var visibleIds = await SearchAsNonAdminAsync(restrictedUserId);

        Assert.Equal(new List<long> { unlabeled.Id }, visibleIds);
    }

    [Fact]
    public async Task SearchRecords_UserWithAllPermittedLabels_SeesAllRecords()
    {
        var fullAccessUserId = await CreateUserAsync("AllLabelsUser");
        var labelAId = await CreateLabelAsync("LabelA", fullAccessUserId);
        var labelBId = await CreateLabelAsync("LabelB", fullAccessUserId);

        var unlabeled = await CreateRecordAsync("Unlabeled Record");
        var singleLabeled = await CreateRecordAsync("Single Labeled Record", labelAId);
        var multiLabeled = await CreateRecordAsync("Multi Labeled Record", labelAId, labelBId);
        await IndexRecordsAsync(new[] { unlabeled.Id, singleLabeled.Id, multiLabeled.Id });

        var visibleIds = await SearchAsNonAdminAsync(fullAccessUserId);

        Assert.Equal(
            new List<long> { unlabeled.Id, singleLabeled.Id, multiLabeled.Id }.OrderBy(id => id).ToList(),
            visibleIds);
    }

    [Fact]
    public async Task SearchRecords_UserWithPartialLabelOverlap_SeesOnlyFullyAuthorizedAndUnlabeledRecords()
    {
        var partialUserId = await CreateUserAsync("PartialLabelsUser");
        var authorizedLabelId = await CreateLabelAsync("AuthorizedLabel", partialUserId);
        var unauthorizedLabelId = await CreateLabelAsync("UnauthorizedLabel"); // not granted to partialUserId

        var unlabeled = await CreateRecordAsync("Unlabeled Record");
        var fullyAuthorized = await CreateRecordAsync("Fully Authorized Record", authorizedLabelId);
        // Has one authorized and one unauthorized label - the all-or-nothing rule must exclude it.
        var partiallyAuthorized = await CreateRecordAsync(
            "Partially Authorized Record", authorizedLabelId, unauthorizedLabelId);
        var fullyUnauthorized = await CreateRecordAsync("Fully Unauthorized Record", unauthorizedLabelId);

        await IndexRecordsAsync(new[]
        {
            unlabeled.Id, fullyAuthorized.Id, partiallyAuthorized.Id, fullyUnauthorized.Id
        });

        var visibleIds = await SearchAsNonAdminAsync(partialUserId);

        Assert.Equal(
            new List<long> { unlabeled.Id, fullyAuthorized.Id }.OrderBy(id => id).ToList(),
            visibleIds);
    }

    [Fact]
    public async Task SearchRecords_UnlabeledRecords_AlwaysVisibleRegardlessOfGrants()
    {
        var noGrantsUserId = await CreateUserAsync("ZeroGrantsUser");

        var unlabeledOne = await CreateRecordAsync("Unlabeled One");
        var unlabeledTwo = await CreateRecordAsync("Unlabeled Two");
        await IndexRecordsAsync(new[] { unlabeledOne.Id, unlabeledTwo.Id });

        var visibleIds = await SearchAsNonAdminAsync(noGrantsUserId);

        Assert.Equal(
            new List<long> { unlabeledOne.Id, unlabeledTwo.Id }.OrderBy(id => id).ToList(),
            visibleIds);
    }

    [Fact]
    public async Task SearchRecords_PermissionLookupFailure_ReturnsNoRecords()
    {
        var userId = await CreateUserAsync("LookupFailureUser");

        // Seed data that would be visible if the lookup failure were not handled,
        // to prove the failure genuinely suppresses results rather than passing vacuously.
        var unlabeled = await CreateRecordAsync("Unlabeled Record");
        await IndexRecordsAsync(new[] { unlabeled.Id });

        var mockSensitivityLabelService = new Mock<ISensitivityLabelService>();
        mockSensitivityLabelService
            .Setup(s => s.GetAuthorizedSensitivityLabels(
                userId, _organizationId, It.IsAny<long[]>(), ReadRecordAction, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("simulated permission lookup failure"));

        var business = new SearchBusiness(
            _fixture.Settings,
            _fixture.Context,
            _mockPermissionService.Object,
            mockSensitivityLabelService.Object,
            _mockAdminService.Object,
            _fixture.Client);

        var result = await business.SearchRecords(userId, _organizationId, new SearchRecordRequestDto(), new PaginatedRequestDto());

        Assert.Empty(result.Results.Items);
        Assert.Equal(0, result.Results.TotalCount);
    }
}
