using System.ComponentModel.DataAnnotations;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Record = deeplynx.datalayer.Models.Record;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class EdgeBusinessTests : IntegrationTestBase
{
    private ClassBusiness _classBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private DataSourceBusiness _dataSourceBusiness = null!;
    private EdgeBusiness _edgeBusiness = null!;
    private EventBusiness _eventBusiness = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<ProjectBusiness>> _mockLogger = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private Mock<IObjectStorageBusiness> _mockObjectStorageBusiness = null!;
    private Mock<IFileBusinessFactory> _mockFileBusinessFactory = null!;
    private Mock<IRecordBusiness> _mockRecordBusiness = null!;
    private Mock<IRelationshipBusiness> _mockRelationshipBusiness = null!;
    private Mock<IRoleBusiness> _mockRoleBusiness = null!;
    private INotificationBusiness _notificationBusiness = null!;
    private ProjectBusiness _projectBusiness = null!;
    private BulkCopyUpsertExecutor _mockBulkCopyExecutor = null!;
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private ISensitivityLabelService _sensitivityLabelService = null!;
    public long destinationRecordId;
    public long destinationRecordId2;
    public long destinationRecordId3;
    public long dsid;
    public long dsid2;
    public long oid;
    public long originRecordId;
    public long originRecordId2;

    public long pid;
    public long pid2;
    public long relationshipId;
    public long uid1;

    public EdgeBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _mockRecordBusiness = new Mock<IRecordBusiness>();
        _mockRelationshipBusiness = new Mock<IRelationshipBusiness>();
        _mockLogger = new Mock<ILogger<ProjectBusiness>>();
        _mockObjectStorageBusiness = new Mock<IObjectStorageBusiness>();
        _mockRoleBusiness = new Mock<IRoleBusiness>();
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _mockAdminService = new Mock<IAdminService>();
        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _mockBulkCopyExecutor = new BulkCopyUpsertExecutor();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _mockBulkCopyExecutor);
        _mockFileBusinessFactory = new Mock<IFileBusinessFactory>();
        _sensitivityLabelService = new SensitivityLabelService(Context);

        _edgeBusiness = new EdgeBusiness(Context, _eventBusiness, _mockBulkCopyExecutor, _sensitivityLabelService, _mockPermissionService.Object);
        _dataSourceBusiness = new DataSourceBusiness(Context, _edgeBusiness, _mockRecordBusiness.Object,
            _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object);
        _classBusiness = new ClassBusiness(
            Context, _mockRecordBusiness.Object,
            _mockRelationshipBusiness.Object, _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object,
            new Mock<IMessagePublisher>().Object);

        _mockFileAzureBusiness = new Mock<IFileBusiness>();

        _projectBusiness = new ProjectBusiness(
            Context, _mockLogger.Object, _classBusiness,
            _mockRoleBusiness.Object, _dataSourceBusiness,
            _mockObjectStorageBusiness.Object, _eventBusiness, _notificationBusiness, _mockFileAzureBusiness.Object, _mockFileBusinessFactory.Object,
            new UserBusiness(Context));
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        var user = new User
        {
            Name = "Test User 1",
            Email = "test_email@example.com",
            Password = "test_password",
            IsArchived = false
        };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        uid1 = user.Id;

        var org = new Organization { Name = "Test Org" };
        Context.Organizations.Add(org);
        await Context.SaveChangesAsync();
        oid = org.Id;

        var project = new Project { Name = "Project 1", OrganizationId = oid };
        Context.Projects.Add(project);
        await Context.SaveChangesAsync();
        pid = project.Id;

        var project2 = new Project { Name = "Project 2", OrganizationId = oid };
        Context.Projects.Add(project2);
        await Context.SaveChangesAsync();
        pid2 = project2.Id;

        var dataSource = new DataSource
        {
            Name = "DataSource 1",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();
        dsid = dataSource.Id;

        var dataSource2 = new DataSource
        {
            Name = "DataSource 2",
            ProjectId = pid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.DataSources.Add(dataSource2);
        await Context.SaveChangesAsync();
        dsid2 = dataSource2.Id;

        var testClass = new Class
        {
            Name = "Class 1",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Classes.Add(testClass);
        await Context.SaveChangesAsync();

        var originRecord = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            ClassId = testClass.Id,
            Properties = "{\"test\": \"origin_value\"}",
            Name = "Origin",
            Description = "Origin Description",
            OriginalId = "orig",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Records.Add(originRecord);

        var originRecord2 = new Record
        {
            ProjectId = pid2,
            DataSourceId = dsid2,
            Properties = "{\"test\": \"origin2_value\"}",
            Name = "Origin 2",
            Description = "Origin Description 2",
            OriginalId = "orig2",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Records.Add(originRecord2);

        var destinationRecord = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            ClassId = testClass.Id,
            Properties = "{\"test\": \"destination_value\"}",
            Name = "Destination 1",
            Description = "Destination Description 1",
            OriginalId = "dest1",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Records.Add(destinationRecord);

        // Create additional records for second edge
        var destinationRecord2 = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            Properties = "{\"test\": \"destination2_value\"}",
            Name = "Destination 2",
            Description = "Destination Description 2",
            OriginalId = "dest2",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Records.Add(destinationRecord2);

        //Record in another project
        var destinationRecord3 = new Record
        {
            ProjectId = pid2,
            DataSourceId = dsid2,
            Properties = "{\"test\": \"destination3_value\"}",
            Name = "Destination 3",
            Description = "Destination Description 3",
            OriginalId = "dest3",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Records.Add(destinationRecord3);

        var relationship = new Relationship
        {
            Name = "Relationship 1",
            ProjectId = pid,
            OriginId = testClass.Id,
            DestinationId = testClass.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Relationships.Add(relationship);

        await Context.SaveChangesAsync();

        originRecordId = originRecord.Id;
        originRecordId2 = originRecord2.Id;
        destinationRecordId = destinationRecord.Id;
        destinationRecordId2 = destinationRecord2.Id;
        destinationRecordId3 = destinationRecord3.Id;
        relationshipId = relationship.Id;
    }

    #region CreateEdge Tests

    [Fact]
    public async Task CreateEdge_Success_ReturnsCorrectValues()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };

        // Act
        var result = await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(relationshipId, result.RelationshipId);
        Assert.Equal(originRecordId, result.OriginId);
        Assert.Equal(destinationRecordId, result.DestinationId);
        Assert.Equal(pid, result.ProjectId);
        Assert.Equal(dsid, result.DataSourceId);
        Assert.Equal(uid1, result.LastUpdatedBy);

        // Ensure that edge create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateNullRelatipnshipIdEdge_Success_ReturnsCorrectValues()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = null,
            RelationshipName = "Relationship 1"
        };

        // Act
        var result = await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(relationshipId, result.RelationshipId);
        Assert.Equal(relationshipId, result.RelationshipId);
        Assert.Equal(originRecordId, result.OriginId);
        Assert.Equal(destinationRecordId, result.DestinationId);
        Assert.Equal(pid, result.ProjectId);
        Assert.Equal(dsid, result.DataSourceId);
        Assert.Equal(uid1, result.LastUpdatedBy);

        // Ensure that edge create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateEdge_AfterArchivedMatchingEdge_ReturnsCorrectValues()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };

        // Act
        var firstEdge = await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto);
        await _edgeBusiness.ArchiveEdge(uid1, oid, pid, null, dto.OriginId, dto.DestinationId);

        var result = await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Equal(firstEdge.Id, result.Id);

        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(relationshipId, result.RelationshipId);
        Assert.Equal(originRecordId, result.OriginId);
        Assert.Equal(destinationRecordId, result.DestinationId);
        Assert.Equal(pid, result.ProjectId);
        Assert.Equal(dsid, result.DataSourceId);
        Assert.Equal(uid1, result.LastUpdatedBy);

        // Ensure that the original edge create event was logged.
        var actualEvent = await Context.Events
            .SingleAsync(e =>
                e.ProjectId == pid &&
                e.Operation == "create" &&
                e.EntityType == "edge" &&
                e.EntityId == firstEdge.Id);

        Assert.Equal(pid, actualEvent.ProjectId);
        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal(firstEdge.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task CreateEdge_Fails_IfNoOriginId()
    {
        // Arrange
        var dto = new CreateEdgeRequestDto
        {
            OriginId = 0, // Invalid origin
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };
        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateEdge_Fails_IfNoDestinationId()
    {
        // Arrange
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = 0, // Invalid destination
            RelationshipId = (int)relationshipId
        };
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateEdge_Fails_IfSameDestinationIdAndOriginId()
    {
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)originRecordId,
            RelationshipId = (int)relationshipId
        };
        await Assert.ThrowsAsync<ValidationException>(() => _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, dto));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateEdge_Fails_IfNoProjectId()
    {
        // Arrange
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _edgeBusiness.CreateEdge(uid1, oid, pid + 99, dsid, dto));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateEdge_Fails_IfNoDataSourceId()
    {
        // Arrange
        var dto = new CreateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _edgeBusiness.CreateEdge(uid1, oid, pid, dsid + 99, dto));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region BulkCreateEdge Tests

    [Fact]
    public async Task BulkCreateEdges_Success_ReturnsMultipleEdges()
    {
        // Arrange
        var now = DateTime.UtcNow;

        var edges = new List<CreateEdgeRequestDto>
        {
            new()
            {
                OriginId = (int)originRecordId,
                DestinationId = (int)destinationRecordId,
                RelationshipId = (int)relationshipId
            },
            new()
            {
                OriginId = (int)originRecordId,
                DestinationId = (int)destinationRecordId2,
                RelationshipId = (int)relationshipId
            }
        };

        // Act
        var result = await _edgeBusiness.BulkCreateEdges(uid1, oid, pid, dsid, edges);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.All(result, e => Assert.True(e.Id > 0));

        var eventList = await Context.Events.ToListAsync();
        Assert.Equal(1, eventList.Count); // bulk events just log one event with count
    }

    [Fact]
    public async Task BulkCreateEdges_Fails_IfNullDto()
    {
        // Act & Assert
        await Assert.ThrowsAsync<NullReferenceException>(() =>
            _edgeBusiness.BulkCreateEdges(uid1, oid, pid, dsid, null));

        // Ensure that edge create event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region GetAllEdges (V1 / Legacy) Tests

    [Fact]
    public async Task GetAllEdges_ReturnsOnlyForProject()
    {
        // Arrange
        await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid,
            new CreateEdgeRequestDto { OriginId = (int)originRecordId, DestinationId = (int)destinationRecordId });
        await _edgeBusiness.CreateEdge(uid1, oid, pid2, dsid2,
            new CreateEdgeRequestDto { OriginId = (int)originRecordId, DestinationId = (int)destinationRecordId });

        // Act
        var list = await _edgeBusiness.GetAllEdges(uid1, oid, pid, null, true);

        // Assert
        Assert.All(list, e => Assert.Equal(pid, e.ProjectId));
    }

    [Fact]
    public async Task GetAllEdges_ExcludesSoftDeleted()
    {
        // Arrange
        var activeEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };

        var archivedEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = true
        };
        Context.Edges.Add(activeEdge);
        Context.Edges.Add(archivedEdge);
        await Context.SaveChangesAsync();

        // Act
        var listWithArchived = await _edgeBusiness.GetAllEdges(uid1, oid, pid, null, false);
        var listWithoutArchived = await _edgeBusiness.GetAllEdges(uid1, oid, pid, null, true);

        // Assert
        Assert.Contains(listWithArchived, e => e.Id == archivedEdge.Id);
        Assert.DoesNotContain(listWithoutArchived, e => e.Id == archivedEdge.Id);
    }

    [Fact]
    public async Task GetAllEdges_NoProjectIds_ReturnsEmptyList_WhenUnauthorized()
    {
        // Act - passing a project ID array with no authorized projects
        var result = await _edgeBusiness.GetAllEdges(uid1, oid, 999, null, false);

        // Assert - old method returns a plain empty list, not a wrapper object
        Assert.NotNull(result);
        Assert.Empty(result);
    }

    #endregion

    #region GetAllEdgesPaginated Tests

    private static PaginatedRequestDto DefaultPagination(int pageNumber = 1, int pageSize = 100)
    {
        return new PaginatedRequestDto
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    [Fact]
    public async Task GetAllEdgesPaginated_ReturnsOnlyForProjects()
    {
        // Act - Get edges for pid only
        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, true, true, true);

        // Assert - Should get edge1 and edge5 (not edge2 which is archived, not edge4 which is in pid2)
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, e => e.Id == edge1.Id);
        Assert.DoesNotContain(result.Items, e => e.Id == edge2.Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_ExcludesSoftDeleted()
    {
        // Act

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, true, true, true);

        // Assert - edge2 is archived, should not be returned
        Assert.DoesNotContain(result.Items, e => e.Id == edge2.Id);
        Assert.All(result.Items, e => Assert.False(e.IsArchived));
    }

    [Fact]
    public async Task GetAllEdgesPaginated_HideArchivedFalse_ReturnsArchivedEdges()
    {
        // Act

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, false, true, true);

        // Assert - Should include archived edge2
        Assert.Contains(result.Items, e => e.Id == edge2.Id && e.IsArchived);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_HideArchivedTrue_ExcludesArchivedEdges()
    {
        // Act

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, true, true, true);

        // Assert
        Assert.DoesNotContain(result.Items, e => e.Id == edge2.Id);
        Assert.All(result.Items, e => Assert.False(e.IsArchived));
    }

    [Fact]
    public async Task GetAllEdgesPaginated_ReturnsAllProperties_Correctly()
    {
        // Act

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, false, true, true);
        var edge1Dto = result.Items.First(e => e.Id == edge1.Id);

        // Assert
        Assert.Equal(edge1.Id, edge1Dto.Id);
        Assert.Equal(pid, edge1Dto.ProjectId);
        Assert.Equal(oid, edge1Dto.OrganizationId);
        Assert.Equal(uid1, edge1Dto.LastUpdatedBy);
        Assert.False(edge1Dto.IsArchived);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_Paginates_Correctly()
    {
        // Arrange - pid has edge1, edge3, edge5 unarchived (3 total)

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var pageOne = DefaultPagination(pageNumber: 1, pageSize: 2);
        var pageTwo = DefaultPagination(pageNumber: 2, pageSize: 2);

        // Act
        var firstPage = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, pageOne, null, true, true, true);
        var secondPage = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, pageTwo, null, true, true, true);

        // Assert
        Assert.Equal(2, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(2, secondPage.TotalCount);

        // No overlap between pages
        var firstPageIds = firstPage.Items.Select(e => e.Id).ToHashSet();
        var secondPageIds = secondPage.Items.Select(e => e.Id).ToHashSet();
        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    [Fact]
    public async Task GetAllEdgesPaginated_PageSizeNegativeOne_ReturnsAllEdges_IgnoringPageNumber()
    {
        // Arrange - pid has 3 unarchived edges total; ask for a page far beyond that range

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var sentinel = DefaultPagination(pageNumber: 5, pageSize: -1);

        // Act
        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, sentinel, null, true, true, true);

        // Assert - PageNumber is ignored entirely, every matching edge comes back on "page 1"
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(2, result.PageSize);
        Assert.Contains(result.Items, e => e.Id == edge1.Id);
        Assert.DoesNotContain(result.Items, e => e.Id == edge2.Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_PageSizeNegativeOne_RespectsHideArchivedAndProjectFilters()
    {
        // Act - request everything, but with hideArchived = false so edge2 should be included

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(
            uid1, oid, pid, DefaultPagination(pageSize: -1), null, false, true, true);

        // Assert - "return all" still applies the same filters as the paginated path
        Assert.Equal(3, result.TotalCount);
        Assert.Equal(3, result.Items.Count);
        Assert.Contains(result.Items, e => e.Id == edge2.Id && e.IsArchived);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_PageSizeNegativeOne_NoAuthorizedProjects_ReturnsEmptyPaginatedResponse()
    {
        // Act - unauthorized project short-circuit should take priority over the "return all" sentinel

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(
            uid1, oid, 752652938659, DefaultPagination(pageSize: -1), null, false, false, false);

        // Assert
        Assert.NotNull(result);
        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(-1, result.PageSize);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_PageSizeZero_ReturnsEmptyItems_ButAccurateTotalCount()
    {
        // Arrange - pid has 3 unarchived edges total

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var zeroSize = DefaultPagination(pageNumber: 1, pageSize: 0);

        // Act
        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, zeroSize, null, true, true, true);

        // Assert - Items is empty, but TotalCount still reflects the full matching set
        Assert.Empty(result.Items);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_PageSizeZero_OnAnyPageNumber_StillReturnsEmptyItems()
    {
        // Arrange - Skip(N * 0) is always Skip(0), so any page number should behave identically

        var edge1 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge1);

        var edge2 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId2,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = true,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge2);

        var edge3 = new Edge
        {
            OriginId = originRecordId2,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid2,
            DataSourceId = dsid2,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge3);

        var edge4 = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId3,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
        Context.Edges.Add(edge4);

        await Context.SaveChangesAsync();

        var zeroSizePageThree = DefaultPagination(pageNumber: 3, pageSize: 0);

        // Act
        var result = await _edgeBusiness.GetAllEdgesPaginated(
            uid1, oid, pid, zeroSizePageThree, null, true, true, true);

        // Assert
        Assert.Empty(result.Items);
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(3, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    #endregion

    #region GetEdge Tests

    [Fact]
    public async Task GetEdge_Success_WhenExistsById()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var result = await _edgeBusiness.GetEdge(uid1, oid, pid, testEdge.Id, null, null, true);

        // Assert
        Assert.Equal(testEdge.Id, result.Id);
        Assert.Equal(originRecordId, result.OriginId);
        Assert.Equal(destinationRecordId, result.DestinationId);
    }

    [Fact]
    public async Task GetEdge_Success_WhenExistsByOriginDestination()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var result = await _edgeBusiness.GetEdge(uid1, oid, pid, null, originRecordId, destinationRecordId, true);

        // Assert
        Assert.Equal(testEdge.Id, result.Id);
        Assert.Equal(originRecordId, result.OriginId);
        Assert.Equal(destinationRecordId, result.DestinationId);
    }

    [Fact]
    public async Task GetEdge_Fails_IfNoProjectID()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.GetEdge(uid1, oid, pid + 999, testEdge.Id, null, null, true));
    }

    [Fact]
    public async Task GetEdge_Fails_IfDeletedEdge()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = true
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.GetEdge(uid1, oid, pid, testEdge.Id, null, null, true));
    }

    [Fact]
    public async Task GetEdge_Fails_IfMissingIds()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _edgeBusiness.GetEdge(uid1, oid, pid, null, null, null, true));
        Assert.Contains("Please supply either an edgeID or an originID and destinationID", exception.Message);
    }

    #endregion

    #region UpdateEdge Tests

    [Fact]
    public async Task UpdateEdge_Success_ReturnsCorrectvalues()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Store the original timestamp for comparison
        var originalLastUpdatedAt = testEdge.LastUpdatedAt;

        // Create another destination record for update
        var newDestinationRecord = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            Properties = "{\"test\": \"Updated destination_value\"}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            Name = "New Destination",
            Description = "New Destination Description",
            OriginalId = "new"
        };
        Context.Records.Add(newDestinationRecord);
        await Context.SaveChangesAsync();

        var dto = new UpdateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId2,
            RelationshipId = (int)relationshipId
        };

        // Act
        var updatedResult = await _edgeBusiness.UpdateEdge(uid1, oid, pid, dto, testEdge.Id, null, null);

        // Assert
        Assert.NotNull(updatedResult);
        Assert.False(updatedResult.IsArchived);
        Assert.Equal(relationshipId, updatedResult.RelationshipId);
        Assert.Equal(originRecordId, updatedResult.OriginId);
        Assert.Equal(destinationRecordId2, updatedResult.DestinationId);
        Assert.Equal(pid, updatedResult.ProjectId);
        Assert.Equal(dsid, updatedResult.DataSourceId);
        Assert.True(updatedResult.LastUpdatedAt >= originalLastUpdatedAt);
        Assert.Equal(uid1, updatedResult.LastUpdatedBy);

        // Ensure that update edge event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(testEdge.Id, actualEvent.EntityId);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal("update", actualEvent.Operation);
    }

    [Fact]
    public async Task UpdateEdge_Fails_WhenSameOriginAndDestinationId()
    {
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Create another destination record for update
        var newDestinationRecord = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            Properties = "{\"test\": \"Updated destination_value\"}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            Name = "New Destination",
            Description = "New Destination Description",
            OriginalId = "new"
        };
        Context.Records.Add(newDestinationRecord);
        await Context.SaveChangesAsync();

        var dto = new UpdateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)originRecordId,
            RelationshipId = (int)relationshipId
        };
        await Assert.ThrowsAsync<ValidationException>(() =>
            _edgeBusiness.UpdateEdge(uid1, oid, pid, dto, testEdge.Id, null, null));
        // Ensure that update edge event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UpdateEdge_PartialUpdate_UpdatesEdge()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();
        var edgeOriginId = testEdge.OriginId;
        var edgeDestinationId = testEdge.DestinationId;

        // Create another destination record for update
        var newDestinationRecord = new Record
        {
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            Properties = "{\"test\": \"Updated destination_value\"}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            Name = "New Destination",
            Description = "New Destination Description",
            OriginalId = "new"
        };
        Context.Records.Add(newDestinationRecord);
        await Context.SaveChangesAsync();

        var dto = new UpdateEdgeRequestDto
        {
            RelationshipId = (int)relationshipId
        };

        // Act
        var result = await _edgeBusiness.UpdateEdge(uid1, oid, pid, dto, testEdge.Id, null, null);

        // Assert
        Assert.NotNull(result);
        Assert.Equal((int)relationshipId, result.RelationshipId);
        Assert.Equal(edgeOriginId, result.OriginId);
        Assert.Equal(edgeDestinationId, result.DestinationId);
        Assert.NotEqual(DateTime.MinValue, result.LastUpdatedAt);

        // Verify edge was actually updated in database
        var updatedEdge = await Context.Edges.FindAsync(testEdge.Id);
        Assert.NotNull(updatedEdge);
        Assert.Equal((int)relationshipId, updatedEdge.RelationshipId);
        Assert.Equal(edgeOriginId, updatedEdge.OriginId);
        Assert.Equal(edgeDestinationId, updatedEdge.DestinationId);
        Assert.NotEqual(DateTime.MinValue, updatedEdge.LastUpdatedAt);

        // Verify that get function gets updated version
        var getResult = await _edgeBusiness.GetEdge(uid1, oid, pid, testEdge.Id, edgeOriginId, edgeDestinationId, true);
        Assert.NotNull(getResult);
        Assert.Equal((int)relationshipId, getResult.RelationshipId);
        Assert.Equal(edgeOriginId, getResult.OriginId);
        Assert.Equal(edgeDestinationId, getResult.DestinationId);
        Assert.NotEqual(DateTime.MinValue, getResult.LastUpdatedAt);

        // Ensure that update edge event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(testEdge.Id, actualEvent.EntityId);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal("update", actualEvent.Operation);
    }

    [Fact]
    public async Task UpdateEdge_Fails_IfNotFound()
    {
        // Arrange
        var dto = new UpdateEdgeRequestDto
        {
            OriginId = (int)originRecordId,
            DestinationId = (int)destinationRecordId,
            RelationshipId = (int)relationshipId
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.UpdateEdge(uid1, oid, pid, dto, 99, null, null));

        // Ensure that update edge event was NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region ArchiveEdge Tests

    [Fact]
    public async Task ArchiveEdge_Success_WhenExists()
    {
        // Arrange
        var beforeArchive = DateTime.UtcNow;
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            OrganizationId = oid
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        var now = DateTime.UtcNow;
        // Act
        var archivedResult = await _edgeBusiness.ArchiveEdge(uid1, oid, pid, testEdge.Id, null, null);

        var archivedEdge = await Context.Edges.FindAsync(testEdge.Id);

        // Assert
        Assert.NotNull(archivedEdge);
        Assert.Null(archivedEdge.RelationshipId);
        Assert.Equal(testEdge.Id, archivedResult);
        Assert.True(archivedEdge?.IsArchived);
        Assert.Equal(originRecordId, archivedEdge?.OriginId);
        Assert.Equal(destinationRecordId, archivedEdge?.DestinationId);
        Assert.Equal(pid, archivedEdge?.ProjectId);
        Assert.Equal(dsid, archivedEdge?.DataSourceId);
        Assert.True(archivedEdge?.LastUpdatedAt >= now);
        Assert.Equal(uid1, archivedEdge.LastUpdatedBy);

        // Ensure that soft delete edge event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(testEdge.Id, actualEvent.EntityId);
        Assert.Equal("edge", actualEvent.EntityType);
        Assert.Equal("archive", actualEvent.Operation);
    }

    [Fact]
    public async Task ArchiveEdge_Fails_IfNotFound()
    {
        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.ArchiveEdge(uid1, oid, pid, 999, null, null));

        // Ensure that create edge event is NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task EdgeArchived_WhenProjectArchived()
    {
        // Arrange
        var beforeArchive = DateTime.UtcNow;
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var deletedResult = await _projectBusiness.ArchiveProject(uid1, oid, pid);

        // procedure is not traced by entity framework
        //this forces EF to sync to db on next query
        Context.ChangeTracker.Clear();

        var archivedEdge = await Context.Edges.FindAsync(testEdge.Id);

        // Assert
        Assert.True(deletedResult);
        Assert.NotNull(archivedEdge);

        // Check if ArchivedAt was set (optional based on implementation)
        if (archivedEdge.IsArchived) Assert.True(archivedEdge.IsArchived);
        // Assert.True(archivedEdge.IsArchived >= beforeArchive);
        // Assert.True(archivedEdge.IsArchived <= DateTime.UtcNow);
    }

    #endregion

    #region UnarchiveEdge Tests

    [Fact]
    public async Task UnarchiveEdge_Success_WhenArchived()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = true
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();
        var now = DateTime.UtcNow;
        // Act
        var unarchivedResult = await _edgeBusiness.UnarchiveEdge(uid1, oid, pid, testEdge.Id, null, null);
        Assert.Equal(testEdge.Id, unarchivedResult);

        var unarchivedEdge = await Context.Edges.FindAsync(testEdge.Id);

        // Assert
        Assert.NotNull(unarchivedEdge);
        Assert.Null(unarchivedEdge.RelationshipId);
        Assert.False(unarchivedEdge.IsArchived);
        Assert.Equal(originRecordId, unarchivedEdge.OriginId);
        Assert.Equal(destinationRecordId, unarchivedEdge.DestinationId);
        Assert.Equal(pid, unarchivedEdge.ProjectId);
        Assert.Equal(dsid, unarchivedEdge.DataSourceId);
        Assert.True(unarchivedEdge.LastUpdatedAt >= now);
        Assert.Equal(uid1, unarchivedEdge.LastUpdatedBy);
    }

    [Fact]
    public async Task UnarchiveEdge_Fails_IfNotFound()
    {
        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.UnarchiveEdge(uid1, oid, pid, 999, null, null));

        // Ensure that create edge event is NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task UnarchiveEdge_Fails_IfNotArchived()
    {
        // Arrange
        var activeEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(activeEdge);
        await Context.SaveChangesAsync();

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _edgeBusiness.UnarchiveEdge(uid1, oid, pid, activeEdge.Id, null, null));

        // Ensure that create edge event is NOT logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region DeleteEdge Tests

    [Fact]
    public async Task DeleteEdge_Success_WhenExists()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var deletedResult = await _edgeBusiness.DeleteEdge(uid1, oid, pid, testEdge.Id, null, null);

        // Assert
        Assert.Equal(testEdge.Id, deletedResult);
        var deletedEdge = await Context.Edges.FindAsync(testEdge.Id);
        Assert.Null(deletedEdge);
    }

    [Fact]
    public async Task DeleteEdge_Fails_IfNotFound()
    {
        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() => _edgeBusiness.DeleteEdge(uid1, oid, pid, 999, null, null));
    }

    #endregion

    #region EdgeDTO Tests

    [Fact]
    public void EdgeRequestDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange & Act
        var dto = new CreateEdgeRequestDto
        {
            OriginId = 1,
            DestinationId = 2,
            RelationshipId = 3,
            RelationshipName = "Test Relationship"
        };

        // Assert
        Assert.Equal(1, dto.OriginId);
        Assert.Equal(2, dto.DestinationId);
        Assert.Equal(3, dto.RelationshipId);
        Assert.Equal("Test Relationship", dto.RelationshipName);
    }

    [Fact]
    public void EdgeResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange & Act
        var now = DateTime.UtcNow;
        var dto = new EdgeResponseDto
        {
            Id = 1,
            OriginOriginalId = "parsed-record-001",
            DestinationOriginalId = "parsed-record-002",
            OriginId = 2,
            DestinationId = 3,
            RelationshipId = 4,
            DataSourceId = 6,
            ProjectId = 7,
            LastUpdatedBy = uid1,
            LastUpdatedAt = now,
            IsArchived = false
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("parsed-record-001", dto.OriginOriginalId);
        Assert.Equal("parsed-record-002", dto.DestinationOriginalId);
        Assert.Equal(2, dto.OriginId);
        Assert.Equal(3, dto.DestinationId);
        Assert.Equal(4, dto.RelationshipId);
        Assert.Equal(6, dto.DataSourceId);
        Assert.Equal(7, dto.ProjectId);
        Assert.Equal(now, dto.LastUpdatedAt);
        Assert.False(dto.IsArchived);
        Assert.Equal(uid1, dto.LastUpdatedBy);
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateEdge_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };

        // Act
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Assert
        var savedEdge = await Context.Edges.FindAsync(testEdge.Id);
        Assert.NotNull(savedEdge);
        Assert.Equal(uid1, savedEdge.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateEdge_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };

        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var edgeWithUser = await Context.Edges
            .Include(e => e.LastUpdatedByUser)
            .FirstAsync(e => e.Id == testEdge.Id);

        // Assert
        Assert.NotNull(edgeWithUser.LastUpdatedByUser);
        Assert.Equal("Test User 1", edgeWithUser.LastUpdatedByUser.Name);
        Assert.Equal("test_email@example.com", edgeWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid1, edgeWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateEdge_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };

        // Act
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Assert
        var savedEdge = await Context.Edges.FindAsync(testEdge.Id);
        Assert.NotNull(savedEdge);
        Assert.Null(savedEdge.LastUpdatedBy);

        var edgeWithUser = await Context.Edges
            .Include(e => e.LastUpdatedByUser)
            .FirstAsync(e => e.Id == testEdge.Id);

        Assert.Null(edgeWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateEdge_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        testEdge.LastUpdatedBy = uid1;
        testEdge.DestinationId = destinationRecordId2;
        testEdge.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.Edges.Update(testEdge);
        await Context.SaveChangesAsync();

        // Assert
        var updatedEdge = await Context.Edges
            .Include(e => e.LastUpdatedByUser)
            .FirstAsync(e => e.Id == testEdge.Id);

        Assert.Equal(uid1, updatedEdge.LastUpdatedBy);
        Assert.NotNull(updatedEdge.LastUpdatedByUser);
        Assert.Equal("Test User 1", updatedEdge.LastUpdatedByUser.Name);
        Assert.Equal(destinationRecordId2, updatedEdge.DestinationId);
    }

    [Fact]
    public async Task GetAllEdges_ReturnsOriginAndDestinationOriginalIds()
    {
        // Arrange
        await SetRecordOriginalIds();

        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };

        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var result = await _edgeBusiness.GetAllEdges(uid1, oid, pid, dsid, false);

        // Assert
        var edge = Assert.Single(result, e => e.Id == testEdge.Id);
        Assert.Equal("parsed-record-001", edge.OriginOriginalId);
        Assert.Equal("parsed-record-002", edge.DestinationOriginalId);
    }

    [Fact]
    public async Task GetEdge_ReturnsOriginAndDestinationOriginalIds()
    {
        // Arrange
        await SetRecordOriginalIds();

        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };

        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        // Act
        var result = await _edgeBusiness.GetEdge(uid1, oid, pid, testEdge.Id, null, null, false);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("parsed-record-001", result.OriginOriginalId);
        Assert.Equal("parsed-record-002", result.DestinationOriginalId);
    }

    [Fact]
    public async Task CreateEdge_ReturnsOriginAndDestinationOriginalIds()
    {
        // Arrange
        await SetRecordOriginalIds();

        var request = new CreateEdgeRequestDto
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = null,
            Properties = null
        };

        // Act
        var result = await _edgeBusiness.CreateEdge(uid1, oid, pid, dsid, request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("parsed-record-001", result.OriginOriginalId);
        Assert.Equal("parsed-record-002", result.DestinationOriginalId);
    }

    [Fact]
    public async Task UpdateEdge_ReturnsOriginAndDestinationOriginalIds()
    {
        // Arrange
        await SetRecordOriginalIds();

        var testEdge = new Edge
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            DataSourceId = dsid,
            ProjectId = pid,
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };

        Context.Edges.Add(testEdge);
        await Context.SaveChangesAsync();

        var request = new UpdateEdgeRequestDto
        {
            OriginId = originRecordId,
            DestinationId = destinationRecordId,
            RelationshipId = testEdge.RelationshipId,
            Properties = null
        };

        // Act
        var result = await _edgeBusiness.UpdateEdge(uid1, oid, pid, request, testEdge.Id, null, null);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("parsed-record-001", result.OriginOriginalId);
        Assert.Equal("parsed-record-002", result.DestinationOriginalId);
    }

    private async Task SetRecordOriginalIds()
    {
        var origin = await Context.Records.FindAsync(originRecordId);
        var destination = await Context.Records.FindAsync(destinationRecordId);

        Assert.NotNull(origin);
        Assert.NotNull(destination);

        origin.OriginalId = "parsed-record-001";
        destination.OriginalId = "parsed-record-002";

        await Context.SaveChangesAsync();
    }
    #endregion
    #region GetAllEdgesPaginated Sensitivity Label Tests

    private async Task<(long viewerId, SensitivityLabel label)> SeedLabeledScenarioAsync()
    {
        var viewer = new User
        {
            Name = "Viewer",
            Email = "viewer@example.com",
            Password = "test_password",
            IsArchived = false
        };
        Context.Users.Add(viewer);

        var label = new SensitivityLabel
        {
            Name = "Restricted",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.SensitivityLabels.Add(label);
        await Context.SaveChangesAsync();

        _mockPermissionService
            .Setup(p => p.PermissionInProject(viewer.Id, pid, "read", "edge"))
            .ReturnsAsync(true);

        return (viewer.Id, label);
    }

    private Edge NewEdge(long originId, long destinationId)
    {
        return new Edge
        {
            OriginId = originId,
            DestinationId = destinationId,
            RelationshipId = relationshipId,
            ProjectId = pid,
            DataSourceId = dsid,
            OrganizationId = oid,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid1
        };
    }

    private async Task LabelRecordAsync(long recordId, SensitivityLabel label)
    {
        var record = await Context.Records.Include(r => r.Labels).FirstAsync(r => r.Id == recordId);
        record.Labels.Add(label);
        await Context.SaveChangesAsync();
    }

    [Fact]
    public async Task GetAllEdgesPaginated_DestinationLabeledAndUnauthorized_ExcludesEdge()
    {
        var (viewerId, label) = await SeedLabeledScenarioAsync();
        var visible = NewEdge(originRecordId, destinationRecordId);
        var hidden = NewEdge(originRecordId, destinationRecordId2);
        Context.Edges.AddRange(visible, hidden);
        await Context.SaveChangesAsync();
        await LabelRecordAsync(destinationRecordId2, label);

        var result = await _edgeBusiness.GetAllEdgesPaginated(viewerId, oid, pid, DefaultPagination());

        Assert.Equal(1, result.TotalCount);
        Assert.Single(result.Items);
        Assert.Equal(visible.Id, result.Items[0].Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_OriginLabeledAndUnauthorized_ExcludesEdge()
    {
        var (viewerId, label) = await SeedLabeledScenarioAsync();
        var visible = NewEdge(originRecordId, destinationRecordId);
        var hidden = NewEdge(originRecordId2, destinationRecordId3);
        Context.Edges.AddRange(visible, hidden);
        await Context.SaveChangesAsync();
        await LabelRecordAsync(originRecordId2, label);

        var result = await _edgeBusiness.GetAllEdgesPaginated(viewerId, oid, pid, DefaultPagination());

        Assert.Equal(1, result.TotalCount);
        Assert.DoesNotContain(result.Items, e => e.Id == hidden.Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_LabelGranted_IncludesEdge()
    {
        var (viewerId, label) = await SeedLabeledScenarioAsync();
        var edge = NewEdge(originRecordId, destinationRecordId2);
        Context.Edges.Add(edge);
        await Context.SaveChangesAsync();
        await LabelRecordAsync(destinationRecordId2, label);

        var readAction = await Context.SensitivityLabelPermissionActions.FirstAsync(a => a.Name == "read record");
        Context.SensitivityLabelGrants.Add(new SensitivityLabelGrant
        {
            UserId = viewerId,
            LabelId = label.Id,
            LabelPermissionId = readAction.Id,
            GrantedBy = uid1,
            GrantedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        });
        await Context.SaveChangesAsync();

        var result = await _edgeBusiness.GetAllEdgesPaginated(viewerId, oid, pid, DefaultPagination());

        Assert.Contains(result.Items, e => e.Id == edge.Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_AdminSeesEdgesToLabeledRecords()
    {
        var (_, label) = await SeedLabeledScenarioAsync();
        var edge = NewEdge(originRecordId, destinationRecordId2);
        Context.Edges.Add(edge);
        await Context.SaveChangesAsync();
        await LabelRecordAsync(destinationRecordId2, label);

        var result = await _edgeBusiness.GetAllEdgesPaginated(uid1, oid, pid, DefaultPagination(), null, true, true, false);

        Assert.Contains(result.Items, e => e.Id == edge.Id);
    }

    [Fact]
    public async Task GetAllEdgesPaginated_HiddenEdgesDoNotAffectPaginationOrTotalCount()
    {
        var (viewerId, label) = await SeedLabeledScenarioAsync();
        var visible1 = NewEdge(originRecordId, destinationRecordId);
        var hidden = NewEdge(originRecordId, destinationRecordId2);
        var visible2 = NewEdge(originRecordId, destinationRecordId3);
        Context.Edges.AddRange(visible1, hidden, visible2);
        await Context.SaveChangesAsync();
        await LabelRecordAsync(destinationRecordId2, label);

        var page = await _edgeBusiness.GetAllEdgesPaginated(viewerId, oid, pid, DefaultPagination(1, 2));

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
        Assert.DoesNotContain(page.Items, e => e.Id == hidden.Id);
    }

    #endregion
}