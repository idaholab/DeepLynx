using System.Text.Json.Nodes;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Cache;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;

namespace deeplynx.tests;

public class DataSourceBusinessTests : IntegrationTestBase
{
    private readonly IBulkCopyUpsertExecutor _bulkCopyUpsertExecutor = null!;
    private readonly EventBusiness _eventBusiness;
    private readonly Mock<IEdgeBusiness> _mockEdgeBusiness;
    private readonly Mock<ILogger<ProjectRolePermissionService>> _projectServiceLogger;
    private readonly Mock<ILogger<AdminService>> _adminServiceLogger;
    private IAdminService _adminService = null!;
    private readonly Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private IProjectRolePermissionService _permissionService = null!;
    private readonly Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private readonly Mock<IRecordBusiness> _mockRecordBusiness;
    private readonly INotificationBusiness _notificationBusiness = null!;
    private DataSourceBusiness _dataSourceBusiness;
    private MetricsBusiness _metricsBusiness = null!;
    public long did;
    public long did2;
    public long did3;
    public long did4;
    private long oid;
    public long pid;
    public long pid2;
    private long uid;

    public DataSourceBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
        _mockEdgeBusiness = new Mock<IEdgeBusiness>();
        _mockRecordBusiness = new Mock<IRecordBusiness>();
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _projectServiceLogger = new Mock<ILogger<ProjectRolePermissionService>>();
        _adminServiceLogger = new Mock<ILogger<AdminService>>();
        _permissionService = new ProjectRolePermissionService(Context, _projectServiceLogger.Object);
        _adminService = new AdminService(Context, _adminServiceLogger.Object);
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _bulkCopyUpsertExecutor = new BulkCopyUpsertExecutor();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _bulkCopyUpsertExecutor);

    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _dataSourceBusiness = new DataSourceBusiness(
            Context,
            _mockEdgeBusiness.Object,
            _mockRecordBusiness.Object,
            _eventBusiness,
            _permissionService,
            _adminService);
        _metricsBusiness = new MetricsBusiness(Context);
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();
        var testUser = new User
        {
            Name = "John Smith",
            Email = "john.smith@company.com",
            Password = "test_password",
            IsActive = true,
            IsSysAdmin = true,
            IsArchived = false
        };
        Context.Users.Add(testUser);
        await Context.SaveChangesAsync();
        uid = testUser.Id;

        var org = new Organization { Name = "Test Org" };
        Context.Organizations.Add(org);
        await Context.SaveChangesAsync();
        oid = org.Id;

        var project = new Project { Name = "Project 1", OrganizationId = oid };
        var project2 = new Project { Name = "Project2", OrganizationId = oid };
        Context.Projects.Add(project);
        Context.Projects.Add(project2);

        await Context.SaveChangesAsync();
        pid = project.Id;
        pid2 = project2.Id;

        var dataSource = new DataSource
        {
            Name = "Customer CRM Database",
            Description = "Primary customer relationship management database",
            Abbreviation = "CRM_DB",
            Type = "SQL Server",
            BaseUri = "Server=crm-prod.company.com;Database=CustomerData;",
            Config =
                @"{""driver"":""sqlserver"",""host"":""crm-prod.company.com"",""port"":1433,""database"":""CustomerData"",""ssl_enabled"":true}",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedBy = testUser.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified).AddMonths(-12),
            IsArchived = false
        };
        var dataSource2 = new DataSource // org-level data source
        {
            Name = "Customer CRM Database 2",
            Description = "Primary customer relationship management database",
            Abbreviation = "CRM_DB",
            Type = "SQL Server",
            BaseUri = "Server=crm-prod.company.com;Database=CustomerData;",
            Config =
                @"{""driver"":""sqlserver"",""host"":""crm-prod.company.com"",""port"":1433,""database"":""CustomerData"",""ssl_enabled"":true}",
            OrganizationId = oid,
            ProjectId = null, // org-level
            LastUpdatedBy = testUser.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified).AddMonths(-12),
            IsArchived = false
        };
        var dataSource3 = new DataSource
        {
            Name = "Customer CRM Database 3",
            Description = "Primary customer relationship management database",
            Abbreviation = "CRM_DB",
            Type = "SQL Server",
            BaseUri = "Server=crm-prod.company.com;Database=CustomerData;",
            Config =
                @"{""driver"":""sqlserver"",""host"":""crm-prod.company.com"",""port"":1433,""database"":""CustomerData"",""ssl_enabled"":true}",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedBy = testUser.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified).AddMonths(-12),
            IsArchived = true
        };
        var dataSource4 = new DataSource
        {
            Name = "Customer CRM Database 4",
            Description = "Primary customer relationship management database 43453434",
            Abbreviation = "CRM_DB 434534534",
            Type = "SQL Server",
            BaseUri = "Server=crm-prod.company.com;Database=CustomerData;",
            Config =
                @"{""driver"":""sqlserver"",""host"":""crm-prod.company.com"",""port"":1433,""database"":""CustomerData"",""ssl_enabled"":true}",
            OrganizationId = oid,
            ProjectId = null,
            LastUpdatedBy = testUser.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified).AddMonths(-12),
            IsArchived = false
        };
        Context.DataSources.AddRange(dataSource, dataSource2, dataSource3, dataSource4);
        await Context.SaveChangesAsync();
        did = dataSource.Id;
        did2 = dataSource2.Id;
        did3 = dataSource3.Id;
        did4 = dataSource4.Id;

        var projectMember = new ProjectMember
        {
            ProjectId = pid,
            UserId = uid
        };
        Context.ProjectMembers.Add(projectMember);
        await Context.SaveChangesAsync();

        var orgUser1 = new OrganizationUser
        {
            OrganizationId = oid,
            UserId = uid
        };
        Context.OrganizationUsers.AddRange(orgUser1);
        await Context.SaveChangesAsync();

        var label = new SensitivityLabel { Name = "Test Label", OrganizationId = oid };
        Context.SensitivityLabels.Add(label);
        await Context.SaveChangesAsync();
        var lid = label.Id;

        var permission1 = new Permission
        {
            Name = "read data source",
            Action = "read",
            Resource = "data source",
            OrganizationId = oid,
            IsDefault = false,
            ProjectId = pid,
        };

        Context.Permissions.Add(permission1);
        await Context.SaveChangesAsync();

    }

    #region GetDefaultDataSource Tests

    [Fact]
    public async Task GetDefaultDataSource_ProjectLevel_ReturnsProjectDefault()
    {
        // Arrange - Set one of the existing data sources as project-level default
        var projectDefault = await Context.DataSources.FindAsync(did);
        projectDefault!.Default = true;
        await Context.SaveChangesAsync();

        // Act
        var result = await _dataSourceBusiness.GetDefaultDataSource(oid, pid);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.Equal("Customer CRM Database", result.Name);
        Assert.Equal(pid, result.ProjectId);
        Assert.True(result.Default);
    }

    [Fact]
    public async Task GetDefaultDataSource_OrgLevel_ReturnsOrgDefault()
    {
        // Arrange - Create an org-level default (ProjectId = null)
        var orgLevelDefault = new DataSource
        {
            Name = "Org-Wide Data Source",
            Description = "Organization-level default",
            Abbreviation = "ORG_DS",
            Type = "PostgreSQL",
            BaseUri = "Server=org-db.company.com;Database=OrgData;",
            Config = @"{""driver"":""postgresql""}",
            OrganizationId = oid,
            ProjectId = null, // Org-level
            Default = true,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgLevelDefault);
        await Context.SaveChangesAsync();

        // Act - Request org-level default (projectId = null)
        var result = await _dataSourceBusiness.GetDefaultDataSource(oid, null);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(orgLevelDefault.Id, result.Id);
        Assert.Equal("Org-Wide Data Source", result.Name);
        Assert.Null(result.ProjectId);
        Assert.True(result.Default);
    }

    [Fact]
    public async Task GetDefaultDataSource_ProjectLevel_NoDefault_ThrowsKeyNotFoundException()
    {
        // Arrange - All seeded data sources have Default = false by default

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.GetDefaultDataSource(oid, pid));

        Assert.Contains("Default data source not found for the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDefaultDataSource_OrgLevel_NoDefault_ThrowsKeyNotFoundException()
    {
        // No org-level defaults exist

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.GetDefaultDataSource(oid, null));

        Assert.Contains("Default data source not found for the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDefaultDataSource_ProjectLevel_IgnoresArchivedDefaults()
    {
        // Arrange - Set the archived data source as default
        var archivedDataSource = await Context.DataSources.FindAsync(did3);
        archivedDataSource!.Default = true;
        await Context.SaveChangesAsync();

        // Act & Assert - Should not find archived default
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.GetDefaultDataSource(oid, pid));

        Assert.Contains("Default data source not found for the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDefaultDataSource_ProjectLevel_DoesNotReturnOrgDefault()
    {
        // Arrange - Create org-level default and project-level default
        var orgLevelDefault = new DataSource
        {
            Name = "Org Default",
            ProjectId = null, // Org-level
            Default = true,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgLevelDefault);

        var projectDefault = await Context.DataSources.FindAsync(did);
        projectDefault!.Default = true;
        await Context.SaveChangesAsync();

        // Act - Request project-level default
        var result = await _dataSourceBusiness.GetDefaultDataSource(oid, pid);

        // Assert - Should return project default, NOT org default
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.Equal(pid, result.ProjectId);
        Assert.NotEqual(orgLevelDefault.Id, result.Id);
    }

    [Fact]
    public async Task GetDefaultDataSource_OrgLevel_DoesNotReturnProjectDefault()
    {
        // Arrange - Set existing project data source as default
        var projectDefault = await Context.DataSources.FindAsync(did);
        projectDefault!.Default = true;
        await Context.SaveChangesAsync();

        // Act & Assert - Requesting org-level should NOT return project-level
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.GetDefaultDataSource(oid, null));

        Assert.Contains("Default data source not found for the specified organization/project context",
            exception.Message);
    }

    #endregion

    #region SetDefaultDataSource

    [Fact]
    public async Task SetDefaultDataSource_WithProjectId_ThrowsWhenOrgLevel()
    {
        // Act & Assert - Cannot set org-level data source as default from a project context
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did2));

        Assert.Contains("Organization data sources cannot be updated from the child projects",
            exception.Message);
    }

    [Fact]
    public async Task SetDefaultDataSource_ProjectLevel_SetsDefaultAndUnsetsPrevious()
    {
        // Arrange - Set did as current default
        var currentDefault = await Context.DataSources.FindAsync(did);
        currentDefault!.Default = true;

        // Arrange - Create second project-level data source
        var newDefault = new DataSource
        {
            Name = "Project Default",
            ProjectId = pid,
            Default = false,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(newDefault);
        await Context.SaveChangesAsync();

        // Act - Set newDefault as new default
        var result = await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, newDefault.Id);

        // Assert - New default is set
        Assert.NotNull(result);
        Assert.True(result.Default);
        Assert.Equal(uid, result.LastUpdatedBy);

        // Assert - Previous default is unset
        Context.ChangeTracker.Clear();
        var previousDefault = await Context.DataSources.FindAsync(did);
        Assert.False(previousDefault!.Default);
        Assert.Equal(uid, previousDefault.LastUpdatedBy);

        // Assert - Event was created
        var events = await Context.Events.Where(e => e.EntityId == newDefault.Id).ToListAsync();
        Assert.Single(events);
        Assert.Equal("update", events[0].Operation);
        Assert.Equal("data_source", events[0].EntityType);
    }

    [Fact]
    public async Task SetDefaultDataSource_OrgLevel_SetsDefaultAndUnsetsPrevious()
    {
        // Arrange - Create two org-level data sources
        var orgDefault1 = new DataSource
        {
            Name = "Org Default 1",
            ProjectId = null,
            Default = true,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        var orgDefault2 = new DataSource
        {
            Name = "Org Default 2",
            ProjectId = null,
            Default = false,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.AddRange(orgDefault1, orgDefault2);
        await Context.SaveChangesAsync();

        // Act - Set orgDefault2 as default
        var result = await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, orgDefault2.Id);

        // Assert - New default is set
        Assert.NotNull(result);
        Assert.Equal(orgDefault2.Id, result.Id);
        Assert.True(result.Default);
        Assert.Null(result.ProjectId);

        // Assert - Previous org-level default is unset
        Context.ChangeTracker.Clear();
        var previousDefault = await Context.DataSources.FindAsync(orgDefault1.Id);
        Assert.False(previousDefault!.Default);
    }

    [Fact]
    public async Task SetDefaultDataSource_ProjectLevel_DoesNotAffectOrgLevelDefault()
    {
        // Arrange - Create org-level default and project-level data source
        var orgDefault = new DataSource
        {
            Name = "Org Default",
            ProjectId = null,
            Default = true,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgDefault);
        await Context.SaveChangesAsync();

        // Act - Set project-level data source as default
        var result = await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did);

        // Assert - Project default is set
        Assert.True(result.Default);
        Assert.Equal(pid, result.ProjectId);

        // Assert - Org-level default is unchanged
        Context.ChangeTracker.Clear();
        var orgDefaultAfter = await Context.DataSources.FindAsync(orgDefault.Id);
        Assert.True(orgDefaultAfter!.Default); // Should still be true
    }

    [Fact]
    public async Task SetDefaultDataSource_OrgLevel_DoesNotAffectProjectLevelDefaults()
    {
        // Arrange - Set project-level data source as default
        var projectDefault = await Context.DataSources.FindAsync(did);
        projectDefault!.Default = true;
        await Context.SaveChangesAsync();

        // Create org-level data source
        var orgDataSource = new DataSource
        {
            Name = "Org Data Source",
            ProjectId = null,
            Default = false,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgDataSource);
        await Context.SaveChangesAsync();

        // Act - Set org-level as default
        var result = await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, orgDataSource.Id);

        // Assert - Org default is set
        Assert.True(result.Default);
        Assert.Null(result.ProjectId);

        // Assert - Project-level default is unchanged
        Context.ChangeTracker.Clear();
        var projectDefaultAfter = await Context.DataSources.FindAsync(did);
        Assert.True(projectDefaultAfter!.Default); // Should still be true
    }


    [Fact]
    public async Task SetDefaultDataSource_NoProjectId_CannotSetProjectLevelDefault()
    {
        // Act & Assert - Cannot set project-level data source as default without projectId
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task SetDefaultDataSource_NoProjectId_CanSetOrgLevelDefault()
    {
        // Act
        var result = await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Default);

        // Verify in database
        Context.ChangeTracker.Clear();
        var updated = await Context.DataSources.FindAsync(did2);
        Assert.True(updated!.Default);
    }

    #endregion

    #region GetAllDataSources Tests

    [Fact]
    public async Task GetAllDataSources_ValidProjectId_ReturnsActiveDataSources()
    {
        // Act
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid]);
        var dataSources = result.ToList();

        // Assert
        Assert.Equal(3, dataSources.Count);
        Assert.All(dataSources, ds => Assert.Equal(oid, ds.OrganizationId));
        Assert.All(dataSources, ds => Assert.False(ds.IsArchived));
        Assert.Contains(dataSources, ds => ds.Id == did);
        Assert.Contains(dataSources, ds => ds.Id == did2);
        Assert.DoesNotContain(dataSources, ds => ds.Id == did3);
    }

    [Fact]
    public async Task GetAllDataSources_DifferentProject_ReturnsCorrectDataSources()
    {
        // Arrange
        Context.DataSources.Add(new DataSource
        { Name = "Project 2 Data Source", OrganizationId = oid, ProjectId = pid2 });
        await Context.SaveChangesAsync();

        // Act
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid]);
        var dataSources = result.ToList();

        // Assert
        Assert.Equal(3, dataSources.Count);
        Assert.DoesNotContain(dataSources, ds => ds.Name == "Project 2 Data Source");
        Assert.All(dataSources, ds => Assert.Equal(oid, ds.OrganizationId));
    }

    [Fact]
    public async Task GetAllDataSources_ConfigParsing_ReturnsValidJsonObject()
    {
        // Act
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid], false);
        var dataSource = result.First(ds => ds.Id == did);

        // Assert
        Assert.NotNull(dataSource.Config);
        Assert.Equal("sqlserver", dataSource.Config["driver"]?.ToString());
        Assert.Equal("crm-prod.company.com", dataSource.Config["host"]?.ToString());
        Assert.Equal(1433, dataSource.Config["port"]?.GetValue<int>());
    }

    [Fact]
    public async Task GetAllDataSources_NullConfig_ReturnsNullJsonObject()
    {
        // Arrange
        var dataSourceWithNullConfig = new DataSource
        {
            Name = "Null Config Test",
            OrganizationId = oid,
            Description = "Primary customer relationship management database",
            Abbreviation = "CRM_DB",
            Type = "SQL Server",
            BaseUri = "Server=crm-prod.company.com;Database=CustomerData;",
            Config = null,
            ProjectId = pid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified).AddMonths(-12),
            IsArchived = false
        };
        await Context.DataSources.AddAsync(dataSourceWithNullConfig);
        await Context.SaveChangesAsync();

        // Act
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid], false);
        var dataSource = result.First(ds => ds.Name == "Null Config Test");

        // Assert
        Assert.Null(dataSource.Config);
    }

    [Fact]
    public async Task GetAllDataSources_NoProjectIds_ReturnsOrgLevelPlusProjectsUserIsMemberOf()
    {
        // Act - Request org-level data sources only (no projectIds)
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, null);

        // Assert - Should return org-level data source and data sources for projects users is a member of 
        Assert.NotNull(result);
        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task GetAllDataSources_WithProjectIds_ReturnsProjectAndOrgLevel()
    {
        // Act - Request data sources for specific project (includes org-level inheritance)
        var result = await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid]);

        // Assert - Should return project-level (did) and org-level (did2)
        Assert.Equal(3, result.Count);
        var ids = result.Select(d => d.Id).ToList();
        Assert.Contains(did, ids);
        Assert.Contains(did2, ids);
    }

    #endregion

    #region GetDataSource Tests

    [Fact]
    public async Task GetDataSource_ValidIds_ReturnsDataSource()
    {
        // Act
        var result = await _dataSourceBusiness.GetDataSource(oid, pid, did, false);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.Equal("Customer CRM Database", result.Name);
        Assert.Equal("Primary customer relationship management database", result.Description);
        Assert.Equal("CRM_DB", result.Abbreviation);
        Assert.Equal("SQL Server", result.Type);
        Assert.Equal("Server=crm-prod.company.com;Database=CustomerData;", result.BaseUri);
        Assert.Equal(pid, result.ProjectId);
        Assert.NotNull(result.Config);
    }

    [Fact]
    public async Task GetDataSource_NonExistentDataSource_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.GetDataSource(oid, pid, 999, false));

        Assert.Contains(
            "Data source with id 999 not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDataSource_WrongProject_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() => _dataSourceBusiness.GetDataSource(oid,
            pid2,
            did,
            false)); // DataSource belongs to project with pid, not pid2

        Assert.Contains(
            $"Data source with id {did} not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDataSource_ArchivedDataSource_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.GetDataSource(oid, pid, did3, true)); // did3 is archived

        Assert.Contains(
            $"Data source with id {did3} not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDataSource_ValidDataSource_ParsesConfigCorrectly()
    {
        // Act
        var result = await _dataSourceBusiness.GetDataSource(oid, pid, did, false);

        // Assert
        Assert.NotNull(result.Config);
        Assert.Equal("sqlserver", result.Config["driver"]?.ToString());
        Assert.Equal("crm-prod.company.com", result.Config["host"]?.ToString());
        Assert.Equal(1433, result.Config["port"]?.GetValue<int>());
    }

    [Fact]
    public async Task GetDataSource_NoProjectId_ReturnsOnlyOrgLevel()
    {
        // Act - Request org-level data source without projectId
        var result = await _dataSourceBusiness.GetDataSource(oid, null, did2, true);

        // Assert - Should return org-level data source
        Assert.NotNull(result);
        Assert.Equal(did2, result.Id);
        Assert.Null(result.ProjectId);
    }

    [Fact]
    public async Task GetDataSource_NoProjectId_ThrowsWhenRequestingProjectLevel()
    {
        // Act & Assert - Requesting project-level data source without projectId should throw
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.GetDataSource(oid, null, did, true));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task GetDataSource_WithProjectId_ReturnsProjectAndOrgLevel()
    {
        // Act - Request project-level data source with projectId (should also access org-level)
        var result = await _dataSourceBusiness.GetDataSource(oid, pid, did, true);

        // Assert - Should return project-level data source
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.Equal(pid, result.ProjectId);
    }

    [Fact]
    public async Task GetDataSource_WithProjectId_ReturnsInheritedOrgLevel()
    {
        // Act - Request org-level data source with projectId (inheritance)
        var result = await _dataSourceBusiness.GetDataSource(oid, pid, did2, true);

        // Assert - Should return org-level data source (inherited by project)
        Assert.NotNull(result);
        Assert.Equal(did2, result.Id);
        Assert.Null(result.ProjectId);
    }

    #endregion

    #region CreateDataSource Tests

    [Fact]
    public async Task CreateDataSource_ValidDto_ReturnsCorrectValues()
    {
        // Arrange
        var config = new JsonObject
        {
            ["driver"] = "postgresql",
            ["host"] = "localhost",
            ["port"] = 5432
        };

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Test Data Source",
            Description = "A newly created test data source",
            Abbreviation = "NEW_TEST",
            Type = "PostgreSQL",
            BaseUri = "Server=localhost;Database=NewTest;",
            Config = config
        };

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.Id > 0);
        Assert.Equal("New Test Data Source", result.Name);
        Assert.Equal("A newly created test data source", result.Description);
        Assert.Equal("NEW_TEST", result.Abbreviation);
        Assert.Equal("PostgreSQL", result.Type);
        Assert.Equal("Server=localhost;Database=NewTest;", result.BaseUri);
        Assert.Equal(pid, result.ProjectId);
        Assert.NotNull(result.Config);
        Assert.Equal("postgresql", result.Config["driver"]?.ToString());
        Assert.Equal(uid, result.LastUpdatedBy);

        // Verify it was actually saved to database
        var savedDataSource = await Context.DataSources.FindAsync(result.Id);
        Assert.NotNull(savedDataSource);
        Assert.Equal("New Test Data Source", savedDataSource.Name);

        // Ensure that datasource create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateDataSource_NullDto_ThrowsArgumentNullException()
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            _dataSourceBusiness.CreateDataSource(oid, pid, uid, null));

        // Ensure that datasource create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateDataSource_NullConfig_CreatesWithNullConfig()
    {
        // Arrange
        var dto = new CreateDataSourceRequestDto
        {
            Name = "No Config Data Source",
            Description = "Data source without config",
            Type = "File System"
        };

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert
        Assert.NotNull(result);
        Assert.Null(result.Config);

        // Ensure that datasource create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateDataSource_SetsCreatedAtAndCreatedBy()
    {
        // Arrange
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Timestamp Test",
            Type = "Test"
        };

        var beforeCreate = DateTime.UtcNow;

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert
        Assert.True(result.LastUpdatedAt >= beforeCreate);
        Assert.True(result.LastUpdatedAt <= DateTime.UtcNow);
        Assert.Equal(uid, result.LastUpdatedBy);
        // Ensure that datasource create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateDataSource_ProjectLevel_AsDefault_UnsetsPreviousDefault()
    {
        // Arrange - Set existing data source as default
        var existingDefault = await Context.DataSources.FindAsync(did);
        existingDefault!.Default = true;
        await Context.SaveChangesAsync();

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Project Default",
            Description = "New default data source",
            Abbreviation = "NEW_DS",
            Type = "PostgreSQL",
            BaseUri = "Server=new-db.company.com",
            Default = true,
            Config = new JsonObject { ["driver"] = "postgresql" }
        };

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert - New data source is default
        Assert.NotNull(result);
        Assert.True(result.Default);
        Assert.Equal("New Project Default", result.Name);
        Assert.Equal(pid, result.ProjectId);

        // ExecuteUpdateAsync bypasses change tracker - must clear to see DB changes
        Context.ChangeTracker.Clear();

        // Assert - Previous default is unset
        var previousDefault = await Context.DataSources.FindAsync(did);
        Assert.False(previousDefault!.Default);
        Assert.Equal(uid, previousDefault.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateDataSource_OrgLevel_AsDefault_UnsetsPreviousOrgDefault()
    {
        // Arrange - Create existing org-level default
        var existingOrgDefault = new DataSource
        {
            Name = "Existing Org Default",
            ProjectId = null,
            Default = true,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(existingOrgDefault);
        await Context.SaveChangesAsync();

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Org Default",
            Description = "New org-level default",
            Abbreviation = "NEW_ORG",
            Type = "MySQL",
            Default = true
        };

        // Act - Create new org-level default (projectId = null)
        var result = await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

        // Assert - New data source is default
        Assert.True(result.Default);
        Assert.Null(result.ProjectId);

        // ExecuteUpdateAsync bypasses change tracker - must clear to see DB changes
        Context.ChangeTracker.Clear();

        // Assert - Previous org-level default is unset
        var previousDefault = await Context.DataSources.FindAsync(existingOrgDefault.Id);
        Assert.False(previousDefault!.Default);
    }

    [Fact]
    public async Task CreateDataSource_ProjectLevel_AsDefault_DoesNotAffectOrgDefault()
    {
        // Arrange - Create org-level default
        var orgDefault = new DataSource
        {
            Name = "Org Default",
            ProjectId = null,
            Default = true,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgDefault);
        await Context.SaveChangesAsync();

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Project Default",
            Abbreviation = "PROJ_DS",
            Type = "SQL Server",
            Default = true
        };

        // Act - Create project-level default
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert - New project default is created
        Assert.True(result.Default);
        Assert.Equal(pid, result.ProjectId);

        // Assert - Org-level default is unchanged
        var orgDefaultAfter = await Context.DataSources.FindAsync(orgDefault.Id);
        Assert.True(orgDefaultAfter!.Default);
    }

    [Fact]
    public async Task CreateDataSource_OrgLevel_AsDefault_DoesNotAffectProjectDefaults()
    {
        // Arrange - Set existing project data source as default
        var projectDefault = await Context.DataSources.FindAsync(did);
        projectDefault!.Default = true;
        await Context.SaveChangesAsync();

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Org Default",
            Abbreviation = "ORG_DS",
            Type = "MongoDB",
            Default = true
        };

        // Act - Create org-level default
        var result = await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

        // Assert - New org default is created
        Assert.True(result.Default);
        Assert.Null(result.ProjectId);

        // Assert - Project-level default is unchanged
        var projectDefaultAfter = await Context.DataSources.FindAsync(did);
        Assert.True(projectDefaultAfter!.Default);
    }

    #endregion

    #region UpdateDataSource Tests

    [Fact]
    public async Task UpdateDataSource_WithProjectId_ThrowsWhenOrgLevel()
    {
        // Act & Assert - Cannot update org-level data source from a project context
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did2,
                new UpdateDataSourceRequestDto { Name = "Updated Name" }));

        Assert.Contains("Organization data sources cannot be updated from the child projects",
            exception.Message);
    }

    [Fact]
    public async Task UpdateDataSource_ValidUpdate_UpdatesDataSource()
    {
        // Arrange
        var config = new JsonObject
        {
            ["driver"] = "mysql",
            ["host"] = "updated.com",
            ["port"] = 3306
        };

        var dto = new UpdateDataSourceRequestDto
        {
            Name = "Updated Test Data Source",
            Description = "Updated description",
            Abbreviation = "UPD_TEST",
            Type = "MySQL",
            BaseUri = "Server=updated.com;Database=UpdatedDB;",
            Config = config
        };

        var beforeUpdate = DateTime.UtcNow;

        // Act
        var result = await _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did, dto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.True(result.LastUpdatedAt >= beforeUpdate);
        Assert.True(result.LastUpdatedAt <= DateTime.UtcNow);
        Assert.Equal("Updated Test Data Source", result.Name);
        Assert.Equal("Updated description", result.Description);
        Assert.Equal("UPD_TEST", result.Abbreviation);
        Assert.Equal("MySQL", result.Type);
        Assert.Equal("Server=updated.com;Database=UpdatedDB;", result.BaseUri);
        Assert.Equal("mysql", result?.Config?["driver"]?.ToString());

        // Verify it was actually updated in database
        var updatedDataSource = await Context.DataSources.FindAsync(did);
        Assert.Equal("Updated Test Data Source", updatedDataSource?.Name);

        // Ensure that datasource update event was logged
        var eventList = await Context.Events.ToListAsync();

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task UpdateDataSource_PartialUpdate_UpdatesDataSource()
    {
        // Arrange
        var updateDto = new UpdateDataSourceRequestDto
        {
            Description = "Updated Description"
        };

        var beforeUpdate = DateTime.UtcNow;

        // Act
        var result = await _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did, updateDto);

        //Assert
        Assert.NotNull(result);
        Assert.Equal(did, result.Id);
        Assert.Equal("Updated Description", result.Description);
        Assert.Equal(pid, result.ProjectId);
        Assert.Equal(uid, result.LastUpdatedBy);
        Assert.True(result.LastUpdatedAt >= beforeUpdate);
        Assert.Equal("Customer CRM Database", result.Name);
        Assert.Equal("CRM_DB", result.Abbreviation);
        Assert.Equal("SQL Server", result.Type);
        Assert.Equal("Server=crm-prod.company.com;Database=CustomerData;", result.BaseUri);
        Assert.NotNull(result.Config);
        Assert.False(result.IsArchived);

        // Verify it was actually updated in database
        var updatedDataSource = await Context.DataSources.FindAsync(did);
        Assert.NotNull(updatedDataSource);
        Assert.Equal("Updated Description", updatedDataSource.Description);
        Assert.NotNull(updatedDataSource?.LastUpdatedAt);

        // Ensure that datasource update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task UpdateDataSource_NonExistentDataSource_ThrowsKeyNotFoundException()
    {
        // Arrange
        var dto = new UpdateDataSourceRequestDto
        {
            Name = "Update Test",
            Type = "Test"
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.UpdateDataSource(oid, pid, uid, 999, dto));

        Assert.Contains(
            "Data source with id 999 not found or does not belong to the specified organization/project context",
            exception.Message);

        // Ensure that datasource update event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateDataSource_WrongProject_ThrowsKeyNotFoundException()
    {
        // Arrange
        var dto = new UpdateDataSourceRequestDto
        {
            Name = "Update Test",
            Type = "Test"
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.UpdateDataSource(oid, pid2, uid, did, dto)); // did belongs to pid not pid2

        Assert.Contains(
            $"Data source with id {did} not found or does not belong to the specified organization/project context",
            exception.Message);

        // Ensure that datasource update event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateDataSource_ArchivedDataSource_ThrowsKeyNotFoundException()
    {
        // Arrange
        var dto = new UpdateDataSourceRequestDto
        {
            Name = "Update Test",
            Type = "Test"
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did3, dto)); // DataSource 3 is archived

        Assert.Contains(
            $"Data source with id {did3} not found or does not belong to the specified organization/project context",
            exception.Message);

        // Ensure that datasource update event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateDataSource_NullConfig_UpdatesWithEmptyConfig()
    {
        // Arrange
        var dto = new UpdateDataSourceRequestDto
        {
            Name = "No Config Update",
            Type = "Test",
            Config = null
        };

        // Act
        var result = await _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did, dto);

        // Assert
        Assert.NotNull(result.Config);
        Assert.Empty(result.Config);
        Assert.Equal(0, result.Config.Count);

        // Ensure that datasource update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task UpdateDataSource_NoProjectId_CannotUpdateProjectLevel()
    {
        // Act & Assert - Cannot update project-level data source without projectId
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.UpdateDataSource(oid, null, uid, did,
                new UpdateDataSourceRequestDto { Name = "Updated Name" }));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task UpdateDataSource_NoProjectId_CanUpdateOrgLevel()
    {
        // Arrange
        var updateDto = new UpdateDataSourceRequestDto { Name = "Updated Org DataSource" };

        // Act
        var result = await _dataSourceBusiness.UpdateDataSource(oid, null, uid, did2, updateDto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Updated Org DataSource", result.Name);

        // Verify in database
        Context.ChangeTracker.Clear();
        var updated = await Context.DataSources.FindAsync(did2);
        Assert.Equal("Updated Org DataSource", updated!.Name);
    }

    #endregion

    #region DeleteDataSource Tests

    [Fact]
    public async Task DeleteDataSource_WithProjectId_ThrowsWhenOrgLevel()
    {
        // Act & Assert - Cannot delete org-level data source from a project context
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dataSourceBusiness.DeleteDataSource(oid, pid, did2));

        Assert.Contains("Organization data sources cannot be updated from the child projects",
            exception.Message);
    }

    [Fact]
    public async Task DeleteDataSource_ValidDataSource_DeletesSuccessfully()
    {
        // Act
        var result = await _dataSourceBusiness.DeleteDataSource(oid, pid, did);

        // Assert
        Assert.True(result);

        // Verify it was actually deleted from database
        var deletedDataSource = await Context.DataSources.FindAsync(did);
        Assert.Null(deletedDataSource);
    }

    [Fact]
    public async Task DeleteDataSource_NonExistentDataSource_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() => _dataSourceBusiness.DeleteDataSource(oid, pid, 999));

        Assert.Contains(
            "Data source with id 999 not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task DeleteDataSource_WrongProject_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.DeleteDataSource(oid, pid2, did)); // DataSource 1 belongs to project 1

        Assert.Contains(
            $"Data source with id {did} not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task DeleteDataSource_NoProjectId_CannotDeleteProjectLevel()
    {
        // Act & Assert - Cannot delete project-level data source without projectId
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.DeleteDataSource(oid, null, did));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task DeleteDataSource_NoProjectId_CanDeleteOrgLevel()
    {
        // Act
        var result = await _dataSourceBusiness.DeleteDataSource(oid, null, did2);

        // Assert
        Assert.True(result);

        // Verify deleted
        Context.ChangeTracker.Clear();
        var deleted = await Context.DataSources.FindAsync(did2);
        Assert.Null(deleted);
    }

    #endregion

    #region ArchiveDataSource Tests

    [Fact]
    public async Task ArchiveDataSource_WithProjectId_ThrowsWhenOrgLevel()
    {
        // Act & Assert - Cannot archive org-level data source from a project context
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did2));

        Assert.Contains("Organization data sources cannot be updated from the child projects",
            exception.Message);
    }

    [Fact]
    public async Task ArchiveDataSource_ValidDataSource_ArchivesSuccessfully()
    {
        var now = DateTime.UtcNow;
        // Act
        var result = await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

        // Assert
        Assert.True(result);

        Context.ChangeTracker.Clear();

        // Verify it was actually archived in database
        var archivedDataSource = await Context.DataSources.FindAsync(did);
        Assert.NotNull(archivedDataSource);
        Assert.Equal(did, archivedDataSource.Id);
        Assert.Equal("Customer CRM Database", archivedDataSource.Name);
        Assert.Equal("Primary customer relationship management database", archivedDataSource.Description);
        Assert.Equal("CRM_DB", archivedDataSource.Abbreviation);
        Assert.Equal("SQL Server", archivedDataSource.Type);
        Assert.Equal("Server=crm-prod.company.com;Database=CustomerData;", archivedDataSource.BaseUri);
        Assert.Equal(pid, archivedDataSource.ProjectId);
        Assert.NotNull(archivedDataSource.Config);
        Assert.True(archivedDataSource.LastUpdatedAt >= now);
        Assert.Equal(uid, archivedDataSource.LastUpdatedBy);
        Assert.True(archivedDataSource.IsArchived);

        // Ensure that data source soft delete event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("archive", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(did, actualEvent.EntityId);
    }

    [Fact]
    public async Task ArchiveDataSource_NonExistentDataSource_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, 999));

        Assert.Contains(
            "Data source with id 999 not found or does not belong to the specified organization/project context",
            exception.Message);

        // Ensure that data source soft delete event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task ArchiveDataSource_AlreadyArchivedDataSource_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did3)); // DataSource 3 is already archived

        Assert.Contains(
            $"Data source with id {did3} not found or does not belong to the specified organization/project context",
            exception.Message);

        // Ensure that data source soft delete event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task ArchiveDataSource_ArchivedDataSourceNotReturnedInGetAll()
    {
        // Arrange
        var initialCount = (await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid])).Count();

        // Act
        await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);
        var finalCount = (await _dataSourceBusiness.GetAllDataSources(uid, oid, [pid])).Count();

        // Assert
        Assert.Equal(initialCount - 1, finalCount);

        // Ensure that data source soft delete event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("archive", actualEvent.Operation);
        Assert.Equal("data_source", actualEvent.EntityType);
        Assert.Equal(did, actualEvent.EntityId);
    }

    [Fact]
    public async Task ArchiveDataSource_NoProjectId_CannotArchiveProjectLevel()
    {
        // Act & Assert - Cannot archive project-level data source without projectId
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.ArchiveDataSource(oid, null, uid, did));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task ArchiveDataSource_NoProjectId_CanArchiveOrgLevel()
    {
        // Act
        var result = await _dataSourceBusiness.ArchiveDataSource(oid, null, uid, did2);

        // Assert
        Assert.True(result);

        // Verify archived
        Context.ChangeTracker.Clear();
        var archived = await Context.DataSources.FindAsync(did2);
        Assert.True(archived!.IsArchived);
    }

    #endregion

    #region Edge Cases and Integration Tests

    [Fact]
    public async Task DataSourceOperations_ConcurrentModification_HandlesCorrectly()
    {
        // This test simulates concurrent operations on the same data source
        // In a real scenario, you might want to test with actual concurrent tasks

        // Arrange
        var dto1 = new UpdateDataSourceRequestDto
        {
            Name = "Concurrent Update 1",
            Type = "Test1"
        };

        var dto2 = new UpdateDataSourceRequestDto
        {
            Name = "Concurrent Update 2",
            Type = "Test2"
        };

        // As noted above, DbContext is not thread-safe so there's not a great way to truly simulate concurrent operations
        // so for now we take the sequential approach

        // Act
        await _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did, dto1);
        await _dataSourceBusiness.UpdateDataSource(oid, pid, uid, did, dto2);

        // Assert
        // Verify it was actually updated in database
        var updatedDataSource = await Context.DataSources.FindAsync(did);
        Assert.NotNull(updatedDataSource);
        Assert.Equal("Concurrent Update 2", updatedDataSource.Name);
    }

    [Fact]
    public async Task DataSourceOperations_LargeConfigJson_HandlesCorrectly()
    {
        // Arrange
        var largeConfig = new JsonObject();
        for (var i = 0; i < 100; i++)
        {
            largeConfig[$"property_{i}"] = $"value_{i}";
            largeConfig[$"nested_{i}"] = new JsonObject
            {
                ["sub_property"] = i,
                ["sub_array"] = new JsonArray { i, i + 1, i + 2 }
            };
        }

        var dto = new CreateDataSourceRequestDto
        {
            Name = "Large Config Test",
            Type = "Test",
            Config = largeConfig
        };

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert
        Assert.NotNull(result.Config);
        Assert.Equal("value_50", result.Config["property_50"]?.ToString());
        Assert.Equal(50, result.Config["nested_50"]?["sub_property"]?.GetValue<int>());
    }

    [Fact]
    public async Task DataSourceOperations_SpecialCharactersInFields_HandlesCorrectly()
    {
        // Arrange
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Test with émojis 🚀 and ñ special chars",
            Description = "Description with quotes \"test\" and 'single quotes'",
            Abbreviation = "SPEC_CHAR",
            Type = "Test & Special",
            BaseUri = "https://test.com/path?param=value&other=123",
            Config = new JsonObject
            {
                ["special"] = "Value with quotes \"test\" and newlines\nand tabs\t",
                ["unicode"] = "Unicode: 中文, العربية, русский"
            }
        };

        // Act
        var result = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert
        Assert.Equal("Test with émojis 🚀 and ñ special chars", result.Name);
        Assert.Contains("quotes \"test\"", result.Description);
        Assert.Equal("Test & Special", result.Type);
        Assert.Contains("Unicode: 中文", result.Config["unicode"]?.ToString());
    }

    #endregion

    #region DataSourceDTO Tests

    [Fact]
    public void DataSourceRequestDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange & Act
        var config = new JsonObject { ["test"] = "value" };
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Test Name",
            Description = "Test Description",
            Abbreviation = "TEST",
            Type = "Test Type",
            BaseUri = "http://test.com",
            Config = config
        };

        // Assert
        Assert.Equal("Test Name", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("TEST", dto.Abbreviation);
        Assert.Equal("Test Type", dto.Type);
        Assert.Equal("http://test.com", dto.BaseUri);
        Assert.Equal(config, dto.Config);
    }

    [Fact]
    public void DataSourceResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange & Act
        var config = new JsonObject { ["test"] = "value" };
        var now = DateTime.UtcNow;

        var dto = new DataSourceResponseDto
        {
            Id = 1,
            Name = "Test Name",
            Description = "Test Description",
            Abbreviation = "TEST",
            Type = "Test Type",
            BaseUri = "http://test.com",
            Config = config,
            ProjectId = 1,
            LastUpdatedBy = uid,
            LastUpdatedAt = now,
            IsArchived = false
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("Test Name", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("TEST", dto.Abbreviation);
        Assert.Equal("Test Type", dto.Type);
        Assert.Equal("http://test.com", dto.BaseUri);
        Assert.Equal(config, dto.Config);
        Assert.Equal(1, dto.ProjectId);
        Assert.Equal(uid, dto.LastUpdatedBy);
        Assert.False(dto.IsArchived);
    }

    #endregion

    #region UnarchiveDataSource Tests

    [Fact]
    public async Task UnarchiveDataSource_WithProjectId_ThrowsWhenOrgLevel()
    {
        // Arrange - Create archived org-level data source
        var archivedOrgDs = new DataSource
        {
            Name = "Archived Org DataSource",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = true,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.DataSources.Add(archivedOrgDs);
        await Context.SaveChangesAsync();
        var archivedOrgDsId = archivedOrgDs.Id;

        // Act & Assert - Cannot unarchive org-level data source from a project context
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, archivedOrgDsId));

        Assert.Contains("Organization data sources cannot be updated from the child projects",
            exception.Message);
    }

    [Fact]
    public async Task UnarchiveDataSource_ValidArchivedDataSource_UnarchivesSuccessfully()
    {
        var now = DateTime.UtcNow;
        // Act
        var result = await _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did3);

        // Assert
        Assert.True(result);

        Context.ChangeTracker.Clear();
        var reloaded = await Context.DataSources.FindAsync(did3);
        Assert.NotNull(reloaded);
        Assert.False(reloaded.IsArchived);
        Assert.Equal(uid, reloaded.LastUpdatedBy);
        Assert.True(reloaded.LastUpdatedAt >= now);
        Assert.Equal("Customer CRM Database 3", reloaded.Name);
        Assert.Equal("Primary customer relationship management database", reloaded.Description);
        Assert.Equal("CRM_DB", reloaded.Abbreviation);
        Assert.Equal("SQL Server", reloaded.Type);
        Assert.Equal("Server=crm-prod.company.com;Database=CustomerData;", reloaded.BaseUri);
        Assert.NotNull(reloaded.Config);
        Assert.Equal(pid, reloaded.ProjectId);
        Assert.Equal(did3, reloaded.Id);
    }

    [Fact]
    public async Task UnarchiveDataSource_NonExistent_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, 99999));

        Assert.Contains(
            "Data source with id 99999 not found or does not belong to the specified organization/project context",
            ex.Message);
        // Ensure that data source unarchive event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UnarchiveDataSource_WrongProject_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.UnarchiveDataSource(oid, pid2, uid, did3)); // did3 is archived and belongs to pid

        Assert.Contains(
            $"Data source with id {did3} not found or does not belong to the specified organization/project context",
            ex.Message);
        // Ensure that data source unarchive event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UnarchiveDataSource_NotArchived_ThrowsKeyNotFoundException()
    {
        // Act & Assert
        var ex = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did)); // did is not archived

        Assert.Contains(
            $"Data source with id {did} not found or does not belong to the specified organization/project context",
            ex.Message);
        // Ensure that data source unarchive event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UnarchiveDataSource_NoProjectId_CannotUnarchiveProjectLevel()
    {
        // Act & Assert - Cannot unarchive project-level data source without projectId
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _dataSourceBusiness.UnarchiveDataSource(oid, null, uid, did3));

        Assert.Contains("not found or does not belong to the specified organization/project context",
            exception.Message);
    }

    [Fact]
    public async Task UnarchiveDataSource_NoProjectId_CanUnarchiveOrgLevel()
    {
        // Arrange - Create archived org-level data source
        var archivedOrgDs = new DataSource
        {
            Name = "Archived Org DataSource",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = true,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.DataSources.Add(archivedOrgDs);
        await Context.SaveChangesAsync();
        var archivedOrgDsId = archivedOrgDs.Id;

        // Act
        var result = await _dataSourceBusiness.UnarchiveDataSource(oid, null, uid, archivedOrgDsId);

        // Assert
        Assert.True(result);

        // Verify unarchived
        Context.ChangeTracker.Clear();
        var unarchived = await Context.DataSources.FindAsync(archivedOrgDsId);
        Assert.False(unarchived!.IsArchived);
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateDataSource_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var testDataSource = new DataSource
        {
            Name = $"Test DataSource with User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description with User ID",
            Type = "Test Type",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        // Act
        Context.DataSources.Add(testDataSource);
        await Context.SaveChangesAsync();

        // Assert
        var savedDataSource = await Context.DataSources.FindAsync(testDataSource.Id);
        Assert.NotNull(savedDataSource);
        Assert.Equal(uid, savedDataSource.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateDataSource_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var testDataSource = new DataSource
        {
            Name = $"Test DataSource Navigation {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Navigation Property",
            Type = "Test Type",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.DataSources.Add(testDataSource);
        await Context.SaveChangesAsync();

        // Act
        var dataSourceWithUser = await Context.DataSources
            .Include(ds => ds.LastUpdatedByUser)
            .FirstAsync(ds => ds.Id == testDataSource.Id);

        // Assert
        Assert.NotNull(dataSourceWithUser.LastUpdatedByUser);
        Assert.Equal("John Smith", dataSourceWithUser.LastUpdatedByUser.Name);
        Assert.Equal("john.smith@company.com", dataSourceWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid, dataSourceWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateDataSource_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var testDataSource = new DataSource
        {
            Name = $"Test DataSource Null User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test with null LastUpdatedBy",
            Type = "Test Type",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = false
        };

        // Act
        Context.DataSources.Add(testDataSource);
        await Context.SaveChangesAsync();

        // Assert
        var savedDataSource = await Context.DataSources.FindAsync(testDataSource.Id);
        Assert.NotNull(savedDataSource);
        Assert.Null(savedDataSource.LastUpdatedBy);

        var dataSourceWithUser = await Context.DataSources
            .Include(ds => ds.LastUpdatedByUser)
            .FirstAsync(ds => ds.Id == testDataSource.Id);

        Assert.Null(dataSourceWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateDataSource_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var testDataSource = new DataSource
        {
            Name = $"Original DataSource {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            Description = "Original Description",
            Type = "Original Type",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.DataSources.Add(testDataSource);
        await Context.SaveChangesAsync();

        // Act
        testDataSource.LastUpdatedBy = uid;
        testDataSource.Description = "Updated Description";
        testDataSource.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.DataSources.Update(testDataSource);
        await Context.SaveChangesAsync();

        // Assert
        var updatedDataSource = await Context.DataSources
            .Include(ds => ds.LastUpdatedByUser)
            .FirstAsync(ds => ds.Id == testDataSource.Id);

        Assert.Equal(uid, updatedDataSource.LastUpdatedBy);
        Assert.NotNull(updatedDataSource.LastUpdatedByUser);
        Assert.Equal("John Smith", updatedDataSource.LastUpdatedByUser.Name);
        Assert.Equal("Updated Description", updatedDataSource.Description);
    }

    #endregion

    #region DataSourceCount Cache Invalidation Tests

    // Each test poisons the relevant cache key(s) with a value the DB would never return. This
    // proves the getters actually read from cache (not the DB) pre-mutation, then the mutation is
    // asserted to either replace the poisoned value with the correct DB-backed count (invalidated)
    // or leave the poisoned value in place (deliberately not invalidated).

    [Fact]
    public async Task CreateDataSource_InvalidatesProjectOrganizationAndSystemDataSourceCountCache()
    {
        // Arrange - get the real pre-mutation counts, then poison the caches with a bogus value
        var projectCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid);
        var orgCountBefore = await _metricsBusiness.GetOrganizationDataSourceCount(oid, null);
        var systemCountBefore = await _metricsBusiness.GetSystemDataSourceCount();

        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationDataSourceCount(oid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.SystemDataSourceCount(true), 9999, TimeSpan.FromHours(1));

        // Confirms the getters actually read from cache instead of the DB
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid));
        Assert.Equal(9999, await _metricsBusiness.GetOrganizationDataSourceCount(oid, null));
        Assert.Equal(9999, await _metricsBusiness.GetSystemDataSourceCount());

        var dto = new CreateDataSourceRequestDto
        {
            Name = "Cache Invalidation Source",
            Type = "PostgreSQL"
        };

        // Act
        await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // Assert - poisoned values are gone; the correct DB-backed counts are returned instead
        Assert.Equal(projectCountBefore + 1, await _metricsBusiness.GetProjectDataSourceCount(pid));
        Assert.Equal(orgCountBefore + 1, await _metricsBusiness.GetOrganizationDataSourceCount(oid, null));
        Assert.Equal(systemCountBefore + 1, await _metricsBusiness.GetSystemDataSourceCount());
    }

    [Fact]
    public async Task CreateDataSource_OrgLevel_DoesNotAffectUnrelatedProjectDataSourceCountCache()
    {
        // Arrange - poison the cache for a project that does not own the new org-level source
        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid2, true), 9999, TimeSpan.FromHours(1));

        // Confirms the getter actually reads from cache instead of the DB
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid2));

        var dto = new CreateDataSourceRequestDto
        {
            Name = "New Org-Level Source",
            Type = "PostgreSQL"
        };

        // Act - create an org-level data source (ProjectId == null)
        await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

        // Assert - still the poisoned value, proving this project's cache was left untouched
        // (GetProjectDataSourceCount never inherits org-level sources, so it shouldn't be invalidated)
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid2));
    }

    [Fact]
    public async Task DeleteDataSource_InvalidatesProjectOrganizationAndSystemDataSourceCountCache()
    {
        // Arrange - get the real pre-mutation counts, then poison the caches with a bogus value
        var projectCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid);
        var orgCountBefore = await _metricsBusiness.GetOrganizationDataSourceCount(oid, null);
        var systemCountBefore = await _metricsBusiness.GetSystemDataSourceCount();

        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationDataSourceCount(oid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.SystemDataSourceCount(true), 9999, TimeSpan.FromHours(1));

        // Confirms the getters actually read from cache instead of the DB
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid));
        Assert.Equal(9999, await _metricsBusiness.GetOrganizationDataSourceCount(oid, null));
        Assert.Equal(9999, await _metricsBusiness.GetSystemDataSourceCount());

        // Act
        await _dataSourceBusiness.DeleteDataSource(oid, pid, did);

        // Assert - poisoned values are gone; the correct DB-backed counts are returned instead
        Assert.Equal(projectCountBefore - 1, await _metricsBusiness.GetProjectDataSourceCount(pid));
        Assert.Equal(orgCountBefore - 1, await _metricsBusiness.GetOrganizationDataSourceCount(oid, null));
        Assert.Equal(systemCountBefore - 1, await _metricsBusiness.GetSystemDataSourceCount());
    }

    [Fact]
    public async Task ArchiveDataSource_InvalidatesDataSourceCountCache_ForHideArchivedTrueOnly()
    {
        // Arrange - get the real pre-mutation counts for both variants, then poison both caches
        var activeCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true);
        var allCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false);

        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, false), 9999, TimeSpan.FromHours(1));

        // Confirms the getters actually read from cache instead of the DB
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true));
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false));

        // Act
        await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

        // Assert - both variants' caches were invalidated; active count reflects the drop, total
        // count (including archived) is unchanged, but both are now correct DB-backed values, not
        // the poisoned one
        Assert.Equal(activeCountBefore - 1, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true));
        Assert.Equal(allCountBefore, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false));
    }

    [Fact]
    public async Task UnarchiveDataSource_InvalidatesDataSourceCountCache_ForHideArchivedTrueOnly()
    {
        // Arrange - get the real pre-mutation counts for both variants (did3 starts archived), then
        // poison both caches
        var activeCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true);
        var allCountBefore = await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false);

        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, true), 9999, TimeSpan.FromHours(1));
        await CacheService.Instance.SetAsync(CacheKeys.ProjectDataSourceCount(pid, false), 9999, TimeSpan.FromHours(1));

        // Confirms the getters actually read from cache instead of the DB
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true));
        Assert.Equal(9999, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false));

        // Act
        await _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did3);

        // Assert - both variants' caches were invalidated; active count reflects the increase, total
        // count (including archived) is unchanged, but both are now correct DB-backed values, not
        // the poisoned one
        Assert.Equal(activeCountBefore + 1, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: true));
        Assert.Equal(allCountBefore, await _metricsBusiness.GetProjectDataSourceCount(pid, hideArchived: false));
    }

    #endregion

    #region DefaultDataSource Caching Tests

    [Fact]
    public async Task SetDefault_InOrganization_CachesDataSourceId()
    {
        // Act
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(did2, cached.Value);
    }

    [Fact]
    public async Task SetDefault_InProject_CachesDataSourceId()
    {
        // Act
        await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did);

        // Assert
        var cacheKey = CacheKeys.ProjectDefaultDataSource(pid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(did, cached.Value);
    }

    [Fact]
    public async Task SetDefault_CalledTwice_OverwritesCachedDataSourceId()
    {
        // Arrange - second org-level data source to switch the default to
        var orgDataSource2 = new DataSource
        {
            Name = "Org Data Source 2",
            ProjectId = null,
            Default = false,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(orgDataSource2);
        await Context.SaveChangesAsync();

        // Act
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, orgDataSource2.Id);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(orgDataSource2.Id, cached.Value);
    }

    [Fact]
    public async Task SetDefault_InProject_DoesNotOverwriteOrganizationCache()
    {
        // Arrange
        var organizationCacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        var projectCacheKey = CacheKeys.ProjectDefaultDataSource(pid);

        await CacheService.Instance.SetAsync(organizationCacheKey, did2, TimeSpan.FromMinutes(2));
        await CacheService.Instance.DeleteAsync(projectCacheKey);

        try
        {
            // Act
            await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did);

            // Assert
            var cachedOrganizationId = await CacheService.Instance.GetAsync<long?>(organizationCacheKey);
            var cachedProjectId = await CacheService.Instance.GetAsync<long?>(projectCacheKey);

            Assert.Equal(did2, cachedOrganizationId);
            Assert.Equal(did, cachedProjectId);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(organizationCacheKey);
            await CacheService.Instance.DeleteAsync(projectCacheKey);
        }
    }

    [Fact]
    public async Task Create_WithDefaultTrue_InOrganization_CachesDataSourceId()
    {
        // Arrange
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Cache Default Org",
            Type = "PostgreSQL",
            Default = true
        };

        // Act
        var created = await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(created.Id, cached.Value);
    }

    [Fact]
    public async Task Create_WithDefaultTrue_InProject_CachesDataSourceId()
    {
        // Arrange
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Cache Default Project",
            Type = "PostgreSQL",
            Default = true
        };

        // Act
        var created = await _dataSourceBusiness.CreateDataSource(oid, pid2, uid, dto);

        // Assert
        var cacheKey = CacheKeys.ProjectDefaultDataSource(pid2);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(created.Id, cached.Value);
    }

    [Fact]
    public async Task Create_WithDefaultFalse_DoesNotWriteCache()
    {
        // Arrange
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        await CacheService.Instance.DeleteAsync(cacheKey);

        var dto = new CreateDataSourceRequestDto
        {
            Name = "Nondefault Organization Source",
            Type = "PostgreSQL",
            Default = false
        };

        try
        {
            // Act
            await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

            // Assert
            Assert.Null(await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task GetDefault_InOrganization_CacheMiss_PopulatesCache()
    {
        // Arrange
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);

        var orgDataSource = await Context.DataSources.FindAsync(did2);
        orgDataSource!.Default = true;
        await Context.SaveChangesAsync();

        await CacheService.Instance.DeleteAsync(cacheKey);

        try
        {
            // Act
            var result = await _dataSourceBusiness.GetDefaultDataSource(oid, null);

            // Assert
            var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);

            Assert.Equal(did2, result.Id);
            Assert.Equal(did2, cached);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task GetDefault_InProject_CacheMiss_PopulatesCache()
    {
        // Arrange
        var cacheKey = CacheKeys.ProjectDefaultDataSource(pid);

        var projectDataSource = await Context.DataSources.FindAsync(did);
        projectDataSource!.Default = true;
        await Context.SaveChangesAsync();

        await CacheService.Instance.DeleteAsync(cacheKey);

        try
        {
            // Act
            var result = await _dataSourceBusiness.GetDefaultDataSource(oid, pid);

            // Assert
            var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);

            Assert.Equal(did, result.Id);
            Assert.Equal(did, cached);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task GetDefault_InOrganization_CacheHit_UsesCachedDataSourceId()
    {
        // Arrange
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);

        // Establish did2 as the database default value.
        var orgDataSource = await Context.DataSources.FindAsync(did2);
        orgDataSource!.Default = true;
        await Context.SaveChangesAsync();

        // Create a second, valid org-level data source and deliberately cache
        // its id instead, to prove the cached value wins over the DB value.
        var alternateOrgDataSource = new DataSource
        {
            Name = "Alternate Org Data Source",
            ProjectId = null,
            Default = false,
            OrganizationId = oid,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(alternateOrgDataSource);
        await Context.SaveChangesAsync();

        await CacheService.Instance.SetAsync(cacheKey, alternateOrgDataSource.Id, TimeSpan.FromMinutes(2));

        try
        {
            // Act
            var result = await _dataSourceBusiness.GetDefaultDataSource(oid, null);

            // Assert
            Assert.Equal(alternateOrgDataSource.Id, result.Id);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Archive_WhenDefault_InvalidatesCache()
    {
        // Arrange - make did the project-level default and confirm it's cached
        await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did);
        var cacheKey = CacheKeys.ProjectDefaultDataSource(pid);
        Assert.Equal(did, await CacheService.Instance.GetAsync<long?>(cacheKey));

        try
        {
            // Act
            await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

            // Assert - cache no longer resolves the now-archived default
            Assert.Null(await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Archive_WhenNotDefault_DoesNotInvalidateCache()
    {
        // Arrange - did2 is the cached org-level default
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        Assert.Equal(did2, await CacheService.Instance.GetAsync<long?>(cacheKey));

        try
        {
            // Act - archive an unrelated, non-default project-level data source
            await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

            // Assert - unrelated org-level default cache entry is untouched
            Assert.Equal(did2, await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Unarchive_WhenDefault_RepopulatesCache()
    {
        // Arrange - did3 is archived; flag it as default (simulating a data source that
        // was default before being archived) and clear any stale cache entry
        var archivedDefault = await Context.DataSources.FindAsync(did3);
        archivedDefault!.Default = true;
        await Context.SaveChangesAsync();

        var cacheKey = CacheKeys.ProjectDefaultDataSource(pid);
        await CacheService.Instance.DeleteAsync(cacheKey);

        try
        {
            // Act
            await _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did3);

            // Assert - cache is repopulated immediately rather than waiting for the next
            // cache-miss lookup
            var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
            Assert.Equal(did3, cached);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Delete_WhenDefault_InvalidatesCache()
    {
        // Arrange
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        Assert.Equal(did2, await CacheService.Instance.GetAsync<long?>(cacheKey));

        try
        {
            // Act
            await _dataSourceBusiness.DeleteDataSource(oid, null, did2);

            // Assert
            Assert.Null(await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Delete_WhenNotDefault_DoesNotInvalidateCache()
    {
        // Arrange - did2 is the cached org-level default
        await _dataSourceBusiness.SetDefaultDataSource(oid, null, uid, did2);
        var cacheKey = CacheKeys.OrganizationDefaultDataSource(oid);
        Assert.Equal(did2, await CacheService.Instance.GetAsync<long?>(cacheKey));

        try
        {
            // Act - delete an unrelated, non-default project-level data source
            await _dataSourceBusiness.DeleteDataSource(oid, pid, did);

            // Assert - unrelated org-level default cache entry is untouched
            Assert.Equal(did2, await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    #endregion
    
    #region DataSource Cache Tests

    // Uses the fixtures from SeedTestDataAsync:
    //   did  -> Active,   OrganizationId = oid, ProjectId = pid   (project-level)
    //   did2 -> Active,   OrganizationId = oid, ProjectId = null  (org-level)
    //   did3 -> Archived, OrganizationId = oid, ProjectId = pid   (project-level)
    //   pid2 -> a second project under the SAME org (oid), with no data sources of its own
    // A couple of tests need a second organization/project to prove cross-org scope checks; those are
    // created inline, following the same ad-hoc pattern used elsewhere in this file (e.g. "Project 2
    // Data Source" in GetAllDataSources_DifferentProject_ReturnsCorrectDataSources).

    [Fact]
    public async Task GetDataSource_PopulatesCache_WithCorrectEntry()
    {
        var cacheKey = CacheKeys.DataSourceStatus(did);
        var precheck = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.Null(precheck);

        await _dataSourceBusiness.GetDataSource(oid, pid, did, false);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task GetDataSource_OrgLevelDataSource_CachesNullProjectId_NotCallerSuppliedProjectId()
    {
        // did2 is an organization-level data source (ProjectId == null in the DB). It's reachable via a
        // project-scoped call because the query allows ProjectId == null. The cached entry must reflect
        // the entity's real ProjectId (null) - caching the caller's pid instead would wrongly make an
        // org-wide data source look scoped to a single project.
        var cacheKey = CacheKeys.DataSourceStatus(did2);

        await _dataSourceBusiness.GetDataSource(oid, pid, did2, true);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_CacheMiss_FallsBackToDatabase_AndPopulatesCache()
    {
        var cacheKey = CacheKeys.DataSourceStatus(did);
        Assert.Null(await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey));

        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, oid);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_NonExistentDataSource_IsNeverCached()
    {
        var missingId = did + 100000;
        var cacheKey = CacheKeys.DataSourceStatus(missingId);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, missingId, pid, oid));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, missingId, pid, oid));

        Assert.Null(await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey));
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_CacheHit_UsesCachedEntry_WithoutQueryingDatabase()
    {
        // did is genuinely Active in the DB. Poison the cache with "Deleted" - a status the DB would never
        // produce for did right now. If the method trusts the cache it throws; if it falls through to the
        // DB instead, it will not.
        await CacheService.Instance.SetAsync(
            CacheKeys.DataSourceStatus(did),
            new EntityStatusCacheEntry { OrganizationId = oid, ProjectId = pid, Status = EntityStatus.Deleted },
            TimeSpan.FromHours(1));

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, oid));
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_ScopeMismatch_ThrowsEvenWhenCacheEntryExists()
    {
        // A second organization, used only to prove the cached entry is rejected across org boundaries.
        var org2 = new Organization { Name = "Other Org" };
        Context.Organizations.Add(org2);
        await Context.SaveChangesAsync();

        // Prime a correct cache entry for did scoped to (oid, pid).
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, oid);

        // Same dataSourceId, wrong organization - must still be rejected. Proves the scope check is
        // applied to the cached value on every call, not skipped just because the key was found.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, org2.Id));

        // Same dataSourceId and organization, wrong project (pid2 belongs to oid but not to did) - must
        // also be rejected.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid2, oid));
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_OrgLevelDataSource_PassesScopeCheck_RegardlessOfProjectId()
    {
        // did2 is org-level (ProjectId == null). Because the helper's projectId parameter is non-nullable,
        // the only way an org-level entry can satisfy "belongs to this project" is via the explicit
        // (entry.ProjectId == null) branch of the scope check. Confirm it passes under two different
        // projects in the same org, and still fails under a different org.
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did2, pid, oid);
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did2, pid2, oid);

        var org2 = new Organization { Name = "Other Org" };
        Context.Organizations.Add(org2);
        await Context.SaveChangesAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did2, pid, org2.Id));
    }

    [Fact]
    public async Task EnsureDataSourceExistsForProjectAsync_HideArchivedFilter_AppliesToSingleCachedEntry()
    {
        // Prime the cache with the real (Archived) status via a hideArchived:false call.
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did3, pid, oid, hideArchived: false);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did3));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Archived, cached.Status);

        // The SAME cache entry correctly serves both filter variants without a second key or a DB round-trip.
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did3, pid, oid, hideArchived: false);
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did3, pid, oid, hideArchived: true));
    }

    [Fact]
    public async Task DeleteDataSource_CachesStatusAsDeleted()
    {
        // Regression test: Delete must not derive Status from IsArchived - it must write Deleted
        // explicitly, even though DeleteDataSource performs a hard delete with no "already archived"
        // precondition.
        await _dataSourceBusiness.DeleteDataSource(oid, pid, did);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Deleted, cached.Status);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
    }

    [Fact]
    public async Task DeleteDataSource_DeletedCacheEntry_CausesExistenceCheckToThrow()
    {
        await _dataSourceBusiness.DeleteDataSource(oid, null, did2);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did2, pid, oid));
    }

    [Fact]
    public async Task ArchiveDataSource_UpdatesCacheStatus_ToArchived()
    {
        await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Archived, cached.Status);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, oid, hideArchived: true));
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did, pid, oid, hideArchived: false);
    }

    [Fact]
    public async Task UnarchiveDataSource_UpdatesCacheStatus_ToActive()
    {
        await _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did3);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did3));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Active, cached.Status);

        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, did3, pid, oid, hideArchived: true);
    }

    [Fact]
    public async Task CreateDataSource_PopulatesCache_Immediately()
    {
        var dto = new CreateDataSourceRequestDto { Name = "Cache Test", Type = "generic" };

        var created = await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(created.Id));
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);

        // A subsequent existence check should not need to touch the DB to succeed.
        await ExistenceHelper.EnsureDataSourceExistsForProjectAsync(Context, created.Id, pid, oid);
    }

    [Fact]
    public async Task UpdateDataSource_RefreshesCache_WithEntityScope_NotCallerProjectIdParam()
    {
        // did2 is org-level (ProjectId == null); update it via an org-scoped call (projectId: null) - org
        // data sources cannot be updated from a project level, so this is the only legal way to reach it -
        // and confirm the cache reflects that, not some stale/incorrect scope.
        var dto = new UpdateDataSourceRequestDto { Name = "Updated Via Cache Test" };

        await _dataSourceBusiness.UpdateDataSource(oid, null, uid, did2, dto);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did2));
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task GetDefaultDataSource_InheritedFromOrganization_CachesEntityScope_NotProjectParam()
    {
        // A fresh org/project pair, used so the org-level default we set up here can't collide with any
        // of the seeded (oid/pid) data. org2Default is org-wide (ProjectId == null) under org2, retrieved
        // via a project-scoped call (proj3). The cached entry must reflect the entity's real scope
        // (org-wide / ProjectId == null), not proj3's id.
        var org2 = new Organization { Name = "Other Org" };
        Context.Organizations.Add(org2);
        await Context.SaveChangesAsync();

        var proj3 = new Project { Name = "Other Org Project", OrganizationId = org2.Id };
        Context.Projects.Add(proj3);
        await Context.SaveChangesAsync();

        var org2Default = new DataSource
        {
            Name = "Org2-Wide Default",
            OrganizationId = org2.Id,
            ProjectId = null, // org-level
            Default = true,
            LastUpdatedBy = uid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        Context.DataSources.Add(org2Default);
        await Context.SaveChangesAsync();

        await _dataSourceBusiness.GetDefaultDataSource(org2.Id, proj3.Id);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(org2Default.Id));
        Assert.NotNull(cached);
        Assert.Equal(org2.Id, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
    }

    [Fact]
    public async Task SetDefaultDataSource_PopulatesCache_WithEntityScope()
    {
        await _dataSourceBusiness.SetDefaultDataSource(oid, pid, uid, did);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.DataSourceStatus(did));
        Assert.NotNull(cached);
        Assert.Equal(oid, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
    }

    #endregion
    
    #region Project Stats Cache Invalidation Tests

    private static async Task SeedProjectStatsCacheSentinel(long projectId)
    {
        await CacheService.Instance.SetAsync(
            CacheKeys.ProjectStats(projectId),
            new ProjectStatResponseDto { classes = 999, records = 999, datasources = 999 },
            (TimeSpan?)null);
    }

    private static async Task AssertProjectStatsCacheCleared(long projectId)
    {
        Assert.Null(await CacheService.Instance.GetAsync<ProjectStatResponseDto?>(CacheKeys.ProjectStats(projectId)));
    }

    [Fact]
    public async Task CreateDataSource_InvalidatesProjectStatsCache()
    {
        await SeedProjectStatsCacheSentinel(pid);

        var dto = new CreateDataSourceRequestDto
        {
            Name = "Project Stats Cache Invalidation Source",
            Type = "PostgreSQL"
        };

        await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        await AssertProjectStatsCacheCleared(pid);
    }

    [Fact]
    public async Task DeleteDataSource_InvalidatesProjectStatsCache()
    {
        await SeedProjectStatsCacheSentinel(pid);

        await _dataSourceBusiness.DeleteDataSource(oid, pid, did);

        await AssertProjectStatsCacheCleared(pid);
    }

    [Fact]
    public async Task ArchiveDataSource_InvalidatesProjectStatsCache()
    {
        await SeedProjectStatsCacheSentinel(pid);

        await _dataSourceBusiness.ArchiveDataSource(oid, pid, uid, did);

        await AssertProjectStatsCacheCleared(pid);
    }

    [Fact]
    public async Task UnarchiveDataSource_InvalidatesProjectStatsCache()
    {
        // did3 is seeded as already archived
        await SeedProjectStatsCacheSentinel(pid);

        await _dataSourceBusiness.UnarchiveDataSource(oid, pid, uid, did3);

        await AssertProjectStatsCacheCleared(pid);
    }

    [Fact]
    public async Task CreateDataSource_OrgLevel_DoesNotThrow_AndSkipsProjectStatsInvalidation()
    {
        // Org-level data sources (projectId == null) have no project scope to invalidate;
        // this just confirms the null-projectId path completes without error.
        var dto = new CreateDataSourceRequestDto
        {
            Name = "Org Level Project Stats Test Source",
            Type = "PostgreSQL"
        };

        var created = await _dataSourceBusiness.CreateDataSource(oid, null, uid, dto);

        Assert.NotNull(created);
        Assert.Null(created.ProjectId);
    }

    [Fact]
    public async Task CreateDataSource_DoesNotInvalidateUnrelatedProjectsStatsCache()
    {
        var pid2Key = CacheKeys.ProjectStats(pid2);
        var pid2Sentinel = new ProjectStatResponseDto { classes = 999, records = 999, datasources = 999 };
        await CacheService.Instance.SetAsync(pid2Key, pid2Sentinel, (TimeSpan?)null);
        await SeedProjectStatsCacheSentinel(pid);

        var dto = new CreateDataSourceRequestDto
        {
            Name = "Scoped Project Stats Invalidation Source",
            Type = "PostgreSQL"
        };

        await _dataSourceBusiness.CreateDataSource(oid, pid, uid, dto);

        // pid's own stats cache is cleared
        await AssertProjectStatsCacheCleared(pid);

        // pid2's cache is untouched — invalidation is scoped to the mutated project only
        var pid2Cached = await CacheService.Instance.GetAsync<ProjectStatResponseDto?>(pid2Key);
        Assert.NotNull(pid2Cached);
        Assert.Equal(999, pid2Cached.classes);
    }

    #endregion

}

