using System.Text.Json.Nodes;
using Azure.Storage.Blobs;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Cache;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Testcontainers.Azurite;

namespace deeplynx.tests;

// Fixture for Azurite container, shared across this test class
public class ObjectStorageAzuriteFixture : IAsyncLifetime
{
    private AzuriteContainer _azuriteContainer = null!;

    public string AzuriteConnectionString { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _azuriteContainer = new AzuriteBuilder()
            .WithImage("mcr.microsoft.com/azure-storage/azurite:latest")
            .Build();

        await _azuriteContainer.StartAsync();
        AzuriteConnectionString = _azuriteContainer.GetConnectionString();
    }

    public async Task DisposeAsync()
    {
        await _azuriteContainer.DisposeAsync();
    }
}

[Collection("Test Suite Collection")]
public class ObjectStorageBusinessTests : IntegrationTestBase, IClassFixture<ObjectStorageAzuriteFixture>
{
    private readonly ObjectStorageAzuriteFixture _azuriteFixture;

    private Mock<IBulkCopyUpsertExecutor> _bulkCopyUpsertExecutor = null!;
    private EventBusiness _eventBusiness = null!;
    private Mock<IClassBusiness> _mockClassBusiness = null!;
    private Mock<IDataSourceBusiness> _mockDataSourceBusiness = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<ProjectBusiness>> _mockLogger = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private Mock<IRoleBusiness> _mockRoleBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private Mock<IFileBusinessFactory> _mockFileBusinessFactory = null!;
    private INotificationBusiness _notificationBusiness = null!;
    private ObjectStorageBusiness _objectStorageBusiness;
    private Mock<IOrganizationBusiness> _organizationBusiness = null!;
    private FileAzureBusiness _fileAzureBusiness;
    private ProjectBusiness _projectBusiness;
    private EncryptionHelper _encryptionHelper = null!;
    private Mock<IRecordBusiness> _mockRecordBusiness = null!;

    public long archivedOs;
    private long organizationId;
    public long os1;
    public long os2;
    public long os4;
    public long os6;
    public long os7;
    public long os8;
    public long os9;
    public long os10;

    public long pid;
    public long pid2;
    public long pid3;
    public long uid;
    public long oid2;
    public long oid3;

    public ObjectStorageBusinessTests(TestSuiteFixture fixture, ObjectStorageAzuriteFixture azuriteFixture) : base(fixture)
    {
        _azuriteFixture = azuriteFixture;
    }

    public override async Task InitializeAsync()
    {
        // Generate valid keys once and reuse them
        // These are pre-generated valid AES-256 keys for testing
        Environment.SetEnvironmentVariable("ENCRYPTION_KEY", "SU5TRUNVUkVfREVWX0tFWV8zMl9CWVRFU19MT05HISE="); // 32 bytes
        Environment.SetEnvironmentVariable("ENCRYPTION_IV", "SU5TRUNVUkVfREVWX0lWIQ=="); // 16 bytes

        _encryptionHelper = new EncryptionHelper();

        await base.InitializeAsync();
        _organizationBusiness = new Mock<IOrganizationBusiness>();
        var protectProvider = new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider();
        _fileAzureBusiness = new FileAzureBusiness(Context, _encryptionHelper, protectProvider);
        _mockRecordBusiness = new Mock<IRecordBusiness>();
        var mockServiceProvider = new Mock<IServiceProvider>();
        mockServiceProvider
            .Setup(sp => sp.GetService(typeof(IRecordBusiness)))
            .Returns(_mockRecordBusiness.Object);
        _objectStorageBusiness = new ObjectStorageBusiness(Context, _encryptionHelper, _fileAzureBusiness, mockServiceProvider.Object);
        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _bulkCopyUpsertExecutor = new Mock<IBulkCopyUpsertExecutor>();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _bulkCopyUpsertExecutor.Object);
        _mockLogger = new Mock<ILogger<ProjectBusiness>>();
        _mockClassBusiness = new Mock<IClassBusiness>();
        _mockDataSourceBusiness = new Mock<IDataSourceBusiness>();
        _mockRoleBusiness = new Mock<IRoleBusiness>();
        _mockFileAzureBusiness = new Mock<IFileBusiness>();
        _mockFileBusinessFactory = new Mock<IFileBusinessFactory>();
        _projectBusiness = new ProjectBusiness(
            Context,
            _mockLogger.Object,
            _mockClassBusiness.Object,
            _mockRoleBusiness.Object,
            _mockDataSourceBusiness.Object,
            _objectStorageBusiness,
            _eventBusiness, _organizationBusiness.Object, _notificationBusiness, _mockFileAzureBusiness.Object, _mockFileBusinessFactory.Object,
            new UserBusiness(Context));
    }

    #region ObjectStorageResponseDto Tests

    [Fact]
    public void ObjectStorageResponseDto_AllProperties_CanBeSetAndRetrieved()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var dto = new ObjectStorageResponseDto
        {
            Id = 1,
            Name = "Test Storage",
            Type = "filesystem",
            ProjectId = 100,
            OrganizationId = 1000,
            Default = true,
            LastUpdatedAt = now,
            LastUpdatedBy = uid,
            IsArchived = false
        };

        // Assert
        Assert.Equal(1, dto.Id);
        Assert.Equal("Test Storage", dto.Name);
        Assert.Equal("filesystem", dto.Type);
        Assert.Equal(100, dto.ProjectId);
        Assert.Equal(1000, dto.OrganizationId);
        Assert.True(dto.Default);
        Assert.Equal(now, dto.LastUpdatedAt);
        Assert.Equal(uid, dto.LastUpdatedBy);
        Assert.False(dto.IsArchived);
    }

    #endregion

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();
        var user = new User
        {
            Name = "Test User",
            Email = "test_user@example.com",
            Password = "test_password",
            IsArchived = false
        };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        uid = user.Id;

        var organization = new Organization { Name = "Test Organization" };
        var organization2 = new Organization { Name = "Test Organization 2" };
        var organization3 = new Organization { Name = "Test Organization 3 No Default" };
        Context.Organizations.Add(organization);
        Context.Organizations.Add(organization2);
        Context.Organizations.Add(organization3);
        await Context.SaveChangesAsync();
        organizationId = organization.Id;
        oid2 = organization2.Id;
        oid3 = organization3.Id;

        var project = new Project { Name = "Test Project 1", OrganizationId = organizationId };
        var project2 = new Project { Name = "Test Project 2", OrganizationId = organizationId };
        var project3 = new Project { Name = "Test Project 3", OrganizationId = oid2 };
        Context.Projects.Add(project);
        Context.Projects.Add(project2);
        Context.Projects.Add(project3);
        await Context.SaveChangesAsync();
        pid = project.Id;
        pid2 = project2.Id;
        pid3 = project3.Id;

        var os1Config = new JsonObject();
        os1Config["mountPath"] = "Test Project 1";
        var objectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 1",
            ProjectId = pid,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os1Config),
        };

        var os2Config = new JsonObject();
        os2Config["mountPath"] = "Test Project 2";
        var objectStorage2 = new ObjectStorage
        {
            Name = "Test Object Storage 2",
            Type = "filesystem",
            ProjectId = pid,
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os2Config),
        };

        var os3Config = new JsonObject();
        os3Config["mountPath"] = "Test Project 3";
        var objectStorage3 = new ObjectStorage
        {
            Name = "Test Object Storage 3",
            ProjectId = pid2,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os3Config),
        };

        var os4Config = new JsonObject();
        os4Config["mountPath"] = "Test Project 4";
        var objectStorage4 = new ObjectStorage
        {
            Name = "Test Object Storage 4",
            Type = "filesystem",
            ProjectId = pid2,
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os4Config),
        };

        var os5Config = new JsonObject();
        os5Config["mountPath"] = "Test Project 5";
        var objectStorage5 = new ObjectStorage
        {
            Name = "Test Object Storage 5",
            Type = "filesystem",
            ProjectId = pid,
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os5Config),
            IsArchived = true
        };

        var os6Config = new JsonObject();
        os6Config["mountPath"] = "Test 6";
        var objectStorage6 = new ObjectStorage
        {
            Name = "Test Object Storage 6",
            Type = "filesystem",
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os6Config),
            IsArchived = false
        };

        var os7Config = new JsonObject();
        os7Config["mountPath"] = "Test 7";
        var objectStorage7 = new ObjectStorage
        {
            Name = "Test Object Storage 7",
            Type = "filesystem",
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os7Config),
            IsArchived = false
        };

        var os8Config = new JsonObject();
        os8Config["mountPath"] = "Test 8";
        var objectStorage8 = new ObjectStorage
        {
            Name = "Test Object Storage 8",
            Type = "filesystem",
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os8Config),
            IsArchived = true
        };

        var os9Config = new JsonObject();
        os9Config["mountPath"] = "Test 9";
        var objectStorage9 = new ObjectStorage
        {
            Name = "Test Object Storage 9",
            Type = "filesystem",
            OrganizationId = organizationId,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os9Config),
            IsArchived = false
        };

        var os10Config = new JsonObject();
        os10Config["mountPath"] = "Test 10";
        var objectStorage10 = new ObjectStorage
        {
            Name = "Test Object Storage 10",
            Type = "filesystem",
            OrganizationId = oid2,
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os10Config),
            IsArchived = false,
        };

        Context.ObjectStorages.Add(objectStorage);
        Context.ObjectStorages.Add(objectStorage2);
        Context.ObjectStorages.Add(objectStorage3);
        Context.ObjectStorages.Add(objectStorage4);
        Context.ObjectStorages.Add(objectStorage5);
        Context.ObjectStorages.Add(objectStorage6);
        Context.ObjectStorages.Add(objectStorage7);
        Context.ObjectStorages.Add(objectStorage8);
        Context.ObjectStorages.Add(objectStorage9);
        Context.ObjectStorages.Add(objectStorage10);

        await Context.SaveChangesAsync();
        os1 = objectStorage.Id;
        os2 = objectStorage2.Id;
        os4 = objectStorage4.Id;
        os6 = objectStorage6.Id;
        os7 = objectStorage7.Id;
        os8 = objectStorage8.Id;
        os9 = objectStorage9.Id;
        os10 = objectStorage10.Id;
        archivedOs = objectStorage5.Id;

        organization.DefaultObjectStorageId = objectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();
    }

    #region Edge Cases

    [Fact]
    public async Task ObjectStoragesArchived_WhenProjectArchived()
    {
        // Act
        var result = await _projectBusiness.ArchiveProject(uid, organizationId, pid);

        // Assert
        Assert.True(result);

        // need to clear change tracker for stored procedure
        Context.ChangeTracker.Clear();

        var archivedObjectStorages = await Context.ObjectStorages.Where(os => os.ProjectId == pid).ToListAsync();
        Assert.NotNull(archivedObjectStorages);
        Assert.All(archivedObjectStorages, os => Assert.True(os.IsArchived));
    }

    #endregion

    #region GetAllObjectStorages Tests

    [Fact]
    public async Task GetAllObjectStorages_Success_ReturnsAllObjectStoragesInProject_AndOrgInheritance()
    {
        // Act
        var objectStorages = await _objectStorageBusiness.GetAllObjectStorages(
            organizationId, pid, true);

        // Assert
        Assert.Equal(5, objectStorages.Count);
        Assert.All(objectStorages, os => Assert.Equal(organizationId, os.OrganizationId));
    }

    [Fact]
    public async Task GetAllObjectStorages_Success_CanFilterOutArchived()
    {
        // Act
        var objectStorages = await _objectStorageBusiness.GetAllObjectStorages(
            organizationId, pid, true);

        // Assert
        Assert.Equal(5, objectStorages.Count);
        Assert.DoesNotContain(objectStorages, os => os.Id == archivedOs);
        Assert.All(objectStorages, os => Assert.False(os.IsArchived));
    }

    [Fact]
    public async Task GetAllObjectStorages_Success_CanContainArchived()
    {
        // Act
        var objectStorages = await _objectStorageBusiness.GetAllObjectStorages(
            organizationId, pid, false);

        // Assert
        Assert.Equal(7, objectStorages.Count);
        Assert.Contains(objectStorages, os => os.Id == archivedOs && os.IsArchived);
        Assert.All(objectStorages, os => Assert.Equal(organizationId, os.OrganizationId));
    }

    [Fact]
    public async Task GetAllObjectStorages_Succeeds_WhenProjectDoesNotExist()
    {
        // Act
        var objectStorages = await _objectStorageBusiness.GetAllObjectStorages(
            organizationId, pid2 + 1000, true);

        Assert.Equal(3, objectStorages.Count);
        Assert.All(objectStorages, os => Assert.Equal(organizationId, os.OrganizationId));
    }

    [Fact]
    public async Task GetAllObjectStorages_Success_ReturnsAllObjectStoragesInProjectAndOrganization()
    {
        // Act
        var objectStorages = await _objectStorageBusiness.GetAllObjectStorages(
            organizationId, pid2, true);

        var actual = Context.ObjectStorages.ToList();
        // Assert
        Assert.Equal(5, objectStorages.Count);
        Assert.All(objectStorages, os => Assert.Equal(organizationId, os.OrganizationId));
    }

    #endregion

    #region GetObjectStorage Tests

    [Fact]
    public async Task GetObjectStorage_Success_ReturnsNameAndTypeInProject()
    {
        // Act
        var objectStorage = await _objectStorageBusiness.GetObjectStorage(
            organizationId, pid, os1, true);

        // Assert
        Assert.NotNull(objectStorage);
        Assert.Equal(os1, objectStorage.Id);
        Assert.Equal("Test Object Storage 1", objectStorage.Name);
    }

    [Fact]
    public async Task GetObjectStorage_Success_ReturnsNameAndTypeInOrganization()
    {
        // Act
        var objectStorage = await _objectStorageBusiness.GetObjectStorage(
            organizationId, null, os6, true);

        // Assert
        Assert.NotNull(objectStorage);
        Assert.Equal(os6, objectStorage.Id);
        Assert.Equal("Test Object Storage 6", objectStorage.Name);
    }

    [Fact]
    public async Task GetObjectStorage_Success_CanIncludeArchived()
    {
        // Act

        var organization = Context.Organizations.First(o => o.Id == organizationId);
        organization.DefaultObjectStorageId = os2;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = os2;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var objectStorage = await _objectStorageBusiness.GetObjectStorage(
            organizationId, pid, archivedOs, false);

        // Assert
        Assert.NotNull(objectStorage);
        Assert.Equal(archivedOs, objectStorage.Id);
        Assert.True(objectStorage.IsArchived);
    }

    [Fact]
    public async Task GetObjectStorage_Fails_WhenObjectStorageIsArchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.GetObjectStorage(organizationId, pid, archivedOs, true));
        Assert.Contains($"Object storage with id {archivedOs} is archived", exception.Message);
    }

    #endregion

    #region CreateObjectStorage Tests

    [Fact]
    public async Task Create_Success_ReturnsNameAndType()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            MountPath = "./storage/"
        };

        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Test",
            Config = config
        };

        // Act
        var objectStorageResponse = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, pid, dto);

        // Assert
        Assert.Equal(dto.Name, objectStorageResponse.Name);
        Assert.Equal(pid, objectStorageResponse.ProjectId);
        Assert.Equal(organizationId, objectStorageResponse.OrganizationId);
        Assert.Equal("filesystem", objectStorageResponse.Type);
    }

    [Fact]
    public async Task Create_Success_ReturnsCorrectValues()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            MountPath = "./storage/"
        };

        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Test",
            Config = config,
            FilesDeletable = false,
        };

        var now = DateTime.UtcNow;

        // Act
        var objectStorageResponse = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, null, dto);

        // Assert
        Assert.NotNull(objectStorageResponse);
        Assert.Equal(dto.Name, objectStorageResponse.Name);
        Assert.Equal(dto.FilesDeletable, objectStorageResponse.FilesDeletable);
        Assert.Equal("filesystem", objectStorageResponse.Type);
        Assert.Null(objectStorageResponse.ProjectId);
        Assert.Equal(organizationId, objectStorageResponse.OrganizationId);
        Assert.False(objectStorageResponse.Default);
        Assert.False(objectStorageResponse.IsArchived);
        Assert.True(objectStorageResponse.LastUpdatedAt >= now);
        Assert.Equal(uid, objectStorageResponse.LastUpdatedBy);

        // check to see if config is in db
        var objectStorage = await Context.ObjectStorages.FindAsync(objectStorageResponse.Id);
        Assert.NotNull(objectStorage);
        Assert.NotNull(objectStorage.ConfigEncrypted);
    }

    [Fact]
    public async Task Create_Success_ReturnsNameAndCorrectType()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            MountPath = "./storage/"
        };

        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Test",
            Config = config
        };

        var config2 = new ObjectStorageConfigDto
        {
            AwsConnectionString = "example-connection-string"
        };
        var dto2 = new CreateObjectStorageRequestDto
        {
            Name = "Test 2",
            Config = config2
        };

        var config3 = new ObjectStorageConfigDto
        {
            AzureObjectConfig = new AzureObjectConfigDto
            {
                AzureConnectionString = "test-azure-connection-string",
                AzureContainerName = "test-container-name"
            }
        };
        var dto3 = new CreateObjectStorageRequestDto
        {
            Name = "Test 3",
            Config = config3
        };

        // Act
        var objectStorageResponse =
            await _objectStorageBusiness.CreateObjectStorage(uid, organizationId, pid, dto);
        var objectStorageResponse2 = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, pid, dto2);
        var objectStorageResponse3 = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, pid, dto3, false);


        // Assert
        Assert.Equal(dto.Name, objectStorageResponse.Name);
        Assert.Equal(dto2.Name, objectStorageResponse2.Name);
        Assert.Equal(dto3.Name, objectStorageResponse3.Name);
        Assert.Equal("filesystem", objectStorageResponse.Type);
        Assert.Equal("aws_s3", objectStorageResponse2.Type);
        Assert.Equal("azure_object", objectStorageResponse3.Type);
    }

    [Fact]
    public async Task Create_Fails_WhenConfigIsEmpty()
    {
        // Arrange
        var config = new ObjectStorageConfigDto();

        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Test",
            Config = config
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.CreateObjectStorage(uid, organizationId, pid, dto));
        Assert.Contains(
            $"Exactly one config must be provided, you provided {0}. Check for empty strings and/or objects.",
            exception.Message);
    }

    [Fact]
    public async Task Create_Azure_Success_CreatesContainerInAzure()
    {
        // Arrange
        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Azure Test",
            Config = new ObjectStorageConfigDto
            {
                AzureObjectConfig = new AzureObjectConfigDto
                {
                    AzureConnectionString = _azuriteFixture.AzuriteConnectionString,
                    AzureContainerName = "azure-create-test"
                }
            }
        };

        // Act
        var created = await _objectStorageBusiness.CreateObjectStorage(uid, organizationId, pid, dto);

        // Assert
        var decrypted = await _objectStorageBusiness.GetDecryptedObjectStorage(created.Id);
        var containerName = decrypted.Config.AzureObjectConfig!.AzureContainerName;

        var container = new BlobContainerClient(_azuriteFixture.AzuriteConnectionString, containerName);
        Assert.True(await container.ExistsAsync());
    }

    [Fact]
    public async Task Create_Azure_ProjectScoped_UniquifiesContainerName()
    {
        // Arrange
        var requestedContainerName = "project-scoped-container";
        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Azure Project Test",
            Config = new ObjectStorageConfigDto
            {
                AzureObjectConfig = new AzureObjectConfigDto
                {
                    AzureConnectionString = _azuriteFixture.AzuriteConnectionString,
                    AzureContainerName = requestedContainerName
                }
            }
        };

        // Act
        // Project-scoped Azure storages used to keep the requested container name as-is;
        // they're now uniquified the same way org-scoped ones are, to avoid name collisions
        // across projects sharing an Azure account.
        var created = await _objectStorageBusiness.CreateObjectStorage(uid, organizationId, pid, dto);

        // Assert
        var decrypted = await _objectStorageBusiness.GetDecryptedObjectStorage(created.Id);
        var actualContainerName = decrypted.Config.AzureObjectConfig!.AzureContainerName;

        Assert.NotEqual(requestedContainerName, actualContainerName);
        Assert.StartsWith(requestedContainerName, actualContainerName);
    }

    #endregion

    #region UpdateObjectStorage Tests

    [Fact]
    public async Task Update_Success_ReturnsUpdatedNameInProject()
    {
        // Arrange
        var updateDto = new UpdateObjectStorageRequestDto
        {
            Name = "Updated Name"
        };
        // Act
        var updatedObjectStorage = await _objectStorageBusiness.UpdateObjectStorage(
            uid, organizationId, pid, os1, updateDto);

        // Assert
        Assert.Equal(updateDto.Name, updatedObjectStorage.Name);
    }

    [Fact]
    public async Task Update_Success_ReturnsUpdatedNameInOrganization()
    {
        // Arrange
        var now = DateTime.UtcNow;
        var updateDto = new UpdateObjectStorageRequestDto
        {
            Name = "Updated Name"
        };
        // Act
        var updatedObjectStorage =
            await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, null, os7, updateDto);

        // Assert
        Assert.Equal(os7, updatedObjectStorage.Id);
        Assert.Equal(updateDto.Name, updatedObjectStorage.Name);
        Assert.Equal("filesystem", updatedObjectStorage.Type);
        Assert.Null(updatedObjectStorage.ProjectId);
        Assert.False(updatedObjectStorage.Default);
        Assert.False(updatedObjectStorage.IsArchived);
        Assert.True(updatedObjectStorage.LastUpdatedAt >= now);
        Assert.Equal(uid, updatedObjectStorage.LastUpdatedBy);
    }

    [Fact]
    public async Task Update_Success_ReturnsUpdatedFilesDeletable()
    {
        var dto = new UpdateObjectStorageRequestDto { Name = "Updated Name", FilesDeletable = true };
        var os = await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, null, os7, dto);
        Assert.True(os.FilesDeletable);

        dto = new UpdateObjectStorageRequestDto { Name = "Updated Name", FilesDeletable = false };
        os = await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, null, os7, dto);
        Assert.False(os.FilesDeletable);
    }

    [Fact]
    public async Task Update_Fails_WhenObjectStorageDoesNotExist()
    {
        // Arrange
        var updateDto = new UpdateObjectStorageRequestDto
        {
            Name = "Updated Name"
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, pid, os1 + 1000, updateDto));
        Assert.Contains($"Object storage with id {os1 + 1000} not found", exception.Message);
    }

    [Fact]
    public async Task Update_Fails_WhenObjectStorageIsArchived()
    {
        // Arrange
        var updateDto = new UpdateObjectStorageRequestDto
        {
            Name = "Updated Name"
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, pid, archivedOs, updateDto));
        Assert.Contains($"Object storage with id {archivedOs} not found", exception.Message);
    }

    [Fact]
    public async Task Update_Fails_WhenObjectStorageBelongsToOrganization()
    {
        // Arrange
        var updateDto = new UpdateObjectStorageRequestDto
        {
            Name = "Updated Name"
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, pid, os9, updateDto));
        Assert.Contains("Organization object storages cannot be updated from the child projects.", exception.Message);
    }

    #endregion

    #region DeleteObjectStorage Tests

    [Fact]
    public async Task Delete_Success_RemovesObjectStorage()
    {
        // Act
        var deleted = await _objectStorageBusiness.DeleteObjectStorage(
            uid, organizationId, pid, os2);

        // Assert
        Assert.True(deleted);
        var deletedObjectStorage = await Context.ObjectStorages.Where(os => os.ProjectId == pid && os.Id == os2)
            .FirstOrDefaultAsync();
        Assert.Null(deletedObjectStorage);
    }

    [Fact]
    public async Task Delete_Success_RemovesObjectStorageInOrganization()
    {
        // Act
        var deleted = await _objectStorageBusiness.DeleteObjectStorage(
            uid, organizationId, null, os7);

        // Assert
        Assert.True(deleted);
        var deletedObjectStorage = await Context.ObjectStorages
            .Where(os => os.OrganizationId == organizationId && os.Id == os7).FirstOrDefaultAsync();
        Assert.Null(deletedObjectStorage);
    }

    [Fact]
    public async Task Delete_Fails_WhenObjectStorageDoesNotExist()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid, os1 + 1000));
        Assert.Contains($"Object storage with id {os1 + 1000} not found", exception.Message);
    }

    [Fact]
    public async Task Delete_Fails_WhenObjectStorageIsDefault()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid, os1));
        Assert.Contains("Object storage is set as the default and cannot be deleted.",
            exception.Message);
    }

    [Fact]
    public async Task Delete_Fails_WhenObjectStorageBelongsToOrganization()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid, os7));
        Assert.Contains("Organization object storages cannot be updated from the child projects.", exception.Message);
    }

    [Fact]
    public async Task Delete_Fails_WhenObjectStorageHasAssociatedRecords_AndFlagNotSet()
    {
        // Arrange: os4 has no default/archive blockers already
        var dataSource = new datalayer.Models.DataSource
        {
            Name = "Test Data Source",
            OrganizationId = organizationId,
            ProjectId = pid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();

        var record = new datalayer.Models.Record
        {
            Name = "r1",
            Description = "d1",
            ObjectStorageId = os4,
            ProjectId = pid2,
            OrganizationId = organizationId,
            DataSourceId = dataSource.Id,
            OriginalId = "rec-1",
            Properties = "{}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid2, os4));
        Assert.Contains("has associated records that must be deleted", exception.Message);

        _mockRecordBusiness.Verify(
            rb => rb.DeleteRecord(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()),
            Times.Never);
    }

    [Fact]
    public async Task Delete_Success_DeletesAssociatedRecords_WhenFlagTrue()
    {
        // Arrange
        var dataSource = new datalayer.Models.DataSource
        {
            Name = "Test Data Source 2",
            OrganizationId = organizationId,
            ProjectId = pid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();

        var record = new datalayer.Models.Record
        {
            Name = "r2",
            Description = "d2",
            ObjectStorageId = os4,
            ProjectId = pid2,
            OrganizationId = organizationId,
            DataSourceId = dataSource.Id,
            OriginalId = "rec-2",
            Properties = "{}",
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        };
        Context.Records.Add(record);
        await Context.SaveChangesAsync();
        var recordId = record.Id;

        // Mock must actually remove the row - DeleteObjectStorage's later ObjectStorages.Remove(...) 
        // will hit the object_storage_id FK if this record is still present in the database.
        _mockRecordBusiness
            .Setup(rb => rb.DeleteRecord(uid, organizationId, pid2, recordId))
            .Callback(() =>
            {
                var r = Context.Records.Find(recordId);
                if (r != null)
                {
                    Context.Records.Remove(r);
                    Context.SaveChanges();
                }
            })
            .ReturnsAsync(true);

        // Act
        var deleted = await _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid2, os4, deleteAssociatedRecords: true);

        // Assert
        Assert.True(deleted);
        _mockRecordBusiness.Verify(rb => rb.DeleteRecord(uid, organizationId, pid2, recordId), Times.Once);
        Assert.Null(await Context.ObjectStorages.FindAsync(os4));
    }

    [Fact]
    public async Task Delete_Succeeds_WithoutCallingRecordBusiness_WhenNoAssociatedRecords()
    {
        // Regression guard: confirms the mock isn't silently required for the no-records path.
        var deleted = await _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid, os2);

        Assert.True(deleted);
        _mockRecordBusiness.Verify(
            rb => rb.DeleteRecord(It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()),
            Times.Never);
    }

    #endregion

    #region ArchiveObjectStorage Tests

    [Fact]
    public async Task Archive_Success_ArchivesObjectStorage()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var archived = await _objectStorageBusiness.ArchiveObjectStorage(
            uid, organizationId, pid, os2);

        // Assert
        Assert.True(archived);
        var archivedObjectStorage = await Context.ObjectStorages.Where(os => os.Id == os2 && os.ProjectId == pid)
            .FirstOrDefaultAsync();
        Assert.NotNull(archivedObjectStorage);
        Assert.True(archivedObjectStorage.IsArchived);
        Assert.Equal(os2, archivedObjectStorage.Id);
        Assert.Equal("Test Object Storage 2", archivedObjectStorage.Name);
        Assert.Equal("filesystem", archivedObjectStorage.Type);
        Assert.Equal(pid, archivedObjectStorage.ProjectId);
        Assert.NotNull(archivedObjectStorage.ConfigEncrypted);
        Assert.True(archivedObjectStorage.LastUpdatedAt >= now);
        Assert.Equal(uid, archivedObjectStorage.LastUpdatedBy);
    }

    [Fact]
    public async Task Archive_Success_ArchivesObjectStorageInOrganization()
    {
        // Act
        var archived = await _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, null, os7);

        // Assert
        Assert.True(archived);
        var archivedObjectStorage = await Context.ObjectStorages
            .Where(os => os.Id == os7 && os.OrganizationId == organizationId).FirstOrDefaultAsync();
        Assert.NotNull(archivedObjectStorage);
        Assert.Equal(os7, archivedObjectStorage.Id);
        Assert.True(archivedObjectStorage.IsArchived);
    }

    [Fact]
    public async Task Archive_Fails_IfObjectStorageDoesNotExist()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, pid, os1 + 1000));
        Assert.Contains($"Object storage with id {os1 + 1000} not found", exception.Message);
    }

    [Fact]
    public async Task Archive_Fails_IfObjectStorageIsDefault()
    {
        // Act & Assert
        var organization = Context.Organizations.First(o => o.Id == organizationId);
        organization.DefaultObjectStorageId = os1;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = os1;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, pid, os1));
        Assert.Contains(
            "Default object storage cannot be archived. Please assign new default storage before archiving.",
            exception.Message);
    }

    [Fact]
    public async Task Archive_Fails_IfObjectStorageIsAlreadyArchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, pid, archivedOs));
        Assert.Contains($"Object storage with id {archivedOs} is already archived", exception.Message);
    }

    [Fact]
    public async Task Archive_Fails_IfObjectStorageBelongsToOrganization()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, pid, os7));
        Assert.Contains("Organization object storages cannot be updated from the child projects.", exception.Message);
    }

    #endregion

    #region UnarchiveObjectStorage Tests

    [Fact]
    public async Task Unarchive_Success_UnarchivesObjectStorage()
    {
        // Arrange
        var now = DateTime.UtcNow;

        // Act
        var unarchived = await _objectStorageBusiness.UnarchiveObjectStorage(
            uid, organizationId, pid, archivedOs);

        // Assert
        Assert.True(unarchived);
        var unarchivedObjectStorage = await Context.ObjectStorages
            .Where(os => os.Id == archivedOs && os.ProjectId == pid).FirstOrDefaultAsync();
        Assert.NotNull(unarchivedObjectStorage);
        Assert.False(unarchivedObjectStorage.IsArchived);
        Assert.Equal(archivedOs, unarchivedObjectStorage.Id);
        Assert.Equal("Test Object Storage 5", unarchivedObjectStorage.Name);
        Assert.Equal("filesystem", unarchivedObjectStorage.Type);
        Assert.Equal(pid, unarchivedObjectStorage.ProjectId);
        Assert.Equal(organizationId, unarchivedObjectStorage.OrganizationId);
        Assert.True(unarchivedObjectStorage.LastUpdatedAt >= now);
        Assert.Equal(uid, unarchivedObjectStorage.LastUpdatedBy);
    }

    [Fact]
    public async Task Unarchive_Success_UnarchivesObjectStorageInOrganization()
    {
        // Act
        var unarchived = await _objectStorageBusiness.UnarchiveObjectStorage(
            uid, organizationId, null, os8);

        // Assert
        Assert.True(unarchived);
        var unarchivedObjectStorage = await Context.ObjectStorages
            .Where(os => os.Id == os8 && os.OrganizationId == organizationId)
            .FirstOrDefaultAsync();
        Assert.NotNull(unarchivedObjectStorage);
        Assert.Equal(os8, unarchivedObjectStorage.Id);
        Assert.False(unarchivedObjectStorage.IsArchived);
    }

    [Fact]
    public async Task Unarchive_Fails_WhenObjectStorageDoesNotExist()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.UnarchiveObjectStorage(uid, organizationId, pid, archivedOs + 1000));
        Assert.Contains($"Object storage with id {archivedOs + 1000} not found", exception.Message);
    }

    [Fact]
    public async Task Unarchive_Fails_WhenObjectIsAlreadyUnarchived()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _objectStorageBusiness.UnarchiveObjectStorage(uid, organizationId, pid, os1));
        Assert.Contains($"Object storage with id {os1} is not archived", exception.Message);
    }

    #endregion

    #region GetDefaultObjectStorage Tests

    [Fact]
    public async Task GetDefaultObjectStorage_Success_ReturnsDefaultObject()
    {
        // Act

        var organization = Context.Organizations.First(o => o.Id == organizationId);
        organization.DefaultObjectStorageId = os1;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = os1;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var defaultObjectStorage = await _objectStorageBusiness.GetDefaultObjectStorage(
            organizationId, pid);

        // Assert
        Assert.NotNull(defaultObjectStorage);
        Assert.Equal(os1, defaultObjectStorage.Id);
    }

    [Fact]
    public async Task GetDefaultObjectStorage_Success_ReturnsDefaultObjectInOrganization()
    {
        // Act

        var organization = Context.Organizations.First(o => o.Id == organizationId);
        organization.DefaultObjectStorageId = os6;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var defaultObjectStorage = await _objectStorageBusiness.GetDefaultObjectStorage(
            organizationId, null);

        // Assert
        Assert.NotNull(defaultObjectStorage);
        Assert.Equal(os6, defaultObjectStorage.Id);
    }

    [Fact]
    public async Task GetDefaultObjectStorage_Fails_WhenNoDefault()
    {
        // Act & Assert
        var exception =
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                _objectStorageBusiness.GetDefaultObjectStorage(oid3, null));
        Assert.Contains("Default object storage not found", exception.Message);
    }

    [Fact]
    public async Task GetDefaultObjectStorage_Success_ReturnsDefaultObjectInherited()
    {
        // Act
        var organization = Context.Organizations.First(o => o.Id == oid2);
        organization.DefaultObjectStorageId = os10;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid3);
        project.DefaultObjectStorageId = os10;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var defaultObjectStorage = await _objectStorageBusiness.GetDefaultObjectStorage(
            oid2, pid3);

        // Assert
        Assert.NotNull(defaultObjectStorage);
        Assert.Equal(os10, defaultObjectStorage.Id);
    }

    #endregion

    #region SetDefaultObjectStorage Tests

    [Fact]
    public async Task SetDefault_InProject_SetsDefault()
    {
        // Act
        var newDefaultObjectStorage = await _objectStorageBusiness.SetDefaultObjectStorage(
            uid, organizationId, pid, os2);

        // Assert
        Assert.NotNull(newDefaultObjectStorage);
        Assert.Equal(os2, newDefaultObjectStorage.Id);
    }

    [Fact]
    public async Task SetDefault_InOrganization_SetsDefault()
    {
        // Act
        var newDefaultObjectStorage =
            await _objectStorageBusiness.SetDefaultObjectStorage(
                uid, organizationId, null, os7);

        // Assert
        Assert.NotNull(newDefaultObjectStorage);
        Assert.Equal(os7, newDefaultObjectStorage.Id);
    }

    [Fact]
    public async Task ChangeDefault_Fails_WhenObjectStorageDoesNotExist()
    {
        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, pid, os1 + 1000));
        Assert.Contains($"Object storage with id {os1 + 1000} not found", exception.Message);
    }

    #endregion

    #region LastUpdatedBy Tests

    [Fact]
    public async Task CreateObjectStorage_Success_StoresLastUpdatedByUserId()
    {
        // Arrange
        var config = new JsonObject();
        config["mountPath"] = "./test/storage/";
        var testObjectStorage = new ObjectStorage
        {
            Name = "Test Object Storage",
            ProjectId = pid,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(config),
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        // Act
        Context.ObjectStorages.Add(testObjectStorage);
        await Context.SaveChangesAsync();

        // Assert
        var savedObjectStorage = await Context.ObjectStorages.FindAsync(testObjectStorage.Id);
        Assert.NotNull(savedObjectStorage);
        Assert.Equal(uid, savedObjectStorage.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateObjectStorage_Success_NavigationPropertyLoadsUser()
    {
        // Arrange
        var config = new JsonObject();
        config["mountPath"] = "./test/storage2/";
        var testObjectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 12345",
            ProjectId = pid,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(config),
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.ObjectStorages.Add(testObjectStorage);
        await Context.SaveChangesAsync();

        // Act
        var objectStorageWithUser = await Context.ObjectStorages
            .Include(os => os.LastUpdatedByUser)
            .FirstAsync(os => os.Id == testObjectStorage.Id);

        // Assert
        Assert.NotNull(objectStorageWithUser.LastUpdatedByUser);
        Assert.Equal("Test User", objectStorageWithUser.LastUpdatedByUser.Name);
        Assert.Equal("test_user@example.com", objectStorageWithUser.LastUpdatedByUser.Email);
        Assert.Equal(uid, objectStorageWithUser.LastUpdatedBy);
    }

    [Fact]
    public async Task CreateObjectStorage_Success_WithNullLastUpdatedBy()
    {
        // Arrange
        var config = new JsonObject();
        config["mountPath"] = "./test/storage3/";
        var testObjectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 3",
            ProjectId = pid,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(config),
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };

        // Act
        Context.ObjectStorages.Add(testObjectStorage);
        await Context.SaveChangesAsync();

        // Assert
        var savedObjectStorage = await Context.ObjectStorages.FindAsync(testObjectStorage.Id);
        Assert.NotNull(savedObjectStorage);
        Assert.Null(savedObjectStorage.LastUpdatedBy);

        var objectStorageWithUser = await Context.ObjectStorages
            .Include(os => os.LastUpdatedByUser)
            .FirstAsync(os => os.Id == testObjectStorage.Id);

        Assert.Null(objectStorageWithUser.LastUpdatedByUser);
    }

    [Fact]
    public async Task UpdateObjectStorage_Success_UpdatesLastUpdatedByUserId()
    {
        // Arrange
        var config = new JsonObject();
        config["mountPath"] = "./test/storage4/";
        var testObjectStorage = new ObjectStorage
        {
            Name = "Test Object Storage 4",
            ProjectId = pid,
            OrganizationId = organizationId,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(config),
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = null
        };
        Context.ObjectStorages.Add(testObjectStorage);
        await Context.SaveChangesAsync();

        // Act
        testObjectStorage.LastUpdatedBy = uid;
        testObjectStorage.Name = "Updated Name";
        testObjectStorage.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

        Context.ObjectStorages.Update(testObjectStorage);
        await Context.SaveChangesAsync();

        // Assert
        var updatedObjectStorage = await Context.ObjectStorages
            .Include(os => os.LastUpdatedByUser)
            .FirstAsync(os => os.Id == testObjectStorage.Id);

        Assert.Equal(uid, updatedObjectStorage.LastUpdatedBy);
        Assert.NotNull(updatedObjectStorage.LastUpdatedByUser);
        Assert.Equal("Test User", updatedObjectStorage.LastUpdatedByUser.Name);
        Assert.Equal("Updated Name", updatedObjectStorage.Name);
    }

    #endregion

    #region GetDecryptedObjectStorages Tests

    [Fact]
    public async Task GetDecryptedObjectStorages_Success_FiltersByObjectStorageIds()
    {
        // Arrange
        var config1 = new ObjectStorageConfigDto
        {
            MountPath = "./storage1/"
        };
        var config2 = new ObjectStorageConfigDto
        {
            AwsConnectionString = "aws-connection-string"
        };
        var config3 = new ObjectStorageConfigDto
        {
            AzureObjectConfig = new AzureObjectConfigDto
            {
                AzureConnectionString = "azure-connection-string",
                AzureContainerName = "container-name"
            }
        };

        var encryptedConfig1 = _encryptionHelper.SerializeAndEncrypt(config1);
        var encryptedConfig2 = _encryptionHelper.SerializeAndEncrypt(config2);
        var encryptedConfig3 = _encryptionHelper.SerializeAndEncrypt(config3);

        var storage1 = new ObjectStorage
        {
            Name = "Storage 1",
            Type = "filesystem",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig1,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        var storage2 = new ObjectStorage
        {
            Name = "Storage 2",
            Type = "aws_s3",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig2,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        var storage3 = new ObjectStorage
        {
            Name = "Storage 3",
            Type = "azure_object",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig3,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.ObjectStorages.AddRange(storage1, storage2, storage3);
        await Context.SaveChangesAsync();

        // Act
        var result = await _objectStorageBusiness.GetDecryptedObjectStorages(
            null, null, new List<long> { storage1.Id, storage3.Id });

        // Assert
        Assert.Equal(2, result.Count);
        Assert.Contains(result, r => r.Name == "Storage 1");
        Assert.Contains(result, r => r.Name == "Storage 3");
        Assert.DoesNotContain(result, r => r.Name == "Storage 2");
    }

    [Fact]
    public async Task GetDecryptedObjectStorages_Success_DecryptsFilesystemConfigCorrectly()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            MountPath = "./my-test-storage/"
        };
        var encryptedConfig = _encryptionHelper.SerializeAndEncrypt(config);

        var storage = new ObjectStorage
        {
            Name = "Test Storage",
            Type = "filesystem",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.ObjectStorages.Add(storage);
        await Context.SaveChangesAsync();

        // Act
        var decryptedStorage = await _objectStorageBusiness.GetDecryptedObjectStorage(storage.Id);

        // Assert
        Assert.Equal("./my-test-storage/", decryptedStorage.Config.MountPath);
    }

    [Fact]
    public async Task GetDecryptedObjectStorages_Success_DecryptsAwsConfigCorrectly()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            AwsConnectionString = "my-aws-connection-string"
        };
        var encryptedConfig = _encryptionHelper.SerializeAndEncrypt(config);

        var storage = new ObjectStorage
        {
            Name = "AWS Storage",
            Type = "aws_s3",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.ObjectStorages.Add(storage);
        await Context.SaveChangesAsync();

        // Act
        var decryptedStorage = await _objectStorageBusiness.GetDecryptedObjectStorage(storage.Id);

        // Assert
        Assert.Equal("my-aws-connection-string", decryptedStorage.Config.AwsConnectionString);
    }

    [Fact]
    public async Task GetDecryptedObjectStorages_Success_DecryptsAzureConfigCorrectly()
    {
        // Arrange
        var config = new ObjectStorageConfigDto
        {
            AzureObjectConfig = new AzureObjectConfigDto
            {
                AzureConnectionString = "my-azure-connection-string",
                AzureContainerName = "my-container"
            }
        };
        var encryptedConfig = _encryptionHelper.SerializeAndEncrypt(config);

        var storage = new ObjectStorage
        {
            Name = "Azure Storage",
            Type = "azure_object",
            OrganizationId = organizationId,
            ProjectId = null,
            ConfigEncrypted = encryptedConfig,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.ObjectStorages.Add(storage);
        await Context.SaveChangesAsync();

        // Act
        var decryptedStorage = await _objectStorageBusiness.GetDecryptedObjectStorage(storage.Id);

        // Assert
        Assert.NotNull(decryptedStorage.Config.AzureObjectConfig);
        Assert.Equal("my-azure-connection-string",
            decryptedStorage.Config.AzureObjectConfig.AzureConnectionString);
        Assert.Equal("my-container",
            decryptedStorage.Config.AzureObjectConfig.AzureContainerName);
    }

    #endregion


    #region ObjectStorage Cache Tests

    [Fact]
    public async Task GetObjectStorage_CacheMiss_PopulatesCache_WithCorrectEntry()
    {
        var cacheKey = CacheKeys.ObjectStorageStatus(os1);
        var precheck = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.Null(precheck);

        await _objectStorageBusiness.GetObjectStorage(organizationId, pid, os1, true);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task GetObjectStorage_OrgLevelObjectStorage_CachesNullProjectId_NotCallerSuppliedProjectId()
    {
        // os6 is an organization-level object storage (ProjectId == null in the DB). It's reachable via a
        // project-scoped call because the query allows ProjectId == null. The cached entry must reflect the
        // entity's real ProjectId (null) - caching the caller's pid instead would wrongly make an org-wide
        // object storage look scoped to a single project.
        var cacheKey = CacheKeys.ObjectStorageStatus(os6);

        await _objectStorageBusiness.GetObjectStorage(organizationId, pid, os6, true);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task EnsureObjectStorageExistsAsync_CacheMiss_FallsBackToDatabase_AndPopulatesCache()
    {
        var cacheKey = CacheKeys.ObjectStorageStatus(os2);
        Assert.Null(await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey));

        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os2);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task EnsureObjectStorageExistsAsync_NonExistentObjectStorage_IsNeverCached()
    {
        var missingId = os1 + 1000;
        var cacheKey = CacheKeys.ObjectStorageStatus(missingId);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, missingId));
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, missingId));

        Assert.Null(await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(cacheKey));
    }

    [Fact]
    public async Task EnsureObjectStorageExistsAsync_CacheHit_UsesCachedEntry_WithoutQueryingDatabase()
    {
        // os1 is genuinely Active in the DB. Poison the cache with "Deleted" - a status the DB would never
        // produce for os1 right now. If the method trusts the cache it throws; if it falls through to the
        // DB instead, it will not.
        await CacheService.Instance.SetAsync(
            CacheKeys.ObjectStorageStatus(os1),
            new EntityStatusCacheEntry { OrganizationId = organizationId, ProjectId = pid, Status = EntityStatus.Deleted },
            TimeSpan.FromHours(1));

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os1));
    }

    [Fact]
    public async Task EnsureObjectStorageExistsAsync_ScopeMismatch_ThrowsEvenWhenCacheEntryExists()
    {
        // Prime a correct cache entry for os1 scoped to (organizationId, pid).
        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os1);

        // Same objectStorageId, wrong organization - must still be rejected. Proves the scope check is
        // applied to the cached value on every call, not skipped just because the key was found.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, oid2, pid, os1));

        // Same objectStorageId and organization, wrong project - must also be rejected.
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid2, os1));
    }

    [Fact]
    public async Task EnsureObjectStorageExistsAsync_HideArchivedFilter_AppliesToSingleCachedEntry()
    {
        // Prime the cache with the real (Archived) status via a hideArchived:false call.
        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, archivedOs, hideArchived: false);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(archivedOs));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Archived, cached.Status);

        // The SAME cache entry correctly serves both filter variants without a second key or a DB round-trip.
        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, archivedOs, hideArchived: false);
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, archivedOs, hideArchived: true));
    }

    [Fact]
    public async Task DeleteObjectStorage_CachesStatusAsDeleted()
    {
        // Regression test: Delete must not derive Status from IsArchived (which is always false here,
        // since delete is blocked on already-archived rows) - it must write Deleted explicitly.
        await _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, pid, os2);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(os2));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Deleted, cached.Status);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
    }

    [Fact]
    public async Task DeleteObjectStorage_DeletedCacheEntry_CausesExistenceCheckToThrow()
    {
        await _objectStorageBusiness.DeleteObjectStorage(uid, organizationId, null, os7);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os7));
    }

    [Fact]
    public async Task ArchiveObjectStorage_UpdatesCacheStatus_ToArchived()
    {
        await _objectStorageBusiness.ArchiveObjectStorage(uid, organizationId, pid, os2);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(os2));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Archived, cached.Status);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os2, hideArchived: true));
        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, os2, hideArchived: false);
    }

    [Fact]
    public async Task UnarchiveObjectStorage_UpdatesCacheStatus_ToActive()
    {
        await _objectStorageBusiness.UnarchiveObjectStorage(uid, organizationId, pid, archivedOs);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(archivedOs));
        Assert.NotNull(cached);
        Assert.Equal(EntityStatus.Active, cached.Status);

        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, archivedOs, hideArchived: true);
    }

    [Fact]
    public async Task CreateObjectStorage_PopulatesCache_Immediately()
    {
        var config = new ObjectStorageConfigDto { MountPath = "./cache-test-storage/" };
        var dto = new CreateObjectStorageRequestDto { Name = "Cache Test", Config = config };

        var created = await _objectStorageBusiness.CreateObjectStorage(uid, organizationId, pid, dto);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(created.Id));
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);

        // A subsequent existence check should not need to touch the DB to succeed.
        await ExistenceHelper.EnsureObjectStorageExistsAsync(Context, organizationId, pid, created.Id);
    }

    [Fact]
    public async Task UpdateObjectStorage_RefreshesCache_WithEntityScope_NotCallerProjectIdParam()
    {
        // os7 is org-level (ProjectId == null); update it via an org-scoped call (projectId: null) and
        // confirm the cache reflects that, not some stale/incorrect scope.
        var dto = new UpdateObjectStorageRequestDto { Name = "Updated Via Cache Test" };

        await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, null, os7, dto);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(os7));
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
        Assert.Equal(EntityStatus.Active, cached.Status);
    }

    [Fact]
    public async Task GetDefaultObjectStorage_InheritedFromOrganization_CachesEntityScope_NotProjectParam()
    {
        // os10 is an org-wide default (ProjectId == null) under oid2, retrieved here via a project-scoped
        // call (pid3). The cached entry must reflect the entity's real scope (org-wide / ProjectId == null),
        // not the pid3 the caller passed in to reach it through inheritance.
        var organization = Context.Organizations.First(o => o.Id == oid2);
        organization.DefaultObjectStorageId = os10;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(p => p.Id == pid3);
        project.DefaultObjectStorageId = os10;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        await _objectStorageBusiness.GetDefaultObjectStorage(oid2, pid3);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(os10));
        Assert.NotNull(cached);
        Assert.Equal(oid2, cached.OrganizationId);
        Assert.Null(cached.ProjectId);
    }

    [Fact]
    public async Task SetDefaultObjectStorage_PopulatesCache_WithEntityScope()
    {
        await _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, pid, os2);

        var cached = await CacheService.Instance.GetAsync<EntityStatusCacheEntry>(CacheKeys.ObjectStorageStatus(os2));
        Assert.NotNull(cached);
        Assert.Equal(organizationId, cached.OrganizationId);
        Assert.Equal(pid, cached.ProjectId);
    }

    #endregion

    #region DefaultObjectStorage Caching Tests

    [Fact]
    public async Task SetDefault_InOrganization_CachesObjectStorageId()
    {
        // Act
        await _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, null, os7);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultObjectStorage(organizationId);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(os7, cached.Value);
    }

    [Fact]
    public async Task SetDefault_InProject_CachesObjectStorageId()
    {
        // Act
        await _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, pid, os2);

        // Assert
        var cacheKey = CacheKeys.ProjectDefaultObjectStorage(pid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(os2, cached.Value);
    }

    [Fact]
    public async Task SetDefault_CalledTwice_OverwritesCachedObjectStorageId()
    {
        // Act
        await _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, null, os7);
        await _objectStorageBusiness.SetDefaultObjectStorage(uid, organizationId, null, os9);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultObjectStorage(organizationId);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(os9, cached.Value);
    }

    [Fact]
    public async Task SetDefault_InProject_DoesNotOverwriteOrganizationCache()
    {
        // Arrange
        var organizationCacheKey =
            CacheKeys.OrganizationDefaultObjectStorage(organizationId);
        var projectCacheKey =
            CacheKeys.ProjectDefaultObjectStorage(pid);

        await CacheService.Instance.SetAsync(
            organizationCacheKey,
            os7,
            TimeSpan.FromMinutes(2));

        await CacheService.Instance.DeleteAsync(projectCacheKey);

        try
        {
            // Act
            await _objectStorageBusiness.SetDefaultObjectStorage(
                uid,
                organizationId,
                pid,
                os2);

            // Assert
            var cachedOrganizationId =
                await CacheService.Instance.GetAsync<long?>(
                    organizationCacheKey);
            var cachedProjectId =
                await CacheService.Instance.GetAsync<long?>(
                    projectCacheKey);

            Assert.Equal(os7, cachedOrganizationId);
            Assert.Equal(os2, cachedProjectId);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(organizationCacheKey);
            await CacheService.Instance.DeleteAsync(projectCacheKey);
        }
    }

    [Fact]
    public async Task Create_WithDefaultTrue_InOrganization_CachesObjectStorageId()
    {
        // Arrange
        var config = new ObjectStorageConfigDto { MountPath = "./cache-test-org/" };
        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Cache Default Org",
            Config = config,
            Default = true
        };

        // Act
        var created = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, null, dto, createContainer: false);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultObjectStorage(organizationId);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(created.Id, cached.Value);
    }

    [Fact]
    public async Task Create_WithDefaultTrue_InProject_CachesObjectStorageId()
    {
        // Arrange
        var config = new ObjectStorageConfigDto { MountPath = "./cache-test-project/" };
        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Cache Default Project",
            Config = config,
            Default = true
        };

        // Act
        var created = await _objectStorageBusiness.CreateObjectStorage(
            uid, organizationId, pid2, dto, createContainer: false);

        // Assert
        var cacheKey = CacheKeys.ProjectDefaultObjectStorage(pid2);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(created.Id, cached.Value);
    }

    [Fact]
    public async Task Create_WithDefaultFalse_DoesNotWriteCache()
    {
        // Arrange
        var cacheKey =
            CacheKeys.OrganizationDefaultObjectStorage(organizationId);

        await CacheService.Instance.DeleteAsync(cacheKey);

        var dto = new CreateObjectStorageRequestDto
        {
            Name = "Nondefault Organization Storage",
            Config = new ObjectStorageConfigDto
            {
                MountPath = "./cache-test-nondefault/"
            },
            Default = false
        };

        try
        {
            // Act
            await _objectStorageBusiness.CreateObjectStorage(
                uid,
                organizationId,
                null,
                dto,
                createContainer: false);

            // Assert
            Assert.Null(
                await CacheService.Instance.GetAsync<long?>(cacheKey));
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task Update_WithDefaultTrue_InOrganization_CachesObjectStorageId()
    {
        // Arrange
        var dto = new UpdateObjectStorageRequestDto { Name = "Updated Org Default", Default = true };

        // Act
        await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, null, os7, dto);

        // Assert
        var cacheKey = CacheKeys.OrganizationDefaultObjectStorage(organizationId);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(os7, cached.Value);
    }

    [Fact]
    public async Task Update_WithDefaultTrue_InProject_CachesObjectStorageId()
    {
        // Arrange
        var dto = new UpdateObjectStorageRequestDto { Name = "Updated Project Default", Default = true };

        // Act
        await _objectStorageBusiness.UpdateObjectStorage(uid, organizationId, pid, os2, dto);

        // Assert
        var cacheKey = CacheKeys.ProjectDefaultObjectStorage(pid);
        var cached = await CacheService.Instance.GetAsync<long?>(cacheKey);
        Assert.NotNull(cached);
        Assert.Equal(os2, cached.Value);
    }

    [Fact]
    public async Task Update_WithDefaultFalse_DoesNotOverwriteExistingCache()
    {
        // Arrange
        var cacheKey =
            CacheKeys.OrganizationDefaultObjectStorage(organizationId);

        await CacheService.Instance.SetAsync(
            cacheKey,
            os9,
            TimeSpan.FromMinutes(2));

        var dto = new UpdateObjectStorageRequestDto
        {
            Name = "Not Default",
            Default = false
        };

        try
        {
            // Act
            await _objectStorageBusiness.UpdateObjectStorage(
                uid,
                organizationId,
                null,
                os7,
                dto);

            // Assert
            var cached =
                await CacheService.Instance.GetAsync<long?>(cacheKey);

            Assert.Equal(os9, cached);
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
        var cacheKey =
            CacheKeys.OrganizationDefaultObjectStorage(organizationId);

        await _objectStorageBusiness.SetDefaultObjectStorage(
            uid,
            organizationId,
            null,
            os7);

        await CacheService.Instance.DeleteAsync(cacheKey);

        try
        {
            // Act
            var result =
                await _objectStorageBusiness.GetDefaultObjectStorage(
                    organizationId,
                    null);

            // Assert
            var cached =
                await CacheService.Instance.GetAsync<long?>(cacheKey);

            Assert.Equal(os7, result.Id);
            Assert.Equal(os7, cached);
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
        var cacheKey = CacheKeys.ProjectDefaultObjectStorage(pid);

        await _objectStorageBusiness.SetDefaultObjectStorage(
            uid,
            organizationId,
            pid,
            os2);

        await CacheService.Instance.DeleteAsync(cacheKey);

        try
        {
            // Act
            var result =
                await _objectStorageBusiness.GetDefaultObjectStorage(
                    organizationId,
                    pid);

            // Assert
            var cached =
                await CacheService.Instance.GetAsync<long?>(cacheKey);

            Assert.Equal(os2, result.Id);
            Assert.Equal(os2, cached);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    [Fact]
    public async Task GetDefault_InOrganization_CacheHit_UsesCachedObjectStorageId()
    {
        // Arrange
        var cacheKey =
            CacheKeys.OrganizationDefaultObjectStorage(organizationId);

        // Establish os7 as the database value.
        await _objectStorageBusiness.SetDefaultObjectStorage(
            uid,
            organizationId,
            null,
            os7);

        // Deliberately cache a different valid value.
        await CacheService.Instance.SetAsync(
            cacheKey,
            os9,
            TimeSpan.FromMinutes(2));

        try
        {
            // Act
            var result =
                await _objectStorageBusiness.GetDefaultObjectStorage(
                    organizationId,
                    null);

            // Assert
            Assert.Equal(os9, result.Id);
        }
        finally
        {
            await CacheService.Instance.DeleteAsync(cacheKey);
        }
    }

    #endregion
}