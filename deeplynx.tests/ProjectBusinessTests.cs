using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Cache;
using deeplynx.helpers.Hubs;
using deeplynx.helpers.Context;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using deeplynx.models.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Record = deeplynx.datalayer.Models.Record;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Cache;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class ProjectBusinessTests : IntegrationTestBase
{
    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "ProjectBusinessTests");
    private ClassBusiness _classBusiness = null!;
    private FileAzureBusiness _fileAzureBusiness;
    private UserBusiness _userBusiness = null!;
    private DataSourceBusiness _dataSourceBusiness = null!;
    private EncryptionHelper _encryptionHelper = null!;
    private EventBusiness _eventBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private Mock<IEdgeBusiness> _mockEdgeBusiness = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<ProjectBusiness>> _mockLogger = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private Mock<IRelationshipBusiness> _mockRelationshipBusiness = null!;
    private Mock<ILogger<AdminService>> _adminServiceLogger;
    private INotificationBusiness _notificationBusiness = null!;
    private IProjectRolePermissionService _permissionService = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private IAdminService _adminService = null!;
    private Mock<ILogger<ProjectRolePermissionService>> _logger = null!;
    private IObjectStorageBusiness _objectStorageBusiness = null!;
    private Mock<IOrganizationBusiness> _organizationBusiness = null!;
    private ProjectBusiness _projectBusiness = null!;
    private RoleBusiness _roleBusiness = null!;
    private Mock<IBulkCopyUpsertExecutor> _bulkCopyUpsertExecutor = null!;
    private SensitivityLabelBusiness _sensitivityLabelBusiness;
    private RecordBusiness _recordBusiness;
    private TagBusiness _tagBusiness = null!;
    private BulkCopyUpsertExecutor _mockBulkCopyUpsertExecutor = null!;
    private Mock<IProvenanceBusiness> _provenanceBusiness = null!;
    private SensitivityLabelService _sensitivityLabelService = null!;
    private Mock<ILogger<RecordBusiness>> _mockRecordLogger = null!;
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IFileBusinessFactory> _fileBusinessFactory = null!;
    private Mock<IEdgeBusiness> _edgeBusiness = null!;
    private FileBusiness _fileBusiness = null!;
    private Mock<IInsightBusiness> _insightBusiness = null!;
    private Mock<ILogger<OlapBusiness>> _mockTimeseriesLogger = null!;
    private OlapBusiness _olapBusiness = null!;
    private Mock<IRelationshipBusiness> _relationshipBusiness = null!;
    private SensitivityLabelGrantBusiness _sensitivityLabelGrantBusiness = null!; 
    private Mock<IMessagePublisher> _messageBus = null!;
    private long cid; // class ID
    private long did; // datasource ID
    private long os1;
    private long osid;
    private long gid; // group ID
    private long gid2;
    private long oid; // org IDs
    private long oid2;

    private long pid; // project ID
    private long pid2;
    private long pid3;
    private long pid4;
    private long pid5;
    private long rid; // role ID
    private long rid2;
    private long rid3;
    private long uid; // user ID
    private long uid2;
    private long uid3;

    public ProjectBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        Environment.SetEnvironmentVariable("ENCRYPTION_KEY", "SU5TRUNVUkVfREVWX0tFWV8zMl9CWVRFU19MT05HISE="); // 32 bytes
        Environment.SetEnvironmentVariable("ENCRYPTION_IV", "SU5TRUNVUkVfREVWX0lWIQ=="); // 16 bytes

        _encryptionHelper = new EncryptionHelper();
        await base.InitializeAsync();
        Environment.SetEnvironmentVariable("FILE_STORAGE_METHOD", "filesystem");
        Environment.SetEnvironmentVariable("STORAGE_DIRECTORY", "./storage/");
        Environment.SetEnvironmentVariable("AZURE_OBJECT_CONNECTION_STRING", "azure-example-connection-string");
        Environment.SetEnvironmentVariable("AWS_S3_CONNECTION_STRING", "aws-example-connection-string");
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _bulkCopyUpsertExecutor = new Mock<IBulkCopyUpsertExecutor>();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _bulkCopyUpsertExecutor.Object);
        _mockFileAzureBusiness = new Mock<IFileBusiness>();
        _objectStorageBusiness = new ObjectStorageBusiness(Context, _encryptionHelper, _mockFileAzureBusiness.Object, new Mock<IServiceProvider>().Object);
        _mockAdminService = new Mock<IAdminService>();
        _adminServiceLogger = new Mock<ILogger<AdminService>>();
        _adminService = new AdminService(Context, _adminServiceLogger.Object);
        _logger = new Mock<ILogger<ProjectRolePermissionService>>();
        _permissionService = new ProjectRolePermissionService(Context, _logger.Object);
        _mockRelationshipBusiness = new Mock<IRelationshipBusiness>();
        _mockEdgeBusiness = new Mock<IEdgeBusiness>();
        _mockLogger = new Mock<ILogger<ProjectBusiness>>();
        _organizationBusiness = new Mock<IOrganizationBusiness>();

        _roleBusiness = new RoleBusiness(Context, _eventBusiness);
        _userBusiness = new UserBusiness(Context);
        _dataSourceBusiness = new DataSourceBusiness(
            Context, _mockEdgeBusiness.Object,
            _recordBusiness, _eventBusiness, _permissionService, _mockAdminService.Object);
        _classBusiness = new ClassBusiness(
            Context, _recordBusiness,
            _mockRelationshipBusiness.Object, _eventBusiness, _permissionService, _adminService);
        var protectProvider = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        _fileAzureBusiness = new FileAzureBusiness(Context, _encryptionHelper, protectProvider);

        var realFileFilesystemBusiness = new FileFilesystemBusiness(Context, _objectStorageBusiness, _classBusiness, _recordBusiness, protectProvider);

        _fileBusinessFactory = new Mock<IFileBusinessFactory>();
        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(realFileFilesystemBusiness);

        _projectBusiness = new ProjectBusiness(
            Context, _mockLogger.Object,
            _classBusiness, _roleBusiness, _dataSourceBusiness,
            _objectStorageBusiness, _eventBusiness, _organizationBusiness.Object, _notificationBusiness, _fileAzureBusiness, _fileBusinessFactory.Object,
            _userBusiness);

        _relationshipBusiness = new Mock<IRelationshipBusiness>();

        _sensitivityLabelService = new SensitivityLabelService(Context);
        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _provenanceBusiness = new Mock<IProvenanceBusiness>();
        _mockRecordLogger = new Mock<ILogger<RecordBusiness>>();
        _mockBulkCopyUpsertExecutor = new BulkCopyUpsertExecutor();
        _sensitivityLabelBusiness = new SensitivityLabelBusiness(Context, _eventBusiness, _userBusiness, _sensitivityLabelGrantBusiness);
        _tagBusiness = new TagBusiness(Context, _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object);
        _recordBusiness = new RecordBusiness(
            Context,
            _eventBusiness,
            _mockBulkCopyUpsertExecutor,
            _tagBusiness,
            _sensitivityLabelBusiness,
            _sensitivityLabelService,
            _provenanceBusiness.Object,
            _mockRecordLogger.Object, _objectStorageBusiness, _fileBusinessFactory.Object);

        _edgeBusiness = new Mock<IEdgeBusiness>();
        _insightBusiness = new Mock<IInsightBusiness>();
        _mockTimeseriesLogger = new Mock<ILogger<OlapBusiness>>();
        _olapBusiness = new OlapBusiness(Context, _recordBusiness, _objectStorageBusiness, _mockTimeseriesLogger.Object);
        
        _messageBus = new Mock<IMessagePublisher>();

        _fileBusiness = new FileBusiness(
            Context,
            _fileBusinessFactory.Object,
            _dataSourceBusiness,
            _classBusiness,
            _recordBusiness,
            _insightBusiness.Object,
            _olapBusiness,
            _objectStorageBusiness,
            NullLogger<FileBusiness>.Instance,
            _eventBusiness,
            protectProvider,
            _messageBus.Object
        );
    }

    /// <summary>
    /// Creates a fresh, unambiguous user scoped to this test rather than relying on shared
    /// fixture fields (uid2, uid3, etc.) whose exact seed semantics vary by test class.
    /// </summary>
    private async Task<long> CreateTestUserAsync(string label)
    {
        var user = new User
        {
            Name = $"Cache Test {label}",
            Email = $"cachetest-{label}-{Guid.NewGuid()}@test.com",
            Username = $"cachetest-{label}-{Guid.NewGuid()}",
            IsActive = true
        };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        return user.Id;
    }

    #region GetProjectStats Tests

    [Fact]
    public async Task GetProjectStats_Success_ReturnsCorrectCounts()
    {
        // Act
        var result = await _projectBusiness.GetProjectStats(oid, pid);

        // Assert
        Assert.Equal(1, result.classes);
        Assert.Equal(1, result.records);
        Assert.Equal(1, result.datasources);
    }

    #endregion

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        // Add org
        var testOrg = new Organization { Name = "Test Org", CreateContainerPerProject = false };
        var deletedOrg = new Organization { Name = "Delete Me", CreateContainerPerProject = false };
        Context.Organizations.AddRange(testOrg, deletedOrg);
        await Context.SaveChangesAsync();
        oid = testOrg.Id;
        oid2 = deletedOrg.Id;

        // delete org 2
        Context.Organizations.Remove(deletedOrg);
        await Context.SaveChangesAsync();

        // Add projects
        var testProj = new Project
        {
            Name = "Test Project",
            Description = "Test project for unit tests",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        var testProj2 = new Project
        {
            Name = "Other Project",
            Description = "Secondary project for unit tests",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        var loneProj = new Project
        {
            Name = "Lone Project",
            Description = "Project with just the lonely user",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        var arcProj = new Project
        {
            Name = "Archived Project",
            Description = "Archived project for unit tests",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = true,
            OrganizationId = oid
        };
        var groupProj = new Project
        {
            Name = "Other Project 2",
            Description = "Another secondary project for unit tests",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        Context.Projects.AddRange(testProj, testProj2, loneProj, arcProj, groupProj);
        await Context.SaveChangesAsync();
        pid = testProj.Id;
        pid2 = testProj2.Id;
        pid3 = loneProj.Id;
        pid4 = arcProj.Id;
        pid5 = groupProj.Id;

        // Add classes
        var testClass = new Class
        {
            Name = "Test Class",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.Classes.Add(testClass);
        await Context.SaveChangesAsync();
        cid = testClass.Id;

        // Add datasource
        var testDataSource = new DataSource
        {
            Name = "Test DataSource",
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(testDataSource);
        await Context.SaveChangesAsync();
        did = testDataSource.Id;

        // Add record
        var testRecord = new Record
        {
            Name = "Test Record",
            ProjectId = pid,
            OrganizationId = oid,
            DataSourceId = did,
            ClassId = cid,
            Properties = "{}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OriginalId = "test-original-1",
            Description = "Test record for unit tests",
            IsArchived = false
        };
        Context.Records.Add(testRecord);
        await Context.SaveChangesAsync();

        // Add users
        var testUser = new User
        {
            Email = "test@example.com",
            Name = "Test User",
            IsSysAdmin = false
        };
        var missingUser = new User
        {
            Email = "ope@example.com",
            Name = "Missing User",
            IsSysAdmin = false
        };
        var lonelyUser = new User
        {
            Email = "lonely@example.com",
            Name = "Lonely User",
            IsSysAdmin = false
        };
        Context.Users.AddRange(testUser, missingUser, lonelyUser);
        await Context.SaveChangesAsync();
        uid = testUser.Id;
        uid2 = missingUser.Id;
        uid3 = lonelyUser.Id;
        Context.Users.Remove(missingUser);
        await Context.SaveChangesAsync();

        // Add test roles
        var testRole = new Role { Name = "Test Role", OrganizationId = oid };
        var adminRole = new Role { Name = "Admin", OrganizationId = oid };
        var missingRole = new Role { Name = "Missing Role", OrganizationId = oid };
        Context.Roles.AddRange(testRole, missingRole, adminRole);
        await Context.SaveChangesAsync();
        rid = testRole.Id;
        rid2 = missingRole.Id;
        rid3 = adminRole.Id;
        Context.Roles.Remove(missingRole);
        await Context.SaveChangesAsync();

        // Add groups
        var testGroup = new Group { Name = "Test Group", OrganizationId = oid };
        var missingGroup = new Group { Name = "Missing Group", OrganizationId = oid };
        Context.Groups.AddRange(testGroup, missingGroup);
        await Context.SaveChangesAsync();
        gid = testGroup.Id;
        gid2 = missingGroup.Id;
        Context.Groups.Remove(missingGroup);
        await Context.SaveChangesAsync();

        // Add project members
        var projectMembers = new List<ProjectMember>
        {
            new()
            {
                ProjectId = pid,
                UserId = uid,
                RoleId = rid
            },
            new()
            {
                ProjectId = pid2,
                UserId = uid,
                RoleId = rid
            },
            new()
            {
                ProjectId = pid3,
                UserId = uid3
            },
            new()
            {
                ProjectId = pid4,
                UserId = uid
            },
            new()
            {
                ProjectId = pid5,
                GroupId = gid,
                RoleId = rid
            },
            new()
            {
                ProjectId = pid2,
                GroupId = gid,
                RoleId = rid
            }
        };
        Context.ProjectMembers.AddRange(projectMembers);
        await Context.SaveChangesAsync();

        var permissions = new List<Permission>
        {
            new() { Resource = "project", Action = "read", Name = "Read Project", IsDefault = true },
            new() { Resource = "project", Action = "write", Name = "Write Project", IsDefault = true },
            new() { Resource = "object_storage", Action = "read", Name = "Read Object Storage", IsDefault = true },
            new() { Resource = "object_storage", Action = "write", Name = "Write Object Source", IsDefault = true },
            new() { Resource = "data_source", Action = "read", Name = "Read Data Source", IsDefault = true },
            new() { Resource = "data_source", Action = "write", Name = "Write Data Source", IsDefault = true },
            new() { Resource = "record", Action = "read", Name = "Read Record", IsDefault = true },
            new() { Resource = "record", Action = "write", Name = "Write Record", IsDefault = true },
            new() { Resource = "edge", Action = "read", Name = "Read Edge", IsDefault = true },
            new() { Resource = "edge", Action = "write", Name = "Write Edge", IsDefault = true },
            new() { Resource = "file", Action = "read", Name = "Read File", IsDefault = true },
            new() { Resource = "file", Action = "write", Name = "Write File", IsDefault = true },
            new() { Resource = "tag", Action = "read", Name = "Read Tag", IsDefault = true },
            new() { Resource = "tag", Action = "write", Name = "Write Tag", IsDefault = true },
            new() { Resource = "class", Action = "read", Name = "Read Class", IsDefault = true },
            new() { Resource = "class", Action = "write", Name = "Write Class", IsDefault = true },
            new() { Resource = "relationship", Action = "read", Name = "Read Relationship", IsDefault = true },
            new() { Resource = "relationship", Action = "write", Name = "Write Relationship", IsDefault = true },
            new() { Resource = "user", Action = "read", Name = "Read User", IsDefault = true },
            new() { Resource = "user", Action = "write", Name = "Write User", IsDefault = true },
            new() { Resource = "group", Action = "read", Name = "Read Group", IsDefault = true },
            new() { Resource = "group", Action = "write", Name = "Write Group", IsDefault = true },
            new() { Resource = "organization", Action = "read", Name = "Read Organization", IsDefault = true },
            new() { Resource = "organization", Action = "write", Name = "Write Organization", IsDefault = true },
            new() { Resource = "role", Action = "read", Name = "Read Role", IsDefault = true },
            new() { Resource = "role", Action = "write", Name = "Write Role", IsDefault = true },
            new() { Resource = "permission", Action = "read", Name = "Read Permission", IsDefault = true },
            new() { Resource = "permission", Action = "write", Name = "Write Permission", IsDefault = true },
            new()
            {
                Resource = "sensitivity_label", Action = "read", Name = "Read Sensitivity Label", IsDefault = true
            },
            new()
            {
                Resource = "sensitivity_label", Action = "write", Name = "Write Sensitivity Label", IsDefault = true
            }
        };

        Context.Permissions.AddRange(permissions);
        await Context.SaveChangesAsync();

        // Add object storage
        var config = new ObjectStorageConfigDto
        {
            MountPath = _testDirectory
        };
        var objectStorageFs = new ObjectStorage
        {
            Name = "Object Storage 1",
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(config),
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.ObjectStorages.Add(objectStorageFs);
        await Context.SaveChangesAsync();
        osid = objectStorageFs.Id;

        // Add object storage
        var os1Config = new JsonObject
        {
            ["MountPath"] = "../data/duckdb"
        };
        var objectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 1",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os1Config),
        };

        Context.ObjectStorages.Add(objectStorage);
        await Context.SaveChangesAsync();
        os1 = objectStorage.Id;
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

    #region CreateProject Tests

    [Fact]
    public async Task CreateProject_Success_ReturnsCorrectFields()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateProjectRequestDto
        {
            Name = $"Test Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            Abbreviation = "TST",
            Banner = "Test Banner",
        };

        // Act
        var result = await _projectBusiness.CreateProject(uid, oid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.Equal(dto.Abbreviation, result.Abbreviation);
        Assert.Equal(oid, result.OrganizationId);
        Assert.Equal(uid, result.LastUpdatedBy);
        Assert.Equal(dto.Banner, result.Banner);

        // Ensure that the project create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Equal(3, eventList.Count);
        Assert.Single(eventList, e =>
            e.ProjectId == result.Id &&
            e.Operation == "create" &&
            e.EntityType == "project" &&
            e.EntityId == result.Id
        );
    }

    [Fact]
    public async Task CreateProject_Creates_DefaultClasses()
    {
        // Arrange
        var dto = new CreateProjectRequestDto
        {
            Name = $"Test Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            Abbreviation = "TST"
        };

        // Act
        var project = await _projectBusiness.CreateProject(uid, oid, dto);

        // Assert
        Assert.Equal(dto.Name, project.Name);
        var classResult = await _classBusiness.GetAllClasses(
            uid, oid, [project.Id], true);

        Assert.Equal(3, classResult.Count);

        var names = classResult.Select(c => c.Name).ToList();

        Assert.Contains("File", names);
        Assert.Contains("Report", names);
        Assert.Contains("Timeseries", names);

        // Ensure that the project create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Equal(3, eventList.Count);
        Assert.Single(eventList, e =>
            e.ProjectId == project.Id &&
            e.Operation == "create" &&
            e.EntityType == "project" &&
            e.EntityId == project.Id
        );
    }

    [Fact]
    public async Task CreateProject_Creates_DefaultDataSource()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateProjectRequestDto
        {
            Name = $"Test Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            Abbreviation = "TST"
        };

        // Act
        var project = await _projectBusiness.CreateProject(uid, oid, dto);

        // Assert
        Assert.Equal(dto.Name, project.Name);
        var dataSourceResult = await _dataSourceBusiness.GetAllDataSources(uid, oid, [project.Id]);
        Assert.Single(dataSourceResult);
        Assert.Equal("Default Data Source", dataSourceResult[0].Name);
        Assert.Equal("This data source was created alongside the project for ease of use.",
            dataSourceResult[0].Description);

        // Ensure that the project create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Equal(3, eventList.Count);
        Assert.Single(eventList, e =>
            e.ProjectId == project.Id &&
            e.Operation == "create" &&
            e.EntityType == "project" &&
            e.EntityId == project.Id
        );
    }

    [Fact]
    public async Task CreateProject_Fails_IfNoName()
    {
        // Arrange
        var dto = new CreateProjectRequestDto { Name = null!, Description = "Test Description" };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(() => _projectBusiness.CreateProject(uid, oid, dto));

        // Ensure that no project create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateProject_Fails_IfNoUser()
    {
        // Arrange
        var dto = new CreateProjectRequestDto { Name = "Test", Description = "Test Description" };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() => _projectBusiness.CreateProject(uid2, oid, dto));

        Assert.Contains($"User with id {uid2} not found", exception.Message);
    }

    [Fact]
    public async Task CreateProject_Fails_IfEmptyName()
    {
        // Arrange
        var dto = new CreateProjectRequestDto { Name = "", Description = "Test Description" };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(() => _projectBusiness.CreateProject(uid, oid, dto));

        // Ensure that no project create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateProject_Success_IfOrgIdSupplied()
    {
        // Arrange
        var dto = new CreateProjectRequestDto
        {
            Name = "Idaho Test",
            Description = "Test Description"
        };

        // Act
        var result = await _projectBusiness.CreateProject(uid, oid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.Equal(oid, result.OrganizationId);
        var persisted = await Context.Projects.FindAsync(result.Id);
        Assert.NotNull(persisted);
        Assert.Equal(oid, persisted.OrganizationId);

        //Ensure
        _organizationBusiness.Verify(
            x => x.GetAllOrganizations(It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<bool>()),
            Times.Never);
        _organizationBusiness.Verify(
            x => x.CreateOrganization(uid, It.IsAny<CreateOrganizationRequestDto>(), It.IsAny<bool>()),
            Times.Never);
        _organizationBusiness.Verify(
            x => x.AddUserToOrganization(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<bool>()),
            Times.Never);
    }

    #endregion

    #region GetAllProjects (V1 / Legacy) Tests

    [Fact]
    public async Task GetAllProjects_ReturnsProjectsForUser()
    {
        // Act
        var listForTestUser = (await _projectBusiness.GetAllProjects(uid, oid)).ToList();
        var listForLonely = (await _projectBusiness.GetAllProjects(uid3, oid)).ToList();

        // Assert
        Assert.NotNull(listForTestUser);
        Assert.NotEmpty(listForTestUser);
        Assert.Equal(2, listForTestUser.Count);
        Assert.Contains(listForTestUser, p => p.Name == "Test Project");
        Assert.Contains(listForTestUser, p => p.Name == "Other Project");

        Assert.NotNull(listForLonely);
        Assert.NotEmpty(listForLonely);
        Assert.Single(listForLonely);
        Assert.Contains(listForLonely, p => p.Name == "Lone Project");
    }

    [Fact]
    public async Task GetAllProjects_SysAdmin_ReturnsAllProjects()
    {
        // Arrange - Mark TestUser as sys admin
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var listForSysAdmin = (await _projectBusiness.GetAllProjects(uid, oid)).ToList();

        // Assert
        Assert.NotNull(listForSysAdmin);
        Assert.NotEmpty(listForSysAdmin);
        Assert.Equal(4, listForSysAdmin.Count); // Should see all non-archived projects
        Assert.Contains(listForSysAdmin, p => p.Name == "Test Project");
        Assert.Contains(listForSysAdmin, p => p.Name == "Other Project");
        Assert.Contains(listForSysAdmin, p => p.Name == "Lone Project");
    }

    [Fact]
    public async Task GetAllProjects_OrgAdmin_ReturnsAllOrganizationProjects()
    {
        // Arrange - LonelyUser is only a member of Lone Project, but org admin should see the whole org.
        Context.OrganizationUsers.Add(new OrganizationUser
        {
            OrganizationId = oid,
            UserId = uid3,
            IsOrgAdmin = true
        });
        await Context.SaveChangesAsync();

        // Act
        var listForOrgAdmin = (await _projectBusiness.GetAllProjects(uid3, oid)).ToList();

        // Assert
        Assert.NotNull(listForOrgAdmin);
        Assert.NotEmpty(listForOrgAdmin);
        Assert.Equal(4, listForOrgAdmin.Count);
        Assert.Contains(listForOrgAdmin, p => p.Name == "Test Project");
        Assert.Contains(listForOrgAdmin, p => p.Name == "Other Project");
        Assert.Contains(listForOrgAdmin, p => p.Name == "Lone Project");
        Assert.Contains(listForOrgAdmin, p => p.Name == "Other Project 2");
        Assert.DoesNotContain(listForOrgAdmin, p => p.Name == "Archived Project");
    }

    [Fact]
    public async Task GetAllProjects_SysAdmin_IncludesArchivedWhenSpecified()
    {
        // Arrange - Mark TestUser as sys admin
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var listWithArchived = (await _projectBusiness.GetAllProjects(uid, oid, false)).ToList();

        // Assert
        Assert.NotNull(listWithArchived);
        Assert.NotEmpty(listWithArchived);
        Assert.Equal(5, listWithArchived.Count); // Should see all projects including archived
        Assert.Contains(listWithArchived, p => p.Name == "Test Project");
        Assert.Contains(listWithArchived, p => p.Name == "Other Project");
        Assert.Contains(listWithArchived, p => p.Name == "Lone Project");
        Assert.Contains(listWithArchived, p => p.Name == "Archived Project");
    }

    [Fact]
    public async Task GetAllProjects_NonSysAdmin_OnlySeesTheirProjects()
    {
        // Arrange - Ensure TestUser is NOT sys admin
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = false;
        await Context.SaveChangesAsync();

        // Act
        var listForRegularUser = (await _projectBusiness.GetAllProjects(uid, oid)).ToList();

        // Assert
        Assert.NotNull(listForRegularUser);
        Assert.NotEmpty(listForRegularUser);
        Assert.Equal(2, listForRegularUser.Count); // Should only see projects they're members of
        Assert.Contains(listForRegularUser, p => p.Name == "Test Project");
        Assert.Contains(listForRegularUser, p => p.Name == "Other Project");
        Assert.DoesNotContain(listForRegularUser, p => p.Name == "Lone Project");
    }

    [Fact]
    public async Task GetAllProjects_Fails_IfUserDoesNotExist()
    {
        // Arrange
        const long nonExistentUserId = 999999;

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() => _projectBusiness.GetAllProjects(nonExistentUserId, oid));

        Assert.Contains($"User with id {nonExistentUserId} not found.", exception.Message);
    }

    [Fact]
    public async Task GetAllProjects_FiltersByOrganizationId()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var projectsForOrganization = (await _projectBusiness.GetAllProjects(uid, oid)).ToList();

        // Assert
        Assert.NotNull(projectsForOrganization);
        Assert.NotEmpty(projectsForOrganization);
        Assert.Equal(4, projectsForOrganization.Count);
        Assert.All(projectsForOrganization, p => Assert.Equal(oid, p.OrganizationId));
    }

    #endregion

    #region GetAllProjectsPaginated Tests

    private static PaginatedRequestDto DefaultPagination(int pageNumber = 1, int pageSize = 100)
    {
        return new PaginatedRequestDto
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    [Fact]
    public async Task GetAllProjectsPaginated_ReturnsProjectsForUser()
    {
        // Act
        var forTestUser = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), true);
        var forLonely = await _projectBusiness.GetAllProjectsPaginated(uid3, oid, DefaultPagination(), true);

        // Assert
        Assert.Equal(2, forTestUser.TotalCount);
        Assert.Equal(2, forTestUser.Items.Count);
        Assert.Contains(forTestUser.Items, p => p.Id == pid);
        Assert.Contains(forTestUser.Items, p => p.Id == pid2);

        Assert.Equal(1, forLonely.TotalCount);
        Assert.Single(forLonely.Items);
        Assert.Contains(forLonely.Items, p => p.Id == pid3);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_ExcludesArchived_ByDefault()
    {
        // Act - uid is a member of pid4 (archived), but hideArchived defaults to true
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination());

        // Assert
        Assert.DoesNotContain(result.Items, p => p.Id == pid4);
        Assert.All(result.Items, p => Assert.False(p.IsArchived));
    }

    [Fact]
    public async Task GetAllProjectsPaginated_HideArchivedFalse_IncludesArchivedProjects()
    {
        // Act - uid is a direct member of pid4 (archived)
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), false);

        // Assert
        Assert.Equal(3, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid4 && p.IsArchived);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_SysAdmin_ReturnsAllNonArchivedProjects()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), true);

        // Assert - sees all non-archived org projects, membership no longer matters
        Assert.Equal(4, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid);
        Assert.Contains(result.Items, p => p.Id == pid2);
        Assert.Contains(result.Items, p => p.Id == pid3);
        Assert.Contains(result.Items, p => p.Id == pid5);
        Assert.DoesNotContain(result.Items, p => p.Id == pid4);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_SysAdmin_HideArchivedFalse_ReturnsAllProjects()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), false);

        // Assert - all 5 projects in the org, including archived
        Assert.Equal(5, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid4 && p.IsArchived);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_OrgAdmin_ReturnsAllOrganizationProjects()
    {
        // Arrange - lonelyUser is only a direct member of pid3, but org admin should see the whole org
        Context.OrganizationUsers.Add(new OrganizationUser
        {
            OrganizationId = oid,
            UserId = uid3,
            IsOrgAdmin = true
        });
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid3, oid, DefaultPagination(), true);

        // Assert
        Assert.Equal(4, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid);
        Assert.Contains(result.Items, p => p.Id == pid2);
        Assert.Contains(result.Items, p => p.Id == pid3);
        Assert.Contains(result.Items, p => p.Id == pid5);
        Assert.DoesNotContain(result.Items, p => p.Id == pid4);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_GroupMembership_GrantsAccess()
    {
        // Arrange - pid5's ProjectMember row grants access via GroupId = gid; add lonelyUser to that group
        var group = await Context.Groups.FindAsync(gid);
        var lonelyUser = await Context.Users.FindAsync(uid3);
        group!.Users.Add(lonelyUser!);
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid3, oid, DefaultPagination(), true);

        // Assert - lonelyUser now sees pid3 (direct), plus pid2 and pid5 (via group gid)
        Assert.Equal(3, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid3);
        Assert.Contains(result.Items, p => p.Id == pid5);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_NonMemberNonAdmin_ReturnsEmptyPaginatedResponse()
    {
        // Arrange - a user with no project memberships and no admin rights
        var outsider = new User { Email = "outsider@example.com", Name = "Outsider", IsSysAdmin = false };
        Context.Users.Add(outsider);
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(outsider.Id, oid, DefaultPagination(), true);

        // Assert
        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(100, result.PageSize);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_Fails_IfUserDoesNotExist()
    {
        // Arrange
        const long nonExistentUserId = 999999;

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _projectBusiness.GetAllProjectsPaginated(nonExistentUserId, oid, DefaultPagination(), true));

        Assert.Contains($"User with id {nonExistentUserId} not found.", exception.Message);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_Fails_IfUserWasDeleted()
    {
        // Act & Assert - uid2 (missingUser) was added then removed in SeedTestDataAsync
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _projectBusiness.GetAllProjectsPaginated(uid2, oid, DefaultPagination(), true));

        Assert.Contains($"User with id {uid2} not found.", exception.Message);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_FiltersByOrganizationId()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), true);

        // Assert
        Assert.Equal(4, result.TotalCount);
        Assert.All(result.Items, p => Assert.Equal(oid, p.OrganizationId));
    }

    [Fact]
    public async Task GetAllProjectsPaginated_ReturnsAllProperties_Correctly()
    {
        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(), true);
        var dto = result.Items.First(p => p.Id == pid);

        // Assert
        Assert.Equal(pid, dto.Id);
        Assert.Equal("Test Project", dto.Name);
        Assert.Equal("Test project for unit tests", dto.Description);
        Assert.Equal("TST", dto.Abbreviation);
        Assert.Equal(oid, dto.OrganizationId);
        Assert.False(dto.IsArchived);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_Paginates_Correctly()
    {
        // Arrange - sys admin sees 4 non-archived projects total (pid, pid2, pid3, pid5)
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        var pageOne = DefaultPagination(pageNumber: 1, pageSize: 3);
        var pageTwo = DefaultPagination(pageNumber: 2, pageSize: 3);

        // Act
        var firstPage = await _projectBusiness.GetAllProjectsPaginated(uid, oid, pageOne, true);
        var secondPage = await _projectBusiness.GetAllProjectsPaginated(uid, oid, pageTwo, true);

        // Assert
        Assert.Equal(4, firstPage.TotalCount);
        Assert.Equal(3, firstPage.Items.Count);
        Assert.Equal(4, secondPage.TotalCount);
        Assert.Single(secondPage.Items);

        var firstPageIds = firstPage.Items.Select(p => p.Id).ToHashSet();
        var secondPageIds = secondPage.Items.Select(p => p.Id).ToHashSet();
        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    [Fact]
    public async Task GetAllProjectsPaginated_PageSizeNegativeOne_ReturnsAllProjects_IgnoringPageNumber()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        var sentinel = DefaultPagination(pageNumber: 5, pageSize: -1);

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, sentinel, true);

        // Assert
        Assert.Equal(4, result.TotalCount);
        Assert.Equal(4, result.Items.Count);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(4, result.PageSize);
        Assert.DoesNotContain(result.Items, p => p.Id == pid4);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_PageSizeNegativeOne_RespectsHideArchivedFilter()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        // Act - request everything with hideArchived = false
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, DefaultPagination(pageSize: -1), false);

        // Assert
        Assert.Equal(5, result.TotalCount);
        Assert.Contains(result.Items, p => p.Id == pid4 && p.IsArchived);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_PageSizeNegativeOne_NonMemberNonAdmin_ReturnsEmptyPaginatedResponse()
    {
        // Arrange
        var outsider = new User { Email = "outsider2@example.com", Name = "Outsider Two", IsSysAdmin = false };
        Context.Users.Add(outsider);
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(
            outsider.Id, oid, DefaultPagination(pageSize: -1), true);

        // Assert
        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_PageSizeZero_ReturnsEmptyItems_ButAccurateTotalCount()
    {
        // Arrange - sys admin sees 4 non-archived projects total
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        var zeroSize = DefaultPagination(pageNumber: 1, pageSize: 0);

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, zeroSize, true);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(4, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    [Fact]
    public async Task GetAllProjectsPaginated_PageSizeZero_OnAnyPageNumber_StillReturnsEmptyItems()
    {
        // Arrange
        var user = await Context.Users.FindAsync(uid);
        user!.IsSysAdmin = true;
        await Context.SaveChangesAsync();

        var zeroSizePageThree = DefaultPagination(pageNumber: 3, pageSize: 0);

        // Act
        var result = await _projectBusiness.GetAllProjectsPaginated(uid, oid, zeroSizePageThree, true);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(4, result.TotalCount);
        Assert.Equal(3, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    #endregion

    #region UpdateProject Tests

    [Fact]
    public async Task UpdateProject_Success_ReturnsCorrectValues()
    {
        // Arrange
        var originalProj = await Context.Projects.FindAsync(pid);
        var originalUpdatedAt = originalProj.LastUpdatedAt;

        var dto = new UpdateProjectRequestDto
        {
            Name = $"Updated Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Updated Description",
            Abbreviation = "UPD",
            Banner = "Updated Banner"
        };

        // Act
        var updatedResult = await _projectBusiness.UpdateProject(uid, oid, pid, dto);

        // Assert
        Assert.True(originalProj.Id == updatedResult.Id);
        Assert.True(originalUpdatedAt <= updatedResult.LastUpdatedAt);
        Assert.Equal(originalProj.Name, updatedResult.Name);
        Assert.Equal(originalProj.Description, updatedResult.Description);
        Assert.Equal(originalProj.Abbreviation, updatedResult.Abbreviation);
        Assert.Equal(originalProj.OrganizationId, updatedResult.OrganizationId);
        Assert.Equal(uid, updatedResult.LastUpdatedBy);
        Assert.Equal(dto.Banner, updatedResult.Banner);

        // Ensure that Project Update Event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(oid, actualEvent.OrganizationId);
        Assert.Equal("project", actualEvent.EntityType);
        Assert.Equal(pid, actualEvent.EntityId);
        Assert.Equal("update", actualEvent.Operation);
    }

    [Fact]
    public async Task UpdateProject_Fails_IfNotFound()
    {
        // Arrange
        var dto = new UpdateProjectRequestDto
        {
            Name = "Updated Project",
            Description = "Updated Description",
            Abbreviation = "UPD"
        };
        const long nonExistentId = 999999;

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UpdateProject(uid, oid, nonExistentId, dto));

        Assert.Contains($"Project with id {nonExistentId} not found", exception.Message);

        // Ensure that no project update event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region DeleteProject Tests

    [Fact]
    public async Task DeleteProject_Success_WhenExists()
    {
        // Act
        var deletedResult = await _projectBusiness.DeleteProject(uid, oid, pid);

        // Assert
        Assert.True(deletedResult);
        var deletedProject = await Context.Projects.FindAsync(pid);
        Assert.Null(deletedProject);
    }

    [Fact]
    public async Task DeleteProject_Fails_IfNotFound()
    {
        // Arrange
        const long nonExistentId = 999999;

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.DeleteProject(uid, oid, nonExistentId));

        Assert.Contains($"Project with id {nonExistentId} not found.", exception.Message);
    }

    #endregion

    #region Integration DeleteProject Tests

    [Fact]
    public async Task DeleteProject_FileDeleted_DeletesProjectFile()
    {
        // Create record file
        var file = CreateMockFile("file_that_is_deleted.txt");
        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Delete project and files
        var result = await _projectBusiness.DeleteProject(uid, oid, pid);
        Assert.True(result);

        // Check file
        Assert.False(File.Exists(record.Uri));
    }

    [Fact]
    public async Task DeleteProject_FileSaved_DeletesProjectNotFile()
    {
        // Disable file deletion
        var os = await Context.ObjectStorages.FindAsync(osid);
        os!.FilesDeletable = false;
        await Context.SaveChangesAsync();

        // Create record file
        var file = CreateMockFile("not_file_that_is_deleted.txt");
        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Delete project but not files
        var result = await _projectBusiness.DeleteProject(uid, oid, pid);
        Assert.True(result);

        // Check file
        Assert.True(File.Exists(record.Uri));
    }

    private static FormFile CreateMockFile(string fileName, string content = "Mock File")
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var stream = new MemoryStream(bytes)
        {
            Position = 0
        };
        var contentType = fileName.EndsWith(".csv", StringComparison.InvariantCultureIgnoreCase)
            ? "text/csv"
            : "text/plain";

        return new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    #endregion

    #region ArchiveProject Tests

    [Fact]
    public async Task ArchiveProject_Success_WhenExists()
    {
        // Arrange
        var originalProject = await Context.Projects.FindAsync(pid);
        var originalUpdatedAt = originalProject.LastUpdatedAt;

        // Act
        var archivedResult = await _projectBusiness.ArchiveProject(uid, oid, pid);

        // Assert
        Assert.True(archivedResult);

        // Force EF to sync with database
        Context.ChangeTracker.Clear();

        // verify saved in db
        var archivedProject = await Context.Projects.FindAsync(pid);
        Assert.NotNull(archivedProject);
        Assert.True(archivedProject.IsArchived);

        //verify other fields preserved
        Assert.True(originalProject.Id == archivedProject.Id);
        Assert.True(originalUpdatedAt <= archivedProject.LastUpdatedAt);
        Assert.Equal(originalProject.Name, archivedProject.Name);
        Assert.Equal(originalProject.Description, archivedProject.Description);
        Assert.Equal(originalProject.Abbreviation, archivedProject.Abbreviation);
        Assert.Equal(originalProject.OrganizationId, archivedProject.OrganizationId);
        Assert.Equal(uid, archivedProject.LastUpdatedBy);


        // Ensure that project soft delete event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("project", actualEvent.EntityType);
        Assert.Equal(pid, actualEvent.EntityId);
        Assert.Equal("archive", actualEvent.Operation);
    }

    [Fact]
    public async Task ArchiveProject_Fails_IfNotFound()
    {
        // Arrange
        const long nonExistentId = 999999;

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.ArchiveProject(uid, oid, nonExistentId));

        Assert.Contains($"Project with id {nonExistentId}", exception.Message);

        // Ensure that project soft delete event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region UnarchiveProject Tests

    [Fact]
    public async Task UnarchiveProject_Success_WhenArchived()
    {
        // Arrange
        var originalProject = await Context.Projects.FindAsync(pid4);
        var originalUpdatedAt = originalProject.LastUpdatedAt;

        // Act
        var unarchivedResult = await _projectBusiness.UnarchiveProject(uid, oid, pid4); //pid4 is archived

        // Assert
        Assert.True(unarchivedResult);

        // Force EF to sync with database
        Context.ChangeTracker.Clear();

        // Verify archived false in DB
        var unarchivedProject = await Context.Projects.FindAsync(pid4);
        Assert.NotNull(unarchivedProject);
        Assert.False(unarchivedProject.IsArchived);
        Assert.Equal(uid, unarchivedProject.LastUpdatedBy);

        // verify saved in db
        var archivedProject = await Context.Projects.FindAsync(pid4);
        Assert.NotNull(archivedProject);
        Assert.False(archivedProject.IsArchived);

        //verify other fields preserved
        Assert.True(originalProject.Id == archivedProject.Id);
        Assert.True(originalUpdatedAt <= archivedProject.LastUpdatedAt);
        Assert.Equal(originalProject.Name, archivedProject.Name);
        Assert.Equal(originalProject.Description, archivedProject.Description);
        Assert.Equal(originalProject.Abbreviation, archivedProject.Abbreviation);
        Assert.Equal(originalProject.OrganizationId, archivedProject.OrganizationId);
        Assert.Equal(uid, archivedProject.LastUpdatedBy);
    }

    [Fact]
    public async Task UnarchiveProject_Fails_IfNotFound()
    {
        // Arrange
        const long nonExistentId = 999999;

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UnarchiveProject(uid, oid, nonExistentId));

        Assert.Contains("Project not found or is not archived.", exception.Message);
    }

    [Fact]
    public async Task UnarchiveProject_Fails_IfNotArchived()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UnarchiveProject(uid, oid, pid)); // pid is not archived

        Assert.Contains("Project not found or is not archived.", exception.Message);
    }

    #endregion

    #region DTO Tests

    [Fact]
    public void ProjectRequestDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Act
        var dto = new CreateProjectRequestDto
        {
            Name = "Test Project",
            Description = "Test Description",
            Abbreviation = "TST"
        };

        // Assert
        Assert.Equal("Test Project", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("TST", dto.Abbreviation);
    }

    [Fact]
    public void ProjectResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var dto = new ProjectResponseDto
        {
            Id = 1,
            Name = "Test Project",
            Description = "Test Description",
            Abbreviation = "TST",
            LastUpdatedBy = uid,
            LastUpdatedAt = now,
            IsArchived = false
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("Test Project", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("TST", dto.Abbreviation);
        Assert.Equal(uid, dto.LastUpdatedBy);
        Assert.False(dto.IsArchived);
    }

    #endregion

    #region GetProjectMembers Tests

    [Fact]
    public async Task GetProjectMembers_WithOnlyUsers_ReturnsUserMembers()
    {
        // Act
        var result = await _projectBusiness.GetProjectMembers(pid); // proj with only users
        var members = result.ToList();

        // Assert
        Assert.NotEmpty(members);
        Assert.Single(members);
        Assert.All(members, m => Assert.Equal("user", m.Type));
        Assert.Contains(members, m => m.Name == "Test User" && m.Email == "test@example.com" && m.Role == "Test Role");
    }

    [Fact]
    public async Task GetProjectMembers_WithOnlyGroups_ReturnsGroupMembers()
    {
        // Act
        var result = await _projectBusiness.GetProjectMembers(pid5); // proj with only groups
        var members = result.ToList();

        // Assert
        Assert.NotEmpty(members);
        Assert.Single(members);
        Assert.All(members, m => Assert.Equal("group", m.Type));
        Assert.Contains(members, m => m.Name == "Test Group" && m.Email == string.Empty && m.Role == "Test Role");
    }

    [Fact]
    public async Task GetProjectMembers_WithUsersAndGroups_ReturnsBothTypes()
    {
        // Act
        var result = await _projectBusiness.GetProjectMembers(pid2);
        var members = result.ToList();

        // Assert
        Assert.NotEmpty(members);
        Assert.Equal(2, members.Count);

        // Verify user
        Assert.Contains(members, m => m.Name == "Test User" && m.Email == "test@example.com" && m.Role == "Test Role");

        // Verify group
        Assert.Contains(members, m => m.Name == "Test Group" && m.Email == string.Empty && m.Role == "Test Role");

        // Verify mix of emails (users have emails, groups don't)
        var usersWithEmails = members.Where(m => !string.IsNullOrEmpty(m.Email)).ToList();
        var groupsWithoutEmails = members.Where(m => string.IsNullOrEmpty(m.Email)).ToList();
        Assert.All(usersWithEmails, m => Assert.Equal("user", m.Type));
        Assert.All(groupsWithoutEmails, m => Assert.Equal("group", m.Type));
        Assert.Single(usersWithEmails);
        Assert.Single(groupsWithoutEmails);
    }

    #endregion

    #region AddMemberToProject Tests

    [Fact]
    public async Task AddProjectAdminUser_UpdatesProjectAdminCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectAdmin(uid, pid3);

        await CacheService.Instance.SetAsync(
            cacheKey,
            false,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.AddMemberToProject(
            pid3,
            null,
            uid,
            null,
            makeProjectAdmin: true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(cacheKey));
    }

    [Fact]
    public async Task AddMemberToProject_ForGroup_UpdatesEveryGroupUsersCache()
    {
        // Arrange
        var group = await Context.Groups
            .Include(g => g.Users)
            .SingleAsync(g => g.Id == gid);
        var firstUser = await Context.Users.SingleAsync(u => u.Id == uid);
        var secondUser = await Context.Users.SingleAsync(u => u.Id == uid3);

        group.Users.Add(firstUser);
        group.Users.Add(secondUser);
        await Context.SaveChangesAsync();

        var firstKey = CacheKeys.ProjectAdmin(uid, pid3);
        var secondKey = CacheKeys.ProjectAdmin(uid3, pid3);
        var unrelatedKey = CacheKeys.ProjectAdmin(uid2, pid3);

        await CacheService.Instance.SetAsync(
            firstKey,
            false,
            TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(
            secondKey,
            false,
            TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(
            unrelatedKey,
            false,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.AddMemberToProject(
            pid3,
            null,
            null,
            gid,
            makeProjectAdmin: true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(firstKey));
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(secondKey));
        Assert.Equal(
            false,
            await CacheService.Instance.GetAsync<bool?>(unrelatedKey));

        await CacheService.Instance.DeleteAsync(firstKey);
        await CacheService.Instance.DeleteAsync(secondKey);
        await CacheService.Instance.DeleteAsync(unrelatedKey);
    }

    [Fact]
    public async Task AddMemberToProject_CanAddUserToProject_WithoutRole()
    {
        // Act
        var result = await _projectBusiness.AddMemberToProject(pid3, null, uid, null);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.UserId == uid);
        Assert.NotNull(projectMember);
        Assert.Null(projectMember.RoleId);
    }

    [Fact]
    public async Task AddMemberToProject_CanAddGroupToProject_WithoutRole()
    {
        // Act
        var result = await _projectBusiness.AddMemberToProject(pid3, null, null, gid);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.GroupId == gid);
        Assert.NotNull(projectMember);
        Assert.Null(projectMember.RoleId);
    }

    [Fact]
    public async Task AddMemberToProject_CanAddUserToProject_WithRole()
    {
        // Act
        var result = await _projectBusiness.AddMemberToProject(pid3, rid, uid, null);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.UserId == uid);
        Assert.NotNull(projectMember);
        Assert.Equal(rid, projectMember.RoleId);
    }

    [Fact]
    public async Task AddMemberToProject_CanAddGroupToProject_WithRole()
    {
        // Act
        var result = await _projectBusiness.AddMemberToProject(pid3, rid, null, gid);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.GroupId == gid);
        Assert.NotNull(projectMember);
        Assert.Equal(rid, projectMember.RoleId);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfBothUserAndGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _projectBusiness.AddMemberToProject(pid3, null, uid, gid));

        Assert.Contains("Please provide only one of User ID or Group ID, not both", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfNeitherUserNorGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _projectBusiness.AddMemberToProject(pid3, null, null, null));

        Assert.Contains("One of User ID or Group ID must be provided", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfUserDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.AddMemberToProject(pid3, null, uid2, null));

        Assert.Contains($"User with id {uid2} not found", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfGroupDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.AddMemberToProject(pid3, null, null, gid2));

        Assert.Contains($"Group with id {gid2} not found", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfRoleDoesNotExist()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.AddMemberToProject(pid3, rid2, uid, null));

        Assert.Contains($"Role with id {rid2} not found", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfProjectDoesNotExist()
    {
        // Act & Assert
        const long MissingProjectId = 999999;
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.AddMemberToProject(MissingProjectId, null, uid, null)
        );
        Assert.Equal($"Project with id {MissingProjectId} not found", exception.Message);
    }

    [Fact]
    public async Task AddMemberToProject_Fails_IfProjectMemberExists()
    {
        // Add the member first
        await _projectBusiness.AddMemberToProject(pid3, null, uid, null);

        // Act & Assert - try to add the same member again
        var result = await _projectBusiness.AddMemberToProject(pid3, null, uid, null);
        Assert.False(result); // Should return false when member already exists
    }

    [Fact]
    public async Task AddMemberToProject_InvalidatesProjectPermissionCache_ForUser()
    {
        var newUserId = await CreateTestUserAsync(nameof(AddMemberToProject_InvalidatesProjectPermissionCache_ForUser));

        var staleKey = CacheKeys.ProjectPermission(newUserId, pid, "read", "test");
        await CacheService.Instance.SetAsync(staleKey, false, (TimeSpan?)null);

        await _projectBusiness.AddMemberToProject(pid, rid, newUserId, null);

        Assert.Null(await CacheService.Instance.GetAsync<bool?>(staleKey));
    }

    [Fact]
    public async Task AddMemberToProject_InvalidatesProjectPermissionCache_ForAllGroupMembers()
    {
        var memberUserId1 = await CreateTestUserAsync("GroupMember1");
        var memberUserId2 = await CreateTestUserAsync("GroupMember2");

        var group = new Group { Name = $"Cache Test Group {Guid.NewGuid()}", OrganizationId = oid };
        Context.Groups.Add(group);
        await Context.SaveChangesAsync();

        var member1 = await Context.Users.FirstAsync(u => u.Id == memberUserId1);
        var member2 = await Context.Users.FirstAsync(u => u.Id == memberUserId2);
        group.Users.Add(member1);
        group.Users.Add(member2);
        await Context.SaveChangesAsync();

        var staleKey1 = CacheKeys.ProjectPermission(memberUserId1, pid, "read", "test");
        var staleKey2 = CacheKeys.ProjectPermission(memberUserId2, pid, "read", "test");
        await CacheService.Instance.SetAsync(staleKey1, false, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(staleKey2, false, (TimeSpan?)null);

        await _projectBusiness.AddMemberToProject(pid, rid, null, group.Id);

        Assert.Null(await CacheService.Instance.GetAsync<bool?>(staleKey1));
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(staleKey2));
    }

    #endregion

    #region UpdateProjectMemberRole Tests

    [Fact]
    public async Task UpdateProjectMemberRole_WithAdminStatus_UpdatesProjectAdminCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectAdmin(uid, pid);

        await CacheService.Instance.SetAsync(
            cacheKey,
            false,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.UpdateProjectMemberRole(
            pid,
            rid,
            uid,
            null,
            isProjectAdmin: true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(cacheKey));
    }

    [Fact]
    public async Task UpdateProjectMemberRole_WithoutAdminStatus_DoesNotInvalidateProjectAdminCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectAdmin(uid, pid);
        await CacheService.Instance.SetAsync(cacheKey, false, TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.UpdateProjectMemberRole(
            pid,
            rid,
            uid,
            null);

        // Assert
        Assert.True(result);
        Assert.False(await CacheService.Instance.GetAsync<bool?>(cacheKey));

        await CacheService.Instance.DeleteAsync(cacheKey);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_CanUpdateUserRole()
    {
        var originalRole = new Role
        {
            Name = "Original Role",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        var newRole = new Role
        {
            Name = "New Role",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        Context.Roles.AddRange(originalRole, newRole);
        await Context.SaveChangesAsync();

        // Add member with original role
        await _projectBusiness.AddMemberToProject(pid3, originalRole.Id, uid, null);

        // Act
        var result = await _projectBusiness.UpdateProjectMemberRole(pid3, newRole.Id, uid, null);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.UserId == uid);
        Assert.NotNull(projectMember);
        Assert.Equal(newRole.Id, projectMember.RoleId);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_CanUpdateGroupRole()
    {
        // Arrange
        var originalRole = new Role
        {
            Name = "Original Role",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        var newRole = new Role
        {
            Name = "New Role",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false,
            OrganizationId = oid
        };
        Context.Roles.AddRange(originalRole, newRole);
        await Context.SaveChangesAsync();

        // Add member with original role
        await _projectBusiness.AddMemberToProject(pid3, originalRole.Id, null, gid);

        // Act
        var result = await _projectBusiness.UpdateProjectMemberRole(pid3, newRole.Id, null, gid);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.GroupId == gid);
        Assert.NotNull(projectMember);
        Assert.Equal(newRole.Id, projectMember.RoleId);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfBothUserAndGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() => _projectBusiness.UpdateProjectMemberRole(pid, rid, 1, 1)
            );
        Assert.Equal("Please provide only one of User ID or Group ID, not both", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfNeitherUserNorGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _projectBusiness.UpdateProjectMemberRole(pid, rid, null, null)
            );
        Assert.Equal("One of User ID or Group ID must be provided", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfUserDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UpdateProjectMemberRole(pid, rid, uid2, null)
            );
        Assert.Equal($"User with id {uid2} is not a member of project {pid}", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfGroupDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UpdateProjectMemberRole(pid, rid, null, gid2)
            );
        Assert.Equal($"Group with id {gid2} is not a member of project {pid}", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfRoleDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UpdateProjectMemberRole(pid, rid2, uid, null)
            );
        Assert.Equal($"Role with id {rid2} not found", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfProjectDoesNotExist()
    {
        // Act & Assert
        const long MissingProjectId = 999999;
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateProjectMemberRole(MissingProjectId, rid, uid, null)
        );
        Assert.Equal($"User with id {uid} is not a member of project {MissingProjectId}", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_Fails_IfProjectMemberNotExists()
    {
        // Act & Assert (user exists but is not a member of the project)
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.UpdateProjectMemberRole(pid3, rid, uid, null)
            );
        Assert.Equal($"User with id {uid} is not a member of project {pid3}", exception.Message);
    }

    [Fact]
    public async Task UpdateProjectMemberRole_InvalidatesProjectPermissionCache_EvenWithoutAdminStatusChange()
    {
        var newUserId = await CreateTestUserAsync(nameof(UpdateProjectMemberRole_InvalidatesProjectPermissionCache_EvenWithoutAdminStatusChange));

        await _projectBusiness.AddMemberToProject(pid, rid, newUserId, null);

        // Second role scoped to this test rather than assuming rid2 exists.
        var secondRole = new Role { Name = $"Cache Test Role {Guid.NewGuid()}", OrganizationId = oid, ProjectId = pid };
        Context.Roles.Add(secondRole);
        await Context.SaveChangesAsync();

        var staleKey = CacheKeys.ProjectPermission(newUserId, pid, "write", "test");
        await CacheService.Instance.SetAsync(staleKey, false, (TimeSpan?)null);

        // isProjectAdmin intentionally omitted (null) — regression test for the gap where
        // UpdateProjectMemberRole originally only invalidated when admin status was touched
        await _projectBusiness.UpdateProjectMemberRole(pid, secondRole.Id, newUserId, null);

        Assert.Null(await CacheService.Instance.GetAsync<bool?>(staleKey));
    }

    #endregion

    #region SetProjectAdminStatus Cache Tests

    [Fact]
    public async Task SetProjectAdminStatus_ForUser_UpdatesProjectAdminCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectAdmin(uid, pid);
        await CacheService.Instance.SetAsync(
            cacheKey,
            false,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.SetProjectAdminStatus(
            pid,
            uid,
            null,
            true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(cacheKey));
    }

    [Fact]
    public async Task SetProjectAdminStatus_ForGroup_UpdatesEveryGroupUsersCache()
    {
        // Arrange
        var group = await Context.Groups
            .Include(g => g.Users)
            .SingleAsync(g => g.Id == gid);
        var firstUser = await Context.Users.SingleAsync(u => u.Id == uid);
        var secondUser = await Context.Users.SingleAsync(u => u.Id == uid3);

        group.Users.Add(firstUser);
        group.Users.Add(secondUser);
        await Context.SaveChangesAsync();

        var firstKey = CacheKeys.ProjectAdmin(uid, pid5);
        var secondKey = CacheKeys.ProjectAdmin(uid3, pid5);
        var unrelatedKey = CacheKeys.ProjectAdmin(uid2, pid5);

        await CacheService.Instance.SetAsync(
            firstKey,
            false,
            TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(
            secondKey,
            false,
            TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(
            unrelatedKey,
            false,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.SetProjectAdminStatus(
            pid5,
            null,
            gid,
            true);

        // Assert
        Assert.True(result);
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(firstKey));
        Assert.Equal(
            true,
            await CacheService.Instance.GetAsync<bool?>(secondKey));
        Assert.Equal(
            false,
            await CacheService.Instance.GetAsync<bool?>(unrelatedKey));

        await CacheService.Instance.DeleteAsync(firstKey);
        await CacheService.Instance.DeleteAsync(secondKey);
        await CacheService.Instance.DeleteAsync(unrelatedKey);
    }

    #endregion

    #region RemoveMemberFromProject Tests

    [Fact]
    public async Task RemoveMemberFromProject_InvalidatesProjectAdminCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectAdmin(uid, pid);
        await CacheService.Instance.SetAsync(cacheKey, true, TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.RemoveMemberFromProject(pid, uid, null, null);

        // Assert
        Assert.True(result);
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(cacheKey));
    }

    [Fact]
    public async Task RemoveMemberFromProject_ForGroup_InvalidatesEveryGroupUsersCache()
    {
        // Arrange - pid5's ProjectMember row already grants access via GroupId = gid (see SeedTestDataAsync)
        var group = await Context.Groups
            .Include(g => g.Users)
            .SingleAsync(g => g.Id == gid);
        var firstUser = await Context.Users.SingleAsync(u => u.Id == uid);
        var secondUser = await Context.Users.SingleAsync(u => u.Id == uid3);

        group.Users.Add(firstUser);
        group.Users.Add(secondUser);
        await Context.SaveChangesAsync();

        var firstKey = CacheKeys.ProjectAdmin(uid, pid5);
        var secondKey = CacheKeys.ProjectAdmin(uid3, pid5);
        var unrelatedKey = CacheKeys.ProjectAdmin(uid2, pid5);

        await CacheService.Instance.SetAsync(firstKey, true, TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(secondKey, true, TimeSpan.FromMinutes(2));
        await CacheService.Instance.SetAsync(unrelatedKey, true, TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.RemoveMemberFromProject(pid5, null, gid, null);

        // Assert
        Assert.True(result);
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(firstKey));
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(secondKey));
        Assert.True(await CacheService.Instance.GetAsync<bool?>(unrelatedKey));

        await CacheService.Instance.DeleteAsync(unrelatedKey);
    }

    [Fact]
    public async Task RemoveMemberFromProject_CanRemoveUser()
    {
        // Act
        var result = await _projectBusiness.RemoveMemberFromProject(pid, uid, null, null);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == uid);
        Assert.Null(projectMember);
    }

    [Fact]
    public async Task RemoveSelfFromProject_CannotRemoveUser()
    {
        //Arrange
        var currentUserId = uid;

        // Act
        var result = await _projectBusiness.RemoveMemberFromProject(pid, uid, null, currentUserId);

        // Assert
        Assert.False(result);

        // Verify the user is still a member of the project
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == uid);
        Assert.NotNull(projectMember);
    }

    [Fact]
    public async Task RemoveMemberFromProject_CanRemoveGroup()
    {
        // Add group to project first - we don't seed this data as of now for groups
        await _projectBusiness.AddMemberToProject(pid3, null, null, gid);

        // Act
        var result = await _projectBusiness.RemoveMemberFromProject(pid3, null, gid, null);

        // Assert
        Assert.True(result);
        var projectMember = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid3 && pm.GroupId == gid);
        Assert.Null(projectMember);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfBothUserAndGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() => _projectBusiness.RemoveMemberFromProject(pid, 1, 1, null)
            );
        Assert.Equal("Please provide only one of User ID or Group ID, not both", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfNeitherUserNorGroupAreSet()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() => _projectBusiness.RemoveMemberFromProject(pid, null, null, null)
            );
        Assert.Equal("One of either User ID or Group ID must be provided", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfUserDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.RemoveMemberFromProject(pid, uid2, null, null)
            );
        Assert.Equal($"User with id {uid2} is not a member of project {pid}", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfGroupDoesNotExist()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.RemoveMemberFromProject(pid, null, gid2, null)
            );
        Assert.Equal($"Group with id {gid2} is not a member of project {pid}", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfProjectDoesNotExist()
    {
        // Act & Assert
        const long nonExistentProjectId = 999999;
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.RemoveMemberFromProject(nonExistentProjectId, uid, null, null)
        );
        Assert.Equal($"User with id {uid} is not a member of project {nonExistentProjectId}", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_Fails_IfProjectMemberNotExists()
    {
        // Act & Assert (user exists but is not a member of the project)
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _projectBusiness.RemoveMemberFromProject(pid3, uid, null, null)
            );
        Assert.Equal($"User with id {uid} is not a member of project {pid3}", exception.Message);
    }

    [Fact]
    public async Task RemoveMemberFromProject_InvalidatesProjectPermissionCache()
    {
        var newUserId = await CreateTestUserAsync(nameof(RemoveMemberFromProject_InvalidatesProjectPermissionCache));

        await _projectBusiness.AddMemberToProject(pid, rid, newUserId, null);

        var staleKey = CacheKeys.ProjectPermission(newUserId, pid, "read", "test");
        await CacheService.Instance.SetAsync(staleKey, true, (TimeSpan?)null);

        // uid (testUser) is confirmed present and distinct from newUserId, so the self-removal
        // guard in RemoveMemberFromProject (userId == currentUserId) won't trip here.
        await _projectBusiness.RemoveMemberFromProject(pid, newUserId, null, uid);

        Assert.Null(await CacheService.Instance.GetAsync<bool?>(staleKey));
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateProject_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var testProject = new Project
        {
            Name = $"Test Project with User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description with User ID",
            Abbreviation = "TST",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false,
            OrganizationId = oid
        };

        // Act
        Context.Projects.Add(testProject);
        await Context.SaveChangesAsync();

        // Assert
        var savedProject = await Context.Projects.FindAsync(testProject.Id);
        Assert.NotNull(savedProject);
        Assert.Equal(uid, savedProject.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateProject_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var testProject = new Project
        {
            Name = $"Test Project Navigation {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Navigation Property",
            Abbreviation = "NAV",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false,
            OrganizationId = oid
        };

        Context.Projects.Add(testProject);
        await Context.SaveChangesAsync();

        // Act
        var projectWithUser = await Context.Projects
            .Include(p => p.LastUpdatedByUser)
            .FirstAsync(p => p.Id == testProject.Id);

        // Assert
        Assert.NotNull(projectWithUser.LastUpdatedByUser);
        Assert.Equal("Test User", projectWithUser.LastUpdatedByUser.Name);
        Assert.Equal("test@example.com", projectWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid, projectWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateProject_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var testProject = new Project
        {
            Name = $"Test Project Null User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test with null LastUpdatedBy",
            Abbreviation = "NUL",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = false,
            OrganizationId = oid
        };

        // Act
        Context.Projects.Add(testProject);
        await Context.SaveChangesAsync();

        // Assert
        var savedProject = await Context.Projects.FindAsync(testProject.Id);
        Assert.NotNull(savedProject);
        Assert.Null(savedProject.LastUpdatedBy);

        var projectWithUser = await Context.Projects
            .Include(p => p.LastUpdatedByUser)
            .FirstAsync(p => p.Id == testProject.Id);

        Assert.Null(projectWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateProject_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var testProject = new Project
        {
            Name = $"Original Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Original Description",
            Abbreviation = "ORI",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            OrganizationId = oid
        };
        Context.Projects.Add(testProject);
        await Context.SaveChangesAsync();

        // Act
        testProject.LastUpdatedBy = uid;
        testProject.Description = "Updated Description";
        testProject.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.Projects.Update(testProject);
        await Context.SaveChangesAsync();

        // Assert
        var updatedProject = await Context.Projects
            .Include(p => p.LastUpdatedByUser)
            .FirstAsync(p => p.Id == testProject.Id);

        Assert.Equal(uid, updatedProject.LastUpdatedBy);
        Assert.NotNull(updatedProject.LastUpdatedByUser);
        Assert.Equal("Test User", updatedProject.LastUpdatedByUser.Name);
        Assert.Equal("Updated Description", updatedProject.Description);
    }

    [Fact]
    public async Task UpdateProject_Fails_UnlabeledRecords()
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
        var testProjectId = project.Id;

        var dataSource = new DataSource
        {
            Name = "Test Data Source",
            Description = "Test data source for unit tests",
            ProjectId = testProjectId,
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
            ProjectId = testProjectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            Uri = "localhost:8090",
            FileType = "pdf",
            Properties = JsonSerializer.Serialize(new { TestProperty = "TestValue" }),
            DataSourceId = did,
            OrganizationId = oid,
        };

        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        var dto = new UpdateProjectRequestDto
        {
            RequireSensitivityLabel = true
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _projectBusiness.UpdateProject(uid, oid, testProjectId, dto));
    }

    [Fact]
    public async Task UpdateProject_RequireSensitivityLabels_Success()
    {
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
        var testProjectId = project.Id;

        var dataSource = new DataSource
        {
            Name = "Test Data Source",
            Description = "Test data source for unit tests",
            ProjectId = testProjectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();
        var did = dataSource.Id;

        var testLabel = new SensitivityLabel
        {
            Name = "Test Label",
            OrganizationId = oid,
            ProjectId = testProjectId,
        };
        Context.SensitivityLabels.Add(testLabel);
        await Context.SaveChangesAsync();

        var record = new Record
        {
            Name = "Test Record",
            Description = "Test record for unit tests",
            OriginalId = Guid.NewGuid().ToString(),
            ProjectId = testProjectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            Properties = JsonSerializer.Serialize(new { TestProperty = "TestValue" }),
            LastUpdatedBy = uid,
            Uri = "localhost:8090",
            FileType = "pdf",
            DataSourceId = did,
            OrganizationId = oid,
            Labels = new List<SensitivityLabel> { testLabel }
        };
        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        var dto = new UpdateProjectRequestDto
        {
            RequireSensitivityLabel = true
        };

        var updateResult = await _projectBusiness.UpdateProject(uid, oid, testProjectId, dto);
        Assert.NotNull(updateResult);
        Assert.NotNull(updateResult.RequireSensitivityLabel);
        Assert.True(updateResult.RequireSensitivityLabel);
    }

    #endregion

    #region ProjectLogo Tests

    [Fact]
    public async Task RemoveLogoFileAsync_RemovesLogoFileSuccessfully()
    {
        // Arrange
        long organizationId = 1;

        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing";

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Act
        await _projectBusiness.UploadProjectLogo(organizationId, pid, os1, testFormFile);
        var result = await _projectBusiness.RemoveLogoFileAsync(organizationId, pid, os1);

        // Assert
        Assert.True(result);

        // Additional asserts to confirm the logo file is removed
        var logosFolderPath = Path.Combine("/data/duckdb", $"org_{oid}", "projects", $"proj_{pid}", "logos");
        var filePath = Path.Combine(logosFolderPath, testFileName);

        Assert.False(File.Exists(filePath), "Logo file should have been deleted.");
    }

    [Fact]
    public async Task UploadProjectLogo_UploadsFileSuccessfully()
    {
        // Arrange
        long organizationId = 1;

        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing"; // This can be any string or real binary data

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Act
        string uploadedFilePath = await _projectBusiness.UploadProjectLogo(organizationId, pid, os1, testFormFile);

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
    public async Task GetProjectLogoStreamAsync_ReturnsActiveLogoStreamSuccessfully()
    {
        // Arrange
        long organizationId = 1;

        var testFileName = "test-logo.png";
        var testFileContent = "Fake image content for testing";

        var testFormFile = CreateTestFormFile(testFileName, testFileContent, "image/png");

        // Upload a logo so there is an active logo file
        string uploadedFilePath = await _projectBusiness.UploadProjectLogo(organizationId, pid, os1, testFormFile);

        // Act
        var result = await _projectBusiness.GetProjectLogoStreamAsync(organizationId, pid, os1);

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

    #region ProjectExists Cache Tests

    // Model under test (mirrors UserExists/OrganizationExists caching - see ExistenceHelper.cs):
    //   - One cache entry per project: CacheKeys.ProjectArchivedStatus(projectId) -> bool.
    //     hideArchived is a filter applied to the cached/DB value at call time, NOT part of the key.
    //   - Existing projects (archived or not) are cached with NO TTL - only explicit mutations
    //     change them.
    //   - Non-existent projects are NEVER cached.
    //   - Deleted projects get a short-TTL CacheKeys.ProjectDeleted(projectId) marker, and the
    //     permanent ProjectArchivedStatus entry is cleared at the same time.
    //   - CreateProject populates the archived-status cache immediately (as not archived).
    //   - ArchiveProject / UnarchiveProject update the archived-status cache directly to the new
    //     value (read after the stored-proc reload, though the value is guaranteed to match what was
    //     requested since the transaction rolls back and throws otherwise).
    //   - UpdateProject has NO cache hook: UpdateProjectRequestDto has no IsArchived field and the
    //     method never assigns project.IsArchived.
    //   - EnsureProjectExistsAsync is boolean/void (throw-or-not), fully cache-satisfiable.
    //   - GetProjectExistsAsync returns the full ProjectResponseDto and always hits the DB, but
    //     opportunistically warms the same archived-status cache entry EnsureProjectExistsAsync reads.
    //
    // Fixtures (from SeedTestDataAsync): pid = not archived, pid4 = archived. 999999 is used
    // throughout this test class as a guaranteed-nonexistent id, matching existing convention.

    [Fact]
    public async Task EnsureProjectExistsAsync_CacheMiss_FallsBackToDatabase_AndSucceeds()
    {
        // Arrange - pid exists in the DB; nothing has populated the cache for it yet
        var cacheKey = CacheKeys.ProjectArchivedStatus(pid);
        var precheck = await CacheService.Instance.GetAsync<bool?>(cacheKey);
        Assert.Null(precheck);

        // Act & Assert - falls through to DB, finds the project (not archived), does not throw
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true);
    }

    [Fact]
    public async Task EnsureProjectExistsAsync_CacheMiss_FallsBackToDatabase_AndThrowsForMissingProject()
    {
        // Arrange - 999999 does not exist; nothing cached for it (and never will be)
        var cacheKey = CacheKeys.ProjectArchivedStatus(999999);
        var precheck = await CacheService.Instance.GetAsync<bool?>(cacheKey);
        Assert.Null(precheck);

        // Act & Assert - falls through to DB, finds nothing, throws
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, 999999, hideArchived: true));
    }

    [Fact]
    public async Task EnsureProjectExistsAsync_CacheMiss_PopulatesCache_WithCorrectArchivedStatus()
    {
        // Arrange - confirm nothing cached yet for pid (not archived) and pid4 (archived)
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid)));
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid4)));

        // Act - first calls are cache misses; hideArchived:false so the archived pid4 doesn't throw
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: false);
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: false);

        // Assert - cache now holds the correct DB-backed archived flag for each
        var cachedPid = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        var cachedPid4 = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid4));
        Assert.NotNull(cachedPid);
        Assert.False(cachedPid.Value); // pid is not archived
        Assert.NotNull(cachedPid4);
        Assert.True(cachedPid4.Value); // pid4 is archived
    }

    [Fact]
    public async Task EnsureProjectExistsAsync_NonExistentProject_IsNeverCached()
    {
        // Arrange/Act - call for a missing project twice
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, 999999, hideArchived: true));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, 999999, hideArchived: true));

        // Assert - still nothing cached for this id, proving negative results are never written
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(999999));
        Assert.Null(cached);
    }

    [Fact]
    public async Task EnsureProjectExistsAsync_CacheHit_ReturnsCachedArchivedStatus_WithoutQueryingDatabase()
    {
        // Arrange - pid is genuinely NOT archived in the DB. Poison the cache with "true" (archived),
        // a value the DB would never produce for pid. If the method reads from cache, hideArchived:true
        // will (incorrectly, by design of this test) throw; if it ignores the cache and hits the DB, it
        // will not throw.
        await CacheService.Instance.SetAsync(CacheKeys.ProjectArchivedStatus(pid), true, (TimeSpan?)null);

        // Act & Assert - the poisoned cached value wins, proving the DB was not consulted
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true));

        // hideArchived:false should still succeed even with the (wrongly) cached archived=true,
        // confirming hideArchived is applied as a post-cache-read filter, not baked into the cache key
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: false);
    }

    [Fact]
    public async Task EnsureProjectExistsAsync_HideArchivedFilter_AppliesToSingleCachedEntry()
    {
        // Arrange - pid4 is archived in the DB; prime the cache once via a hideArchived:false call
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: false);
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid4));
        Assert.NotNull(cached);
        Assert.True(cached.Value);

        // Act & Assert - the SAME cache entry now correctly serves both filter variants without
        // re-querying the DB or requiring a second cache key
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: false); // should not throw
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: true)); // archived excluded
    }

    [Fact]
    public async Task CreateProject_PopulatesArchivedStatusCache_Immediately()
    {
        // Arrange
        var dto = new CreateProjectRequestDto
        {
            Name = $"Cache Test Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Created to verify cache population on create"
        };

        // Act
        var created = await _projectBusiness.CreateProject(uid, oid, dto);

        // Assert - cache is already populated with "not archived", without needing a read first
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(created.Id));
        Assert.NotNull(cached);
        Assert.False(cached.Value);

        // And a subsequent existence check should not need to touch the DB to succeed
        await ExistenceHelper.EnsureProjectExistsAsync(Context, created.Id, hideArchived: true);
    }

    [Fact]
    public async Task DeleteProject_SetsShortTtlDeletedMarker_AndClearsArchivedStatusCache()
    {
        // Arrange - prime the archived-status cache for pid (not archived) before deleting
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true);
        var primedCache = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.NotNull(primedCache);

        // Act
        await _projectBusiness.DeleteProject(uid, oid, pid);

        // Assert - the old no-TTL archived-status entry is gone
        var staleCache = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.Null(staleCache);

        // Assert - the short-TTL deleted marker is set
        var deletedMarker = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectDeleted(pid));
        Assert.NotNull(deletedMarker);
        Assert.True(deletedMarker.Value);

        // Assert - existence check now correctly throws, served by the deleted marker rather than the DB
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true));
    }

    [Fact]
    public async Task ArchiveProject_UpdatesArchivedStatusCache_ToTrue_WithoutClearingIt()
    {
        // Arrange - prime the cache with "not archived" (the correct pre-archive state)
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: false);
        var before = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.NotNull(before);
        Assert.False(before.Value);

        // Act
        await _projectBusiness.ArchiveProject(uid, oid, pid);

        // Assert - cache entry still exists (not cleared) but now reflects archived=true directly
        var after = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.NotNull(after);
        Assert.True(after.Value);

        // hideArchived:true now correctly excludes the archived project; hideArchived:false still finds it
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true));
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: false);
    }

    [Fact]
    public async Task UnarchiveProject_UpdatesArchivedStatusCache_ToFalse_WithoutClearingIt()
    {
        // Arrange - pid4 starts archived; prime the cache with that correct state
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: false);
        var before = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid4));
        Assert.NotNull(before);
        Assert.True(before.Value);

        // Act
        await _projectBusiness.UnarchiveProject(uid, oid, pid4);

        // Assert - cache entry still exists but now reflects archived=false directly
        var after = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid4));
        Assert.NotNull(after);
        Assert.False(after.Value);

        // Both filter variants now succeed since the project is no longer archived
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: true);
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid4, hideArchived: false);
    }

    [Fact]
    public async Task GetProjectExistsAsync_ReturnsFullDto_AndWarmsArchivedStatusCache()
    {
        // Arrange - confirm nothing cached yet for pid
        Assert.Null(await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid)));

        // Act
        var result = await ExistenceHelper.GetProjectExistsAsync(Context, pid, hideArchived: true);

        // Assert - DTO is correctly populated
        Assert.Equal(pid, result.Id);
        Assert.Equal(oid, result.OrganizationId);
        Assert.False(result.IsArchived);

        // Assert - cache was opportunistically warmed
        var cached = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.NotNull(cached);
        Assert.False(cached.Value);

        // A subsequent EnsureProjectExistsAsync call benefits from that warmed cache
        await ExistenceHelper.EnsureProjectExistsAsync(Context, pid, hideArchived: true);
    }

    [Fact]
    public async Task GetProjectExistsAsync_DoesNotOverwrite_AlreadyCachedArchivedStatus()
    {
        // Arrange - poison the cache with an impossible value; if GetProjectExistsAsync
        // unconditionally overwrote it, this poisoned value would disappear even though it was
        // already present. The method should only fill in a MISSING cache entry, not overwrite one.
        await CacheService.Instance.SetAsync(CacheKeys.ProjectArchivedStatus(pid), true, (TimeSpan?)null);

        // Act
        var result = await ExistenceHelper.GetProjectExistsAsync(Context, pid, hideArchived: false);

        // Assert - DTO still reflects the true DB state (not archived), since GetProjectExistsAsync
        // always fetches from the DB regardless of cache state
        Assert.False(result.IsArchived);

        // Assert - but the poisoned cache entry was left untouched (opportunistic-fill-if-missing only)
        var stillPoisoned = await CacheService.Instance.GetAsync<bool?>(CacheKeys.ProjectArchivedStatus(pid));
        Assert.NotNull(stillPoisoned);
        Assert.True(stillPoisoned.Value);
    }

    [Fact]
    public async Task GetProjectExistsAsync_Throws_ForDeletedProject_ViaDeletedMarker()
    {
        // Arrange
        await _projectBusiness.DeleteProject(uid, oid, pid);

        // Act & Assert - GetProjectExistsAsync checks the same short-TTL deleted marker
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.GetProjectExistsAsync(Context, pid, hideArchived: true));
    }

    #endregion

    #region GetProjectStats Cache Tests

    [Fact]
    public async Task GetProjectStats_CacheMiss_CachesCalculatedStats()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectStats(pid);
        await CacheService.Instance.DeleteAsync(cacheKey);

        // Act
        var result = await _projectBusiness.GetProjectStats(oid, pid);
        var cachedStats = await CacheService.Instance
            .GetAsync<ProjectStatResponseDto?>(cacheKey);

        // Assert
        Assert.NotNull(cachedStats);
        Assert.Equal(result.classes, cachedStats.classes);
        Assert.Equal(result.records, cachedStats.records);
        Assert.Equal(result.datasources, cachedStats.datasources);
    }

    [Fact]
    public async Task GetProjectStats_CacheHit_ReturnsCachedStats()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectStats(pid);
        var expected = new ProjectStatResponseDto
        {
            classes = 11,
            records = 22,
            datasources = 33
        };

        await CacheService.Instance.SetAsync(
            cacheKey,
            expected,
            TimeSpan.FromMinutes(2));

        // Act
        var result = await _projectBusiness.GetProjectStats(oid, pid);

        // Assert
        Assert.Equal(expected.classes, result.classes);
        Assert.Equal(expected.records, result.records);
        Assert.Equal(expected.datasources, result.datasources);
    }

    [Fact]
    public async Task InvalidateProjectStatsCache_RemovesCachedStats()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectStats(pid);
        var cachedStats = new ProjectStatResponseDto
        {
            classes = 1,
            records = 1,
            datasources = 1
        };

        await CacheService.Instance.SetAsync(
            cacheKey,
            cachedStats,
            TimeSpan.FromMinutes(2));

        // Act
        await ProjectBusiness.InvalidateProjectStatsCache(
            pid,
            _mockLogger.Object);

        // Assert
        Assert.Null(await CacheService.Instance
            .GetAsync<ProjectStatResponseDto?>(cacheKey));
    }

    #endregion

    #region DeleteServiceAccount Tests

    private async Task<User> CreateServiceAccountFixture(long organizationId, long projectId, string name)
    {
        var serviceAccount = new User
        {
            Name = name,
            Email = $"service_{Guid.NewGuid()}",
            Username = $"service_{Guid.NewGuid()}",
            AccountType = AccountType.Service
        };
        Context.Users.Add(serviceAccount);
        await Context.SaveChangesAsync();

        Context.OrganizationUsers.Add(new OrganizationUser
        {
            OrganizationId = organizationId,
            UserId = serviceAccount.Id
        });
        Context.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = projectId,
            UserId = serviceAccount.Id
        });
        await Context.SaveChangesAsync();

        return serviceAccount;
    }

    [Fact]
    public async Task DeleteServiceAccount_Succeeds_AndCascadesRelatedRows()
    {
        // Arrange
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Doomed Service Account");

        Context.ApiKeys.Add(new ApiKey
        {
            UserId = serviceAccount.Id,
            Key = "test_key",
            Secret = "test_secret"
        });
        await Context.SaveChangesAsync();

        // Act
        var result = await _projectBusiness.DeleteServiceAccount(oid, pid, serviceAccount.Id);

        // Assert
        Assert.True(result);
        Assert.False(await Context.Users.AnyAsync(u => u.Id == serviceAccount.Id));
        Assert.False(await Context.ApiKeys.AnyAsync(k => k.UserId == serviceAccount.Id));
        Assert.False(await Context.ProjectMembers.AnyAsync(pm => pm.UserId == serviceAccount.Id));
        Assert.False(await Context.OrganizationUsers.AnyAsync(ou => ou.UserId == serviceAccount.Id));
    }

    [Fact]
    public async Task DeleteServiceAccount_Fails_WhenAccountNotInGivenProject()
    {
        // Arrange - service account belongs to pid, not pid2
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Scoped Service Account");

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.DeleteServiceAccount(oid, pid2, serviceAccount.Id));

        Assert.True(await Context.Users.AnyAsync(u => u.Id == serviceAccount.Id));
    }

    [Fact]
    public async Task DeleteServiceAccount_Fails_WhenAccountNotInGivenOrg()
    {
        // Arrange - service account belongs to oid, not oid2
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Org Scoped Service Account");

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.DeleteServiceAccount(oid2, pid, serviceAccount.Id));

        Assert.True(await Context.Users.AnyAsync(u => u.Id == serviceAccount.Id));
    }

    [Fact]
    public async Task DeleteServiceAccount_Fails_WhenTargetIsNotAServiceAccount()
    {
        // Arrange - uid is a standard user, add them to the org/project directly
        Context.OrganizationUsers.Add(new OrganizationUser { OrganizationId = oid, UserId = uid });
        Context.ProjectMembers.Add(new ProjectMember { ProjectId = pid, UserId = uid });
        await Context.SaveChangesAsync();

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.DeleteServiceAccount(oid, pid, uid));

        Assert.True(await Context.Users.AnyAsync(u => u.Id == uid));
    }

    [Fact]
    public async Task DeleteServiceAccount_Fails_WhenAccountDoesNotExist()
    {
        // Arrange
        var nonExistentServiceAccountId = 99999L;

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.DeleteServiceAccount(oid, pid, nonExistentServiceAccountId));
    }

    #endregion
    
    #region UpdateServiceAccount Tests

    [Fact]
    public async Task UpdateServiceAccount_Success_UpdatesName()
    {
        // Arrange
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Original Name");
        var dto = new UpdateServiceAccountRequestDto { Name = "Renamed Service Account" };

        // Act
        var result = await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert
        Assert.Equal("Renamed Service Account", result.Name);
        var persisted = await Context.Users.FindAsync(serviceAccount.Id);
        Assert.Equal("Renamed Service Account", persisted!.Name);
    }

    [Fact]
    public async Task UpdateServiceAccount_Success_UpdatesRoleAndAdminStatus()
    {
        // Arrange
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Role Update Target");
        var dto = new UpdateServiceAccountRequestDto { RoleId = rid, IsProjectAdmin = true };

        // Act
        var result = await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert
        Assert.NotNull(result);
        var membership = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == serviceAccount.Id);
        Assert.NotNull(membership);
        Assert.Equal(rid, membership!.RoleId);
        Assert.True(membership.IsProjectAdmin);
    }

    [Fact]
    public async Task UpdateServiceAccount_PartialUpdate_OnlyRoleId_LeavesNameAndAdminUnchanged()
    {
        // Arrange
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Stable Name");
        var dto = new UpdateServiceAccountRequestDto { RoleId = rid };

        // Act
        var result = await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert
        Assert.Equal("Stable Name", result.Name); // untouched, dto.Name was null
        var membership = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == serviceAccount.Id);
        Assert.Equal(rid, membership!.RoleId);
        Assert.False(membership.IsProjectAdmin); // untouched, dto.IsProjectAdmin was null
    }

    [Fact]
    public async Task UpdateServiceAccount_NoRoleFieldsSupplied_DoesNotTouchMembership()
    {
        // Arrange - fixture starts with RoleId = rid, IsProjectAdmin = false
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Membership Untouched", roleId: rid);
        var dto = new UpdateServiceAccountRequestDto { Name = "New Name Only" };

        // Act
        var result = await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert
        Assert.Equal("New Name Only", result.Name);
        var membership = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == serviceAccount.Id);
        Assert.Equal(rid, membership!.RoleId); // unchanged
        Assert.False(membership.IsProjectAdmin); // unchanged
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenAccountNotFound()
    {
        // Arrange
        const long nonExistentId = 999999;
        var dto = new UpdateServiceAccountRequestDto { Name = "Doesn't Matter" };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid, pid, nonExistentId, dto));
        Assert.Contains($"Service account {nonExistentId} not found", exception.Message);
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenAccountNotInGivenProject()
    {
        // Arrange - service account belongs to pid, not pid2
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Scoped Service Account");
        var dto = new UpdateServiceAccountRequestDto { Name = "Attempted Rename" };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid, pid2, serviceAccount.Id, dto));

        var persisted = await Context.Users.FindAsync(serviceAccount.Id);
        Assert.Equal("Scoped Service Account", persisted!.Name); // untouched
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenAccountNotInGivenOrg()
    {
        // Arrange - service account belongs to oid, not oid2
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Org Scoped Service Account");
        var dto = new UpdateServiceAccountRequestDto { Name = "Attempted Rename" };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid2, pid, serviceAccount.Id, dto));
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenTargetIsNotAServiceAccount()
    {
        // Arrange - uid is a standard user, add them to the org/project directly
        Context.OrganizationUsers.Add(new OrganizationUser { OrganizationId = oid, UserId = uid });
        Context.ProjectMembers.Add(new ProjectMember { ProjectId = pid, UserId = uid });
        await Context.SaveChangesAsync();
        var dto = new UpdateServiceAccountRequestDto { Name = "Should Not Apply" };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid, pid, uid, dto));
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenRoleDoesNotExist()
    {
        // Arrange
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Bad Role Target");
        const long nonExistentRoleId = 999999;
        var dto = new UpdateServiceAccountRequestDto { RoleId = nonExistentRoleId };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto));
        Assert.Contains($"Role with id {nonExistentRoleId} not found", exception.Message);
    }

    [Fact]
    public async Task UpdateServiceAccount_Fails_WhenRoleDoesNotExist_RollsBackNameChange()
    {
        // Arrange - proves the single-transaction guarantee: an invalid role update must not
        // leave a partially-applied Name change behind. 
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Original Name");
        const long nonExistentRoleId = 999999;
        var dto = new UpdateServiceAccountRequestDto { Name = "Should Not Persist", RoleId = nonExistentRoleId };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto));

        Context.ChangeTracker.Clear();
        var persisted = await Context.Users.FindAsync(serviceAccount.Id);
        Assert.Equal("Original Name", persisted!.Name); // rolled back, not "Should Not Persist"
    }

    [Fact]
    public async Task UpdateServiceAccount_UpdatesProjectAdminCache_WhenAdminStatusChanges()
    {
        // Arrange - proves the refactor correctly delegates to UpdateProjectMemberRole's cache
        // invalidation rather than bypassing it via direct ProjectMembers mutation.
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Cache Test Target");
        var cacheKey = CacheKeys.ProjectAdmin(serviceAccount.Id, pid);
        await CacheService.Instance.SetAsync(cacheKey, false, TimeSpan.FromMinutes(2));

        var dto = new UpdateServiceAccountRequestDto { RoleId = rid, IsProjectAdmin = true };

        // Act
        await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert
        Assert.Equal(true, await CacheService.Instance.GetAsync<bool?>(cacheKey));

        await CacheService.Instance.DeleteAsync(cacheKey);
    }

    [Fact]
    public async Task UpdateServiceAccount_UpdatesProjectAdminCache_WhenOnlyAdminStatusChanges_NoRoleGiven()
    {
        // Arrange - proves the SetProjectAdminStatus fallback branch is reached, and its cache
        // invalidation fires, when IsProjectAdmin is supplied without a RoleId.
        var serviceAccount = await CreateServiceAccountFixture(oid, pid, "Admin Only Target", roleId: rid);
        var cacheKey = CacheKeys.ProjectAdmin(serviceAccount.Id, pid);
        await CacheService.Instance.SetAsync(cacheKey, false, TimeSpan.FromMinutes(2));

        var dto = new UpdateServiceAccountRequestDto { IsProjectAdmin = true };

        // Act
        await _projectBusiness.UpdateServiceAccount(oid, pid, serviceAccount.Id, dto);

        // Assert - admin flag flipped, existing role left untouched, cache invalidated
        var membership = await Context.ProjectMembers
            .FirstOrDefaultAsync(pm => pm.ProjectId == pid && pm.UserId == serviceAccount.Id);
        Assert.True(membership!.IsProjectAdmin);
        Assert.Equal(rid, membership.RoleId);
        Assert.Equal(true, await CacheService.Instance.GetAsync<bool?>(cacheKey));

        await CacheService.Instance.DeleteAsync(cacheKey);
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

    // Helper method to create a service account 
    private async Task<User> CreateServiceAccountFixture(
        long organizationId, long projectId, string name, long? roleId = null)
    {
        var serviceAccount = new User
        {
            Name = name,
            Email = $"service_{Guid.NewGuid()}",
            Username = $"service_{Guid.NewGuid()}",
            AccountType = AccountType.Service
        };
        Context.Users.Add(serviceAccount);
        await Context.SaveChangesAsync();

        Context.OrganizationUsers.Add(new OrganizationUser
        {
            OrganizationId = organizationId,
            UserId = serviceAccount.Id
        });
        Context.ProjectMembers.Add(new ProjectMember
        {
            ProjectId = projectId,
            UserId = serviceAccount.Id,
            RoleId = roleId
        });
        await Context.SaveChangesAsync();

        return serviceAccount;
    }

}