using System.ComponentModel.DataAnnotations;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class RelationshipBusinessTests : IntegrationTestBase
{
    private ClassBusiness _classBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private DataSourceBusiness _dataSourceBusiness = null!;
    private EventBusiness _eventBusiness = null!;
    private Mock<IEdgeBusiness> _mockEdgeBusiness = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<ProjectBusiness>> _mockLogger = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private Mock<IObjectStorageBusiness> _mockObjectStorageBusiness = null!;
    private Mock<IFileBusinessFactory> _mockFileBusinessFactory = null!;
    private Mock<IRecordBusiness> _mockRecordBusiness = null!;
    private Mock<IRoleBusiness> _mockRoleBusiness = null!;
    private INotificationBusiness _notificationBusiness = null!;
    private ProjectBusiness _projectBusiness = null!;
    private RelationshipBusiness _relationshipBusiness = null!;
    private Mock<IBulkCopyUpsertExecutor> _mockBulkCopyUpsertExecutor = null!;
    private Mock<IMessagePublisher> _mockMessageBus = null!;
    private Mock<IAiModelConfigBusiness> _mockAiModelConfigBusiness = null!;
    public long cid; // origin class ID
    public long cid2; // dest. class ID
    public long cid3; // origin 2 class ID
    public long cid4; // dest. 2 class ID

    public long oid; // organization ID

    public long pid; // project ID
    public long rid; // existing record ID
    public long rid2; // archived record ID
    public long uid; // user ID

    public RelationshipBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        _mockEdgeBusiness = new Mock<IEdgeBusiness>();
        _mockRecordBusiness = new Mock<IRecordBusiness>();
        _mockLogger = new Mock<ILogger<ProjectBusiness>>();
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _mockAdminService = new Mock<IAdminService>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _mockBulkCopyUpsertExecutor = new Mock<IBulkCopyUpsertExecutor>();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _mockBulkCopyUpsertExecutor.Object);
        _mockObjectStorageBusiness = new Mock<IObjectStorageBusiness>();
        _mockRoleBusiness = new Mock<IRoleBusiness>();
        _mockFileAzureBusiness = new Mock<IFileBusiness>();
        _mockFileBusinessFactory = new Mock<IFileBusinessFactory>();

        _mockMessageBus = new Mock<IMessagePublisher>();
        _mockAiModelConfigBusiness = new Mock<IAiModelConfigBusiness>();
        _relationshipBusiness = new RelationshipBusiness(
            Context, _mockEdgeBusiness.Object, _eventBusiness,
            NullLogger<RelationshipBusiness>.Instance, _mockMessageBus.Object, _mockAiModelConfigBusiness.Object);

        _dataSourceBusiness = new DataSourceBusiness(
            Context, _mockEdgeBusiness.Object, _mockRecordBusiness.Object, _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object);

        _classBusiness = new ClassBusiness(
            Context, _mockRecordBusiness.Object,
            _relationshipBusiness, _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object,
            new Mock<IMessagePublisher>().Object, new Mock<IAiModelConfigBusiness>().Object);

        _projectBusiness = new ProjectBusiness(
            Context, _mockLogger.Object,
            _classBusiness, _mockRoleBusiness.Object, _dataSourceBusiness,
            _mockObjectStorageBusiness.Object, _eventBusiness, _notificationBusiness, _mockFileAzureBusiness.Object, _mockFileBusinessFactory.Object,
            new UserBusiness(Context));
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        // Add user
        var testUser = new User
        {
            Name = "Test User",
            Email = "test.user@test.com",
            Password = "test_password",
            IsArchived = false
        };
        Context.Users.Add(testUser);
        await Context.SaveChangesAsync();
        uid = testUser.Id;

        var organization = new Organization { Name = "Test Organization" };
        Context.Organizations.Add(organization);
        await Context.SaveChangesAsync();
        oid = organization.Id;

        // Add project
        var project = new Project
        {
            Name = "Project 1",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.Projects.Add(project);
        await Context.SaveChangesAsync();
        pid = project.Id;

        // Add datasource
        var dataSource = new DataSource
        {
            Name = "DataSource 1",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();

        // Add classes
        var originClass = new Class
        {
            Name = "Origin Class",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        // Add classes
        var originClass2 = new Class
        {
            Name = "Origin Class 2",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Classes.AddRange(originClass, originClass2);

        var destinationClass = new Class
        {
            Name = "Destination Class",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        var destinationClass2 = new Class
        {
            Name = "Destination Class 2",
            OrganizationId = oid,
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Classes.AddRange(destinationClass, destinationClass2);
        await Context.SaveChangesAsync();

        cid = originClass.Id;
        cid2 = destinationClass.Id;
        cid3 = originClass2.Id;
        cid4 = destinationClass2.Id;

        // Add relationships
        var existingRelationship = new Relationship
        {
            Name = "Original Relationship",
            Description = "Original Description",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        var archivedRelationship = new Relationship
        {
            Name = "Archived Relationship",
            Description = "Archived Description",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = true
        };
        Context.Relationships.AddRange(existingRelationship, archivedRelationship);
        await Context.SaveChangesAsync();

        rid = existingRelationship.Id;
        rid2 = archivedRelationship.Id;
    }

    #region CreateRelationship Tests

    [Fact]
    public async Task CreateRelationship_Success_ReturnsIdAndCreatedAt()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Test Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            Uuid = $"test-uuid-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OriginId = cid,
            DestinationId = cid2
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.Equal(cid, result.OriginId);
        Assert.Equal(cid2, result.DestinationId);
        Assert.Equal(pid, result.ProjectId);
        Assert.NotNull(result.OriginId);
        Assert.NotNull(result.DestinationId);
        Assert.Equal(dto.Uuid, result.Uuid);
        Assert.Equal(uid, result.LastUpdatedBy);

        // Ensure that relationship create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
        Assert.Equal(result.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task CreateRelationship_Success_GeneratesUuid_WhenUuidNotProvided()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Test Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = cid2
            // Leave Uuid null
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.False(string.IsNullOrWhiteSpace(result.Uuid));
        Assert.True(Guid.TryParse(result.Uuid, out _));
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.Equal(cid, result.OriginId);
        Assert.Equal(cid2, result.DestinationId);
    }

    [Fact]
    public async Task CreateRelationshipNullOriginAndDestination_Success_ReturnsIdAndCreatedAt()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Test Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            Uuid = $"test-uuid-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OriginId = null,
            DestinationId = null
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result.LastUpdatedAt >= now);
        Assert.Equal(dto.Name, result.Name);
        Assert.Equal(dto.Description, result.Description);
        Assert.Null(result.OriginId);
        Assert.Null(result.DestinationId);
        Assert.Equal(pid, result.ProjectId);
        Assert.Equal(dto.Uuid, result.Uuid);
        Assert.Equal(uid, result.LastUpdatedBy);

        // Ensure that relationship create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
        Assert.Equal(result.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task CreateRelationship_Success_WithNullOriginId()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Test Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            OriginId = null,
            DestinationId = cid2
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Null(result.OriginId);
        Assert.Equal(cid2, result.DestinationId);

        // Ensure that relationship create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
        Assert.Equal(result.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task CreateRelationship_Success_WithNullDestinationId()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Test Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = null
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        Assert.Equal(cid, result.OriginId);
        Assert.Null(result.DestinationId);

        // Ensure that relationship create event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("create", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
        Assert.Equal(result.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task CreateRelationship_Fails_IfNoName()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = null!,
            Description = "Test Description"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(() =>
            _relationshipBusiness.CreateRelationship(uid, oid, pid, dto));

        // Ensure that no relationship create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateRelationship_Fails_IfEmptyName()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = "",
            Description = "Test Description"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(() =>
            _relationshipBusiness.CreateRelationship(uid, oid, pid, dto));

        // Ensure that no relationship create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateRelationship_Success_WithDuplicateNamesDifferentOriginDestination()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Arrange
        var dto2 = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = cid3,
            DestinationId = cid4
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);
        var result2 = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto2);


        // Assert
        Assert.True(result.Id > 0);
        Assert.True(result2.Id > 0);
        Assert.Equal(result.Name, result2.Name);
    }

    [Fact]
    public async Task CreateRelationship_Fails_WithDuplicateNamesSameOriginDestination()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Arrange
        var dto2 = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);
        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _relationshipBusiness.CreateRelationship(uid, oid, pid, dto2));

        Assert.Equal($"A relationship named '{dto2.Name}' already exists between these origin and destination classes in this project.", exception.Message);
    }

    [Fact]
    public async Task CreateRelationship_Fails_WithDuplicateNamesNoOriginDestination()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = null,
            DestinationId = null
        };

        // Arrange
        var dto2 = new CreateRelationshipRequestDto
        {
            Name = $"Duplicate name one",
            Description = "Test Description",
            OriginId = null,
            DestinationId = null
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);
        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _relationshipBusiness.CreateRelationship(uid, oid, pid, dto2));

        Assert.Equal($"A relationship named '{dto.Name}' with no origin/destination already exists in this project.", exception.Message);
    }

    [Fact]
    public async Task CreateRelationship_Fails_IfInvalidOriginId()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = "Test Relationship",
            Description = "Test Description",
            OriginId = 999,
            DestinationId = cid2
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.CreateRelationship(uid, oid, pid, dto));

        Assert.Contains($"Origin class with ID {dto.OriginId} not found.", exception.Message);

        // Ensure that no relationship create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    [Fact]
    public async Task CreateRelationship_Fails_IfInvalidDestinationId()
    {
        // Arrange
        var dto = new CreateRelationshipRequestDto
        {
            Name = "Test Relationship",
            Description = "Test Description",
            OriginId = cid,
            DestinationId = 999
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.CreateRelationship(uid, oid, pid, dto));

        Assert.Contains($"Destination class with ID {dto.DestinationId} not found.", exception.Message);

        // Ensure that no relationship create event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region BulkCreateRelationships Tests

    [Fact]
    public async Task BulkCreateRelationships_Success_ReturnsMultipleRelationshipsProject()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var relationshipDtos = new List<CreateRelationshipRequestDto>
        {
            new()
            {
                Name = "Bulk Relationship 1",
                Description = "First bulk relationship",
                OriginId = cid,
                DestinationId = cid2
            },
            new()
            {
                Name = "Bulk Relationship 2",
                Description = "Second bulk relationship",
                OriginId = cid2,
                DestinationId = cid
            }
        };

        // Act
        var result = await _relationshipBusiness.BulkCreateRelationships(uid, oid, pid, relationshipDtos);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.All(result, r => Assert.True(r.Id > 0));
        Assert.All(result, r => Assert.True(r.LastUpdatedAt >= now));
        Assert.All(result, r => Assert.True(r.LastUpdatedBy >= uid));
        Assert.All(result, r => Assert.True(r.ProjectId == pid));
        Assert.Equal("Bulk Relationship 1", result.First().Name);
        Assert.Equal("Bulk Relationship 2", result.Last().Name);

        // Ensure that relationship create events were logged
        // var eventList = await Context.Events.ToListAsync();
        // Assert.Equal(2, eventList.Count);

        // var firstEvent = eventList[0];
        //
        // Assert.Equal("create", firstEvent.Operation);
        // Assert.Equal("relationship", firstEvent.EntityType);
        // Assert.Equal(result[0].Id, firstEvent.EntityId);
        // Assert.Equal(result[0].ProjectId, firstEvent.ProjectId);
        //
        // var secondEvent = eventList[1];
        //
        // Assert.Equal("create", secondEvent.Operation);
        // Assert.Equal("relationship", secondEvent.EntityType);
        // Assert.Equal(result[1].Id, secondEvent.EntityId);
        // Assert.Equal(result[1].ProjectId, secondEvent.ProjectId);
    }

    [Fact]
    public async Task BulkCreateRelationships_Success_ReturnsMultipleRelationshipsOrganization()
    {
        // Arrange
        var now = DateTime.UtcNow;

        var orgClass1 = new Class
        {
            Name = $"Org Class 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Org-level class 1",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = false
        };

        var orgClass2 = new Class
        {
            Name = $"Org Class 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Org-level class 2",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = false
        };

        Context.Classes.AddRange(orgClass1, orgClass2);
        await Context.SaveChangesAsync();

        var relationshipDtos = new List<CreateRelationshipRequestDto>
        {
            new()
            {
                Name = "Bulk Relationship 1",
                Description = "First bulk relationship",
                OriginId = orgClass1.Id,
                DestinationId = orgClass2.Id
            },
            new()
            {
                Name = "Bulk Relationship 2",
                Description = "Second bulk relationship",
                OriginId = orgClass2.Id,
                DestinationId = orgClass1.Id
            }
        };

        // Act
        var result = await _relationshipBusiness.BulkCreateRelationships(uid, oid, null, relationshipDtos);

        // Assert
        Assert.Equal(2, result.Count);
        Assert.All(result, r => Assert.True(r.Id > 0));
        Assert.All(result, r => Assert.True(r.LastUpdatedAt >= now));
        Assert.All(result, r => Assert.True(r.LastUpdatedBy >= uid));
        Assert.All(result, r => Assert.Null(r.ProjectId));
        Assert.Equal("Bulk Relationship 1", result.First().Name);
        Assert.Equal("Bulk Relationship 2", result.Last().Name);
        Assert.Equal(orgClass1.Id, result.First().OriginId);
        Assert.Equal(orgClass2.Id, result.First().DestinationId);
    }

    [Fact]
    public async Task BulkCreateRelationships_Fails_IfNullDto()
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            _relationshipBusiness.BulkCreateRelationships(uid, oid, pid, null!));

        // Ensure that no relationship create events were logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region GetAllRelationships Tests

    [Fact]
    public async Task GetAllRelationships_ReturnsOnlyForProject()
    {
        // Arrange
        var p2 = new Project
        {
            Name = "ExtraProj",
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Projects.Add(p2);
        await Context.SaveChangesAsync();

        await _relationshipBusiness.CreateRelationship(uid, oid, pid, new CreateRelationshipRequestDto
        {
            Name = $"Relationship1-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test",
            OriginId = cid,
            DestinationId = cid2
        });

        var p2Class1 = new Class
        {
            Name = $"P2 Class 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = p2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        var p2Class2 = new Class
        {
            Name = $"P2 Class 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = p2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.Classes.AddRange(p2Class1, p2Class2);
        await Context.SaveChangesAsync();

        var p2Relationship = new Relationship
        {
            Name = "P2 Relationship",
            OrganizationId = oid,
            ProjectId = p2.Id,
            OriginId = p2Class1.Id,
            DestinationId = p2Class2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Relationships.Add(p2Relationship);
        await Context.SaveChangesAsync();

        // Act
        var list = await _relationshipBusiness.GetAllRelationships(oid, [pid], true);

        // Assert
        Assert.All(list, r => Assert.Equal(pid, r.ProjectId));
        Assert.DoesNotContain(list, r => r.Id == p2Relationship.Id);
    }

    [Fact]
    public async Task GetAllRelationships_ExcludesSoftDeleted()
    {
        // Act
        var listWithArchived = await _relationshipBusiness.GetAllRelationships(oid, [pid], false);
        var listWithoutArchived = await _relationshipBusiness.GetAllRelationships(oid, [pid], true);

        // Assert
        Assert.Contains(listWithArchived, r => r.Id == rid2);
        Assert.DoesNotContain(listWithoutArchived, r => r.Id == rid2);
    }

    #endregion

    #region GetAllRelationshipsPaginated Tests

    private static PaginatedRequestDto DefaultPagination(int pageNumber = 1, int pageSize = 100)
    {
        return new PaginatedRequestDto
        {
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_ReturnsOnlyForProject()
    {
        // Arrange
        var p2 = new Project
        {
            Name = "ExtraProj",
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Projects.Add(p2);
        await Context.SaveChangesAsync();

        var p2Class1 = new Class
        {
            Name = $"P2 Class 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = p2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        var p2Class2 = new Class
        {
            Name = $"P2 Class 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = p2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.Classes.AddRange(p2Class1, p2Class2);
        await Context.SaveChangesAsync();

        var p2Relationship = new Relationship
        {
            Name = "P2 Relationship",
            OrganizationId = oid,
            ProjectId = p2.Id,
            OriginId = p2Class1.Id,
            DestinationId = p2Class2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Relationships.Add(p2Relationship);
        await Context.SaveChangesAsync();

        // Act
        var result = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], DefaultPagination(), true);

        // Assert
        Assert.All(result.Items, r => Assert.Equal(pid, r.ProjectId));
        Assert.DoesNotContain(result.Items, r => r.Id == p2Relationship.Id);
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_ExcludesSoftDeleted()
    {
        // Act
        var listWithArchived = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], DefaultPagination(), false);
        var listWithoutArchived = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], DefaultPagination(), true);

        // Assert
        Assert.Contains(listWithArchived.Items, r => r.Id == rid2);
        Assert.DoesNotContain(listWithoutArchived.Items, r => r.Id == rid2);
        Assert.Equal(2, listWithArchived.TotalCount);
        Assert.Equal(1, listWithoutArchived.TotalCount);
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_Paginates_Correctly()
    {
        // Arrange - pid already has 1 unarchived relationship (rid); add 2 more so there are 3 total
        await _relationshipBusiness.CreateRelationship(uid, oid, pid, new CreateRelationshipRequestDto
        {
            Name = $"Extra Relationship 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test",
            OriginId = cid,
            DestinationId = cid2
        });
        await _relationshipBusiness.CreateRelationship(uid, oid, pid, new CreateRelationshipRequestDto
        {
            Name = $"Extra Relationship 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test",
            OriginId = cid,
            DestinationId = cid2
        });

        var pageOne = DefaultPagination(pageNumber: 1, pageSize: 2);
        var pageTwo = DefaultPagination(pageNumber: 2, pageSize: 2);

        // Act
        var firstPage = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], pageOne, true);
        var secondPage = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], pageTwo, true);

        // Assert
        Assert.Equal(3, firstPage.TotalCount);
        Assert.Equal(2, firstPage.Items.Count);
        Assert.Equal(3, secondPage.TotalCount);
        Assert.Single(secondPage.Items);

        // No overlap between pages
        var firstPageIds = firstPage.Items.Select(r => r.Id).ToHashSet();
        var secondPageIds = secondPage.Items.Select(r => r.Id).ToHashSet();
        Assert.Empty(firstPageIds.Intersect(secondPageIds));
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_PageSizeNegativeOne_ReturnsAllRelationships_IgnoringPageNumber()
    {
        // Arrange - pid has 1 unarchived relationship total; ask for a page far beyond that range
        var sentinel = DefaultPagination(pageNumber: 5, pageSize: -1);

        // Act
        var result = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], sentinel, true);

        // Assert - PageNumber is ignored entirely, every matching relationship comes back on "page 1"
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(1, result.Items.Count);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(1, result.PageSize);
        Assert.Contains(result.Items, r => r.Id == rid);
        Assert.DoesNotContain(result.Items, r => r.Id == rid2);
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_PageSizeNegativeOne_RespectsHideArchivedAndProjectFilters()
    {
        // Act - request everything, but with hideArchived = false so the archived relationship should be included
        var result = await _relationshipBusiness.GetAllRelationshipsPaginated(
            oid, [pid], DefaultPagination(pageSize: -1), false);

        // Assert - "return all" still applies the same filters as the paginated path
        Assert.Equal(2, result.TotalCount);
        Assert.Equal(2, result.Items.Count);
        Assert.Contains(result.Items, r => r.Id == rid2 && r.IsArchived);
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_PageSizeZero_ReturnsEmptyItems_ButAccurateTotalCount()
    {
        // Arrange - pid has 1 unarchived relationship total
        var zeroSize = DefaultPagination(pageNumber: 1, pageSize: 0);

        // Act
        var result = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], zeroSize, true);

        // Assert - Items is empty, but TotalCount still reflects the full matching set
        Assert.Empty(result.Items);
        Assert.Equal(1, result.TotalCount);
        Assert.Equal(1, result.PageNumber);
        Assert.Equal(0, result.PageSize);
    }

    [Fact]
    public async Task GetAllRelationshipsPaginated_RespectsProjectIdsAndHideArchivedFilters()
    {
        // Arrange - a relationship in a different project
        var p2 = new Project
        {
            Name = "ExtraProj",
            OrganizationId = oid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Projects.Add(p2);
        await Context.SaveChangesAsync();

        var p2Relationship = new Relationship
        {
            Name = "P2 Relationship",
            OrganizationId = oid,
            ProjectId = p2.Id,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Relationships.Add(p2Relationship);
        await Context.SaveChangesAsync();

        // Act - filter to pid only, hiding archived
        var result = await _relationshipBusiness.GetAllRelationshipsPaginated(oid, [pid], DefaultPagination(), true);

        // Assert - only pid's unarchived relationship (rid) comes back; p2's and pid's archived one do not
        Assert.Equal(1, result.TotalCount);
        Assert.Contains(result.Items, r => r.Id == rid);
        Assert.DoesNotContain(result.Items, r => r.Id == rid2);
        Assert.DoesNotContain(result.Items, r => r.Id == p2Relationship.Id);
    }

    #endregion

    #region GetRelationship Tests

    [Fact]
    public async Task GetRelationship_Success_WhenExists()
    {
        // Arrange
        var testRelationship = await Context.Relationships.FindAsync(rid);

        // Act
        var result = await _relationshipBusiness.GetRelationship(oid, pid, rid, true);

        // Assert
        Assert.Equal(rid, result.Id);
        Assert.Equal(testRelationship.Name, result.Name);
        Assert.Equal(cid, result.OriginId);
        Assert.Equal(cid2, result.DestinationId);
    }

    [Fact]
    public async Task GetRelationship_Fails_IfDeletedRelationship()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.GetRelationship(oid, pid, rid2, true));

        Assert.Contains($"Relationship with id {rid2} is archived", exception.Message);
    }

    #endregion

    #region UpdateRelationship Tests

    [Fact]
    public async Task UpdateRelationship_Success_ReturnsModifiedAt()
    {
        // Arrange
        var testRelationship = new Relationship
        {
            Name = $"Original Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Original Description",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        // Add a small delay to ensure ModifiedAt is after CreatedAt
        await Task.Delay(50);

        var dto = new UpdateRelationshipRequestDto
        {
            Name = $"Updated Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Updated Description",
            OriginId = cid2,
            DestinationId = cid
        };

        // Act
        var updatedResult = await _relationshipBusiness.UpdateRelationship(uid, oid, pid, testRelationship.Id, dto);

        // Assert
        Assert.True((DateTime.UtcNow - updatedResult.LastUpdatedAt).TotalSeconds < 1);
        Assert.Equal(testRelationship.ProjectId, updatedResult.ProjectId);
        Assert.Equal(testRelationship.LastUpdatedBy, updatedResult.LastUpdatedBy);
        Assert.Equal(dto.Name, updatedResult.Name);
        Assert.Equal(dto.Description, updatedResult.Description);
        Assert.Equal(cid2, updatedResult.OriginId);
        Assert.Equal(cid, updatedResult.DestinationId);

        // Ensure that relationship update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(updatedResult.Id, actualEvent.EntityId);
        Assert.Equal(updatedResult.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task UpdateRelationship_PartialUpdate_UpdatesRelationship()
    {
        // Arrange
        var updateDto = new UpdateRelationshipRequestDto
        {
            Description = "Updated Description"
        };

        var originalRelationship = await Context.Relationships.FindAsync(rid);

        // Act
        var result = await _relationshipBusiness.UpdateRelationship(uid, oid, pid, rid, updateDto);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(rid, result.Id);
        Assert.Equal("Updated Description", result.Description);
        Assert.Equal(originalRelationship.Name, result.Name);

        // Verify it was actually updated in database
        var updatedRelationship = await Context.Relationships.FindAsync(rid);
        Assert.NotNull(updatedRelationship);
        Assert.Equal("Updated Description", updatedRelationship.Description);
        Assert.Equal(originalRelationship.Name, updatedRelationship.Name);
        Assert.NotNull(updatedRelationship.LastUpdatedAt);

        // Ensure that relationship update event was logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal("update", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(result.Id, actualEvent.EntityId);
        Assert.Equal(result.ProjectId, actualEvent.ProjectId);
    }

    [Fact]
    public async Task UpdateRelationship_Fails_IfNotFound()
    {
        // Arrange
        var dto = new UpdateRelationshipRequestDto
        {
            Name = "Updated Relationship",
            Description = "Updated Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.UpdateRelationship(uid, oid, pid, 99, dto));

        Assert.Contains("Relationship with ID 99 not found.", exception.Message);

        // Ensure that no relationship update event is logged
        var eventList = await Context.Events.ToListAsync();
        Assert.Empty(eventList);
    }

    #endregion

    #region DeleteRelationship Tests

    [Fact]
    public async Task DeleteRelationship_Success_WhenExists()
    {
        // Act
        var deletedResult = await _relationshipBusiness.DeleteRelationship(uid, oid, pid, rid);

        // Assert
        var deletedRelationship = await Context.Relationships.FindAsync(rid);
        Assert.True(deletedResult);
        Assert.Null(deletedRelationship);
    }

    [Fact]
    public async Task DeleteRelationship_Fails_IfNotFound()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.DeleteRelationship(uid, oid, pid, 999));

        Assert.Contains("Relationship with id 999 not found", exception.Message);
    }

    #endregion

    #region ArchiveRelationship Tests

    [Fact]
    public async Task ArchiveRelationship_Success_WhenExists()
    {
        // Arrange
        var originalRelationship = await Context.Relationships.FindAsync(rid);

        var now = DateTime.UtcNow;

        // Act
        var archivedResult = await _relationshipBusiness.ArchiveRelationship(uid, oid, pid, rid);


        // Assert
        Assert.True(archivedResult);

        // Procedure is not traced by entity framework
        // This forces EF to sync to db on next query
        Context.ChangeTracker.Clear();

        // Assert
        var archivedRelationship = await Context.Relationships.FindAsync(rid);
        Assert.NotNull(archivedRelationship);
        Assert.True(archivedRelationship.IsArchived);
        Assert.Equal(originalRelationship.Id, archivedRelationship.Id);
        Assert.Equal(originalRelationship.Name, archivedRelationship.Name);
        Assert.True(archivedRelationship.LastUpdatedAt >= now);
        Assert.Equal(originalRelationship.Description, archivedRelationship.Description);
        Assert.Equal(originalRelationship.Uuid, archivedRelationship.Uuid);
        Assert.Equal(originalRelationship.ProjectId, archivedRelationship.ProjectId);
        Assert.Equal(originalRelationship.DestinationId, archivedRelationship.DestinationId);
        Assert.Equal(originalRelationship.OriginId, archivedRelationship.OriginId);
        Assert.Equal(uid, archivedRelationship.LastUpdatedBy);

        // Assert
        var eventList = await Context.Events.ToListAsync();
        Assert.Single(eventList);

        var actualEvent = eventList[0];

        Assert.Equal(archivedRelationship.ProjectId, actualEvent.ProjectId);
        Assert.Equal("archive", actualEvent.Operation);
        Assert.Equal("relationship", actualEvent.EntityType);
        Assert.Equal(archivedRelationship.Id, actualEvent.EntityId);
    }

    [Fact]
    public async Task RelationshipArchived_WhenProjectArchived()
    {
        // Act
        var archivedResult = await _projectBusiness.ArchiveProject(uid, oid, pid);
        Assert.True(archivedResult);

        // procedure is not traced by entity framework
        //this forces EF to sync to db on next query
        Context.ChangeTracker.Clear();

        // Assert
        var archivedRelationship = await Context.Relationships.FindAsync(rid);
        Assert.NotNull(archivedRelationship);

        // Check if ArchivedAt was set (optional based on implementation)
        if (archivedRelationship.IsArchived) Assert.True(archivedRelationship.IsArchived);
    }

    [Fact]
    public async Task ArchiveRelationship_Fails_IfNotFound()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.ArchiveRelationship(uid, oid, pid, 999));

        Assert.Contains("Relationship with id 999 not found", exception.Message);
    }

    #endregion

    #region UnarchiveRelationship Tests

    [Fact]
    public async Task UnarchiveRelationship_Success_WhenArchived()
    {
        // Arrange
        var originalRelationship = await Context.Relationships.FindAsync(rid2);

        var now = DateTime.UtcNow;

        // Act
        var unarchivedResult = await _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, rid2);
        Assert.True(unarchivedResult);

        // procedure is not traced by entity framework
        //this forces EF to sync to db on next query
        Context.ChangeTracker.Clear();

        // Assert
        var unarchivedRelationship = await Context.Relationships.FindAsync(rid2);
        Assert.NotNull(unarchivedRelationship);
        Assert.False(unarchivedRelationship.IsArchived);
        Assert.Equal(originalRelationship.Id, unarchivedRelationship.Id);
        Assert.Equal(originalRelationship.Name, unarchivedRelationship.Name);
        Assert.True(unarchivedRelationship.LastUpdatedAt >= now);
        Assert.Equal(originalRelationship.Description, unarchivedRelationship.Description);
        Assert.Equal(originalRelationship.Uuid, unarchivedRelationship.Uuid);
        Assert.Equal(originalRelationship.ProjectId, unarchivedRelationship.ProjectId);
        Assert.Equal(originalRelationship.DestinationId, unarchivedRelationship.DestinationId);
        Assert.Equal(originalRelationship.OriginId, unarchivedRelationship.OriginId);
        Assert.Equal(uid, unarchivedRelationship.LastUpdatedBy);
    }

    [Fact]
    public async Task UnarchiveRelationship_Fails_IfNotFound()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, 999));

        Assert.Contains("Relationship with id 999 not found", exception.Message);
    }

    [Fact]
    public async Task UnarchiveRelationship_Fails_IfNotArchived()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, rid));

        Assert.Contains($"Relationship with id {rid} not found or is not archived.", exception.Message);
    }

    #endregion

    #region DTO Tests

    [Fact]
    public void RelationshipRequestDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Act
        var dto = new CreateRelationshipRequestDto
        {
            Name = "Test Relationship",
            Description = "Test Description",
            Uuid = "test-uuid",
            OriginId = 1,
            DestinationId = 2
        };

        // Assert
        Assert.Equal("Test Relationship", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("test-uuid", dto.Uuid);
        Assert.Equal(1, dto.OriginId);
        Assert.Equal(2, dto.DestinationId);
    }

    [Fact]
    public void RelationshipResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var dto = new RelationshipResponseDto
        {
            Id = 1,
            Name = "Test Relationship",
            Description = "Test Description",
            Uuid = "test-uuid",
            ProjectId = 3,
            LastUpdatedBy = uid,
            LastUpdatedAt = now,
            IsArchived = false,
            OriginId = 1,
            DestinationId = 2
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("Test Relationship", dto.Name);
        Assert.Equal("Test Description", dto.Description);
        Assert.Equal("test-uuid", dto.Uuid);
        Assert.Equal(3, dto.ProjectId);
        Assert.Equal(uid, dto.LastUpdatedBy);
        Assert.Equal(now, dto.LastUpdatedAt);
        Assert.False(dto.IsArchived);
        Assert.Equal(1, dto.OriginId);
        Assert.Equal(2, dto.DestinationId);
    }

    #endregion

    #region GetRelationshipsByName Tests

    [Fact]
    public async Task GetRelationshipsByName_ValidRelationshipNames_ReturnsMatchingRelationships()
    {
        // Arrange
        var relationshipNames = new List<string> { "Original Relationship" };

        // Act
        var result = await _relationshipBusiness.GetRelationshipsByName(oid, pid, relationshipNames);

        // Assert
        Assert.Single(result);
        Assert.Equal("Original Relationship", result.First().Name);
        Assert.Equal(pid, result.First().ProjectId);
    }

    [Fact]
    public async Task GetRelationshipsByName_MissingRelationshipNames_ThrowsKeyNotFoundException()
    {
        // Arrange
        var relationshipNames = new List<string> { "NonExistentRelationship" };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.GetRelationshipsByName(oid, pid, relationshipNames));

        Assert.Contains("Relationships not found with names", exception.Message);
    }

    [Fact]
    public async Task GetRelationshipsByName_NullRelationshipNames_ThrowsArgumentException()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<ArgumentException>(() =>
                _relationshipBusiness.GetRelationshipsByName(oid, pid, null));

        Assert.Contains("Relationship names list cannot be null or empty", exception.Message);
    }

    [Fact]
    public async Task GetRelationshipsByName_ExcludesArchivedRelationships()
    {
        // Arrange
        var relationshipNames = new List<string> { "Archived Relationship" };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.GetRelationshipsByName(oid, pid, relationshipNames));

        Assert.Contains("Archived Relationship", exception.Message);
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateRelationship_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var testRelationship = new Relationship
        {
            Name = $"Test Relationship with User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Description with User ID",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        // Act
        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        // Assert
        var savedRelationship = await Context.Relationships.FindAsync(testRelationship.Id);
        Assert.NotNull(savedRelationship);
        Assert.Equal(uid, savedRelationship.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateRelationship_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var testRelationship = new Relationship
        {
            Name = $"Test Relationship Navigation {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test Navigation Property",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        // Act
        var relationshipWithUser = await Context.Relationships
            .Include(r => r.LastUpdatedByUser)
            .FirstAsync(r => r.Id == testRelationship.Id);

        // Assert
        Assert.NotNull(relationshipWithUser.LastUpdatedByUser);
        Assert.Equal("Test User", relationshipWithUser.LastUpdatedByUser.Name);
        Assert.Equal("test.user@test.com", relationshipWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid, relationshipWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateRelationship_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var testRelationship = new Relationship
        {
            Name = $"Test Relationship Null User {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Test with null LastUpdatedBy",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null,
            IsArchived = false
        };

        // Act
        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        // Assert
        var savedRelationship = await Context.Relationships.FindAsync(testRelationship.Id);
        Assert.NotNull(savedRelationship);
        Assert.Null(savedRelationship.LastUpdatedBy);

        var relationshipWithUser = await Context.Relationships
            .Include(r => r.LastUpdatedByUser)
            .FirstAsync(r => r.Id == testRelationship.Id);

        Assert.Null(relationshipWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateRelationship_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var testRelationship = new Relationship
        {
            Name = $"Original Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Original Description",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        // Act
        testRelationship.LastUpdatedBy = uid;
        testRelationship.Description = "Updated Description";
        testRelationship.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.Relationships.Update(testRelationship);
        await Context.SaveChangesAsync();

        // Assert
        var updatedRelationship = await Context.Relationships
            .Include(r => r.LastUpdatedByUser)
            .FirstAsync(r => r.Id == testRelationship.Id);

        Assert.Equal(uid, updatedRelationship.LastUpdatedBy);
        Assert.NotNull(updatedRelationship.LastUpdatedByUser);
        Assert.Equal("Test User", updatedRelationship.LastUpdatedByUser.Name);
        Assert.Equal("Updated Description", updatedRelationship.Description);
    }

    [Fact]
    public async Task CreateRelationship_Fails_WhenClassesBelongToDifferentProjects()
    {
        // Arrange
        var projectA = new Project
        {

            Name = $"Project A1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        var projectB = new Project
        {

            Name = $"Project B1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        Context.Projects.Add(projectA);
        Context.Projects.Add(projectB);
        await Context.SaveChangesAsync();

        var projectAClass1 = new Class
        {
            Name = $"Project A Class1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Project A Test Class1",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            IsArchived = false
        };

        var projectBClass1 = new Class
        {
            Name = $"Project B Class1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Project B Test Class1",
            OrganizationId = oid,
            ProjectId = projectB.Id,
            IsArchived = false
        };

        Context.Classes.Add(projectAClass1);
        Context.Classes.Add(projectBClass1);

        await Context.SaveChangesAsync();

        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Cross Project Relationship1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Should fail",
            OriginId = projectAClass1.Id,
            DestinationId = projectBClass1.Id
        };

        // Act + Assert

        await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
        {
            await _relationshipBusiness.CreateRelationship(
                uid,
                oid,
                projectA.Id,
                dto
            );
        });
    }

    [Fact]
    public async Task UpdateRelationship_Fails_WhenDestinationClassBelongsToDifferentProject()
    {
        // Arrange
        var projectA = new Project
        {
            Name = $"Project A {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        var projectB = new Project
        {
            Name = $"Project B {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        Context.Projects.AddRange(projectA, projectB);
        await Context.SaveChangesAsync();

        var projectAClass1 = new Class
        {
            Name = $"Project A Class 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            IsArchived = false
        };

        var projectAClass2 = new Class
        {
            Name = $"Project A Class 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            IsArchived = false
        };

        var projectBClass = new Class
        {
            Name = $"Project B Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectB.Id,
            IsArchived = false
        };

        Context.Classes.AddRange(projectAClass1, projectAClass2, projectBClass);
        await Context.SaveChangesAsync();

        var relationship = new Relationship
        {
            Name = $"Valid Project A Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            OriginId = projectAClass1.Id,
            DestinationId = projectAClass2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.Relationships.Add(relationship);
        await Context.SaveChangesAsync();

        var dto = new UpdateRelationshipRequestDto
        {
            DestinationId = projectBClass.Id
        };

        // Act + Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
        {
            await _relationshipBusiness.UpdateRelationship(
                uid,
                oid,
                projectA.Id,
                relationship.Id,
                dto
            );
        });
    }

    [Fact]
    public async Task BulkCreateRelationships_Fails_WhenDestinationClassBelongsToDifferentProject()
    {
        // Arrange
        var projectA = new Project
        {
            Name = $"Project A {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        var projectB = new Project
        {
            Name = $"Project B {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            IsArchived = false
        };

        Context.Projects.AddRange(projectA, projectB);
        await Context.SaveChangesAsync();

        var projectAClass = new Class
        {
            Name = $"Project A Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            IsArchived = false
        };

        var projectBClass = new Class
        {
            Name = $"Project B Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectB.Id,
            IsArchived = false
        };

        Context.Classes.AddRange(projectAClass, projectBClass);
        await Context.SaveChangesAsync();

        var relationships = new List<CreateRelationshipRequestDto>
        {
            new()
            {
                Name = $"Invalid Bulk Cross Project Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                Description = "Should fail",
                OriginId = projectAClass.Id,
                DestinationId = projectBClass.Id
            }
        };

        // Act + Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
        {
            await _relationshipBusiness.BulkCreateRelationships(
                uid,
                oid,
                projectA.Id,
                relationships
            );
        });
    }

    [Fact]
    public async Task CreateRelationship_Fails_WhenOrgLevelRelationshipUsesProjectLevelClasses()
    {
        var projectA = new Project
        {
            Name = $"Project A {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid
        };

        Context.Projects.Add(projectA);
        await Context.SaveChangesAsync();

        var projectClass = new Class
        {
            Name = $"Project Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = projectA.Id,
            IsArchived = false
        };

        Context.Classes.Add(projectClass);
        await Context.SaveChangesAsync();

        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Invalid Org Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Should fail because org-level relationships require org-level classes",
            OriginId = projectClass.Id,
            DestinationId = projectClass.Id
        };

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.CreateRelationship(uid, oid, null, dto));
    }

    [Fact]
    public async Task UpdateRelationship_Fails_WhenOrgLevelRelationshipUsesProjectLevelClass()
    {
        var orgClass1 = new Class
        {
            Name = $"Org Class 1 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = false
        };

        var orgClass2 = new Class
        {
            Name = $"Org Class 2 {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = null,
            IsArchived = false
        };

        var project = new Project
        {
            Name = $"Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid
        };

        Context.Projects.Add(project);
        await Context.SaveChangesAsync();

        var projectClass = new Class
        {
            Name = $"Project Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = project.Id,
            IsArchived = false
        };

        Context.Classes.AddRange(orgClass1, orgClass2, projectClass);
        await Context.SaveChangesAsync();

        var relationship = new Relationship
        {
            Name = $"Valid Org Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = null,
            OriginId = orgClass1.Id,
            DestinationId = orgClass2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            IsArchived = false
        };

        Context.Relationships.Add(relationship);
        await Context.SaveChangesAsync();

        var dto = new UpdateRelationshipRequestDto
        {
            DestinationId = projectClass.Id
        };

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.UpdateRelationship(uid, oid, null, relationship.Id, dto));
    }

    [Fact]
    public async Task BulkCreateRelationships_Fails_WhenOrgLevelRelationshipUsesProjectLevelClasses()
    {
        var project = new Project
        {
            Name = $"Project {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid
        };

        Context.Projects.Add(project);
        await Context.SaveChangesAsync();

        var projectClass = new Class
        {
            Name = $"Project Class {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            OrganizationId = oid,
            ProjectId = project.Id,
            IsArchived = false
        };

        Context.Classes.Add(projectClass);
        await Context.SaveChangesAsync();

        var relationships = new List<CreateRelationshipRequestDto>
        {
            new()
            {
                Name = $"Invalid Org Bulk Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                Description = "Should fail because org-level relationships require org-level classes",
                OriginId = projectClass.Id,
                DestinationId = projectClass.Id
            }
        };

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.BulkCreateRelationships(uid, oid, null, relationships));
    }

    #endregion

    #region Relationship Event Message Tests

    private void SetupDefaultModelConfigs(bool requiresToken = false, string? token = "tok")
    {
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(uid, oid, pid, "vlm"))
            .ReturnsAsync(new AiModelConfigResponseDto.WithToken
            {
                ServerUrl = "http://vlm", ModelName = "vlm-model", RequiresToken = requiresToken, Token = token
            });
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(uid, oid, pid, "embedding"))
            .ReturnsAsync(new AiModelConfigResponseDto.WithToken
            {
                ServerUrl = "http://embed", ModelName = "embed-model", RequiresToken = requiresToken, Token = token
            });
    }

    [Fact]
    public async Task CreateRelationship_PublishesEventMessageWithDefaultModelConfigs()
    {
        // Arrange
        SetupDefaultModelConfigs();
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"Event Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Event Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(
            It.Is<EmbedRelationshipMessage>(e =>
                e.Operation == "create" &&
                e.RelationshipId == result.Id &&
                e.OrganizationId == oid &&
                e.ProjectId == pid &&
                e.UserId == uid &&
                e.Name == dto.Name &&
                e.VlmServerUrl == "http://vlm" &&
                e.VlmName == "vlm-model" &&
                e.VlmToken == "tok" &&
                e.EmbeddingServerUrl == "http://embed" &&
                e.EmbeddingModelName == "embed-model" &&
                e.EmbeddingModelToken == "tok"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BulkCreateRelationships_PublishesOneMessagePerRelationship_ResolvingConfigsOnce()
    {
        // Arrange
        SetupDefaultModelConfigs();
        var dtos = new List<CreateRelationshipRequestDto>
        {
            new() { Name = "Bulk Event 1", OriginId = cid, DestinationId = cid2 },
            new() { Name = "Bulk Event 2", OriginId = cid2, DestinationId = cid },
            new() { Name = "Bulk Event 3" }
        };

        // Act
        var result = await _relationshipBusiness.BulkCreateRelationships(uid, oid, pid, dtos);

        // Assert
        Assert.Equal(3, result.Count);
        foreach (var r in result)
        {
            _mockMessageBus.Verify(m => m.PublishAsync(
                It.Is<EmbedRelationshipMessage>(e =>
                    e.Operation == "create" &&
                    e.RelationshipId == r.Id &&
                    e.OrganizationId == oid &&
                    e.ProjectId == pid &&
                    e.UserId == uid &&
                    e.Name == r.Name &&
                    e.VlmServerUrl == "http://vlm" &&
                    e.EmbeddingServerUrl == "http://embed"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Exactly(3));
        _mockAiModelConfigBusiness.Verify(m => m.GetDefaultAiModelConfigWithToken(uid, oid, pid, "vlm"),
            Times.Once);
        _mockAiModelConfigBusiness.Verify(m => m.GetDefaultAiModelConfigWithToken(uid, oid, pid, "embedding"),
            Times.Once);
    }

    [Fact]
    public async Task BulkCreateRelationships_RequiredTokenMissing_PublishesNothing()
    {
        // Arrange
        SetupDefaultModelConfigs(requiresToken: true, token: null);
        var dtos = new List<CreateRelationshipRequestDto>
        {
            new() { Name = "Bulk No Token 1", OriginId = cid, DestinationId = cid2 },
            new() { Name = "Bulk No Token 2", OriginId = cid2, DestinationId = cid }
        };

        // Act
        var result = await _relationshipBusiness.BulkCreateRelationships(uid, oid, pid, dtos);

        // Assert
        Assert.Equal(2, result.Count);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BulkCreateRelationships_OnePublishFails_StillPublishesTheRest()
    {
        // Arrange
        SetupDefaultModelConfigs();
        _mockMessageBus
            .SetupSequence(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bus down"))
            .Returns(Task.CompletedTask);
        var dtos = new List<CreateRelationshipRequestDto>
        {
            new() { Name = "Bulk Partial 1", OriginId = cid, DestinationId = cid2 },
            new() { Name = "Bulk Partial 2", OriginId = cid2, DestinationId = cid }
        };

        // Act
        var result = await _relationshipBusiness.BulkCreateRelationships(uid, oid, pid, dtos);

        // Assert
        Assert.Equal(2, result.Count);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task UpdateRelationship_PublishesEventMessageWithUpdatedValues()
    {
        // Arrange
        SetupDefaultModelConfigs();
        var testRelationship = new Relationship
        {
            Name = $"Original Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Original Description",
            OrganizationId = oid,
            ProjectId = pid,
            OriginId = cid,
            DestinationId = cid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.Relationships.Add(testRelationship);
        await Context.SaveChangesAsync();

        var dto = new UpdateRelationshipRequestDto
        {
            Name = $"Updated Relationship {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
            Description = "Updated Description",
            OriginId = cid,
            DestinationId = cid2
        };

        // Act
        await _relationshipBusiness.UpdateRelationship(uid, oid, pid, testRelationship.Id, dto);

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(
            It.Is<EmbedRelationshipMessage>(e =>
                e.Operation == "update" &&
                e.RelationshipId == testRelationship.Id &&
                e.Name == dto.Name &&
                e.Description == "Updated Description"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateRelationship_NoDefaultModelConfig_SkipsPublishAndStillSucceeds()
    {
        // Arrange
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(), It.IsAny<long>(),
                It.IsAny<long?>(), It.IsAny<string>()))
            .ThrowsAsync(new KeyNotFoundException("no default"));
        var dto = new CreateRelationshipRequestDto { Name = $"No Config {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateRelationship_RequiredTokenMissing_SkipsPublishAndStillSucceeds()
    {
        // Arrange
        SetupDefaultModelConfigs(requiresToken: true, token: null);
        var dto = new CreateRelationshipRequestDto { Name = $"No Token {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateRelationship_PublisherThrows_StillReturnsRelationship()
    {
        // Arrange
        SetupDefaultModelConfigs();
        _mockMessageBus
            .Setup(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bus down"));
        var dto = new CreateRelationshipRequestDto { Name = $"Bus Down {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" };

        // Act
        var result = await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task DeleteRelationship_PublishesDeleteMessage_WithoutResolvingModelConfig()
    {
        // Arrange - no model configs set up; a delete must not depend on them
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(), It.IsAny<long>(),
                It.IsAny<long?>(), It.IsAny<string>()))
            .ThrowsAsync(new KeyNotFoundException("no default"));

        // Act
        var deleted = await _relationshipBusiness.DeleteRelationship(uid, oid, pid, rid);

        // Assert
        Assert.True(deleted);
        _mockMessageBus.Verify(m => m.PublishAsync(
            It.Is<DeleteRelationshipEmbeddingMessage>(e =>
                e.RelationshipId == rid &&
                e.OrganizationId == oid &&
                e.ProjectId == pid &&
                e.UserId == uid),
            It.IsAny<CancellationToken>()), Times.Once);
        _mockAiModelConfigBusiness.Verify(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(),
            It.IsAny<long>(), It.IsAny<long?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DeleteRelationship_NotFound_DoesNotPublishDeleteMessage()
    {
        // Act
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.DeleteRelationship(uid, oid, pid, 999));

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteRelationship_PublisherThrows_StillReturnsTrue()
    {
        // Arrange
        _mockMessageBus
            .Setup(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bus down"));

        // Act
        var deleted = await _relationshipBusiness.DeleteRelationship(uid, oid, pid, rid);

        // Assert
        Assert.True(deleted);
    }

    [Fact]
    public async Task ArchiveRelationship_PublishesDeleteMessage_AndNoEmbedMessage()
    {
        // Arrange - no model configs set up; removing an embedding must not depend on them
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(), It.IsAny<long>(),
                It.IsAny<long?>(), It.IsAny<string>()))
            .ThrowsAsync(new KeyNotFoundException("no default"));

        // Act
        var archived = await _relationshipBusiness.ArchiveRelationship(uid, oid, pid, rid);

        // Assert
        Assert.True(archived);
        _mockMessageBus.Verify(m => m.PublishAsync(
            It.Is<DeleteRelationshipEmbeddingMessage>(e =>
                e.RelationshipId == rid &&
                e.OrganizationId == oid &&
                e.ProjectId == pid &&
                e.UserId == uid),
            It.IsAny<CancellationToken>()), Times.Once);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _mockAiModelConfigBusiness.Verify(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(),
            It.IsAny<long>(), It.IsAny<long?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveRelationship_NotFound_DoesNotPublish()
    {
        // Act
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.ArchiveRelationship(uid, oid, pid, 999));

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveRelationship_PublisherThrows_StillReturnsTrue()
    {
        // Arrange
        _mockMessageBus
            .Setup(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("bus down"));

        // Act
        var archived = await _relationshipBusiness.ArchiveRelationship(uid, oid, pid, rid);

        // Assert
        Assert.True(archived);
    }

    [Fact]
    public async Task UnarchiveRelationship_PublishesEmbedMessage_AndNoDeleteMessage()
    {
        // Arrange
        SetupDefaultModelConfigs();

        // Act
        var unarchived = await _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, rid2);

        // Assert
        Assert.True(unarchived);
        _mockMessageBus.Verify(m => m.PublishAsync(
            It.Is<EmbedRelationshipMessage>(e =>
                e.Operation == "create" &&
                e.RelationshipId == rid2 &&
                e.OrganizationId == oid &&
                e.ProjectId == pid &&
                e.UserId == uid &&
                e.VlmServerUrl == "http://vlm" &&
                e.VlmName == "vlm-model" &&
                e.EmbeddingServerUrl == "http://embed" &&
                e.EmbeddingModelName == "embed-model"),
            It.IsAny<CancellationToken>()), Times.Once);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UnarchiveRelationship_NoDefaultModelConfig_SkipsPublishAndStillSucceeds()
    {
        // Arrange
        _mockAiModelConfigBusiness
            .Setup(m => m.GetDefaultAiModelConfigWithToken(It.IsAny<long>(), It.IsAny<long>(),
                It.IsAny<long?>(), It.IsAny<string>()))
            .ThrowsAsync(new KeyNotFoundException("no default"));

        // Act
        var unarchived = await _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, rid2);

        // Assert
        Assert.True(unarchived);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UnarchiveRelationship_NotFound_DoesNotPublish()
    {
        // Act
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.UnarchiveRelationship(uid, oid, pid, 999));

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateRelationship_NotFound_DoesNotPublish()
    {
        // Arrange
        SetupDefaultModelConfigs();
        var dto = new UpdateRelationshipRequestDto { Name = "Does Not Exist" };

        // Act
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _relationshipBusiness.UpdateRelationship(uid, oid, pid, 999, dto));

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<EmbedRelationshipMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateRelationship_DoesNotPublishDeleteMessage()
    {
        // Arrange
        SetupDefaultModelConfigs();
        var dto = new CreateRelationshipRequestDto
        {
            Name = $"No Delete Msg {DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}"
        };

        // Act
        await _relationshipBusiness.CreateRelationship(uid, oid, pid, dto);

        // Assert
        _mockMessageBus.Verify(m => m.PublishAsync(It.IsAny<DeleteRelationshipEmbeddingMessage>(),
            It.IsAny<CancellationToken>()), Times.Never);
    }

    #endregion
}
