using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Cache;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.models;
using deeplynx.models.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit.Sdk;
using Record = deeplynx.datalayer.Models.Record;
using deeplynx.helpers.Cache;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class OrganizationBusinessTests : IntegrationTestBase
{
    private EventBusiness _eventBusiness = null!;
    private Mock<IBulkCopyUpsertExecutor> _mockBulkCopyUpsertExecutor = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<OrganizationBusiness>> _mockLoggerOrg = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private ObjectStorageBusiness _objectStorageBusiness = null!;
    private INotificationBusiness _notificationBusiness = null!;
    private OrganizationBusiness _organizationBusiness = null!;
    private Mock<IProjectBusiness> _mockProjectBusiness = null!;
    private RoleBusiness _roleBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private EncryptionHelper _encryptionHelper = null!;

    public long oid; // organization ID
    public long oid2; // second organization ID
    public long uid; // user IDs
    public long os1;
    public long uid2;

    public OrganizationBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        // Generate valid keys once and reuse them
        // These are pre-generated valid AES-256 keys for testing
        Environment.SetEnvironmentVariable("ENCRYPTION_KEY", "SU5TRUNVUkVfREVWX0tFWV8zMl9CWVRFU19MT05HISE="); // 32 bytes
        Environment.SetEnvironmentVariable("ENCRYPTION_IV", "SU5TRUNVUkVfREVWX0lWIQ=="); // 16 bytes
        _encryptionHelper = new EncryptionHelper();

        await base.InitializeAsync();

        // used in multiple contexts
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _mockBulkCopyUpsertExecutor = new Mock<IBulkCopyUpsertExecutor>();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _mockBulkCopyUpsertExecutor.Object);
        _roleBusiness = new RoleBusiness(Context, _eventBusiness);
        _mockFileAzureBusiness = new Mock<IFileBusiness>();
        _objectStorageBusiness = new ObjectStorageBusiness(Context, _encryptionHelper, _mockFileAzureBusiness.Object, new Mock<IServiceProvider>().Object);

        // org business and dependencies
        _mockLoggerOrg = new Mock<ILogger<OrganizationBusiness>>();
        _mockProjectBusiness = new Mock<IProjectBusiness>();
        _organizationBusiness = new OrganizationBusiness(
            Context, _eventBusiness, _roleBusiness, _mockLoggerOrg.Object, _objectStorageBusiness,
            _mockProjectBusiness.Object);
    }

    #region OrganizationResponseDto Tests

    [Fact]
    public void OrganizationResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new OrganizationResponseDto
        {
            Id = 1,
            Name = "Test Organization",
            Description = "Test Description",
            LastUpdatedAt = now,
            LastUpdatedBy = uid,
            IsArchived = false,
            Theme = "nord"
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("Test Organization", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal(now, dto.LastUpdatedAt);
        Assert.Equal(uid, dto.LastUpdatedBy);
        Assert.False(dto.IsArchived);
        Assert.Equal("nord", dto.Theme);
    }

    #endregion

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();
        // create test organization
        var testOrg = new Organization
        {
            Name = "Test Organization",
            Description = "Test org for unit tests",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };
        var archivedOrg = new Organization
        {
            Name = "Archived Organization",
            Description = "Archived org for tests",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = true
        };
        Context.Organizations.AddRange(testOrg, archivedOrg);
        await Context.SaveChangesAsync();
        oid = testOrg.Id;
        oid2 = archivedOrg.Id;

        // create test users
        var testUser = new User
        {
            Name = "Test User",
            Email = "test@test.com"
        };
        var newUser = new User
        {
            Name = "New User",
            Email = "newuser@test.com"
        };
        Context.Users.AddRange(testUser, newUser);
        await Context.SaveChangesAsync();
        uid = testUser.Id;
        uid2 = newUser.Id;

        // create test organization user
        var testOrgUser = new OrganizationUser
        {
            OrganizationId = oid,
            UserId = uid,
            IsOrgAdmin = false
        };

        var testOrg2User = new OrganizationUser
        {
            OrganizationId = oid2,
            UserId = uid,
            IsOrgAdmin = false
        };

        Context.OrganizationUsers.Add(testOrgUser);
        Context.OrganizationUsers.Add(testOrg2User);
        await Context.SaveChangesAsync();

        // Add object storage
        var os1Config = new JsonObject
        {
            ["MountPath"] = "../data/duckdb"
        };
        var objectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 1",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os1Config),
        };

        Context.ObjectStorages.Add(objectStorage);
        await Context.SaveChangesAsync();
        os1 = objectStorage.Id;

        testOrg.DefaultObjectStorageId = os1;
        Context.Organizations.Update(testOrg);
        await Context.SaveChangesAsync();
    }

    private void AssertRolePermissions(
        Role role,
        Dictionary<string, string[]> expectedPermissions)
    {
        // All permissions should be marked as default
        Assert.True(
            role.Permissions.All(p => p.IsDefault),
            $"Role '{role.Name}' has permissions not marked as default"
        );

        // Verify permission count
        var expectedCount = expectedPermissions.Sum(kvp => kvp.Value.Length);
        Assert.Equal(expectedCount, role.Permissions.Count);

        // Verify each resource type has the correct actions
        foreach (var (resource, expectedActions) in expectedPermissions)
        {
            var actualActions = role.Permissions
                .Where(p => p.Resource == resource)
                .Select(p => p.Action)
                .OrderBy(a => a)
                .ToList();

            var sortedExpectedActions = expectedActions.OrderBy(a => a).ToList();

            Assert.Equal(sortedExpectedActions, actualActions);
        }
    }

    #region GetAllOrganizations Tests

    [Fact]
    public async Task GetAllOrganizations_ExcludesArchived()
    {
        // Act
        var result = await _organizationBusiness.GetAllOrganizations(uid);
        var organizations = result.ToList();

        // Assert
        Assert.All(organizations, o => Assert.False(o.IsArchived));
        Assert.Contains(organizations, o => o.Id == oid);
        Assert.DoesNotContain(organizations, o => o.Id == oid2); // archived organization
    }

    [Fact]
    public async Task GetAllOrganizations_WithHideArchivedFalse_IncludesArchived()
    {
        // Act
        var result = await _organizationBusiness.GetAllOrganizations(uid, hideArchived: false);
        var organizations = result.ToList();

        // Assert
        Assert.Contains(organizations, o => o.IsArchived);
        Assert.Contains(organizations, o => o.Id == oid);
        Assert.Contains(organizations, o => o.Id == oid2); // archived organization
    }

    #endregion

    #region GetAllOrganizationsPaginated Tests

    [Fact]
    public async Task GetAllOrganizationsPaginated_ExcludesArchived_WhenHideArchivedTrue()
    {
        // Arrange
        var paginatedRequest = new PaginatedRequestDto { PageNumber = 1, PageSize = 10 };

        // Act
        var result = await _organizationBusiness.GetAllOrganizationsForUserPaginated(uid, paginatedRequest, hideArchived: true);
        var organizations = result.Items.ToList();

        // Assert
        Assert.All(organizations, o => Assert.False(o.IsArchived));
        Assert.Contains(organizations, o => o.Id == oid);
        Assert.DoesNotContain(organizations, o => o.Id == oid2);
    }

    [Fact]
    public async Task GetAllOrganizationsPaginated_IncludesArchived_WhenHideArchivedFalse()
    {
        // Arrange
        var paginatedRequest = new PaginatedRequestDto { PageNumber = 1, PageSize = 10 };

        // Act
        var result = await _organizationBusiness.GetAllOrganizationsForUserPaginated(uid, paginatedRequest, hideArchived: false);
        var organizations = result.Items.ToList();

        // Assert
        Assert.Contains(organizations, o => o.IsArchived);
        Assert.Contains(organizations, o => o.Id == oid);
        Assert.Contains(organizations, o => o.Id == oid2);
    }

    [Fact]
    public async Task GetAllOrganizationsPaginated_ReturnsAll_WhenPageSizeIsMinusOne()
    {
        // Arrange
        var paginatedRequest = new PaginatedRequestDto { PageNumber = 5, PageSize = -1 };

        // Act
        var result = await _organizationBusiness.GetAllOrganizationsForUserPaginated(uid, paginatedRequest, hideArchived: true);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(result.TotalCount, result.PageSize);
        Assert.Equal(result.TotalCount, result.Items.Count);
    }

    [Fact]
    public async Task GetAllOrganizationsPaginated_PaginatesCorrectly()
    {
        // Arrange
        var pageSize = 1;
        var firstPageRequest = new PaginatedRequestDto { PageNumber = 1, PageSize = pageSize };
        var secondPageRequest = new PaginatedRequestDto { PageNumber = 2, PageSize = pageSize };

        // Act
        var firstPage = await _organizationBusiness.GetAllOrganizationsForUserPaginated(uid, firstPageRequest, hideArchived: true);
        var secondPage = await _organizationBusiness.GetAllOrganizationsForUserPaginated(uid, secondPageRequest, hideArchived: true);

        // Assert
        Assert.NotNull(firstPage);
        Assert.NotNull(secondPage);

        Assert.Equal(firstPage.TotalCount, secondPage.TotalCount);

        Assert.Equal(pageSize, firstPage.Items.Count);
        Assert.True(secondPage.Items.Count <= pageSize);

        var firstPageIds = firstPage.Items.Select(o => o.Id).ToHashSet();
        var secondPageIds = secondPage.Items.Select(o => o.Id).ToHashSet();

        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    #endregion

    #region GetOrganization Tests

    [Fact]
    public async Task GetOrganization_Succeeds_WhenExists()
    {
        // Act
        var result = await _organizationBusiness.GetOrganization(oid);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(oid, result.Id);
        Assert.Equal("Test Organization", result.Name);
        Assert.Equal("Test org for unit tests", result.Description);
        Assert.False(result.IsArchived);
    }

    [Fact]
    public async Task GetOrganization_Fails_IfNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.GetOrganization(99999));

        Assert.Contains("Organization with id 99999 does not exist", exception.Message);
    }

    [Fact]
    public async Task GetOrganization_Fails_IfArchivedOrg()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.GetOrganization(oid2)); // archived organization

        Assert.Contains($"Organization with id {oid2} is archived", exception.Message);
    }

    #endregion

    #region CreateOrganization Tests

    [Fact]
    public async Task CreateOrganization_Success_ReturnsCorrectValues()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "New Test Organization",
            Description = "New Test Organization Description",
            Banner = "Banner",
            RequireSensitivityLabel = true
        };

        var now = DateTime.UtcNow;

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.False(result.DefaultOrg);
        Assert.False(result.IsArchived);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(uid, result.LastUpdatedBy);
        Assert.Equal(dto.Banner, result.Banner);
        Assert.True(result.RequireSensitivityLabel);
        Assert.Equal("default", result.Theme);

        // verify org was actually created in database
        var createdOrg = await Context.Organizations.FindAsync(result.Id);
        Assert.NotNull(createdOrg);
        Assert.Equal(dto.Name, createdOrg.Name);
    }

    [Fact]
    public async Task CreateOrganization_Success_CreatesDefaultRolesWithCorrectPermissions()
    {
        var defaultPermissions = DefaultPermissions.AllDefaultPermissions;

        foreach (var defaultPermission in defaultPermissions)
        {
            var permission = new Permission
            {
                Name = defaultPermission.Name,
                Resource = defaultPermission.Resource,
                Action = defaultPermission.Action,
                Description = defaultPermission.Description,
                IsDefault = true
            };
            Context.Permissions.Add(permission);
        }

        await Context.SaveChangesAsync();

        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "New Test Organization",
            Description = "New Test Organization Description"
        };

        var now = DateTime.UtcNow;

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.False(result.DefaultOrg);
        Assert.False(result.IsArchived);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(uid, result.LastUpdatedBy);

        // verify org was actually created in database
        var createdOrg = await Context.Organizations.FindAsync(result.Id);
        Assert.NotNull(createdOrg);
        Assert.Equal(dto.Name, createdOrg.Name);

        var defaultRoles = await Context.Roles.Where(r => r.OrganizationId == result.Id).Include(r => r.Permissions)
            .ToListAsync();
        Assert.DoesNotContain(defaultRoles, r => r.Name == "Admin");
        var userRole = defaultRoles.Single(r => r.Name == "User");

        AssertRolePermissions(userRole, DefaultRolePermissions.User.AllowedPermissions);
    }

    [Fact]
    public async Task CreateOrganization_Success_CreatesEvent()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "Event Test Organization",
            Description = "A test organization for event logging",
            Banner = "Banner"
        };

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Event Test Organization", result.Name);
        Assert.Equal(dto.Banner, result.Banner);

        // Ensure that the Organization create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Equal(2, eventList.Count);

        var orgEvent = eventList.Single(e =>
            e.Operation == "create" && e.EntityType == "organization" && e.EntityId == result.Id);

        Assert.NotNull(orgEvent);
    }

    [Fact]
    public async Task CreateOrganization_Fails_IfNoName()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Description = "Organization without name"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(
            () => _organizationBusiness.CreateOrganization(uid, dto));

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateOrganization_Fails_IfEmptyName()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "",
            Description = "Organization with empty name"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(
            () => _organizationBusiness.CreateOrganization(uid, dto));

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateOrganization_CreatesDefaultObjectStorages()
    {
        var dto = new CreateOrganizationRequestDto
        {
            Name = "New Org with OS Defaults",
            Description = "Organization test"
        };

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto);

        var orgStorages = await Context.ObjectStorages
            .Where(s => s.OrganizationId == result.Id)
            .ToListAsync();

        // Assert
        var orgLevelStorages = orgStorages.Where(s => s.ProjectId == null).ToList();
        Assert.Equal(1, orgLevelStorages.Count);
    }

    [Fact]
    public async Task CreateOrganization_Success_OnSetsDefault()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "Default Org A",
            Description = "Should be default"
        };

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto, true);

        // Assert
        Assert.NotNull(result);

        var created = await Context.Organizations.FindAsync(result.Id);
        Assert.NotNull(created);
        Assert.True(created!.DefaultOrg); // ensure the new org is default
    }

    [Fact]
    public async Task CreateOrganization_Success_NoDefaultOnCreatedOrg()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "Non-Default Org",
            Description = "Should NOT be default"
        };

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto);

        // Assert
        Assert.NotNull(result);

        var created = await Context.Organizations.FindAsync(result.Id);
        Assert.NotNull(created);
        Assert.False(created!.DefaultOrg); // ensure the new org is not default
    }

    [Fact]
    public async Task CreateOrganization_Success_ClearsOtherDefaultOrgs()
    {
        // Arrange
        // Ensure there is at least one existing default org
        var existingDefault = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(existingDefault);
        existingDefault!.DefaultOrg = true;
        Context.Organizations.Update(existingDefault);
        await Context.SaveChangesAsync();

        var dto = new CreateOrganizationRequestDto
        {
            Name = "Default Org B",
            Description = "Becomes the new default"
        };

        // Act
        var result = await _organizationBusiness.CreateOrganization(uid, dto, true);

        // Assert
        Assert.NotNull(result);

        var allOrgs = await Context.Organizations.ToListAsync();

        // New org is default
        var created = allOrgs.Single(o => o.Id == result.Id);
        Assert.True(created.DefaultOrg);

        // All *other* orgs are no longer default
        foreach (var org in allOrgs.Where(o => o.Id != result.Id)) Assert.False(org.DefaultOrg);
    }

    #endregion

    #region UpdateOrganization Tests

    [Fact]
    public async Task UpdateOrganization_Success_ReturnsOrganization()
    {
        // Arrange
        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Updated Organization",
            Description = "Updated description",
            Banner = "Updated banner"
        };

        var now = DateTime.UtcNow;

        // Act
        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(oid, result.Id);
        Assert.Equal("Updated Organization", result.Name);
        Assert.Equal("Updated description", result.Description);
        Assert.False(result.DefaultOrg);
        Assert.False(result.IsArchived);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(uid, result.LastUpdatedBy);
        Assert.Equal(dto.Banner, result.Banner);

        // Verify it was actually saved to DB
        var savedOrg = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(savedOrg);
        Assert.Equal("Updated Organization", savedOrg.Name);
        Assert.Equal("Updated description", savedOrg.Description);

        // Ensure that the Organization update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("organization", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task UpdateOrganization_Success_CreatesEvent()
    {
        // Arrange
        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Event Updated Organization",
            Banner = "Updated banner"
        };

        // Act
        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Event Updated Organization", result.Name);
        Assert.Equal(dto.Banner, result.Banner);

        // Ensure that the Organization update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("organization", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task UpdateOrganization_Fails_IfNotFound()
    {
        // Arrange
        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Updated Organization"
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.UpdateOrganization(uid, 99999, dto));

        Assert.Contains("Organization with id 99999 does not exist", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateOrganization_Fails_IfArchived()
    {
        // Arrange
        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Updated Archived Organization"
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.UpdateOrganization(uid, oid2, dto)); // archived organization

        Assert.Contains($"Organization with id {oid2} does not exist", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateOrganization_Success_SetsOrgAsDefault()
    {
        // Arrange: ensure current org starts non-default
        var org = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(org);
        org!.DefaultOrg = false;
        Context.Organizations.Update(org);
        await Context.SaveChangesAsync();

        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Becomes Default",
            Description = "Set DefaultOrg = true",
            DefaultOrg = true
        };

        // Act
        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        // Assert
        Assert.NotNull(result);
        var saved = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(saved);
        Assert.True(saved!.DefaultOrg);
    }

    [Fact]
    public async Task UpdateOrganization_Success_SetsOrgAsNonDefault()
    {
        // Arrange: make target org currently default
        var org = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(org);
        org!.DefaultOrg = true;
        Context.Organizations.Update(org);
        await Context.SaveChangesAsync();

        var dto = new UpdateOrganizationRequestDto
        {
            Name = "No Longer Default",
            Description = "Set DefaultOrg = false",
            DefaultOrg = false
        };

        // Act
        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        // Assert
        Assert.NotNull(result);
        var saved = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(saved);
        Assert.False(saved!.DefaultOrg);
    }

    [Fact]
    public async Task UpdateOrganization_Success_ClearsOtherDefaultOrgs()
    {
        // Arrange: seed another active org that is currently default
        var otherOrg = new Organization
        {
            Name = "Existing Default Org",
            Description = "Pre-existing default",
            DefaultOrg = true,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Organizations.Add(otherOrg);

        // Ensure target org is explicitly non-default before update
        var targetOrg = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(targetOrg);
        targetOrg!.DefaultOrg = false;

        await Context.SaveChangesAsync();

        var dto = new UpdateOrganizationRequestDto
        {
            Name = "Promoted To Default",
            Description = "Will become the sole default",
            DefaultOrg = true
        };

        // Act
        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        // Assert
        Assert.NotNull(result);

        var all = await Context.Organizations.ToListAsync();

        // Updated org should now be default
        var updated = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(updated);
        Assert.True(updated!.DefaultOrg);

        // All other orgs should be non-default
        foreach (var o in all.Where(o => o.Id != oid)) Assert.False(o.DefaultOrg);
    }

    [Fact]
    public async Task UpdateOrganization_Fails_RequireSensitivityLabels_UnlabeledRecords()
    {
        // add unlabeled record in project in organization
        var project = new Project
        {
            Name = "Test Project",
            Description = "Test project for unit tests",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.Projects.Add(project);
        await Context.SaveChangesAsync();
        var pid = project.Id;

        var dataSource = new DataSource
        {
            Name = "Test Data Source",
            Description = "Test data source for unit tests",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();
        var did = dataSource.Id;

        var record = new Record
        {
            Name = "Test Record",
            Description = "Test record for unit tests",
            OriginalId = Guid.NewGuid().ToString(),
            Properties = JsonSerializer.Serialize(new { TestProperty = "TestValue" }),
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            Uri = "localhost:8090",
            FileType = "pdf",
            DataSourceId = did,
            OrganizationId = oid,
        };

        Context.Records.Add(record);
        await Context.SaveChangesAsync();


        var dto = new UpdateOrganizationRequestDto
        {
            RequireSensitivityLabel = true
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _organizationBusiness.UpdateOrganization(uid, oid, dto));
    }

    [Fact]
    public async Task UpdateOrganization_Success_RequireSensitivityLabels()
    {
        var otherOrg = new Organization
        {
            Name = "New Default Org",
            Description = "New Default Org",
            DefaultOrg = true,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Organizations.Add(otherOrg);
        await Context.SaveChangesAsync();

        var project = new Project
        {
            Name = "Test Project",
            Description = "Test project for unit tests",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = otherOrg.Id
        };
        Context.Projects.Add(project);
        await Context.SaveChangesAsync();
        var pid = project.Id;

        var dataSource = new DataSource
        {
            Name = "Test Data Source",
            Description = "Test data source for unit tests",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = otherOrg.Id
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();
        var did = dataSource.Id;

        var testLabel = new SensitivityLabel
        {
            Name = "Test Label",
            OrganizationId = otherOrg.Id,
            ProjectId = pid,
        };
        Context.SensitivityLabels.Add(testLabel);
        await Context.SaveChangesAsync();

        var record = new Record
        {
            Name = "Test Record",
            Description = "Test record for unit tests",
            OriginalId = Guid.NewGuid().ToString(),
            Properties = JsonSerializer.Serialize(new { TestProperty = "TestValue" }),
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            Uri = "localhost:8090",
            FileType = "pdf",
            DataSourceId = did,
            OrganizationId = otherOrg.Id,
            Labels = new List<SensitivityLabel> { testLabel }
        };
        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        var dto = new UpdateOrganizationRequestDto
        {
            RequireSensitivityLabel = true
        };

        var updateResult = await _organizationBusiness.UpdateOrganization(uid, oid, dto);
        Assert.NotNull(updateResult);
        Assert.NotNull(updateResult.RequireSensitivityLabel);
        Assert.True(updateResult.RequireSensitivityLabel);
    }

    [Fact]
    public async Task UpdateOrganization_Success_UpdateTheme()
    {
        var dto = new UpdateOrganizationRequestDto
        {
            Theme = OrganizationTheme.Nord
        };

        var result = await _organizationBusiness.UpdateOrganization(uid, oid, dto);

        Assert.NotNull(result);
        Assert.Equal("nord", result.Theme);

        var savedOrg = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(savedOrg);
        Assert.Equal("nord", savedOrg!.Theme);
    }

    #endregion

    #region ArchiveOrganization Tests

    [Fact]
    public async Task ArchiveOrganization_Succeeds_IfNotArchived()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var result = await _organizationBusiness.ArchiveOrganization(uid, oid);

        // Assert
        Assert.True(result);

        // Verify it was actually saved to DB
        var savedOrg = await Context.Organizations.FindAsync(oid);
        Assert.NotNull(savedOrg);
        Assert.True(savedOrg.IsArchived);
        Assert.Equal("Test Organization", savedOrg.Name);
        Assert.Equal("Test org for unit tests", savedOrg.Description);
        Assert.True(savedOrg.LastUpdatedAt >= now);
        Assert.False(savedOrg.DefaultOrg);
        Assert.Equal(uid, savedOrg.LastUpdatedBy);

        // Ensure that the Organization archive event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("archive", actualEvent.Operation);
        Assert.Equal("organization", actualEvent.EntityType);
        Assert.Equal(oid, actualEvent.EntityId);
    }

    [Fact]
    public async Task ArchiveOrganization_Fails_IfArchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.ArchiveOrganization(uid, oid2)); // already archived

        Assert.Contains($"Organization with id {oid2} not found", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task ArchiveOrganization_Fails_IfNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.ArchiveOrganization(uid, 99999));

        Assert.Contains("Organization with id 99999 not found", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region UnarchiveOrganization Tests

    [Fact]
    public async Task UnarchiveOrganization_Succeeds_IfArchived()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var result = await _organizationBusiness.UnarchiveOrganization(uid, oid2);

        // Assert
        Assert.True(result);

        // Verify it was actually saved to DB
        var savedOrg = await Context.Organizations.FindAsync(oid2);
        Assert.Equal("Archived Organization", savedOrg?.Name);
        Assert.Equal("Archived org for tests", savedOrg?.Description);
        Assert.False(savedOrg?.DefaultOrg);
        Assert.False(savedOrg?.IsArchived);
        Assert.True(savedOrg?.LastUpdatedAt >= now);
        Assert.Equal(uid, savedOrg.LastUpdatedBy);

        // Ensure that the Organization unarchive event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("unarchive", actualEvent.Operation);
        Assert.Equal("organization", actualEvent.EntityType);
        Assert.Equal(oid2, actualEvent.EntityId);
    }

    [Fact]
    public async Task UnarchiveOrganization_Fails_IfNotArchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.UnarchiveOrganization(uid, oid)); // not archived

        Assert.Contains($"Organization with id {oid} not found", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UnarchiveOrganization_Fails_IfNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.UnarchiveOrganization(uid, 99999));

        Assert.Contains("Organization with id 99999 not found", exception.Message);

        // Ensure that no event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region DeleteOrganization Tests

    [Fact]
    public async Task DeleteOrganization_Succeeds_WhenExists()
    {
        // Act
        var result = await _organizationBusiness.DeleteOrganization(oid);

        // Assert
        Assert.True(result);

        // Verify it was actually deleted from DB
        var deletedOrg = await Context.Organizations.FindAsync(oid);
        Assert.Null(deletedOrg);
    }

    [Fact]
    public async Task DeleteOrganization_Fails_IfNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.DeleteOrganization(99999));

        Assert.Contains("Organization with id 99999 not found", exception.Message);
    }

    [Fact]
    public async Task DeleteOrganization_Fails_IfArchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.DeleteOrganization(oid2)); // archived organization

        Assert.Contains($"Organization with id {oid2} not found", exception.Message);
    }

    #endregion

    #region AddUser Tests

    [Fact]
    public async Task AddUserToOrganization_UpdatesOrgMemberAndOrgAdminCache()
    {
        // Arrange
        var orgMemberKey = CacheKeys.OrgMember(uid2, oid);
        var orgAdminKey = CacheKeys.OrgAdmin(uid2, oid);

        await CacheService.Instance.SetAsync(
            orgMemberKey,
            false,
            TimeSpan.FromMinutes(2));

        // Use the opposite value to prove the cache is updated.
        await CacheService.Instance.SetAsync(
            orgAdminKey,
            true,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _organizationBusiness.AddUserToOrganization(oid, uid2);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(orgMemberKey));
        Assert.Equal(
            false,
            await CacheService.Instance.GetAsync<bool?>(orgAdminKey));
    }

    [Fact]
    public async Task AddUser_Succeeds_IfOrgAndUserExists()
    {
        // Act
        var result = await _organizationBusiness.AddUserToOrganization(oid, uid2);

        // Assert
        Assert.True(result);

        // Verify it was actually saved to DB
        var orgUser = await Context.OrganizationUsers
            .FirstOrDefaultAsync(ou => ou.OrganizationId == oid && ou.UserId == uid2);
        Assert.NotNull(orgUser);
        Assert.False(orgUser.IsOrgAdmin);
    }

    [Fact]
    public async Task AddUser_Fails_IfOrgUserExists()
    {
        // Act - try to add user that's already in the org
        var result = await _organizationBusiness.AddUserToOrganization(oid, uid);

        // Assert
        Assert.False(result); // should return false when user already exists
    }

    [Fact]
    public async Task AddUser_Fails_IfUserNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.AddUserToOrganization(oid, 99999));

        Assert.Contains("User with id 99999 not found", exception.Message);
    }

    [Fact]
    public async Task AddUser_Fails_IfOrgNotFound()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.AddUserToOrganization(99999, uid));

        Assert.Contains("Organization with id 99999 not found", exception.Message);
    }

    [Fact]
    public async Task AddUser_Fails_IfServiceAccount_AndNotAllowed()
    {
        // Arrange - create a service account user
        var serviceUser = new User
        {
            AccountType = AccountType.Service,
            Name = "test Service Account",
            Email = "asdfasdfasdfasdf"
        };
        Context.Users.Add(serviceUser);
        await Context.SaveChangesAsync();

        // Act & Assert - default is allowServiceAccounts: false
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _organizationBusiness.AddUserToOrganization(oid, serviceUser.Id));

        Assert.Contains("Service accounts must be added directly to a project", exception.Message);

        // Verify nothing was saved to DB
        var orgUser = await Context.OrganizationUsers
            .FirstOrDefaultAsync(ou => ou.OrganizationId == oid && ou.UserId == serviceUser.Id);
        Assert.Null(orgUser);
    }

    [Fact]
    public async Task AddUser_Succeeds_IfServiceAccount_AndAllowed()
    {
        // Arrange - create a service account user
        var serviceUser = new User
        {
            AccountType = AccountType.Service,
            Name = "test Service Account",
            Email = "asdfasdfasdfasdf"
        };
        Context.Users.Add(serviceUser);
        await Context.SaveChangesAsync();

        // Act
        var result = await _organizationBusiness.AddUserToOrganization(
            oid, serviceUser.Id, allowServiceAccounts: true);

        // Assert
        Assert.True(result);

        var orgUser = await Context.OrganizationUsers
            .FirstOrDefaultAsync(ou => ou.OrganizationId == oid && ou.UserId == serviceUser.Id);
        Assert.NotNull(orgUser);
        Assert.False(orgUser.IsOrgAdmin);
    }

    [Fact]
    public async Task AddUser_Fails_IfServiceAccountExplicitlyDisallowed()
    {
        // Arrange
        var serviceUser = new User
        {
            AccountType = AccountType.Service,
            Name = "test Service Account",
            Email = "asdfasdfasdfasdf"
        };
        Context.Users.Add(serviceUser);
        await Context.SaveChangesAsync();

        // Act & Assert - explicitly passing false behaves the same as the default
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _organizationBusiness.AddUserToOrganization(
                oid, serviceUser.Id, allowServiceAccounts: false));
    }

    #endregion

    #region UpdateUserAdmin Tests

    [Fact]
    public async Task SetOrganizationAdminStatus_UpdatesOnlyOrgAdminCache()
    {
        // Arrange
        var orgAdminKey = CacheKeys.OrgAdmin(uid, oid);
        var orgMemberKey = CacheKeys.OrgMember(uid, oid);

        await CacheService.Instance.SetAsync(
            orgAdminKey,
            false,
            TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(
            orgMemberKey,
            true,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _organizationBusiness.SetOrganizationAdminStatus(
            oid,
            uid,
            true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(orgAdminKey));

        // The unrelated member cache value should remain unchanged.
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(orgMemberKey));

        await CacheService.Instance.DeleteAsync(orgAdminKey);
        await CacheService.Instance.DeleteAsync(orgMemberKey);
    }

    [Fact]
    public async Task UpdateUserAdmin_Succeeds_IfOrgUserExists()
    {
        // Act - set user as admin
        var result = await _organizationBusiness.SetOrganizationAdminStatus(oid, uid, true);

        // Assert
        Assert.True(result);

        // Verify it was actually saved to DB
        var orgUser = await Context.OrganizationUsers
            .FirstOrDefaultAsync(ou => ou.OrganizationId == oid && ou.UserId == uid);
        Assert.NotNull(orgUser);
        Assert.True(orgUser.IsOrgAdmin);
    }

    [Fact]
    public async Task UpdateUserAdmin_Fails_IfOrgUserNotExists()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.SetOrganizationAdminStatus(oid, uid2, true));

        Assert.Contains($"User with id {uid2} not found in Org with id {oid}", exception.Message);
    }

    #endregion

    #region RemoveUser Tests

    [Fact]
    public async Task RemoveUserFromOrganization_InvalidatesOrgMemberAndOrgAdminCache()
    {
        // Arrange
        var orgMemberKey = CacheKeys.OrgMember(uid, oid);
        var orgAdminKey = CacheKeys.OrgAdmin(uid, oid);

        await CacheService.Instance.SetAsync(orgMemberKey, true, TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(orgAdminKey, true, TimeSpan.FromMinutes(2));

        // Act
        var result = await _organizationBusiness.RemoveUserFromOrganization(oid, uid);

        // Assert
        Assert.True(result);
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(orgMemberKey));
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(orgAdminKey));
    }

    [Fact]
    public async Task RemoveUser_Succeeds_IfOrgUserExists()
    {
        // Act
        var result = await _organizationBusiness.RemoveUserFromOrganization(oid, uid);

        // Assert
        Assert.True(result);

        // Verify it was actually removed from DB
        var orgUser = await Context.OrganizationUsers
            .FirstOrDefaultAsync(ou => ou.OrganizationId == oid && ou.UserId == uid);
        Assert.Null(orgUser);
    }

    [Fact]
    public async Task RemoveUser_Fails_IfOrgUserNotExists()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
            () => _organizationBusiness.RemoveUserFromOrganization(oid, uid2));

        Assert.Contains($"User with id {uid2} not found in Org with id {oid}", exception.Message);
    }

    [Fact]
    public async Task RemoveUserFromOrganization_RemovesUserFromEveryProjectInThatOrg()
    {
        // Arrange: two projects in oid that uid belongs to, one project in a different org
        var project1 = new Project
        {
            Name = "Org Project 1",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        var project2 = new Project
        {
            Name = "Org Project 2",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        var otherOrgProject = new Project
        {
            Name = "Other Org Project",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid2
        };
        Context.Projects.AddRange(project1, project2, otherOrgProject);
        await Context.SaveChangesAsync();

        Context.ProjectMembers.AddRange(
            new ProjectMember { ProjectId = project1.Id, UserId = uid },
            new ProjectMember { ProjectId = project2.Id, UserId = uid },
            new ProjectMember { ProjectId = otherOrgProject.Id, UserId = uid });
        await Context.SaveChangesAsync();

        // Act
        var result = await _organizationBusiness.RemoveUserFromOrganization(oid, uid);

        // Assert
        Assert.True(result);

        // removed from both projects within oid, bypassing the normal removal guards
        _mockProjectBusiness.Verify(
            x => x.RemoveMemberFromProject(project1.Id, uid, null, null),
            Times.Once);
        _mockProjectBusiness.Verify(
            x => x.RemoveMemberFromProject(project2.Id, uid, null, null),
            Times.Once);

        // never touched the project belonging to a different organization
        _mockProjectBusiness.Verify(
            x => x.RemoveMemberFromProject(otherOrgProject.Id, It.IsAny<long?>(), It.IsAny<long?>(), It.IsAny<long?>()),
            Times.Never);
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateOrganization_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var testOrganization = new Organization
        {
            Name = "Test Organization LastUpdatedBy",
            Description = "Test description",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        // Act
        Context.Organizations.Add(testOrganization);
        await Context.SaveChangesAsync();

        // Assert
        var savedOrganization = await Context.Organizations.FindAsync(testOrganization.Id);
        Assert.NotNull(savedOrganization);
        Assert.Equal(uid, savedOrganization.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateOrganization_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var testOrganization = new Organization
        {
            Name = "Test Organization Navigation",
            Description = "Test description 2",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Organizations.Add(testOrganization);
        await Context.SaveChangesAsync();

        // Act
        var organizationWithUser = await Context.Organizations
            .Include(o => o.LastUpdatedByUser)
            .FirstAsync(o => o.Id == testOrganization.Id);

        // Assert
        Assert.NotNull(organizationWithUser.LastUpdatedByUser);
        Assert.Equal("Test User", organizationWithUser.LastUpdatedByUser.Name);
        Assert.Equal("test@test.com", organizationWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid, organizationWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateOrganization_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var testOrganization = new Organization
        {
            Name = "Test Organization Null",
            Description = "Test description 3",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };

        // Act
        Context.Organizations.Add(testOrganization);
        await Context.SaveChangesAsync();

        // Assert
        var savedOrganization = await Context.Organizations.FindAsync(testOrganization.Id);
        Assert.NotNull(savedOrganization);
        Assert.Null(savedOrganization.LastUpdatedBy);

        var organizationWithUser = await Context.Organizations
            .Include(o => o.LastUpdatedByUser)
            .FirstAsync(o => o.Id == testOrganization.Id);

        Assert.Null(organizationWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateOrganization_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var testOrganization = new Organization
        {
            Name = "Test Organization Update",
            Description = "Test description 4",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Organizations.Add(testOrganization);
        await Context.SaveChangesAsync();

        // Act
        testOrganization.LastUpdatedBy = uid;
        testOrganization.Name = "Updated Organization Name";
        testOrganization.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.Organizations.Update(testOrganization);
        await Context.SaveChangesAsync();

        // Assert
        var updatedOrganization = await Context.Organizations
            .Include(o => o.LastUpdatedByUser)
            .FirstAsync(o => o.Id == testOrganization.Id);

        Assert.Equal(uid, updatedOrganization.LastUpdatedBy);
        Assert.NotNull(updatedOrganization.LastUpdatedByUser);
        Assert.Equal("Test User", updatedOrganization.LastUpdatedByUser.Name);
        Assert.Equal("Updated Organization Name", updatedOrganization.Name);
    }

    #endregion

    #region OrganizationLogo Tests

    [Fact]
    public async Task RemoveLogoFileAsync_RemovesLogoFileSuccessfully()
    {
        // Arrange
        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing";

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Act
        await _organizationBusiness.UploadOrganizationLogo(oid, testFormFile);
        var result = await _organizationBusiness.RemoveLogoFileAsync(oid);

        // Assert
        Assert.True(result);

        // Additional asserts to confirm the logo file is removed
        var logosFolderPath = Path.Combine("/data/duckdb", $"org_{oid}", "logos");
        var filePath = Path.Combine(logosFolderPath, testFileName);

        Assert.False(File.Exists(filePath), "Logo file should have been deleted.");
    }

    [Fact]
    public async Task UploadOrganizationLogo_UploadsFileSuccessfully()
    {
        // Arrange
        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing";

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Act
        string uploadedFilePath = await _organizationBusiness.UploadOrganizationLogo(oid, testFormFile);

        // Assert
        Assert.False(string.IsNullOrEmpty(uploadedFilePath));
        Assert.True(File.Exists(uploadedFilePath), "Uploaded file should exist at returned path.");

        // Cleanup if necessary
        if (File.Exists(uploadedFilePath))
        {
            File.Delete(uploadedFilePath);
        }
    }

    [Fact]
    public async Task GetOrganizationLogoStreamAsync_ReturnsActiveLogoStreamSuccessfully()
    {
        // Arrange
        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing";

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Upload a logo so there is an active logo file
        string uploadedFilePath = await _organizationBusiness.UploadOrganizationLogo(oid, testFormFile);

        // Act
        var result = await _organizationBusiness.GetOrganizationLogoStreamAsync(oid);

        // Assert
        Assert.NotNull(result);
        Assert.NotNull(result?.Stream);
        Assert.NotNull(result?.FullPath);
        Assert.True(File.Exists(result?.FullPath), "Returned logo file path should exist");

        var logosFolderPath = Path.Combine(
            Path.GetDirectoryName(uploadedFilePath) ?? "",
            "");

        var activeLogoFileName = await File.ReadAllTextAsync(Path.Combine(logosFolderPath, "active_logo.txt"));
        Assert.Equal(Path.GetFileName(result?.FullPath), activeLogoFileName.Trim());

        // Cleanup
        result?.Stream.Dispose();
        if (File.Exists(uploadedFilePath))
        {
            File.Delete(uploadedFilePath);
        }
        var metadataFilePath = Path.Combine(logosFolderPath, "active_logo.txt");
        if (File.Exists(metadataFilePath))
        {
            File.Delete(metadataFilePath);
        }
    }

    #endregion

    #region OrganizationExists Cache Tests

    // Model under test (mirrors UserExists caching - see ExistenceHelper.cs for full rationale):
    //   - One cache entry per organization: CacheKeys.OrganizationArchivedStatus(organizationId) -> bool.
    //     hideArchived is a filter applied to the cached/DB value at call time, NOT part of the key.
    //   - Existing organizations (archived or not) are cached with NO TTL - only explicit mutations
    //     change them.
    //   - Non-existent organizations are NEVER cached - every call for a missing id re-queries the DB.
    //   - Deleted organizations are the one exception: CacheKeys.OrganizationDeleted(organizationId) is
    //     set to true with a short TTL immediately after delete, and the old
    //     OrganizationArchivedStatus entry is cleared so it can't outlive the short TTL and mislead a
    //     later read.
    //   - CreateOrganization populates the archived-status cache immediately (as not archived).
    //   - ArchiveOrganization / UnarchiveOrganization update the archived-status cache directly to the
    //     new value.
    //   - UpdateOrganization has NO cache hook: UpdateOrganizationRequestDto has no IsArchived field
    //     and the method never assigns organization.IsArchived, so there is nothing for it to
    //     invalidate or update.

    [Fact]
    public async Task EnsureOrganizationExistsAsync_CacheMiss_FallsBackToDatabase_AndSucceeds()
    {
        // Arrange - oid exists in the DB; nothing has populated the cache for it yet
        var cacheKey = CacheKeys.OrganizationArchivedStatus(oid);
        var precheck = await CacheService.Instance.GetAsync<bool?>(cacheKey);
        Assert.Null(precheck);

        // Act & Assert - falls through to DB, finds the organization (not archived), does not throw
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: true);
    }

    [Fact]
    public async Task EnsureOrganizationExistsAsync_CacheMiss_FallsBackToDatabase_AndThrowsForMissingOrg()
    {
        // Arrange - 99999 does not exist; nothing cached for it (and never will be)
        var cacheKey = CacheKeys.OrganizationArchivedStatus(99999);
        var precheck = await CacheService.Instance.GetAsync<bool?>(cacheKey);
        Assert.Null(precheck);

        // Act & Assert - falls through to DB, finds nothing, throws
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, 99999, hideArchived: true));
    }

    [Fact]
    public async Task EnsureOrganizationExistsAsync_CacheMiss_PopulatesCache_WithCorrectArchivedStatus()
    {
        // Arrange - confirm nothing cached yet for oid (not archived) and oid2 (archived)
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid)));
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid2)));

        // Act - first calls are cache misses; hideArchived:false so the archived oid2 doesn't throw
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: false);
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: false);

        // Assert - cache now holds the correct DB-backed archived flag for each
        var cachedOid = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid));
        var cachedOid2 = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid2));
        Assert.NotNull(cachedOid);
        Assert.False(cachedOid.Value); // oid is not archived
        Assert.NotNull(cachedOid2);
        Assert.True(cachedOid2.Value); // oid2 is archived
    }

    [Fact]
    public async Task EnsureOrganizationExistsAsync_NonExistentOrg_IsNeverCached()
    {
        // Arrange/Act - call for a missing organization twice
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, 99999, hideArchived: true));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, 99999, hideArchived: true));

        // Assert - still nothing cached for this id, proving negative results are never written
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(99999));
        Assert.Null(cached);
    }

    [Fact]
    public async Task EnsureOrganizationExistsAsync_CacheHit_ReturnsCachedArchivedStatus_WithoutQueryingDatabase()
    {
        // Arrange - oid is genuinely NOT archived in the DB. Poison the cache with "true" (archived),
        // a value the DB would never produce for oid. If the method reads from cache, hideArchived:true
        // will (incorrectly, by design of this test) throw; if it ignores the cache and hits the DB, it
        // will not throw.
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationArchivedStatus(oid), true, (TimeSpan?)null);

        // Act & Assert - the poisoned cached value wins, proving the DB was not consulted
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: true));

        // hideArchived:false should still succeed even with the (wrongly) cached archived=true,
        // confirming hideArchived is applied as a post-cache-read filter, not baked into the cache key
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: false);
    }

    [Fact]
    public async Task EnsureOrganizationExistsAsync_HideArchivedFilter_AppliesToSingleCachedEntry()
    {
        // Arrange - oid2 is archived in the DB; prime the cache once via a hideArchived:false call
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: false);
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid2));
        Assert.NotNull(cached);
        Assert.True(cached.Value);

        // Act & Assert - the SAME cache entry now correctly serves both filter variants without
        // re-querying the DB or requiring a second cache key
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: false); // should not throw
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: true)); // archived excluded
    }

    [Fact]
    public async Task CreateOrganization_PopulatesArchivedStatusCache_Immediately()
    {
        // Arrange
        var dto = new CreateOrganizationRequestDto
        {
            Name = "Cache Test Org",
            Description = "Created to verify cache population on create"
        };

        // Act
        var created = await _organizationBusiness.CreateOrganization(uid, dto);

        // Assert - cache is already populated with "not archived", without needing a read first
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(created.Id));
        Assert.NotNull(cached);
        Assert.False(cached.Value);

        // And a subsequent existence check should not need to touch the DB to succeed
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, created.Id, hideArchived: true);
    }

    [Fact]
    public async Task DeleteOrganization_SetsShortTtlDeletedMarker_AndClearsArchivedStatusCache()
    {
        // Arrange - prime the archived-status cache for oid (not archived) before deleting.
        // DeleteOrganization requires the org to be non-archived (throws otherwise - see
        // DeleteOrganization_Fails_IfArchived), so oid (not oid2) is the correct fixture here.
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: true);
        var primedCache = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid));
        Assert.NotNull(primedCache);

        // Act
        await _organizationBusiness.DeleteOrganization(oid);

        // Assert - the old no-TTL archived-status entry is gone
        var staleCache = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid));
        Assert.Null(staleCache);

        // Assert - the short-TTL deleted marker is set
        var deletedMarker = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationDeleted(oid));
        Assert.NotNull(deletedMarker);
        Assert.True(deletedMarker.Value);

        // Assert - existence check now correctly throws, served by the deleted marker rather than the DB
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: true));
    }

    [Fact]
    public async Task ArchiveOrganization_UpdatesArchivedStatusCache_ToTrue_WithoutClearingIt()
    {
        // Arrange - prime the cache with "not archived" (the correct pre-archive state)
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: false);
        var before = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid));
        Assert.NotNull(before);
        Assert.False(before.Value);

        // Act
        await _organizationBusiness.ArchiveOrganization(uid, oid);

        // Assert - cache entry still exists (not cleared) but now reflects archived=true directly
        var after = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid));
        Assert.NotNull(after);
        Assert.True(after.Value);

        // hideArchived:true now correctly excludes the archived org; hideArchived:false still finds it
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: true));
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid, hideArchived: false);
    }

    [Fact]
    public async Task UnarchiveOrganization_UpdatesArchivedStatusCache_ToFalse_WithoutClearingIt()
    {
        // Arrange - oid2 starts archived; prime the cache with that correct state
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: false);
        var before = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid2));
        Assert.NotNull(before);
        Assert.True(before.Value);

        // Act
        await _organizationBusiness.UnarchiveOrganization(uid, oid2);

        // Assert - cache entry still exists but now reflects archived=false directly
        var after = await CacheService.Instance.GetAsync<bool?>(CacheKeys.OrganizationArchivedStatus(oid2));
        Assert.NotNull(after);
        Assert.False(after.Value);

        // Both filter variants now succeed since the org is no longer archived
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: true);
        await ExistenceHelper.EnsureOrganizationExistsAsync(Context, oid2, hideArchived: false);
    }

    #endregion

    // Helper method to create an IFormFile from a string or byte array
    private IFormFile CreateTestFormFile(string fileName, string content, string contentType = "image/png")
    {
        var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return new FormFile(stream, 0, stream.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }
}