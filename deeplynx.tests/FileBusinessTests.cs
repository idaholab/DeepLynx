using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.BigData;
using deeplynx.helpers.Cache;
using deeplynx.helpers.Hubs;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Record = deeplynx.datalayer.Models.Record;
using Microsoft.AspNetCore.DataProtection;

namespace deeplynx.tests;

[Collection("Test Suite Collection")]
public class FileBusinessTests : IntegrationTestBase
{
    private readonly Mock<IFileBusiness> _innerFileBusiness = null!;
    private readonly string _orgDefaultDirectory = Path.Combine(Path.GetTempPath(), "OrgDefaultStorage");
    private readonly string _testDirectory = Path.Combine(Path.GetTempPath(), "FileBusinessChunkedTests");
    private ClassBusiness _classBusiness = null!;
    private DataSourceBusiness _dataSourceBusiness = null!;
    private Mock<IFileBusiness> _mockFileAzureBusiness;
    private Mock<IEdgeBusiness> _edgeBusiness = null!;
    private EventBusiness _eventBusiness = null!;
    private UserBusiness _userBusiness = null!;
    private FileBusiness _fileBusiness = null!;
    private Mock<IFileBusinessFactory> _fileBusinessFactory = null!;
    private BulkCopyUpsertExecutor _mockBulkCopyExecutor = null!;
    private Mock<IHubContext<EventNotificationHub>> _mockHubContext = null!;
    private Mock<ILogger<NotificationBusiness>> _mockNotificationLogger = null!;
    private Mock<ILogger<OlapBusiness>> _mockTimeseriesLogger = null!;
    private Mock<ILogger<RecordBusiness>> _mockRecordLogger = null!;
    private INotificationBusiness _notificationBusiness = null!;
    private IObjectStorageBusiness _objectStorageBusiness = null!;
    private RecordBusiness _recordBusiness = null!;
    private OlapBusiness _olapBusiness = null!;
    private Mock<IRelationshipBusiness> _relationshipBusiness = null!;
    private Mock<IAdminService> _mockAdminService = null!;
    private SensitivityLabelBusiness _sensitivityLabelBusiness = null!;
    private ISensitivityLabelService _sensitivityLabelService = null!;
    private TagBusiness _tagBusiness = null!;
    private Mock<IInsightBusiness> _insightBusiness = null!;
    private Mock<IProjectRolePermissionService> _mockPermissionService = null!;
    private Mock<IProvenanceBusiness> _provenanceBusiness = null!;
    private EncryptionHelper _encryptionHelper = null!;
    private ObjectStorageConfigDto _osConfig = null!;
    private ITimeLimitedDataProtector _downloadProtector = null!;
    private SensitivityLabelGrantBusiness _sensitivityLabelGrantBusiness = null!; 
    public long did; // datasource ID
    public long oid; // organization ID
    public long osid; // object storage ID
    public long pid; // project ID
    public long uid; // user ID
    const long currentUserId = 1;
    private const string CsvHeaders = "timestamp,sensor_id,value,temperature,pressure";

    public FileBusinessTests(TestSuiteFixture fixture) : base(fixture)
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
        Directory.CreateDirectory(_testDirectory);
        Directory.CreateDirectory(_orgDefaultDirectory);

        _mockHubContext = new Mock<IHubContext<EventNotificationHub>>();
        _edgeBusiness = new Mock<IEdgeBusiness>();
        _relationshipBusiness = new Mock<IRelationshipBusiness>();
        _mockNotificationLogger = new Mock<ILogger<NotificationBusiness>>();
        _mockAdminService = new Mock<IAdminService>();
        _mockPermissionService = new Mock<IProjectRolePermissionService>();
        _mockTimeseriesLogger = new Mock<ILogger<OlapBusiness>>();
        _notificationBusiness =
            new NotificationBusiness(Context, _mockNotificationLogger.Object, _mockHubContext.Object);
        _mockBulkCopyExecutor = new BulkCopyUpsertExecutor();
        _eventBusiness = new EventBusiness(Context, _notificationBusiness, _mockBulkCopyExecutor);

        _insightBusiness = new Mock<IInsightBusiness>();
        _fileBusinessFactory = new Mock<IFileBusinessFactory>();
        _provenanceBusiness = new Mock<IProvenanceBusiness>();

        _mockRecordLogger = new Mock<ILogger<RecordBusiness>>();

        _dataSourceBusiness = new DataSourceBusiness(Context, _edgeBusiness.Object, _recordBusiness,
            _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object);
        _mockFileAzureBusiness = new Mock<IFileBusiness>();
        _objectStorageBusiness = new ObjectStorageBusiness(Context, _encryptionHelper, _mockFileAzureBusiness.Object, new Mock<IServiceProvider>().Object);

        _tagBusiness = new TagBusiness(Context, _eventBusiness, _mockPermissionService.Object, _mockAdminService.Object);
        _userBusiness = new UserBusiness(Context);
        _sensitivityLabelGrantBusiness = new SensitivityLabelGrantBusiness(Context, _sensitivityLabelService);
        _sensitivityLabelBusiness = new SensitivityLabelBusiness(Context, _eventBusiness, _userBusiness, _sensitivityLabelGrantBusiness);
        _sensitivityLabelService = new SensitivityLabelService(Context);
        _recordBusiness = new RecordBusiness(
            Context,
            _eventBusiness,
            _mockBulkCopyExecutor,
            _tagBusiness,
            _sensitivityLabelBusiness,
            _sensitivityLabelService,
            _provenanceBusiness.Object,
            _mockRecordLogger.Object, _objectStorageBusiness, _fileBusinessFactory.Object);

        _olapBusiness = new OlapBusiness(Context, _recordBusiness, _objectStorageBusiness, _mockTimeseriesLogger.Object);
        _classBusiness = new ClassBusiness(Context,
        _recordBusiness,
        _relationshipBusiness.Object,
        _eventBusiness,
        _mockPermissionService.Object,
        _mockAdminService.Object,
            new Mock<IMessagePublisher>().Object);

        var protectProvider = new EphemeralDataProtectionProvider();
        _downloadProtector = protectProvider
            .CreateProtector(RecordUrlHelper.DownloadProtector)
            .ToTimeLimitedDataProtector();
        var realFileFilesystemBusiness =
            new FileFilesystemBusiness(Context, _objectStorageBusiness, _classBusiness, _recordBusiness, protectProvider);

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(realFileFilesystemBusiness);
        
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
            protectProvider        );
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        var user = new User
        {
            Name = "Test User",
            Email = "test_chunked@example.com",
            Password = "test_password",
            IsArchived = false
        };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        uid = user.Id;

        var organization = new Organization { Name = "Test Organization" };
        Context.Organizations.Add(organization);
        await Context.SaveChangesAsync();
        oid = organization.Id;

        var project = new Project { Name = "Test Project", OrganizationId = oid };
        Context.Projects.Add(project);
        await Context.SaveChangesAsync();
        pid = project.Id;

        var dataSource = new DataSource
        {
            Name = "Test Data Source",
            Description = "Test data source for chunked upload tests",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid,
            Default = true
        };
        Context.DataSources.Add(dataSource);
        await Context.SaveChangesAsync();
        did = dataSource.Id;

        _osConfig = new ObjectStorageConfigDto
        {
            MountPath = _testDirectory
        };

        var objectStorage = new ObjectStorage
        {
            Name = "Test Object Storage",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(_osConfig),
        };

        Context.ObjectStorages.Add(objectStorage);
        await Context.SaveChangesAsync();
        osid = objectStorage.Id;

        project.DefaultObjectStorageId = osid;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        organization.DefaultObjectStorageId = osid;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var testClass = new Class
        {
            Name = "File",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        var testClass2 = new Class
        {
            Name = "Report",
            ProjectId = pid,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            OrganizationId = oid
        };
        Context.Classes.AddRange(testClass, testClass2);
        await Context.SaveChangesAsync();
    }


    public override Task DisposeAsync()
    {
        if (Directory.Exists(_testDirectory)) Directory.Delete(_testDirectory, true);
        if (Directory.Exists(_orgDefaultDirectory)) Directory.Delete(_orgDefaultDirectory, true);

        return base.DisposeAsync();
    }

    #region Helpers


    private static FormFile CreateMockFile(string fileName, string content)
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

    private IFormFile CreateFormFile(string content)
    {
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        return new FormFile(ms, 0, ms.Length, "chunk", "chunk.part")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/octet-stream"
        };
    }

    private IFormFile CreateFormFileFromBytes(byte[] data)
    {
        var ms = new MemoryStream(data);
        return new FormFile(ms, 0, data.Length, "chunk", "chunk.part")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/octet-stream"
        };
    }

    private async Task<Record> CreateBackfillFileRecord(
        string fileName,
        string content,
        long objectStorageId,
        bool isArchived = false)
    {
        var filePath = Path.Combine(_testDirectory, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        await File.WriteAllTextAsync(filePath, content);

        var record = new Record
        {
            Name = fileName,
            Description = fileName,
            ClassId = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid).Id,
            DataSourceId = did,
            ProjectId = pid,
            OrganizationId = oid,
            OriginalId = Guid.NewGuid().ToString(),
            Properties = "{}",
            Uri = filePath,
            ObjectStorageId = objectStorageId,
            FileSize = null,
            IsArchived = isArchived,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        return record;
    }

    #endregion

    #region GenerateDownloadUrl Tests

    [Fact]
    public async Task GenerateDownloadUrl_Success_ReturnsValidSasUri()
    {
        // Arrange
        var mockFile = CreateMockFile("mock_valid_sas.txt", "MOCK CONTENT");

        // Upload file first
        var recordDto = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, mockFile);

        var filesystem = _fileBusinessFactory.Object.CreateFileBusiness("filesystem");

        // Act
        var result = await filesystem.GenerateDownloadUrl(
            recordDto, _osConfig, expirationHours: 1, directUrl: "https://example.com");

        // Assert
        Assert.NotNull(result);
        Assert.StartsWith("https://example.com?token=", result);
    }

    [Fact]
    public async Task GenerateDownloadUrl_Success_ValidatesToken()
    {
        // Arrange
        var mockFile = CreateMockFile("mock_valid_sas.txt", "MOCK CONTENT");

        // Upload file first
        var recordDto = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, mockFile);

        var filesystem = _fileBusinessFactory.Object.CreateFileBusiness("filesystem");

        // Act
        var result = await filesystem.GenerateDownloadUrl(
            recordDto, _osConfig, expirationHours: 1, directUrl: "https://example.com");

        var token = result.Split("https://example.com?token=")[1];

        // Assert
        Assert.NotNull(result);
        Assert.True(RecordUrlHelper.IsValidToken(_downloadProtector, token, recordDto.Id));
    }

    [Fact]
    public async Task GenerateDownloadUrl_Failure_ValidatesTokenModified()
    {
        // Arrange
        var mockFile = CreateMockFile("mock_valid_sas.txt", "MOCK CONTENT");

        // Upload file first
        var recordDto = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, mockFile);

        var filesystem = _fileBusinessFactory.Object.CreateFileBusiness("filesystem");

        // Act
        var result = await filesystem.GenerateDownloadUrl(
            recordDto, _osConfig, expirationHours: 1, directUrl: "https://example.com");

        var token = "MODIFIED" + result.Split("https://example.com?token=")[1];

        // Assert
        Assert.NotNull(result);
        Assert.False(RecordUrlHelper.IsValidToken(_downloadProtector, token, recordDto.Id));
    }

    [Fact]
    public async Task GenerateDownloadUrl_Failure_ValidatesTokenRecordDifferent()
    {
        // Arrange
        var mockFile = CreateMockFile("mock_valid_sas.txt", "MOCK CONTENT");

        // Upload file first
        var recordDto = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, mockFile);

        var filesystem = _fileBusinessFactory.Object.CreateFileBusiness("filesystem");

        // Act
        var result = await filesystem.GenerateDownloadUrl(
            recordDto, _osConfig, expirationHours: 1, directUrl: "https://example.com");

        var token = result.Split("https://example.com?token=")[1];

        // Assert
        Assert.NotNull(result);
        Assert.False(RecordUrlHelper.IsValidToken(_downloadProtector, token, recordDto.Id + 1));
    }

    #endregion

    #region UploadFile Tests

    [Fact]
    public async Task UploadFile_WithSpecificObjectStorageId_UsesSpecifiedStorage()
    {
        // Arrange
        var content = "Test file with specific storage";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "specific-storage.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act: Upload with explicit objectStorageId
        var result = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            osid, // Explicitly specify project storage
            file
        );

        // Assert
        Assert.NotNull(result);
        Assert.Equal("specific-storage.txt", result.Name);
        Assert.Equal(osid, result.ObjectStorageId); // Should use specified storage
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_testDirectory), "File should be in project directory");
    }

    [Fact]
    public async Task UploadFile_WithOrgLevelObjectStorageId_UsesOrgStorage()
    {
        // Arrange: Create org-level storage
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Level Storage",
            ProjectId = null, // Org-level storage
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();
        var orgOsId = orgObjectStorage.Id;

        var content = "Test file in org storage";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "org-storage-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act: Explicitly specify org-level storage
        var result = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            orgOsId, // Explicitly use org storage
            file
        );

        // Assert
        Assert.NotNull(result);
        Assert.Equal("org-storage-file.txt", result.Name);
        Assert.Equal(orgOsId, result.ObjectStorageId);
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_orgDefaultDirectory),
            $"File should be in org directory. Actual: {result.Uri}");
        Assert.False(result.Uri.Contains(_testDirectory),
            $"File should NOT be in project directory. Actual: {result.Uri}");
    }

    [Fact]
    public async Task UploadFile_WithProjectStorageId_IgnoresOrgDefault()
    {
        // Arrange: Create org default
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        var content = "Explicit project storage";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "explicit-project.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act: Explicitly specify project storage even though org default exists
        var result = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            osid, // Explicitly use project storage
            file
        );

        // Assert: Should use project storage, not org default
        Assert.NotNull(result);
        Assert.Equal(osid, result.ObjectStorageId);
        Assert.True(result.Uri.Contains(_testDirectory),
            "Should use specified project storage, not org default");
        Assert.False(result.Uri.Contains(_orgDefaultDirectory));
    }

    [Fact]
    public async Task UploadFile_WithNonDefaultStorageId_UsesSpecifiedStorage()
    {
        // Arrange: Create a second project-level storage (not default)
        var secondaryOsConfig = new ObjectStorageConfigDto
        {
            MountPath = Path.Combine(Path.GetTempPath(), "SecondaryStorage")
        };

        var secondaryObjectStorage = new ObjectStorage
        {
            Name = "Secondary Project Storage",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(secondaryOsConfig),
        };

        Context.ObjectStorages.Add(secondaryObjectStorage);
        await Context.SaveChangesAsync();
        var secondaryOsId = secondaryObjectStorage.Id;

        // Create the directory
        var secondaryDir = Path.Combine(Path.GetTempPath(), "SecondaryStorage");
        Directory.CreateDirectory(secondaryDir);

        try
        {
            var content = "Non-default storage file";
            var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
            var file = new FormFile(ms, 0, ms.Length, "file", "secondary-storage.txt")
            {
                Headers = new HeaderDictionary(),
                ContentType = "text/plain"
            };

            // Act: Explicitly use non-default storage
            var result = await _fileBusiness.UploadFile(
                uid,
                oid,
                pid,
                did,
                secondaryOsId, // Use non-default storage
                file
            );

            // Assert
            Assert.NotNull(result);
            Assert.Equal(secondaryOsId, result.ObjectStorageId);
            Assert.True(result.Uri.Contains("SecondaryStorage"),
                $"Should use secondary storage. Actual: {result.Uri}");
            Assert.False(result.Uri.Contains(_testDirectory));
            Assert.False(result.Uri.Contains(_orgDefaultDirectory));
        }
        finally
        {
            // Cleanup secondary directory
            if (Directory.Exists(secondaryDir)) Directory.Delete(secondaryDir, true);
        }
    }

    [Fact]
    public async Task UploadFile_WithInvalidObjectStorageId_ThrowsException()
    {
        // Arrange
        var content = "Test file";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "invalid-storage.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var invalidStorageId = 99999L; // Non-existent ID

        // Act & Assert
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, invalidStorageId, file)
        );

        Assert.Contains("not found", exception.Message);
    }

    [Fact]
    public async Task UploadFile_WithStorageFromDifferentOrg_ThrowsException()
    {
        // Arrange: Create storage for a different organization
        var otherOrg = new Organization { Name = "Other Organization" };
        Context.Organizations.Add(otherOrg);
        await Context.SaveChangesAsync();

        var otherOrgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _testDirectory
        };

        var otherOrgStorage = new ObjectStorage
        {
            Name = "Other Org Storage",
            ProjectId = null,
            OrganizationId = otherOrg.Id, // Different org
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(otherOrgOsConfig),
        };

        Context.ObjectStorages.Add(otherOrgStorage);
        await Context.SaveChangesAsync();

        var content = "Test file";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "wrong-org.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act & Assert: Should not be able to use storage from different org
        var exception = await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, otherOrgStorage.Id, file)
        );

        Assert.Contains("does not exist", exception.Message);
    }

    [Fact]
    public async Task UploadFile_MultipleFilesWithDifferentStorages_WorksCorrectly()
    {
        // Arrange: Create org storage
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Storage",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();
        var orgOsId = orgObjectStorage.Id;

        // Upload file 1 to project storage
        var content1 = "File in project storage";
        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content1));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "file1.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var result1 = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);

        // Upload file 2 to org storage
        var content2 = "File in org storage";
        var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(content2));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "file2.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var result2 = await _fileBusiness.UploadFile(uid, oid, pid, did, orgOsId, file2);

        // Assert: Both files should be in their respective storages
        Assert.NotNull(result1);
        Assert.Equal(osid, result1.ObjectStorageId);
        Assert.True(result1.Uri.Contains(_testDirectory));
        Assert.True(File.Exists(result1.Uri));

        Assert.NotNull(result2);
        Assert.Equal(orgOsId, result2.ObjectStorageId);
        Assert.True(result2.Uri.Contains(_orgDefaultDirectory));
        Assert.True(File.Exists(result2.Uri));
    }

    [Fact]
    public async Task UploadFile_CustomMetadata_WorksCorrectly()
    {
        // Arrange: Create org storage
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        // Upload file to project storage
        var content1 = "File in project storage";
        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content1));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "file1.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId"
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        var result1 = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1, null, metadataFile);

        // Assert
        Assert.NotNull(result1);
        Assert.Equal(osid, result1.ObjectStorageId);
        Assert.True(result1.Uri.Contains(_testDirectory));
        Assert.True(File.Exists(result1.Uri));
        Assert.Equal(metadata.Name, result1.Name);
        Assert.Equal(metadata.Description, result1.Description);
        Assert.Equal(metadata.OriginalId, result1.OriginalId);
    }

    [Fact]
    public async Task UploadFile_MetadataWithoutOriginalId_UsesGeneratedGuid()
    {
        // Arrange
        var content = "File without explicit OriginalId";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "no-original-id.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Metadata deliberately omits OriginalId, which is now optional
        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "No OriginalId",
            Description = "Should fall back to generated guid",
            Properties = new JsonObject { ["Name"] = "Name" }
            // OriginalId intentionally not set
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(metadata.Name, result.Name);
        Assert.Equal(metadata.Description, result.Description);
        Assert.False(string.IsNullOrWhiteSpace(result.OriginalId));
        Assert.True(Guid.TryParse(result.OriginalId, out _), "OriginalId should be a generated GUID when not provided");
    }

    [Fact]
    public async Task UploadFile_MetadataFileMissingRequiredFields_ThrowsValidationException()
    {
        // Arrange
        var content = "File in project storage";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "file1.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Metadata missing required fields: Description, Properties, OriginalId
        var incompleteMetadata = new
        {
            Name = "Only Name Provided"
        };

        var metadataJson = JsonSerializer.Serialize(incompleteMetadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ValidationException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile));
    }

    [Fact]
    public async Task UploadFile_CsvFile_AssignsTimeseriesClassAndExtractsColumns()
    {
        // Arrange
        var csvContent = "timestamp,temperature,humidity\n2024-01-01,22.5,60.1\n2024-01-02,23.0,58.3";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
        var file = new FormFile(ms, 0, ms.Length, "file", "sensor-data.csv")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Assert: Class should be upgraded to Timeseries
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("Timeseries", resultClass.Name);

        // Assert: Columns should be present in the properties JSON
        Assert.NotNull(result.Properties);
        var properties = JsonNode.Parse(result.Properties)?.AsObject();
        Assert.NotNull(properties);

        var columnsArray = properties!["columns"]?.AsArray();
        Assert.NotNull(columnsArray);
        Assert.NotEmpty(columnsArray);
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "timestamp");
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "temperature");
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "humidity");
    }

    [Fact]
    public async Task UploadFile_NonTabularFile_KeepsFileClassAndHasNoColumns()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Assert: Class should remain "File" and no columns should be written to properties
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("File", resultClass.Name);

        if (result.Properties != null)
        {
            var properties = JsonNode.Parse(result.Properties)?.AsObject();
            Assert.Null(properties?["columns"]);
        }
    }

    [Fact]
    public async Task UploadFile_CsvOnlyWhitespace_KeepsFileClass()
    {
        // Arrange: Empty CSV produces no parseable headers,
        // so ExtractTabularColumns should return null/empty and the class should stay "File"
        var csvContent = "                                                         " +
                         "            \n                                                      " +
                         "                                                                    " +
                         "                                                                    " +
                         "                                                                     " +
                         "                                  ";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
        var file = new FormFile(ms, 0, ms.Length, "file", "empty-headers.csv")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Assert: Without extractable columns the record should fall back to "File"
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("File", resultClass.Name);

        if (result.Properties != null)
        {
            var properties = JsonNode.Parse(result.Properties)?.AsObject();
            Assert.Null(properties?["columns"]);
        }
    }

    [Fact]
    public async Task UploadFile_CsvFile_MetadataClassIdOverridesTimeseriesClass()
    {
        // Arrange: A CSV that would normally resolve to Timeseries, but explicit metadata
        // supplies a ClassId which takes precedence via the null-coalescing assignment
        var csvContent = "id,value\n1,100\n2,200";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
        var file = new FormFile(ms, 0, ms.Length, "file", "data.csv")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = fileClass.Id,
            ClassName = fileClass.Name
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert: Explicit ClassId in metadata wins over the Timeseries upgrade
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task UploadFile_MetadataFileWithTags_AttachesTagsToRecord()
    {
        // Arrange
        var ms = new MemoryStream(Encoding.UTF8.GetBytes("hello world"));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Tagged File",
            Description = "File with tags supplied via metadata file",
            Properties = new JsonObject(),
            OriginalId = "tagged-file-original-id",
            Tags = new List<string> { "Tag1", "Tag2" }
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert: Tags from the metadata file are attached to the created record
        Assert.NotNull(result);
        Assert.Equal(new[] { "Tag1", "Tag2" }, result.Tags.Select(tag => tag.Name).OrderBy(name => name));
    }

    [Fact]
    public async Task UploadFile_CsvFile_ColumnsAreMergedWithExistingMetadataProperties()
    {
        // Arrange: Metadata carries pre-existing properties; columns should be added alongside them
        var csvContent = "voltage,current\n5.0,1.2\n3.3,0.8";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(csvContent));
        var file = new FormFile(ms, 0, ms.Length, "file", "measurements.csv")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Measurements",
            Description = "Electrical measurements",
            Properties = new JsonObject { ["source"] = "lab-bench-1" },
            OriginalId = "measurements-001"
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert: Both the original metadata property and the extracted columns should be present
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("Timeseries", resultClass.Name);

        Assert.NotNull(result.Properties);
        var properties = JsonNode.Parse(result.Properties)?.AsObject();
        Assert.NotNull(properties);
        Assert.NotNull(properties!["columns"]);
        Assert.Equal("lab-bench-1", properties["source"]!.GetValue<string>());
    }

    [Fact]
    public async Task UploadFile_MetadataNoClassInformation_ReturnsDefault()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id"
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task UploadFile_MetadataOnlyClassId_ReturnsCorrectClass()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = fileClass.Id
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task UploadFile_MetadataOnlyClassName_ReturnsCorrectClass()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task UploadFile_MetadataClassInformation_ReturnsCorrectClass()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass.Id
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task UploadFile_MetadataMismatchingClassInformation_ThrowsArgumentException()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);
        var fileClass2 = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass2.Id
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile));
    }

    [Fact]
    public async Task UploadFile_MetadataInvalidClassId_ThrowsKeyNotFoundException()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile));
    }

    [Fact]
    public async Task UploadFile_MetadataInvalidClassIdAndName_ThrowsKeyNotFoundException()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4,
            ClassName = fileClass.Name
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile));
    }

    [Fact]
    public async Task UploadFile_MetadataInvalidClassName_CreatesNewClass()
    {
        // Arrange
        var content = "This is a plain text document, not tabular data.";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "notes.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = "Bob",
        };

        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var result = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file, null, metadataFile);

        // Assert
        var fileClass = Context.Classes.First(c => c.Name == "Bob" && c.ProjectId == pid);
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    #endregion

    #region UpdateFile Tests

    [Fact]
    public async Task UpdateFile_UsesRecordObjectStorage()
    {
        // Arrange: First upload a file
        var content = "Original content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "update-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var originalRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Now update it
        var newContent = "Updated content";
        var newMs = new MemoryStream(Encoding.UTF8.GetBytes(newContent));
        var newFile = new FormFile(newMs, 0, newMs.Length, "file", "updated.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act: UpdateFile should use the record's stored objectStorageId
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, originalRecord.Id, newFile);

        // Assert
        Assert.NotNull(updatedRecord);
        Assert.Equal("updated.txt", updatedRecord.Name);
        Assert.Equal(osid, updatedRecord.ObjectStorageId);
        Assert.True(File.Exists(updatedRecord.Uri));

        var savedContent = await File.ReadAllTextAsync(updatedRecord.Uri);
        Assert.Equal(newContent, savedContent);
    }

    [Fact]
    public async Task UpdateFile_WithFilesystemHashing_ReplacesPreviousContentHash()
    {
        await using var originalStream = new MemoryStream(Encoding.UTF8.GetBytes("original"));
        var originalFile = new FormFile(
            originalStream,
            0,
            originalStream.Length,
            "file",
            "original.txt");
        var originalRecord = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            osid,
            originalFile);

        var storedRecord = await Context.Records.FindAsync(originalRecord.Id);
        storedRecord!.FileContentHash = new string('a', 64);
        await Context.SaveChangesAsync();

        await using var updatedStream = new MemoryStream(Encoding.UTF8.GetBytes("updated"));
        var updatedFile = new FormFile(
            updatedStream,
            0,
            updatedStream.Length,
            "file",
            "updated.txt");

        var updatedRecord = await _fileBusiness.UpdateFile(
            uid,
            oid,
            pid,
            originalRecord.Id,
            updatedFile);

        const string expectedHash = "27eb5e51506c911f6fc4bb345c0d9db6f60415fceab7c18e1e9b862637415777";
        Assert.Equal(expectedHash, updatedRecord.FileContentHash);
        Assert.Equal(expectedHash, (await Context.Records.FindAsync(originalRecord.Id))!.FileContentHash);
    }

    [Fact]
    public async Task UpdateFile_WithProjectDefault_WorksCorrectly()
    {
        // Arrange: Upload using project default
        var content = "Original content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "update-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var originalRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);

        // Update the file
        var newContent = "Updated with default";
        var newMs = new MemoryStream(Encoding.UTF8.GetBytes(newContent));
        var newFile = new FormFile(newMs, 0, newMs.Length, "file", "updated-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, originalRecord.Id, newFile);

        // Assert
        Assert.NotNull(updatedRecord);
        Assert.Equal("updated-default.txt", updatedRecord.Name);
        Assert.Equal(osid, updatedRecord.ObjectStorageId);
        Assert.True(updatedRecord.Uri.Contains(_testDirectory));
    }

    [Fact]
    public async Task UpdateFile_WithOrgDefault_WorksCorrectly()
    {
        // Arrange: Create org default, disable project default
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();
        var orgOsId = orgObjectStorage.Id;

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var projectStorage = Context.ObjectStorages.First(os => os.Id == osid);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        // Upload using org default
        var content = "Original content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "org-update.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var originalRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);

        // Update the file
        var newContent = "Updated in org storage";
        var newMs = new MemoryStream(Encoding.UTF8.GetBytes(newContent));
        var newFile = new FormFile(newMs, 0, newMs.Length, "file", "org-updated.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, originalRecord.Id, newFile);

        // Assert
        Assert.NotNull(updatedRecord);
        Assert.Equal("org-updated.txt", updatedRecord.Name);
        Assert.Equal(orgOsId, updatedRecord.ObjectStorageId);
        Assert.True(updatedRecord.Uri.Contains(_orgDefaultDirectory));
        Assert.False(updatedRecord.Uri.Contains(_testDirectory));
    }

    [Fact]
    public async Task UpdateFile_WithOriginalProperties_WorksCorrectly()
    {
        // Arrange: set up the file and metadata
        var content = "Original content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "update-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Test"] = "Property" },
            OriginalId = "OriginalId"
        };
        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        var originalRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file, null, metadataFile);

        // Update the file
        var newContent = "Updated with default";
        var newMs = new MemoryStream(Encoding.UTF8.GetBytes(newContent));
        var newFile = new FormFile(newMs, 0, newMs.Length, "file", "updated-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, originalRecord.Id, newFile);

        // Assert
        var properties = JsonNode.Parse(updatedRecord.Properties)!.AsObject();
        Assert.Equal("Property", properties["Test"]?.GetValue<string>());
        Assert.Equal("txt", properties["fileType"]?.GetValue<string>());
    }

    [Fact]
    public async Task UpdateFile_WithMetadata_WorksCorrectly()
    {
        // Arrange: set up the file
        var content = "Original content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "update-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var originalRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file, null);

        // Update the file
        var newContent = "Updated with default";
        var newMs = new MemoryStream(Encoding.UTF8.GetBytes(newContent));
        var newFile = new FormFile(newMs, 0, newMs.Length, "file", "updated-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata File",
            Description = "Awesome Description",
            Properties = new JsonObject { ["Test"] = "Property" },
            OriginalId = "OriginalId",
            Tags = new List<string> { "Tag1", "Tag2" }
        };
        var metadataJson = JsonSerializer.Serialize(metadata);
        var metadataBytes = Encoding.UTF8.GetBytes(metadataJson);
        var metadataStream = new MemoryStream(metadataBytes);
        var metadataFile = new FormFile(metadataStream, 0, metadataStream.Length, "metadataFile", "metadata.json")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/json"
        };

        // Act
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, originalRecord.Id, newFile, null, null, null, metadataFile);

        // Assert
        Assert.NotNull(updatedRecord);
        Assert.Equal("Metadata File", updatedRecord.Name);
        Assert.Equal("Awesome Description", updatedRecord.Description);
        Assert.Equal("OriginalId", updatedRecord.OriginalId);
        var properties = JsonNode.Parse(updatedRecord.Properties)!.AsObject();
        Assert.Equal("Property", properties["Test"]?.GetValue<string>());
        Assert.Equal("txt", properties["fileType"]?.GetValue<string>());
        Assert.Equal(new[] { "Tag1", "Tag2" }, updatedRecord.Tags.Select(tag => tag.Name).OrderBy(name => name));
    }

    #endregion

    #region DownloadAppendedFile Tests

    [Fact]
    public async Task DownloadAppendedFile_WorksCorrectly_WithAppendedFiles()
    {
        // Arrange: Prepare a record with appended files
        var recordDto = await PrepareRecordDtoWithAppendedFilesAsync();

        // Act: Call the method to download the appended file
        var result = await _fileBusiness.DownloadAppendedFile(
            uid, oid, pid, recordDto.Id, false, false, false, CancellationToken.None);

        // Assert: Verify the file content and properties
        Assert.NotNull(result);
        Assert.Equal("application/zip", result.ContentType);

        using var reader = new StreamReader(result.FileStream);
        var content = await reader.ReadToEndAsync();
        Assert.NotNull(content);
    }

    [Fact]
    public async Task DownloadAppendedFile_ThrowsInvalidOperationException_ForInvalidAppendedFile()
    {
        // Arrange: Upload a base file and append additional rows
        var result = await UploadFilesystemCsv(CsvHeaders, 5, "dataset.csv");

        var appendFile = CreateTestCsvFile(CsvHeaders, 3, "append.csv");

        await _olapBusiness.AppendTabularBlob(uid, oid, pid, result.Id, 1, appendFile);

        var record = await GetRecordEntity(result.Id);

        // Modify the record URI to an invalid value
        record.Uri = "invalid-uri";

        // Act & Assert: Expect the method to throw InvalidOperationException
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.DownloadAppendedFile(uid, oid, pid, record.Id, false, false, false));
    }

    [Fact]
    public async Task DownloadAppendedFile_ThrowsKeyNotFoundException_WhenObjectStorageIdIsNull()
    {
        // Arrange: Upload a base file and append a file
        var result = await UploadFilesystemCsv(CsvHeaders, 5, "dataset.csv");

        var appendFile = CreateTestCsvFile(CsvHeaders, 3, "append.csv");

        var record = await GetRecordEntity(result.Id);
        record.ObjectStorageId = null;

        // Act & Assert: Expect the method to throw KeyNotFoundException
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.DownloadAppendedFile(uid, oid, pid, record.Id, false, false, false));
    }

    [Fact]
    public async Task DownloadAppendedFile_ThrowsInvalidOperationException_WhenUriOrgIdDoesNotMatchRecord()
    {
        // Arrange: Upload a valid appended file record
        var record = await PrepareRecordDtoWithAppendedFilesAsync();

        // Fetch the underlying record entity to modify Uri
        var dbRecord = await GetRecordEntity(record.Id);

        // Assuming object storage type is azure_object (adjust if needed)
        dbRecord.Uri = $"org_89572359/project_{dbRecord.ProjectId}/datasource_{dbRecord.DataSourceId}/subfolder/";

        // Save change to the database to simulate updated record state
        await Context.SaveChangesAsync();

        // Act & Assert: DownloadAppendedFile must throw because prefix won't match
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.DownloadAppendedFile(uid, oid, pid, dbRecord.Id, false, false, false));
    }

    [Fact]
    public async Task DownloadAppendedFile_ThrowsInvalidOperationException_WhenUriProjectIdDoesNotMatchRecord()
    {
        // Arrange: Upload a valid appended file record
        var record = await PrepareRecordDtoWithAppendedFilesAsync();

        // Fetch the underlying record entity to modify Uri
        var dbRecord = await GetRecordEntity(record.Id);

        // Assuming object storage type is azure_object (adjust if needed)
        dbRecord.Uri = $"org_{dbRecord.OrganizationId}/project_5720597/datasource_{dbRecord.DataSourceId}/subfolder/";

        // Save change to the database to simulate updated record state
        await Context.SaveChangesAsync();

        // Act & Assert: DownloadAppendedFile must throw because prefix won't match
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.DownloadAppendedFile(uid, oid, pid, dbRecord.Id, false, false, false));
    }

    [Fact]
    public async Task DownloadAppendedFile_ThrowsInvalidOperationException_WhenUriDatasourceIdDoesNotMatchRecord()
    {
        // Arrange: Upload a valid appended file record
        var record = await PrepareRecordDtoWithAppendedFilesAsync();

        // Fetch the underlying record entity to modify Uri
        var dbRecord = await GetRecordEntity(record.Id);

        // Assuming object storage type is azure_object (adjust if needed)
        dbRecord.Uri = $"org_{dbRecord.OrganizationId}/project_{dbRecord.ProjectId}/datasource_2975023/subfolder/";

        // Save change to the database to simulate updated record state
        await Context.SaveChangesAsync();

        // Act & Assert: DownloadAppendedFile must throw because prefix won't match
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.DownloadAppendedFile(uid, oid, pid, dbRecord.Id, false, false, false));
    }


    #endregion

    #region DownloadFile Tests

    [Fact]
    public async Task DownloadFile_WorksWithProjectDefault()
    {
        // Arrange: Upload a file using project default
        var content = "Download test content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "download-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);

        // Act: Download the file
        var result = await _fileBusiness.DownloadFile(uid, oid, pid, record.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("download-test.txt", result.FileDownloadName);

        using var reader = new StreamReader(result.FileStream);
        var downloadedContent = await reader.ReadToEndAsync();
        Assert.Equal(content, downloadedContent);
    }

    [Fact]
    public async Task DownloadFile_WorksWithOrgDefault()
    {
        // Arrange: Create org default, disable project default
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        // Upload file using org default
        var content = "Org download test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "org-download.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);

        // Act
        var result = await _fileBusiness.DownloadFile(uid, oid, pid, record.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("org-download.txt", result.FileDownloadName);

        using var reader = new StreamReader(result.FileStream);
        var downloadedContent = await reader.ReadToEndAsync();
        Assert.Equal(content, downloadedContent);
    }

    [Fact]
    public async Task DownloadFile_WithSpecificObjectStorage_WorksCorrectly()
    {
        // Arrange: Upload with specific object storage
        var content = "Specific storage download";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "specific-download.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Act
        var result = await _fileBusiness.DownloadFile(uid, oid, pid, record.Id);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("specific-download.txt", result.FileDownloadName);

        using var reader = new StreamReader(result.FileStream);
        var downloadedContent = await reader.ReadToEndAsync();
        Assert.Equal(content, downloadedContent);
    }

    #endregion

    #region DeleteFile Tests

    [Fact]
    public async Task DeleteFile_EmitsFileDeletedMessageOnce()
    {
        var file = CreateTestCsvFile(CsvHeaders, "delete-message-test.csv");
        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        var result = await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        Assert.True(result);
        _insightBusiness.Verify(
            insight => insight.EmitFileDeletedMessage(
                It.Is<FileDeletedMessage>(message =>
                    message.RecordId == record.Id &&
                    message.OrganizationId == oid &&
                    message.ProjectId == pid)),
            Times.Once);
    }

    [Fact]
    public async Task DeleteFile_WorksWithProjectDefault()
    {
        // Arrange: Upload file using project default
        var content = "Delete test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "delete-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);
        var filePath = record.Uri;

        Assert.True(File.Exists(filePath));
        Assert.True(filePath.Contains(_testDirectory));

        // Act: Delete the file
        var result = await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        // Assert
        Assert.True(result);
        Assert.False(File.Exists(filePath)); // File should be deleted
    }

    [Fact]
    public async Task DeleteFile_WorksWithOrgDefault()
    {
        // Arrange: Create org default, disable project default
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();


        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var content = "Delete test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "delete-org-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, null, file);
        var filePath = record.Uri;

        // Verify file is in ORG directory
        Assert.True(filePath.Contains(_orgDefaultDirectory),
            $"File should be in org directory. Actual: {filePath}");
        Assert.True(File.Exists(filePath));

        // Act
        var result = await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        // Assert
        Assert.True(result);
        Assert.False(File.Exists(filePath));
    }

    [Fact]
    public async Task DeleteFile_WithSpecificObjectStorage_WorksCorrectly()
    {
        // Arrange: Upload with specific object storage
        var content = "Specific delete test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "specific-delete.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);
        var filePath = record.Uri;

        Assert.True(File.Exists(filePath));

        // Act
        var result = await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        // Assert
        Assert.True(result);
        Assert.False(File.Exists(filePath));
    }

    #endregion

    #region CancelUpload Tests

    [Fact]
    public async Task CancelUpload_NoObjectStorageId_UsesProjectDefault()
    {
        // Arrange: Start upload without objectStorageId
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null,
            new FileUploadInitRequestDto { FileName = "cancel-test.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk0"), session.UploadId, 0);

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
        Assert.True(File.Exists(Path.Combine(uploadPath, "0.part")));

        // Act: Cancel the upload
        await _fileBusiness.CancelUpload(uid, oid, pid, did, null, session.UploadId);

        // Assert: Upload directory should be cleaned up
        Assert.False(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task CancelUpload_NoObjectStorageId_FallsBackToOrgDefault()
    {
        // Arrange: Org default with different directory
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null,
            new FileUploadInitRequestDto { FileName = "cancel-org.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk"), session.UploadId, 0);

        var uploadPath = Path.Combine(
            _orgDefaultDirectory, // ← ORG directory
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath), "Upload should be in org directory");

        // Act
        await _fileBusiness.CancelUpload(uid, oid, pid, did, null, session.UploadId);

        // Assert
        Assert.False(Directory.Exists(uploadPath), "Upload directory should be cleaned up");
    }

    [Fact]
    public async Task CancelUpload_WithSpecificObjectStorage_CleansUpCorrectly()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "cancel-specific.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("chunk1"), session.UploadId, 1);

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
        Assert.True(File.Exists(Path.Combine(uploadPath, "0.part")));
        Assert.True(File.Exists(Path.Combine(uploadPath, "1.part")));

        // Act
        await _fileBusiness.CancelUpload(uid, oid, pid, did, osid, session.UploadId);

        // Assert: All chunks and directory should be cleaned up
        Assert.False(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task CancelUpload_MultipleChunks_CleansUpAll()
    {
        // Arrange: Upload multiple chunks
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null,
            new FileUploadInitRequestDto { FileName = "cancel-multi.txt", FileSize = 4096 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk1"), session.UploadId, 1);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk2"), session.UploadId, 2);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk3"), session.UploadId, 3);

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        // Verify all chunks exist
        Assert.True(File.Exists(Path.Combine(uploadPath, "0.part")));
        Assert.True(File.Exists(Path.Combine(uploadPath, "1.part")));
        Assert.True(File.Exists(Path.Combine(uploadPath, "2.part")));
        Assert.True(File.Exists(Path.Combine(uploadPath, "3.part")));

        // Act
        await _fileBusiness.CancelUpload(uid, oid, pid, did, null, session.UploadId);

        // Assert: Everything should be cleaned up
        Assert.False(Directory.Exists(uploadPath));
    }

    #endregion

    #region StartUpload Tests

    [Fact]
    public async Task StartUpload_CreatesUploadDirectory_AndReturnsSessionInfo()
    {
        // Arrange
        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024 // 2GB
        };

        // Act
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request
        );

        // Assert
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.UploadId));
        Assert.Equal(100_000_000, session.ChunkSize);
        Assert.Equal(22, session.TotalChunks); // 2GB / 100MB = 22 chunks

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task FileExactly501MB_UsesChunking()
    {
        // Arrange: File just over threshold
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = "501mb.bin",
            FileSize = 501L * 1024 * 1024 // 501MB
        };

        // Act: Start upload (should create chunked upload session)
        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        // Assert: Should use chunking
        Assert.NotNull(session);
        Assert.NotNull(session.UploadId);
        Assert.True(session.TotalChunks > 1); // More than 1 chunk

        // Verify upload directory was created (sign of chunking)
        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.True(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task StartUpload_ValidMetadata_StartsUpload()
    {
        // Arrange
        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);
        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId",
            ClassId = fileClass.Id
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        );

        // Assert
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.UploadId));
        Assert.Equal(100_000_000, session.ChunkSize);
        Assert.Equal(22, session.TotalChunks); // 2GB / 100MB = 22 chunks

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task StartUpload_MetadataOnlyClassName_StartsUpload()
    {
        // Arrange
        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId",
            ClassName = "Cool Class"
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        );

        // Assert
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.UploadId));
        Assert.Equal(100_000_000, session.ChunkSize);
        Assert.Equal(22, session.TotalChunks); // 2GB / 100MB = 22 chunks

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task StartUpload_InvalidMetadataPropertiesDepth_ThrowsException()
    {
        // Arrange
        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            OriginalId = "OriginalId",
            Properties = new JsonObject
            {
                ["property"] = new JsonObject
                {
                    ["property2"] = new JsonObject
                    {
                        ["more nested properties"] = new JsonObject
                        {
                            ["one more"] = new JsonObject
                            {
                                ["last one"] = new JsonObject
                                {
                                    ["i was wrong"] = "this is last"
                                }
                            }
                        }
                    }
                }
            }
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act & Assert
        await Assert.ThrowsAsync<Exception>(() =>
         _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        ));
    }

    [Fact]
    public async Task StartUpload_MetadataDuplicateOriginalId_ThrowsArgumentException()
    {
        // Arrange
        var record1 = new Record
        {
            Name = "bob",
            Description = "record1",
            OriginalId = "OriginalId",
            DataSourceId = did,
            ProjectId = pid,
            OrganizationId = oid,
            Properties = JsonSerializer.Serialize(new { name = "name" })
        };
        Context.Records.Add(record1);
        await Context.SaveChangesAsync();

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId"
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
         _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        ));
    }

    [Fact]
    public async Task StartUpload_MetadataInvalidClassId_ThrowsKeyNotFoundException()
    {
        // Arrange
        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId",
            ClassId = 4
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
         _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        ));
    }

    [Fact]
    public async Task StartUpload_MetadataMismatchClassIdAndName_ThrowsArgumentException()
    {
        // Arrange
        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);
        var fileClass2 = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Name"] = "Name" },
            OriginalId = "OriginalId",
            ClassId = fileClass.Id,
            ClassName = fileClass2.Name
        };

        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024, // 2GB
            Metadata = metadata
        };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
         _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            request,
            request.Metadata
        ));
    }

    #endregion

    #region UploadChunk Tests

    [Fact]
    public async Task UploadChunk_WritesChunkFile_WhenSessionExists()
    {
        // Arrange: create an upload session first
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = "file.txt",
            FileSize = 1024
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var content = "CHUNK-0-CONTENT";
        var formFile = CreateFormFile(content);

        var expectedChunkPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId,
            "0.part"
        );

        // Act
        var result = await _fileBusiness.UploadChunk(
            oid,
            pid,
            did,
            osid,
            formFile,
            session.UploadId,
            0
        );

        // Assert
        Assert.Equal("success", result);
        Assert.True(File.Exists(expectedChunkPath));

        var saved = await File.ReadAllTextAsync(expectedChunkPath);
        Assert.Equal(content, saved);
    }

    [Fact]
    public async Task UploadChunk_OutOfOrder_StillMergesCorrectly()
    {
        // Arrange: create an upload session
        var fileName = "out-of-order.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 3072 // 3 chunks worth
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        // Act: Upload chunks OUT OF ORDER (2, 0, 1)
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("CHUNK-2"), session.UploadId, 2);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("CHUNK-0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("CHUNK-1"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 3
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert: Chunks should be merged in CORRECT ORDER (0, 1, 2)
        Assert.NotNull(result);
        Assert.Equal(fileName, result.Name);

        // Verify file content is in correct order
        var finalFilePath = result.Uri;
        Assert.True(File.Exists(finalFilePath));

        var mergedContent = await File.ReadAllTextAsync(finalFilePath);
        Assert.Equal("CHUNK-0CHUNK-1CHUNK-2", mergedContent);
    }

    [Fact]
    public async Task UploadChunk_DuplicateChunk_LastWriteWins()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "duplicate.txt", FileSize = 2048 }
        );

        // Act: Upload chunk 0 twice with different content
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("FIRST"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("SECOND"), session.UploadId,
            0); // Overwrites
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("CHUNK-1"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "duplicate.txt",
            TotalChunks = 2
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);



        // Assert: Should use SECOND upload (last write wins)
        var finalFilePath = result.Uri;
        var mergedContent = await File.ReadAllTextAsync(finalFilePath);
        Assert.Equal("SECONDCHUNK-1", mergedContent);
    }


    [Fact]
    public async Task UploadChunk_EmptyChunk_ThrowsException()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "empty-chunk.txt", FileSize = 2048 }
        );

        // Act & Assert: Empty chunk should throw ArgumentException
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadChunk(
                oid, pid, did, osid,
                CreateFormFile(""), // Empty chunk
                session.UploadId,
                0
            )
        );
    }

    [Fact]
    public async Task UploadChunk_NullChunk_ThrowsException()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "null-chunk.txt", FileSize = 2048 }
        );

        // Act & Assert: Null chunk should throw ArgumentException
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadChunk(
                oid, pid, did, osid,
                null!, // Null chunk
                session.UploadId,
                0
            )
        );
    }

    [Fact]
    public async Task UploadChunk_InvalidUploadId_ThrowsException()
    {
        // Arrange: Don't start an upload session

        // Act & Assert: Upload chunk with non-existent uploadId
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.UploadChunk(
                oid, pid, did, osid,
                CreateFormFile("chunk"),
                "non-existent-upload-id",
                0
            )
        );
    }

    #endregion

    #region CompleteUpload Tests

    [Fact]
    public async Task CompleteUpload_MergesChunks_AndCreatesRecord()
    {
        // Arrange: create an upload session
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        // Upload two chunks
        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileName, result.Name);
        Assert.NotNull(result.Uri);
        Assert.Equal(osid, result.ObjectStorageId);

        // Upload directory should be cleaned up
        Assert.False(Directory.Exists(uploadPath));

        // Verify final file exists in object storage location
        var finalFilePath = result.Uri; // This is the path returned by FileFilesystemBusiness
        Assert.True(File.Exists(finalFilePath));

        // Verify merged content
        var mergedContent = await File.ReadAllTextAsync(finalFilePath);
        Assert.Equal("first-second", mergedContent);
    }

    [Fact]
    public async Task CompleteUpload_DoesNotCalculateFileContentHash()
    {
        // Arrange: chunked uploads skip hash calculation to avoid timeouts on large files
        // (see TODO in FileBusiness.CompleteUpload: hash calc is deferred until a background job runner exists)
        var fileName = "no-hash.txt";
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid, new FileUploadInitRequestDto { FileName = fileName, FileSize = 4 });
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("data"), session.UploadId, 0);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 1
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert
        Assert.Null(result.FileContentHash);
        var storedRecord = await Context.Records.FindAsync(result.Id);
        Assert.Null(storedRecord!.FileContentHash);
    }

    [Fact]
    public async Task CompleteUpdateUpload_ReplacesChunkUploadedFileContent()
    {
        var initialContent = "original content";
        var initialSession = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            new FileUploadInitRequestDto { FileName = "original.txt", FileSize = Encoding.UTF8.GetByteCount(initialContent) });

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("original "), initialSession.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), initialSession.UploadId, 1);

        var initialCompleteRequest = new FileUploadCompleteRequestDto
        {
            UploadId = initialSession.UploadId,
            FileName = "original.txt",
            TotalChunks = 2
        };

        var initialRecord = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, initialCompleteRequest);
        var originalUri = initialRecord.Uri;

        var updatedContent = "updated content";
        var session = await _fileBusiness.StartUpdateUpload(
            uid,
            oid,
            pid,
            initialRecord.Id,
            new FileUploadInitRequestDto { FileName = "updated.txt", FileSize = Encoding.UTF8.GetByteCount(updatedContent) });

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("updated "), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "updated.txt",
            TotalChunks = 2
        };

        var updatedRecord = await _fileBusiness.CompleteUpdateUpload(uid, oid, pid, initialRecord.Id, completeRequest);
        var downloadedFile = await _fileBusiness.DownloadFile(uid, oid, pid, updatedRecord.Id);

        using var reader = new StreamReader(downloadedFile.FileStream);
        var downloadedContent = await reader.ReadToEndAsync();

        Assert.Equal(initialRecord.Id, updatedRecord.Id);
        Assert.Equal("updated.txt", updatedRecord.Name);
        Assert.Equal(osid, updatedRecord.ObjectStorageId);
        Assert.Equal(did, updatedRecord.DataSourceId);
        Assert.Equal(Encoding.UTF8.GetByteCount(updatedContent), updatedRecord.FileSize);
        Assert.True(File.Exists(updatedRecord.Uri));
        Assert.Equal(updatedContent, await File.ReadAllTextAsync(updatedRecord.Uri));
        Assert.Equal(updatedContent, downloadedContent);
        Assert.False(File.Exists(originalUri));
    }

    [Fact]
    public async Task CompleteUpdateUpload_ReplacesExistingFileContentHashWithNull()
    {
        // Arrange: an existing record with a stale hash from before this file was replaced
        var initialSession = await _fileBusiness.StartUpload(
            oid, pid, did, osid, new FileUploadInitRequestDto { FileName = "original.txt", FileSize = 7 });
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("original"), initialSession.UploadId, 0);

        var initialRecord = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, new FileUploadCompleteRequestDto
        {
            UploadId = initialSession.UploadId,
            FileName = "original.txt",
            TotalChunks = 1
        });

        var storedRecord = await Context.Records.FindAsync(initialRecord.Id);
        storedRecord!.FileContentHash = new string('a', 64);
        await Context.SaveChangesAsync();

        var session = await _fileBusiness.StartUpdateUpload(
            uid, oid, pid, initialRecord.Id, new FileUploadInitRequestDto { FileName = "updated.txt", FileSize = 7 });
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("updated"), session.UploadId, 0);

        // Act: replacing the file's content should clear the now-stale hash, not leave it in place
        var updatedRecord = await _fileBusiness.CompleteUpdateUpload(uid, oid, pid, initialRecord.Id, new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "updated.txt",
            TotalChunks = 1
        });

        // Assert
        Assert.Null(updatedRecord.FileContentHash);
        Assert.Null((await Context.Records.FindAsync(initialRecord.Id))!.FileContentHash);
    }

    [Fact]
    public async Task CompleteUpdateUpload_MetadataStaysCorrect()
    {
        // Arrange
        var initialContent = "original content";
        var initialSession = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            new FileUploadInitRequestDto { FileName = "original.txt", FileSize = Encoding.UTF8.GetByteCount(initialContent) });

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject { ["Test"] = "Property" },
            OriginalId = "OriginalId"
        };

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("original "), initialSession.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), initialSession.UploadId, 1);

        var initialCompleteRequest = new FileUploadCompleteRequestDto
        {
            UploadId = initialSession.UploadId,
            FileName = "original.txt",
            TotalChunks = 2
        };

        var initialRecord = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, initialCompleteRequest, null, metadata);

        var updatedContent = "updated content";
        var session = await _fileBusiness.StartUpdateUpload(
            uid,
            oid,
            pid,
            initialRecord.Id,
            new FileUploadInitRequestDto { FileName = "updated.txt", FileSize = Encoding.UTF8.GetByteCount(updatedContent) });

        // Act
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("updated "), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "updated.txt",
            TotalChunks = 2
        };

        var updatedRecord = await _fileBusiness.CompleteUpdateUpload(uid, oid, pid, initialRecord.Id, completeRequest);

        // Assert
        var properties = JsonNode.Parse(updatedRecord.Properties)!.AsObject();
        Assert.Equal("Property", properties["Test"]?.GetValue<string>());
        Assert.Equal("txt", properties["fileType"]?.GetValue<string>());
    }

    [Fact]
    public async Task CompleteUpdateUpload_WithMetadata_UpdatesCorrectly()
    {
        // Arrange
        var initialContent = "original content";
        var initialSession = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            new FileUploadInitRequestDto { FileName = "original.txt", FileSize = Encoding.UTF8.GetByteCount(initialContent) });

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("original "), initialSession.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), initialSession.UploadId, 1);

        var initialCompleteRequest = new FileUploadCompleteRequestDto
        {
            UploadId = initialSession.UploadId,
            FileName = "original.txt",
            TotalChunks = 2
        };

        var initialRecord = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, initialCompleteRequest, null);

        var updatedContent = "updated content";
        var session = await _fileBusiness.StartUpdateUpload(
            uid,
            oid,
            pid,
            initialRecord.Id,
            new FileUploadInitRequestDto { FileName = "updated.txt", FileSize = Encoding.UTF8.GetByteCount(updatedContent) });

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata File",
            Description = "Awesome Description",
            Properties = new JsonObject { ["Test"] = "Property" },
            OriginalId = "OriginalId",
            Tags = new List<string> { "Tag1", "Tag2" }
        };

        // Act
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("updated "), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("content"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "updated.txt",
            TotalChunks = 2
        };

        var updatedRecord = await _fileBusiness.CompleteUpdateUpload(uid, oid, pid, initialRecord.Id, completeRequest, null, null, null, metadata);

        // Assert
        Assert.NotNull(updatedRecord);
        Assert.Equal("Metadata File", updatedRecord.Name);
        Assert.Equal("Awesome Description", updatedRecord.Description);
        Assert.Equal("OriginalId", updatedRecord.OriginalId);
        var properties = JsonNode.Parse(updatedRecord.Properties)!.AsObject();
        Assert.Equal("Property", properties["Test"]?.GetValue<string>());
        Assert.Equal("txt", properties["fileType"]?.GetValue<string>());
        Assert.Equal(new[] { "Tag1", "Tag2" }, updatedRecord.Tags.Select(tag => tag.Name).OrderBy(name => name));
    }

    [Fact]
    public async Task CancelUpdateUpload_CleansUpUploadSession()
    {
        var initialContent = "original content";
        var initialStream = new MemoryStream(Encoding.UTF8.GetBytes(initialContent));
        var initialFile = new FormFile(initialStream, 0, initialStream.Length, "file", "original.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var initialRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, initialFile);

        var session = await _fileBusiness.StartUpdateUpload(
            uid,
            oid,
            pid,
            initialRecord.Id,
            new FileUploadInitRequestDto { FileName = "updated.txt", FileSize = 2048 });

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("chunk0"), session.UploadId, 0);

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
        Assert.True(File.Exists(Path.Combine(uploadPath, "0.part")));

        await _fileBusiness.CancelUpdateUpload(uid, oid, pid, initialRecord.Id, session.UploadId);

        Assert.False(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task CompleteUpload_CsvFile_AssignsTimeseriesClassAndExtractsColumns()

    {
        // Arrange
        var csvContent = "timestamp,temperature,humidity\n2024-01-01,22.5,60.1\n2024-01-02,23.0,58.3";
        var fileName = "sensor-data.csv";
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            new FileUploadInitRequestDto { FileName = fileName, FileSize = Encoding.UTF8.GetByteCount(csvContent) }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(csvContent[..30]), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(csvContent[30..]), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("Timeseries", resultClass.Name);

        Assert.NotNull(result.Properties);
        var properties = JsonNode.Parse(result.Properties)?.AsObject();
        Assert.NotNull(properties);
        Assert.True(properties!["uploadedViaChunking"]?.GetValue<bool>());
        Assert.Equal(session.UploadId, properties["originalUploadId"]?.GetValue<string>());

        var columnsArray = properties["columns"]?.AsArray();
        Assert.NotNull(columnsArray);
        Assert.NotEmpty(columnsArray);
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "timestamp");
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "temperature");
        Assert.Contains(columnsArray, c => c!.AsObject()["name"]?.ToString() == "humidity");
    }

    [Fact]
    public async Task CompleteUpload_CsvFile_ColumnsAreMergedWithExistingMetadataProperties()
    {
        // Arrange
        var csvContent = "voltage,current\n5.0,1.2\n3.3,0.8";
        var fileName = "measurements.csv";
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            osid,
            new FileUploadInitRequestDto { FileName = fileName, FileSize = Encoding.UTF8.GetByteCount(csvContent) }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(csvContent[..10]), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(csvContent[10..]), session.UploadId, 1);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Measurements",
            Description = "Electrical measurements",
            Properties = new JsonObject { ["source"] = "lab-bench-1" },
            OriginalId = "measurements-001"
        };

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        Assert.NotNull(result);
        var resultClass = Context.Classes.First(c => c.Id == result.ClassId);
        Assert.Equal("Timeseries", resultClass.Name);

        Assert.NotNull(result.Properties);
        var properties = JsonNode.Parse(result.Properties)?.AsObject();
        Assert.NotNull(properties);
        Assert.Equal("lab-bench-1", properties!["source"]!.GetValue<string>());
        Assert.NotNull(properties["columns"]);
    }

    [Fact]
    public async Task CompleteUpload_MissingChunk_ThrowsException()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "test.txt", FileSize = 2048 }
        );

        // Upload only chunk 0, skip chunk 1
        await _fileBusiness.UploadChunk(
            oid, pid, did, osid,
            CreateFormFile("chunk0"),
            session.UploadId,
            0
        );

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "test.txt",
            TotalChunks = 2
        };

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest)
        );

        // Verify cleanup happened
        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.False(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task CompleteUpload_VerifyMergedFileIntegrity()
    {
        // Arrange: Create known content chunks
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "integrity-test.txt", FileSize = 3072 }
        );

        var chunk0Content = "AAAA";
        var chunk1Content = "BBBB";
        var chunk2Content = "CCCC";

        // Act: Upload chunks with known content
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(chunk0Content), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(chunk1Content), session.UploadId, 1);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(chunk2Content), session.UploadId, 2);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "integrity-test.txt",
            TotalChunks = 3
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert: Verify merged file has exact expected content
        var finalFilePath = result.Uri;
        Assert.True(File.Exists(finalFilePath));

        var mergedContent = await File.ReadAllTextAsync(finalFilePath);
        var expectedContent = chunk0Content + chunk1Content + chunk2Content;

        Assert.Equal(expectedContent, mergedContent);
        Assert.Equal(expectedContent.Length, mergedContent.Length);
    }

    [Fact]
    public async Task CompleteUpload_LargerChunks_MergesCorrectly()
    {
        // Arrange: Simulate larger chunks with binary data
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "binary-test.bin", FileSize = 1024 * 1024 }
        );

        // Create chunks with binary data (different patterns)
        var chunk0Data = new byte[256];
        var chunk1Data = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            chunk0Data[i] = (byte)i; // 0-255
            chunk1Data[i] = (byte)(255 - i); // 255-0
        }

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFileFromBytes(chunk0Data), session.UploadId,
            0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFileFromBytes(chunk1Data), session.UploadId,
            1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "binary-test.bin",
            TotalChunks = 2
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert: Verify binary data integrity
        var finalFilePath = result.Uri;
        var mergedBytes = await File.ReadAllBytesAsync(finalFilePath);

        Assert.Equal(512, mergedBytes.Length); // 256 + 256

        // Verify first chunk
        for (var i = 0; i < 256; i++) Assert.Equal((byte)i, mergedBytes[i]);

        // Verify second chunk
        for (var i = 0; i < 256; i++) Assert.Equal((byte)(255 - i), mergedBytes[256 + i]);
    }

    [Fact]
    public async Task CompleteUpload_NoChunksUploaded_ThrowsException()
    {
        // Arrange: Start upload but don't upload any chunks
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "no-chunks.txt", FileSize = 2048 }
        );

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "no-chunks.txt",
            TotalChunks = 2
        };

        // Act & Assert: Should throw because chunks are missing
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest)
        );
    }


    [Fact]
    public async Task CompleteUpload_CleansUpUploadDirectory()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "cleanup-test.txt", FileSize = 2048 }
        );

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile("chunk1"), session.UploadId, 1);

        // Verify upload directory exists before complete
        Assert.True(Directory.Exists(uploadPath));
        Assert.True(File.Exists(Path.Combine(uploadPath, "0.part")));
        Assert.True(File.Exists(Path.Combine(uploadPath, "1.part")));

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "cleanup-test.txt",
            TotalChunks = 2
        };

        // Act
        await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert: Upload directory should be deleted
        Assert.False(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task CompleteUpload_WithAzureBlobObjectStorage_GetsFileSizeFromStorageBusiness()
    {
        // Arrange
        var expectedFileSize = 512L;

        // This intentionally looks like a blob key, not a local filesystem path.
        // If FileBusiness uses new FileInfo(uri).Length, this test should fail.
        var blobUri =
            $"organization_{oid}/project_{pid}/datasource_{did}/{Guid.NewGuid():N}_binary-test.bin";

        var azureObjectStorage = new ObjectStorage
        {
            Name = "Azure Blob Regression Test Storage",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "azure_object",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(new ObjectStorageConfigDto()),
        };

        Context.ObjectStorages.Add(azureObjectStorage);
        await Context.SaveChangesAsync();

        var azureOsId = azureObjectStorage.Id;

        var azureFileBusiness = new Mock<IFileBusiness>(MockBehavior.Strict);

        azureFileBusiness
            .Setup(x => x.CompleteUpload(
                oid,
                pid,
                did,
                It.IsAny<ObjectStorageConfigDto>(),
                It.Is<FileUploadCompleteRequestDto>(r => r.FileName == "binary-test.bin"),
                It.IsAny<Guid>()))
            .ReturnsAsync(blobUri);

        azureFileBusiness
            .Setup(x => x.GetFileSize(
                blobUri,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(expectedFileSize);

        azureFileBusiness
            .Setup(x => x.CalculateStoredFileContentHash(
                blobUri,
                It.IsAny<ObjectStorageConfigDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string?)null);

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("azure_object"))
            .Returns(azureFileBusiness.Object);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = Guid.NewGuid().ToString(),
            FileName = "binary-test.bin",
            TotalChunks = 2
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(
            uid,
            oid,
            pid,
            did,
            azureOsId,
            completeRequest
        );

        // Assert
        Assert.NotNull(result);
        Assert.Equal("binary-test.bin", result.Name);
        Assert.Equal(azureOsId, result.ObjectStorageId);
        Assert.Equal(blobUri, result.Uri);

        Assert.True(result.FileSize.HasValue);
        Assert.Equal(expectedFileSize, result.FileSize.Value);

        azureFileBusiness.Verify(x => x.CompleteUpload(
                oid,
                pid,
                did,
                It.IsAny<ObjectStorageConfigDto>(),
                It.IsAny<FileUploadCompleteRequestDto>(),
                It.IsAny<Guid>()),
            Times.Once);

        azureFileBusiness.Verify(x => x.GetFileSize(
                blobUri,
                It.IsAny<ObjectStorageConfigDto>()),
            Times.Once);

        _fileBusinessFactory.Verify(x => x.CreateFileBusiness("azure_object"), Times.Once);
    }

    [Fact]
    public async Task CompleteUpload_MetadataNoClassInformation_ReturnsDefault()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id"
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task CompleteUpload_MetadataWithTags_AttachesTagsToRecord()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Tagged Chunked File",
            Description = "File with tags supplied via chunked upload metadata",
            Properties = new JsonObject(),
            OriginalId = "tagged-chunked-file-original-id",
            Tags = new List<string> { "Tag1", "Tag2" }
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert: Tags from the completion request's metadata are attached to the created record
        Assert.NotNull(result);
        Assert.Equal(new[] { "Tag1", "Tag2" }, result.Tags.Select(tag => tag.Name).OrderBy(name => name));
    }

    [Fact]
    public async Task CompleteUpload_MetadataOnlyClassId_ReturnsCorrectClass()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = fileClass.Id
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task CompleteUpload_MetadataOnlyClassName_ReturnsCorrectClass()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task CompleteUpload_MetadataClassInformation_ReturnsCorrectClass()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass.Id
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    [Fact]
    public async Task CompleteUpload_MetadataMismatchingClassInformation_ThrowsArgumentException()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);
        var fileClass2 = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass2.Id
        };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata));
    }

    [Fact]
    public async Task CompleteUpload_MetadataInvalidClassId_ThrowsKeyNotFoundException()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata));
    }

    [Fact]
    public async Task CompleteUpload_MetadataInvalidClassIdAndName_ThrowsKeyNotFoundException()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4,
            ClassName = fileClass.Name
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata));
    }

    [Fact]
    public async Task CompleteUpload_MetadataInvalidClassName_CreatesNewClass()
    {
        // Arrange
        var fileName = "final.txt";
        var initRequest = new FileUploadInitRequestDto
        {
            FileName = fileName,
            FileSize = 2048
        };

        var session = await _fileBusiness.StartUpload(oid, pid, did, osid, initRequest);

        var chunk0 = CreateFormFile("first-");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk0, session.UploadId, 0);

        var chunk1 = CreateFormFile("second");
        await _fileBusiness.UploadChunk(oid, pid, did, osid, chunk1, session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = fileName,
            TotalChunks = 2
        };

        var uploadPath = Path.Combine(
            _testDirectory,
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = "Bob",
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest, metadata: metadata);

        // Assert
        var fileClass = Context.Classes.First(c => c.Name == "Bob" && c.ProjectId == pid);
        Assert.NotNull(result);
        Assert.Equal(fileClass.Id, result.ClassId);
    }

    #endregion

    #region Default Object Storage Tests

    [Fact]
    public async Task StartUpload_NoObjectStorageId_UsesProjectDefault()
    {
        // Arrange
        var request = new FileUploadInitRequestDto
        {
            FileName = "test.txt",
            FileSize = 2048
        };

        // Act: Call without specifying objectStorageId (null)
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            null, // objectStorageId is null
            request
        );

        // Assert: Should use the project default (osid)
        Assert.NotNull(session);
        Assert.NotNull(session.UploadId);

        // Verify the upload directory was created with correct project path
        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.True(Directory.Exists(uploadPath));
    }

    [Fact]
    public async Task StartUpload_NoObjectStorageId_FallsBackToOrgDefault()
    {
        // Arrange: Create org-level default storage with different directory
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory // Use org-specific directory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null, // Organization-level (no project)
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var request = new FileUploadInitRequestDto
        {
            FileName = "org-default-test.txt",
            FileSize = 2048
        };

        // Act: Call without specifying objectStorageId
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            null, // objectStorageId is null
            request
        );

        // Assert: Should use org default in org directory
        Assert.NotNull(session);
        Assert.NotNull(session.UploadId);

        var orgUploadPath = Path.Combine(
            _orgDefaultDirectory, // ← ORG directory
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.True(Directory.Exists(orgUploadPath), "Upload should be in org default directory");

        // Verify it's NOT in project directory
        var projectUploadPath = Path.Combine(
            _testDirectory, // ← PROJECT directory
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.False(Directory.Exists(projectUploadPath), "Upload should NOT be in project directory");
    }

    [Fact]
    public async Task StartUpload_NoObjectStorageId_PrioritizesProjectOverOrg()
    {
        // Arrange: Create both project and org defaults with different directories
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory // Org-specific directory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null, // Organization-level
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();

        // Project default already exists (osid) with _testDirectory

        var request = new FileUploadInitRequestDto
        {
            FileName = "priority-test.txt",
            FileSize = 2048
        };

        // Act
        var session = await _fileBusiness.StartUpload(
            oid,
            pid,
            did,
            null, // objectStorageId is null
            request
        );

        // Assert: Should use PROJECT default (_testDirectory), not org default
        var projectUploadPath = Path.Combine(
            _testDirectory, // ← PROJECT directory (should be used)
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.True(Directory.Exists(projectUploadPath), "Should use PROJECT default storage");

        // Verify org path was NOT used
        var orgUploadPath = Path.Combine(
            _orgDefaultDirectory, // ← ORG directory (should NOT be used)
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );
        Assert.False(Directory.Exists(orgUploadPath), "Should NOT use org default when project default exists");
    }

    [Fact]
    public async Task CompleteUpload_NoObjectStorageId_UsesProjectDefault()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null, // No objectStorageId
            new FileUploadInitRequestDto { FileName = "complete-default.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk1"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "complete-default.txt",
            TotalChunks = 2
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, null, completeRequest);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(osid, result.ObjectStorageId); // Should use project default
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_testDirectory), "File should be in project directory");
    }

    [Fact]
    public async Task CompleteUpload_CustomMetadata_WorksCorrectly()
    {
        // Arrange
        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null,
            new FileUploadInitRequestDto { FileName = "complete-default.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk1"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "complete-default.txt",
            TotalChunks = 2
        };

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Metadata",
            Description = "Description",
            Properties = new JsonObject
            {
                ["Name"] = "Name"
            },
            OriginalId = "OriginalId"
        };

        // Act
        var result1 = await _fileBusiness.CompleteUpload(uid, oid, pid, did, null, completeRequest, null, metadata);

        // Assert: Both files should be in their respective storages
        Assert.NotNull(result1);
        Assert.True(File.Exists(result1.Uri));
        Assert.Equal(result1.Name, metadata.Name);
        Assert.Equal(result1.Description, metadata.Description);
        Assert.Equal(result1.OriginalId, metadata.OriginalId);
    }

    [Fact]
    public async Task CompleteUpload_NoObjectStorageId_UsesOrgDefault()
    {
        // Arrange: Create org default, disable project default
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();
        var orgOsId = orgObjectStorage.Id;

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var session = await _fileBusiness.StartUpload(
            oid, pid, did, null,
            new FileUploadInitRequestDto { FileName = "complete-org.txt", FileSize = 2048 }
        );

        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk0"), session.UploadId, 0);
        await _fileBusiness.UploadChunk(oid, pid, did, null, CreateFormFile("chunk1"), session.UploadId, 1);

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "complete-org.txt",
            TotalChunks = 2
        };

        // Act
        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, null, completeRequest);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(orgOsId, result.ObjectStorageId); // Should use org default
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_orgDefaultDirectory),
            $"File should be in org directory. Actual: {result.Uri}");
        Assert.False(result.Uri.Contains(_testDirectory),
            $"File should NOT be in project directory. Actual: {result.Uri}");
    }

    [Fact]
    public async Task UploadFile_NoObjectStorageId_UsesProjectDefault()
    {
        // Arrange
        var content = "Test file content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act: Upload without specifying objectStorageId
        var result = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            null, // objectStorageId is null
            file
        );

        // Assert
        Assert.NotNull(result);
        Assert.Equal("test.txt", result.Name);
        Assert.Equal(osid, result.ObjectStorageId); // Should use project default
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_testDirectory), "File should be in project directory");
    }

    [Fact]
    public async Task UploadFile_NoObjectStorageId_FallsBackToOrgDefault()
    {
        // Arrange: Create org-level default with different directory
        var orgOsConfig = new ObjectStorageConfigDto
        {
            MountPath = _orgDefaultDirectory
        };

        var orgObjectStorage = new ObjectStorage
        {
            Name = "Org Default Storage",
            ProjectId = null,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(orgOsConfig),
        };

        Context.ObjectStorages.Add(orgObjectStorage);
        await Context.SaveChangesAsync();
        var orgOsId = orgObjectStorage.Id;

        var organization = Context.Organizations.First(o => o.Id == oid);
        organization.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Organizations.Update(organization);
        await Context.SaveChangesAsync();

        var project = Context.Projects.First(o => o.Id == pid);
        project.DefaultObjectStorageId = orgObjectStorage.Id;
        Context.Projects.Update(project);
        await Context.SaveChangesAsync();

        var content = "Test file content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "org-default.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var result = await _fileBusiness.UploadFile(
            uid,
            oid,
            pid,
            did,
            null, // objectStorageId is null
            file
        );

        // Assert
        Assert.NotNull(result);
        Assert.Equal(orgOsId, result.ObjectStorageId); // Should use org default
        Assert.True(File.Exists(result.Uri));
        Assert.True(result.Uri.Contains(_orgDefaultDirectory),
            $"File should be in org directory. Actual: {result.Uri}");
        Assert.False(result.Uri.Contains(_testDirectory),
            $"File should NOT be in project directory. Actual: {result.Uri}");
    }

    #endregion

    #region FileSize Tests

    [Fact]
    public async Task UploadFile_CapturesFileSize()
    {
        // Arrange
        var content = "Test file content with some length";
        var expectedSize = System.Text.Encoding.UTF8.GetBytes(content).Length;
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "filesize-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var result = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, file
        );

        // Assert
        Assert.NotNull(result);
        Assert.NotNull(result.FileSize);
        Assert.Equal(expectedSize, result.FileSize);

        // Verify file size persisted in database
        var dbRecord = await Context.Records.FindAsync(result.Id);
        Assert.NotNull(dbRecord);
        Assert.Equal(expectedSize, dbRecord.FileSize);
    }

    [Fact]
    public async Task UploadFile_LargeFile_CapturesCorrectFileSize()
    {
        // Arrange - Create a 1MB file
        var content = new string('A', 1024 * 1024); // 1MB of 'A' characters
        var expectedSize = System.Text.Encoding.UTF8.GetBytes(content).Length;
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "large-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act
        var result = await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, file
        );

        // Assert
        Assert.NotNull(result.FileSize);
        Assert.Equal(expectedSize, result.FileSize);
        Assert.True(result.FileSize > 1000000); // Over 1MB
    }

    [Fact]
    public async Task UpdateFile_UpdatesFileSize()
    {
        // Arrange - Upload initial file
        var initialContent = "Initial content";
        var ms1 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(initialContent));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "update-size-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var initialRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);
        var initialSize = initialRecord.FileSize;

        // Act - Update with larger file
        var newContent = "This is much longer content for the updated file";
        var expectedNewSize = System.Text.Encoding.UTF8.GetBytes(newContent).Length;
        var ms2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(newContent));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "updated-size.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var updatedRecord = await _fileBusiness.UpdateFile(uid, oid, pid, initialRecord.Id, file2);

        // Assert
        Assert.NotNull(updatedRecord.FileSize);
        Assert.Equal(expectedNewSize, updatedRecord.FileSize);
        Assert.NotEqual(initialSize, updatedRecord.FileSize);
        Assert.True(updatedRecord.FileSize > initialSize);

        // Verify in database
        var dbRecord = await Context.Records.FindAsync(updatedRecord.Id);
        Assert.Equal(expectedNewSize, dbRecord.FileSize);
    }

    [Fact]
    public async Task GetRecord_ReturnsFileSize()
    {
        // Arrange
        var content = "Content for get test";
        var expectedSize = System.Text.Encoding.UTF8.GetBytes(content).Length;
        var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "get-size-test.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var uploadedRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Act
        var retrievedRecord = await _recordBusiness.GetRecord(uid, oid, pid, uploadedRecord.Id, true);

        // Assert
        Assert.NotNull(retrievedRecord);
        Assert.NotNull(retrievedRecord.FileSize);
        Assert.Equal(expectedSize, retrievedRecord.FileSize);
    }

    [Fact]
    public async Task GetAllRecords_ReturnsFileSizes()
    {
        // Arrange - Upload multiple files with different sizes
        var file1Content = "Small file";
        var file1Size = System.Text.Encoding.UTF8.GetBytes(file1Content).Length;
        var ms1 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(file1Content));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "small.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var file2Content = new string('B', 5000); // Larger file
        var file2Size = System.Text.Encoding.UTF8.GetBytes(file2Content).Length;
        var ms2 = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(file2Content));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "large.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);
        await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file2);

        // Act
        var allRecords = await _recordBusiness.GetAllRecords(uid, oid, pid, did, true);

        // Assert
        var uploadedRecords = allRecords.Where(r => r.Name == "small.txt" || r.Name == "large.txt").ToList();
        Assert.Equal(2, uploadedRecords.Count);
        Assert.All(uploadedRecords, r => Assert.NotNull(r.FileSize));

        var smallFile = uploadedRecords.First(r => r.Name == "small.txt");
        var largeFile = uploadedRecords.First(r => r.Name == "large.txt");

        Assert.Equal(file1Size, smallFile.FileSize);
        Assert.Equal(file2Size, largeFile.FileSize);
        Assert.True(largeFile.FileSize > smallFile.FileSize);
    }

    [Fact]
    public async Task CompleteUpload_ChunkedUpload_CapturesCorrectFileSize()
    {
        // Arrange
        var content = "Chunked upload content with multiple parts that will be merged";
        var expectedSize = System.Text.Encoding.UTF8.GetBytes(content).Length;
        var chunks = new[] { "Chunked upload ", "content with ", "multiple parts ", "that will be merged" };

        var session = await _fileBusiness.StartUpload(
            oid, pid, did, osid,
            new FileUploadInitRequestDto { FileName = "chunked-size.txt", FileSize = expectedSize }
        );

        // Act - Upload chunks
        for (int i = 0; i < chunks.Length; i++)
        {
            await _fileBusiness.UploadChunk(oid, pid, did, osid, CreateFormFile(chunks[i]), session.UploadId, i);
        }

        var completeRequest = new FileUploadCompleteRequestDto
        {
            UploadId = session.UploadId,
            FileName = "chunked-size.txt",
            TotalChunks = chunks.Length
        };

        var result = await _fileBusiness.CompleteUpload(uid, oid, pid, did, osid, completeRequest);

        // Assert
        Assert.NotNull(result.FileSize);
        Assert.Equal(expectedSize, result.FileSize);

        // Verify actual file size matches
        var filePath = result.Uri;
        var actualFileSize = new FileInfo(filePath).Length;
        Assert.Equal(expectedSize, actualFileSize);
    }

    [Fact]
    public async Task UploadFile_EmptyFile_CapturesZeroSize()
    {
        // Arrange
        var ms = new MemoryStream(Array.Empty<byte>());
        var file = new FormFile(ms, 0, 0, "file", "empty.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Act & Assert - Should throw because empty files aren't allowed
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadFile(uid, oid, pid, did, osid, file)
        );
    }

    #endregion

    #region BackfillFileSizes Tests

    [Fact]
    public async Task BackfillFileSizes_ThrowsException_WhenBothOrganizationAndProjectAreNull()
    {
        // Arrange & Act & Assert
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.BackfillFileSizes(null, null));

        Assert.Contains("At least one of organization or project must be specified", exception.Message);
    }

    [Fact]
    public async Task BackfillFileSizes_OnlyBackfillsRecordsWithUriAndObjectStorageId()
    {
        // Arrange: Create records with various states
        var content = "Test content";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "valid.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        // Upload a valid file (has URI and ObjectStorageId)
        var validRecord = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Manually clear FileSize to simulate old record
        var dbRecord = await Context.Records.FindAsync(validRecord.Id);
        dbRecord.FileSize = null;
        await Context.SaveChangesAsync();

        // Create a record without URI
        var recordWithoutUri = new Record
        {
            Name = "No URI",
            ClassId = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid).Id,
            DataSourceId = did,
            ProjectId = pid,
            OrganizationId = oid,
            OriginalId = "greg-123",
            Description = "fake record with no URI",
            Properties = "{\"test\":\"value\"}",
            Uri = null, // No URI
            ObjectStorageId = osid,
            FileSize = null,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Records.Add(recordWithoutUri);

        // Create a record without ObjectStorageId
        var recordWithoutStorageId = new Record
        {
            Name = "No Storage ID",
            ClassId = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid).Id,
            DataSourceId = did,
            ProjectId = pid,
            OrganizationId = oid,
            OriginalId = "phil-123",
            Description = "fake record with no object storage",
            Properties = "{\"test\":\"value\"}",
            Uri = "some-uri",
            ObjectStorageId = null, // No ObjectStorageId
            FileSize = null,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };
        Context.Records.Add(recordWithoutStorageId);
        await Context.SaveChangesAsync();

        // Act
        await _fileBusiness.BackfillFileSizes(oid, pid);

        // Assert: Only the valid record should have FileSize backfilled
        var validAfter = await Context.Records.FindAsync(validRecord.Id);
        var noUriAfter = await Context.Records.FindAsync(recordWithoutUri.Id);
        var noStorageAfter = await Context.Records.FindAsync(recordWithoutStorageId.Id);

        Assert.NotNull(validAfter.FileSize);
        Assert.Null(noUriAfter.FileSize);
        Assert.Null(noStorageAfter.FileSize);
    }

    [Fact]
    public async Task BackfillFileSizes_SkipsRecordsWithExistingFileSize()
    {
        // Arrange: Upload a file with FileSize already set
        var content = "Test content";
        var expectedSize = Encoding.UTF8.GetBytes(content).Length;
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "existing-size.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // Verify FileSize is already set
        var dbRecord = await Context.Records.FindAsync(record.Id);
        Assert.NotNull(dbRecord.FileSize);
        var originalSize = dbRecord.FileSize;

        // Act
        await _fileBusiness.BackfillFileSizes(oid, pid);

        // Assert: FileSize should remain unchanged
        var afterBackfill = await Context.Records.FindAsync(record.Id);
        Assert.Equal(originalSize, afterBackfill.FileSize);
    }

    [Fact]
    public async Task BackfillFileSizes_FiltersToOrganization_WhenOrganizationIdProvided()
    {
        // Arrange: Create second organization
        var org2 = new Organization { Name = "Organization 2" };
        Context.Organizations.Add(org2);
        await Context.SaveChangesAsync();
        var org2Id = org2.Id;

        var project2 = new Project { Name = "Test Project 2", OrganizationId = org2Id };
        Context.Projects.Add(project2);
        await Context.SaveChangesAsync();
        var pid2 = project2.Id;

        var dataSource2 = new DataSource
        {
            Name = "Test Data Source 2",
            ProjectId = pid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = org2Id
        };
        Context.DataSources.Add(dataSource2);
        await Context.SaveChangesAsync();
        var did2 = dataSource2.Id;

        var osConfig2 = new ObjectStorageConfigDto { MountPath = _testDirectory };
        var objectStorage2 = new ObjectStorage
        {
            Name = "Test Object Storage 2",
            ProjectId = pid2,
            OrganizationId = org2Id,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(osConfig2)
        };
        Context.ObjectStorages.Add(objectStorage2);
        await Context.SaveChangesAsync();
        var osid2 = objectStorage2.Id;

        // Upload files to both organizations
        var content = "Test content";
        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "org1-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var org1Record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);

        var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "org2-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var org2Record = await _fileBusiness.UploadFile(uid, org2Id, pid2, did2, osid2, file2);

        // Clear FileSizes
        var db1 = await Context.Records.FindAsync(org1Record.Id);
        var db2 = await Context.Records.FindAsync(org2Record.Id);
        db1.FileSize = null;
        db2.FileSize = null;
        await Context.SaveChangesAsync();

        // Act: Backfill only for organization 1
        await _fileBusiness.BackfillFileSizes(oid, null);

        // Assert: Only org1 record should have FileSize backfilled
        var org1After = await Context.Records.FindAsync(org1Record.Id);
        var org2After = await Context.Records.FindAsync(org2Record.Id);

        Assert.NotNull(org1After.FileSize);
        Assert.Null(org2After.FileSize);
    }

    [Fact]
    public async Task BackfillFileSizes_FiltersToProject_WhenProjectIdProvided()
    {
        // Arrange: Create second project in same organization
        var project2 = new Project { Name = "Test Project 2", OrganizationId = oid };
        Context.Projects.Add(project2);
        await Context.SaveChangesAsync();
        var pid2 = project2.Id;

        var dataSource2 = new DataSource
        {
            Name = "Test Data Source 2",
            ProjectId = pid2,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.DataSources.Add(dataSource2);
        await Context.SaveChangesAsync();
        var did2 = dataSource2.Id;

        var osConfig2 = new ObjectStorageConfigDto { MountPath = _testDirectory };
        var objectStorage2 = new ObjectStorage
        {
            Name = "Test Object Storage 2",
            ProjectId = pid2,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(osConfig2)
        };
        Context.ObjectStorages.Add(objectStorage2);
        await Context.SaveChangesAsync();
        var osid2 = objectStorage2.Id;

        // Upload files to both projects
        var content = "Test content";
        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "project1-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var project1Record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);

        var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "project2-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var project2Record = await _fileBusiness.UploadFile(uid, oid, pid2, did2, osid2, file2);

        // Clear FileSizes
        var db1 = await Context.Records.FindAsync(project1Record.Id);
        var db2 = await Context.Records.FindAsync(project2Record.Id);
        db1.FileSize = null;
        db2.FileSize = null;
        await Context.SaveChangesAsync();

        // Act: Backfill only for project 1
        await _fileBusiness.BackfillFileSizes(oid, pid);

        // Assert: Only project1 record should have FileSize backfilled
        var project1After = await Context.Records.FindAsync(project1Record.Id);
        var project2After = await Context.Records.FindAsync(project2Record.Id);

        Assert.NotNull(project1After.FileSize);
        Assert.Null(project2After.FileSize);
    }

    [Fact]
    public async Task BackfillFileSizes_FiltersToOrganizationAndProject_WhenBothProvided()
    {
        // Arrange: Create second organization and projects
        var org2 = new Organization { Name = "Organization 2" };
        Context.Organizations.Add(org2);
        await Context.SaveChangesAsync();
        var org2Id = org2.Id;

        var org1Project2 = new Project { Name = "Org1 Project 2", OrganizationId = oid };
        var org2Project1 = new Project { Name = "Org2 Project 1", OrganizationId = org2Id };
        Context.Projects.AddRange(org1Project2, org2Project1);
        await Context.SaveChangesAsync();

        // Create necessary infrastructure for org1project2
        var ds1p2 = new DataSource
        {
            Name = "DS Org1 Project2",
            ProjectId = org1Project2.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = oid
        };
        Context.DataSources.Add(ds1p2);
        await Context.SaveChangesAsync();

        var os1p2Config = new ObjectStorageConfigDto { MountPath = _testDirectory };
        var os1p2 = new ObjectStorage
        {
            Name = "OS Org1 Project2",
            ProjectId = org1Project2.Id,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os1p2Config)
        };
        Context.ObjectStorages.Add(os1p2);
        await Context.SaveChangesAsync();

        // Create necessary infrastructure for org2project1
        var ds2p1 = new DataSource
        {
            Name = "DS Org2 Project1",
            ProjectId = org2Project1.Id,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid,
            OrganizationId = org2Id
        };
        Context.DataSources.Add(ds2p1);
        await Context.SaveChangesAsync();

        var os2p1Config = new ObjectStorageConfigDto { MountPath = _testDirectory };
        var os2p1 = new ObjectStorage
        {
            Name = "OS Org2 Project1",
            ProjectId = org2Project1.Id,
            OrganizationId = org2Id,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(os2p1Config)
        };
        Context.ObjectStorages.Add(os2p1);
        await Context.SaveChangesAsync();

        // Upload files
        var content = "Test content";

        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "org1-proj1.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var org1proj1Record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);

        var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "org1-proj2.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var org1proj2Record = await _fileBusiness.UploadFile(uid, oid, org1Project2.Id, ds1p2.Id, os1p2.Id, file2);

        var ms3 = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file3 = new FormFile(ms3, 0, ms3.Length, "file", "org2-proj1.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var org2proj1Record = await _fileBusiness.UploadFile(uid, org2Id, org2Project1.Id, ds2p1.Id, os2p1.Id, file3);

        // Clear FileSizes
        var db1 = await Context.Records.FindAsync(org1proj1Record.Id);
        var db2 = await Context.Records.FindAsync(org1proj2Record.Id);
        var db3 = await Context.Records.FindAsync(org2proj1Record.Id);
        db1.FileSize = null;
        db2.FileSize = null;
        db3.FileSize = null;
        await Context.SaveChangesAsync();

        // Act: Backfill only for org1, project1
        await _fileBusiness.BackfillFileSizes(oid, pid);

        // Assert: Only org1proj1 record should have FileSize backfilled
        var after1 = await Context.Records.FindAsync(org1proj1Record.Id);
        var after2 = await Context.Records.FindAsync(org1proj2Record.Id);
        var after3 = await Context.Records.FindAsync(org2proj1Record.Id);

        Assert.NotNull(after1.FileSize);
        Assert.Null(after2.FileSize);
        Assert.Null(after3.FileSize);
    }

    [Fact]
    public async Task BackfillFileSizes_HandlesMultipleObjectStorages()
    {
        // Arrange: Create second storage in same project
        var osConfig2 = new ObjectStorageConfigDto { MountPath = _testDirectory };
        var objectStorage2 = new ObjectStorage
        {
            Name = "Test Object Storage 2",
            ProjectId = pid,
            OrganizationId = oid,
            Type = "filesystem",
            ConfigEncrypted = _encryptionHelper.SerializeAndEncrypt(osConfig2)
        };
        Context.ObjectStorages.Add(objectStorage2);
        await Context.SaveChangesAsync();
        var osid2 = objectStorage2.Id;

        // Upload files to both storages
        var content1 = "Content for storage 1";
        var ms1 = new MemoryStream(Encoding.UTF8.GetBytes(content1));
        var file1 = new FormFile(ms1, 0, ms1.Length, "file", "storage1-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var record1 = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file1);

        var content2 = "Content for storage 2";
        var ms2 = new MemoryStream(Encoding.UTF8.GetBytes(content2));
        var file2 = new FormFile(ms2, 0, ms2.Length, "file", "storage2-file.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };
        var record2 = await _fileBusiness.UploadFile(uid, oid, pid, did, osid2, file2);

        // Clear FileSizes
        var db1 = await Context.Records.FindAsync(record1.Id);
        var db2 = await Context.Records.FindAsync(record2.Id);
        db1.FileSize = null;
        db2.FileSize = null;
        await Context.SaveChangesAsync();

        // Act
        await _fileBusiness.BackfillFileSizes(oid, pid);

        // Assert: Both should be backfilled correctly
        var after1 = await Context.Records.FindAsync(record1.Id);
        var after2 = await Context.Records.FindAsync(record2.Id);

        Assert.NotNull(after1.FileSize);
        Assert.NotNull(after2.FileSize);
        Assert.Equal(Encoding.UTF8.GetBytes(content1).Length, after1.FileSize);
        Assert.Equal(Encoding.UTF8.GetBytes(content2).Length, after2.FileSize);
    }

    // Verifies that invalid batch sizes are rejected before any backfill work starts.
    [Fact]
    public async Task BackfillFileSizes_ThrowsException_WhenBatchSizeIsZeroOrNegative()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.BackfillFileSizes(oid, pid, batchSize: 0));
    }

    // Verifies that invalid maxBatches values are rejected before any backfill work starts.
    [Fact]
    public async Task BackfillFileSizes_ThrowsException_WhenMaxBatchesIsZeroOrNegative()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.BackfillFileSizes(oid, pid, maxBatches: 0));
    }

    // Verifies that archived records are excluded from file size backfill.
    [Fact]
    public async Task BackfillFileSizes_SkipsArchivedRecords()
    {
        var record = await CreateBackfillFileRecord(
            "archived-backfill.txt",
            "archived content",
            osid,
            isArchived: true);

        var result = await _fileBusiness.BackfillFileSizes(oid, pid);

        var afterBackfill = await Context.Records.FindAsync(record.Id);

        Assert.Equal(0, result.Processed);
        Assert.Equal(0, result.Updated);
        Assert.Equal(0, result.Failed);
        Assert.Null(result.LastRecordId);
        Assert.Null(afterBackfill!.FileSize);
    }

    // Verifies that only records with IDs greater than afterRecordId are processed.
    [Fact]
    public async Task BackfillFileSizes_RespectsAfterRecordId()
    {
        var skippedRecord = await CreateBackfillFileRecord(
            "before-cursor.txt",
            "before cursor",
            osid);

        var processedRecord = await CreateBackfillFileRecord(
            "after-cursor.txt",
            "after cursor",
            osid);

        var result = await _fileBusiness.BackfillFileSizes(
            oid,
            pid,
            afterRecordId: skippedRecord.Id);

        var skippedAfter = await Context.Records.FindAsync(skippedRecord.Id);
        var processedAfter = await Context.Records.FindAsync(processedRecord.Id);

        Assert.Equal(1, result.Processed);
        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.Failed);
        Assert.Equal(processedRecord.Id, result.LastRecordId);
        Assert.Null(skippedAfter!.FileSize);
        Assert.NotNull(processedAfter!.FileSize);
    }

    // Verifies that one backfill call is bounded by batchSize multiplied by maxBatches.
    [Fact]
    public async Task BackfillFileSizes_ProcessesAtMostBatchSizeTimesMaxBatches()
    {
        var records = new List<Record>();

        for (var i = 0; i < 5; i++)
        {
            records.Add(await CreateBackfillFileRecord(
                $"bounded-backfill-{i}.txt",
                $"bounded content {i}",
                osid));
        }

        var result = await _fileBusiness.BackfillFileSizes(
            oid,
            pid,
            batchSize: 2,
            maxBatches: 2);

        var recordIds = records.Select(r => r.Id).ToList();

        var updatedCount = Context.Records
            .Count(r => recordIds.Contains(r.Id) && r.FileSize != null);

        var remainingCount = Context.Records
            .Count(r => recordIds.Contains(r.Id) && r.FileSize == null);

        Assert.Equal(4, result.Processed);
        Assert.Equal(4, result.Updated);
        Assert.Equal(0, result.Failed);
        Assert.Equal(4, updatedCount);
        Assert.Equal(1, remainingCount);
        Assert.NotNull(result.LastRecordId);
    }

    // Verifies that one failed file lookup does not prevent other records from being saved.
    [Fact]
    public async Task BackfillFileSizes_ContinuesWhenOneFileFails()
    {
        var firstGoodRecord = await CreateBackfillFileRecord(
            "good-backfill-file.txt",
            "good content",
            osid);

        var badRecord = await CreateBackfillFileRecord(
            "missing-backfill-file.txt",
            "missing content",
            osid);

        var secondGoodRecord = await CreateBackfillFileRecord(
            "second-good-backfill-file.txt",
            "second good content",
            osid);

        File.Delete(badRecord.Uri!);

        var result = await _fileBusiness.BackfillFileSizes(oid, pid);

        var firstGoodAfter = await Context.Records.FindAsync(firstGoodRecord.Id);
        var badAfter = await Context.Records.FindAsync(badRecord.Id);
        var secondGoodAfter = await Context.Records.FindAsync(secondGoodRecord.Id);

        Assert.Equal(3, result.Processed);
        Assert.Equal(2, result.Updated);
        Assert.Equal(1, result.Failed);
        Assert.Equal(secondGoodRecord.Id, result.LastRecordId);

        Assert.NotNull(firstGoodAfter!.FileSize);
        Assert.Null(badAfter!.FileSize);
        Assert.NotNull(secondGoodAfter!.FileSize);
    }

    // Scenario test - Verifies that a later call can resume from the LastRecordId returned by a previous bounded call.
    [Fact]
    public async Task BackfillFileSizes_CanResumeFromLastRecordId()
    {
        var records = new List<Record>();

        for (var i = 0; i < 5; i++)
        {
            records.Add(await CreateBackfillFileRecord(
                $"resume-backfill-{i}.txt",
                $"resume content {i}",
                osid));
        }

        var firstResult = await _fileBusiness.BackfillFileSizes(
            oid,
            pid,
            batchSize: 2,
            maxBatches: 1);

        var secondResult = await _fileBusiness.BackfillFileSizes(
            oid,
            pid,
            afterRecordId: firstResult.LastRecordId,
            batchSize: 10,
            maxBatches: 1);

        var updatedCount = 0;

        foreach (var record in records)
        {
            var dbRecord = await Context.Records.FindAsync(record.Id);

            if (dbRecord?.FileSize != null)
                updatedCount++;
        }

        Assert.Equal(2, firstResult.Processed);
        Assert.Equal(2, firstResult.Updated);
        Assert.Equal(0, firstResult.Failed);
        Assert.NotNull(firstResult.LastRecordId);

        Assert.Equal(3, secondResult.Processed);
        Assert.Equal(3, secondResult.Updated);
        Assert.Equal(0, secondResult.Failed);
        Assert.Equal(records.Max(r => r.Id), secondResult.LastRecordId);

        Assert.Equal(5, updatedCount);
    }

    // Verifies that project storage size cache is cleared after backfill
    [Fact]
    public async Task BackfillFileSizes_InvalidateProjectStorageSizeCache()
    {
        var cacheKey = CacheKeys.ProjectStorageSize(pid);

        await CacheService.Instance.SetAsync(
            cacheKey,
            999L,
            TimeSpan.FromHours(1));

        await CreateBackfillFileRecord(
            "cache-invalidation-backfill.txt",
            "cache invalidation content",
            osid);

        await _fileBusiness.BackfillFileSizes(oid, pid);

        var cachedValue = await CacheService.Instance.GetAsync<long?>(cacheKey);

        Assert.Null(cachedValue);
    }

    // Verifies that backfill updates FileSize for a filesystem record without an ObjectStorageId, but exists.
    [Fact]
    public async Task BackfillFileSizes_BackfillsRecordWithoutObjectStorageId_WhenFileExists()
    {
        var filePath = Path.Combine(_testDirectory, "legacy-file.txt");

        await File.WriteAllTextAsync(
            filePath,
            "legacy content");

        var record = new Record
        {
            Name = "legacy-file.txt",
            Description = "legacy-file.txt",
            ClassId = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid).Id,
            DataSourceId = did,
            ProjectId = pid,
            OrganizationId = oid,
            OriginalId = Guid.NewGuid().ToString(),
            Properties = "{}",
            Uri = filePath,
            ObjectStorageId = null,
            FileSize = null,
            IsArchived = false,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = uid
        };

        Context.Records.Add(record);
        await Context.SaveChangesAsync();

        var result = await _fileBusiness.BackfillFileSizes(oid, pid);

        var updated = await Context.Records.FindAsync(record.Id);

        Assert.Equal(1, result.Processed);
        Assert.Equal(1, result.Updated);
        Assert.Equal(0, result.Failed);

        Assert.NotNull(updated!.FileSize);
        Assert.Equal(
            Encoding.UTF8.GetBytes("legacy content").Length,
            updated.FileSize);
    }

    #endregion

    #region CreateUploadTus Tests

    [Fact]
    public async Task CreateUpload_CreatesUploadDirectory_AndReturnsSessionInfo()
    {
        // Arrange
        var request = new FileUploadInitRequestDto
        {
            FileName = "bigfile.bin",
            FileSize = 2L * 1024 * 1024 * 1024 // 2GB
        };

        // Act
        var session = await _fileBusiness.CreateUploadTus(
            oid,
            pid,
            did,
            osid,
            request
        );

        // Assert
        Assert.NotNull(session);
        Assert.False(string.IsNullOrWhiteSpace(session.UploadId));

        var uploadPath = Path.Combine(
            _testDirectory,
            $"org_{oid}",
            $"project_{pid}",
            $"datasource_{did}",
            "uploads",
            session.UploadId
        );

        Assert.True(Directory.Exists(uploadPath));
    }
    #endregion

    #region GetUploadOffset Tests

    [Fact]
    public async Task GetUploadOffset_WithExplicitDataSourceAndObjectStorage_ReturnsOffsetAndLength()
    {
        // Arrange
        const string uploadId = "test-upload-id";
        const long expectedOffset = 25;
        const long expectedLength = 100;

        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(expectedOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(expectedLength);

        // Act
        var result = await _fileBusiness.GetUploadOffsetTus(
            oid,
            pid,
            did,
            osid,
            uploadId);

        // Assert
        Assert.Equal(expectedOffset, result.Item1);
        Assert.Equal(expectedLength, result.Item2);

        _fileBusinessFactory.Verify(
            x => x.CreateFileBusiness("filesystem"),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);
    }

    [Fact]
    public async Task GetUploadOffset_WithNullDataSourceAndObjectStorage_UsesDefaults()
    {
        // Arrange
        const string uploadId = "test-upload-defaults";
        const long expectedOffset = 10;
        const long expectedLength = 50;

        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(expectedOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(expectedLength);

        // Act
        var result = await _fileBusiness.GetUploadOffsetTus(
            oid,
            pid,
            null,
            null,
            uploadId);

        // Assert
        Assert.Equal(expectedOffset, result.Item1);
        Assert.Equal(expectedLength, result.Item2);

        innerFileBusiness.Verify(
            x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);
    }


    [Fact]
    public async Task GetUploadOffset_WhenGetUploadOffsetFails_DoesNotGetUploadLength()
    {
        // Arrange
        const string uploadId = "test-upload-offset-fails";

        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ThrowsAsync(new InvalidOperationException("Could not get upload offset"));

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.GetUploadOffsetTus(
                oid,
                pid,
                did,
                osid,
                uploadId));

        // Assert
        Assert.Equal("Could not get upload offset", exception.Message);

        innerFileBusiness.Verify(
            x => x.GetUploadOffset(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<string>(),
                It.IsAny<ObjectStorageConfigDto>()),
            Times.Never);
    }
    #endregion

    #region UploadPart Tests

    [Fact]
    public async Task UploadPart_WithValidBody_ReturnsNewOffset()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = 100;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);
    }

    [Fact]
    public async Task UploadPart_WithNullDataSourceAndObjectStorage_UsesDefaults()
    {
        // Arrange
        const string uploadId = "test-upload-part-defaults";
        const long uploadOffset = 5;
        const long expectedNewOffset = 20;
        const long uploadLength = 100;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("chunk content"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            null,
            null,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);
    }

    [Fact]
    public async Task UploadPart_WhenUploadBodyIsNull_ThrowsArgumentException()
    {
        // Arrange
        const string uploadId = "test-null-body";
        const long uploadOffset = 0;

        // Act
        var exception = await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadPartTus(
                oid,
                pid,
                did,
                osid,
                uploadId,
                uploadOffset,
                currentUserId,
                null!));

        // Assert
        Assert.Equal("uploadBody cannot be null", exception.Message);

        _fileBusinessFactory.Verify(
            x => x.CreateFileBusiness(It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task UploadPart_WhenNewOffsetEqualsUploadLength_ReturnsNewOffset()
    {
        // Arrange
        const string uploadId = "test-upload-complete";
        const long uploadOffset = 25;
        const long uploadLength = 50;
        const long expectedNewOffset = 50;
        const string fileName = "test.txt";

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("final chunk"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        var completedFilePath = Path.Combine(_testDirectory, "completed-test.txt");
        await File.WriteAllTextAsync(completedFilePath, "final file contents");

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(fileName);

        innerFileBusiness
            .Setup(x => x.CompleteUploadTus(
                oid,
                pid,
                did,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadId,
                It.IsAny<Guid>(),
                fileName))
            .ReturnsAsync(completedFilePath);

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            uid,
            uploadBody);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(x => x.GetFileNameTus(
            oid,
            pid,
            did,
            uploadId,
            It.IsAny<ObjectStorageConfigDto>()), Times.Once);

        innerFileBusiness.Verify(x => x.CompleteUploadTus(
            oid,
            pid,
            did,
            It.IsAny<ObjectStorageConfigDto>(),
            uploadId,
            It.IsAny<Guid>(),
            fileName), Times.Once);
    }

    [Fact]
    public async Task UploadPart_WhenUploadCompletes_DoesNotCalculateFileContentHash()
    {
        // Arrange
        const string uploadId = "test-tus-upload-complete-no-hash";
        const long uploadOffset = 25;
        const long uploadLength = 50;
        const long expectedNewOffset = 50;
        const string fileName = "tus-no-hash.txt";

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("final chunk"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        var completedFilePath = Path.Combine(_testDirectory, "completed-tus-no-hash.txt");
        await File.WriteAllTextAsync(completedFilePath, "final file contents");

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(fileName);

        innerFileBusiness
            .Setup(x => x.CompleteUploadTus(
                oid,
                pid,
                did,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadId,
                It.IsAny<Guid>(),
                fileName))
            .ReturnsAsync(completedFilePath);

        // Act: this Tus branch reaches the same deferred-hash TODO as the chunked upload paths
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            uid,
            uploadBody);

        // Assert
        Assert.Equal(expectedNewOffset, result);
        var createdRecord = Context.Records.Single(r => r.Name == fileName);
        Assert.Null(createdRecord.FileContentHash);
    }

    [Fact]
    public async Task UploadPart_WhenNewOffsetExceedsUploadLength_ThrowsInvalidOperationException()
    {
        // Arrange
        const string uploadId = "test-offset-too-large";
        const long uploadOffset = 40;
        const long newOffset = 75;
        const long uploadLength = 50;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("too much data"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody))
            .ReturnsAsync(newOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()))
            .ReturnsAsync(uploadLength);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.UploadPartTus(
                oid,
                pid,
                did,
                osid,
                uploadId,
                uploadOffset,
                currentUserId,
                uploadBody));

        // Assert
        Assert.Equal(
            $"Upload offset {newOffset} exceeds declared Upload-Length {uploadLength}",
            exception.Message);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.IsAny<ObjectStorageConfigDto>()),
            Times.Once);
    }

    [Fact]
    public async Task UploadPart_WhenInnerUploadPartFails_DoesNotGetUploadLength()
    {
        // Arrange
        const string uploadId = "test-upload-part-fails";
        const long uploadOffset = 0;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("chunk"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody))
            .ThrowsAsync(new InvalidOperationException("Upload failed"));

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _fileBusiness.UploadPartTus(
                oid,
                pid,
                did,
                osid,
                uploadId,
                uploadOffset,
                currentUserId,
                uploadBody));

        // Assert
        Assert.Equal("Upload failed", exception.Message);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.IsAny<ObjectStorageConfigDto>(),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<long>(),
                It.IsAny<string>(),
                It.IsAny<ObjectStorageConfigDto>()),
            Times.Never);
    }

    [Fact]
    public async Task UploadPart_MetadataNoClassInformation_ReturnsDefault()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id"
        };

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        var createdRecord = Context.Records
            .SingleOrDefault(r =>
                r.Name == metadata.Name &&
                r.Description == metadata.Description &&
                r.OriginalId == metadata.OriginalId);

        Assert.NotNull(createdRecord);
        Assert.Equal(fileClass.Id, createdRecord.ClassId);
    }

    [Fact]
    public async Task UploadPart_MetadataOnlyClassId_ReturnsCorrectClass()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = fileClass.Id
        };

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        var createdRecord = Context.Records
            .SingleOrDefault(r =>
                r.Name == metadata.Name &&
                r.Description == metadata.Description &&
                r.OriginalId == metadata.OriginalId);

        Assert.NotNull(createdRecord);
        Assert.Equal(fileClass.Id, createdRecord.ClassId);
    }

    [Fact]
    public async Task UploadPart_MetadataOnlyClassName_ReturnsCorrectClass()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name
        };

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        var createdRecord = Context.Records
            .SingleOrDefault(r =>
                r.Name == metadata.Name &&
                r.Description == metadata.Description &&
                r.OriginalId == metadata.OriginalId);

        Assert.NotNull(createdRecord);
        Assert.Equal(fileClass.Id, createdRecord.ClassId);
    }

    [Fact]
    public async Task UploadPart_MetadataClassInformation_ReturnsCorrectClass()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass.Id
        };

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata);

        // Assert
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        var createdRecord = Context.Records
            .SingleOrDefault(r =>
                r.Name == metadata.Name &&
                r.Description == metadata.Description &&
                r.OriginalId == metadata.OriginalId);

        Assert.NotNull(createdRecord);
        Assert.Equal(fileClass.Id, createdRecord.ClassId);
    }

    [Fact]
    public async Task UploadPart_MetadataMismatchingClassInformation_ThrowsArgumentException()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);
        var fileClass2 = Context.Classes.First(c => c.Name == "Report" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = fileClass.Name,
            ClassId = fileClass2.Id
        };

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata));
    }

    [Fact]
    public async Task UploadPart_MetadataInvalidClassId_ThrowsKeyNotFoundException()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata));
    }

    [Fact]
    public async Task UploadPart_MetadataInvalidClassIdAndName_ThrowsKeyNotFoundException()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var fileClass = Context.Classes.First(c => c.Name == "File" && c.ProjectId == pid);

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassId = 4,
            ClassName = fileClass.Name
        };

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata));
    }

    [Fact]
    public async Task UploadPart_MetadataInvalidClassName_CreatesNewClass()
    {
        // Arrange
        const string uploadId = "test-upload-part";
        const long uploadOffset = 0;
        const long expectedNewOffset = 12;
        const long uploadLength = expectedNewOffset;

        using var uploadBody = new MemoryStream(Encoding.UTF8.GetBytes("hello world!"));
        var innerFileBusiness = new Mock<IFileBusiness>();

        _fileBusinessFactory
            .Setup(x => x.CreateFileBusiness("filesystem"))
            .Returns(innerFileBusiness.Object);

        innerFileBusiness
            .Setup(x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody))
            .ReturnsAsync(expectedNewOffset);

        innerFileBusiness
            .Setup(x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)))
            .ReturnsAsync(uploadLength);

        innerFileBusiness
            .Setup(x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)
            ))
            .ReturnsAsync("test-file.txt");

        var metadata = new CreateRecordFileUploadRequestDto
        {
            Name = "Override Name",
            Description = "Override Description",
            Properties = new JsonObject(),
            OriginalId = "override-original-id",
            ClassName = "Bob",
        };

        // Act
        var result = await _fileBusiness.UploadPartTus(
            oid,
            pid,
            did,
            osid,
            uploadId,
            uploadOffset,
            currentUserId,
            uploadBody,
            metadata: metadata);

        // Assert
        var fileClass = Context.Classes.First(c => c.Name == "Bob" && c.ProjectId == pid);
        Assert.Equal(expectedNewOffset, result);

        innerFileBusiness.Verify(
            x => x.UploadPartTus(
                oid,
                pid,
                did,
                uploadId,
                uploadOffset,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory),
                uploadBody),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetUploadLength(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        innerFileBusiness.Verify(
            x => x.GetFileNameTus(
                oid,
                pid,
                did,
                uploadId,
                It.Is<ObjectStorageConfigDto>(c => c != null && c.MountPath == _testDirectory)),
            Times.Once);

        var createdRecord = Context.Records
            .SingleOrDefault(r =>
                r.Name == metadata.Name &&
                r.Description == metadata.Description &&
                r.OriginalId == metadata.OriginalId);

        Assert.NotNull(createdRecord);
        Assert.Equal(fileClass.Id, createdRecord.ClassId);
    }
    #endregion
    
    #region File Count Cache Invalidation Tests

    private static async Task SeedFileCountCacheSentinels(long organizationId, long projectId)
    {
        await CacheService.Instance.SetAsync(CacheKeys.ProjectFileCount(projectId, true), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.ProjectFileCount(projectId, false), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationFileCount(organizationId, true), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationFileCount(organizationId, false), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.SystemFileCount(true), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.SystemFileCount(false), 999, (TimeSpan?)null);
    }

    private static async Task AssertAllFileCountCacheKeysCleared(long organizationId, long projectId)
    {
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.ProjectFileCount(projectId, true)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.ProjectFileCount(projectId, false)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.OrganizationFileCount(organizationId, true)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.OrganizationFileCount(organizationId, false)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.SystemFileCount(true)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.SystemFileCount(false)));
    }

    [Fact]
    public async Task UploadFile_InvalidatesFileCountCache()
    {
        await SeedFileCountCacheSentinels(oid, pid);

        var content = "Cache invalidation upload test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "cache-invalidation-upload.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        await AssertAllFileCountCacheKeysCleared(oid, pid);
    }

    [Fact]
    public async Task DeleteFile_InvalidatesFileCountCache()
    {
        var content = "Cache invalidation delete test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "cache-invalidation-delete.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        await SeedFileCountCacheSentinels(oid, pid);

        await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        await AssertAllFileCountCacheKeysCleared(oid, pid);
    }

    [Fact]
    public async Task UploadFile_DoesNotInvalidateUnrelatedProjectsCache()
    {
        // Arrange: a second project in the same organization
        var project2 = new Project { Name = "Unrelated Project", OrganizationId = oid };
        Context.Projects.Add(project2);
        await Context.SaveChangesAsync();
        var pid2 = project2.Id;

        var pid2Key = CacheKeys.ProjectFileCount(pid2, true);
        await CacheService.Instance.SetAsync(pid2Key, 999, (TimeSpan?)null);
        await SeedFileCountCacheSentinels(oid, pid);

        var content = "Scoped invalidation test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "scoped-invalidation.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        // pid's own project-scope key is cleared
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.ProjectFileCount(pid, true)));

        // pid2's key is untouched — the invalidation is scoped to the mutated project only
        Assert.Equal(999, await CacheService.Instance.GetAsync<int?>(pid2Key));
    }

    #endregion
    #region Data Modality Count Cache Invalidation Tests

    private static async Task SeedModalityCountCacheSentinels(long organizationId, long projectId)
    {
        await CacheService.Instance.SetAsync(CacheKeys.ProjectModalityCount(projectId), 999, (TimeSpan?)null);
        await CacheService.Instance.SetAsync(CacheKeys.OrganizationModalityCount(organizationId), 999, (TimeSpan?)null);
    }

    private static async Task AssertAllModalityCountCacheKeysCleared(long organizationId, long projectId)
    {
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.ProjectModalityCount(projectId)));
        Assert.Null(await CacheService.Instance.GetAsync<int?>(CacheKeys.OrganizationModalityCount(organizationId)));
    }

    [Fact]
    public async Task UploadFile_InvalidatesModalityCountCache()
    {
        await SeedModalityCountCacheSentinels(oid, pid);

        var content = "Modality cache invalidation upload test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "modality-cache-invalidation-upload.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        await AssertAllModalityCountCacheKeysCleared(oid, pid);
    }

    [Fact]
    public async Task DeleteFile_InvalidatesModalityCountCache()
    {
        // DeleteFile bypasses RecordBusiness.DeleteRecord (it calls a private DeleteFileRecordOnly
        // helper directly), so invalidation must be wired up explicitly on this path too — this
        // test exists specifically to catch that gap.
        var content = "Modality cache invalidation delete test";
        var ms = new MemoryStream(Encoding.UTF8.GetBytes(content));
        var file = new FormFile(ms, 0, ms.Length, "file", "modality-cache-invalidation-delete.txt")
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/plain"
        };

        var record = await _fileBusiness.UploadFile(uid, oid, pid, did, osid, file);

        await SeedModalityCountCacheSentinels(oid, pid);

        await _fileBusiness.DeleteFile(uid, oid, pid, record.Id);

        await AssertAllModalityCountCacheKeysCleared(oid, pid);
    }

    #endregion

    private static IFormFile CreateTestCsvFile(string content, string fileName = "test.csv")
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        var stream = new MemoryStream(bytes);
        stream.Position = 0;
        return new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = "text/csv"
        };
    }


    private static IFormFile CreateTestCsvFile(string headers, int rowCount, string fileName = "test.csv")
    {
        var sb = new StringBuilder();
        sb.AppendLine(headers);
        for (var i = 0; i < rowCount; i++)
            sb.AppendLine($"2024-01-01T00:00:0{i},sensor_{i % 5},{i}.{i},{20 + i}.0,{1000 + i}.0");

        return CreateTestCsvFile(sb.ToString(), fileName);
    }


    private async Task<RecordResponseDto> UploadAzureCsv(string headers, int rowCount, string fileName = "base.csv")
    {
        var file = CreateTestCsvFile(headers, rowCount, fileName);
        return await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, file);
    }

    private async Task<Record> GetRecordEntity(long recordId)
    {
        var record = await Context.Records.FirstOrDefaultAsync(r => r.Id == recordId);
        Assert.NotNull(record);
        return record!;
    }

    private RecordResponseDto MapRecordToDto(Record record)
    {
        if (record == null)
            throw new ArgumentNullException(nameof(record));

        return new RecordResponseDto
        {
            Id = record.Id,
            Name = record.Name,
            Description = record.Description,
            Uri = record.Uri,
            Properties = record.Properties ?? string.Empty,  // avoid null
            ObjectStorageId = record.ObjectStorageId,
            OriginalId = record.OriginalId ?? string.Empty,
            ClassId = record.ClassId,
            DataSourceId = record.DataSourceId,
            ProjectId = record.ProjectId,
            OrganizationId = record.OrganizationId,
            LastUpdatedAt = record.LastUpdatedAt,
            LastUpdatedBy = record.LastUpdatedBy,
            IsArchived = record.IsArchived,
            FileType = record.FileType,
            FileSize = record.FileSize,
            Embedded = record.Embedded,
            Tags = record.Tags?.Select(t => new RecordTagDto
            {
                // Map properties as needed
                Id = t.Id,
                Name = t.Name
            }).ToList() ?? new List<RecordTagDto>(),
            Labels = record.Labels?.Select(l => new RecordLabelDto
            {
                // Map properties as needed
                Id = l.Id,
                Name = l.Name
            }).ToList() ?? new List<RecordLabelDto>()
        };
    }

    private async Task<RecordResponseDto> UploadFilesystemCsv(string headers, int rowCount, string fileName = "base.csv")
    {
        var file = CreateTestCsvFile(headers, rowCount, fileName);
        return await _fileBusiness.UploadFile(
            uid, oid, pid, did, osid, file);
    }

    private async Task<RecordResponseDto> PrepareRecordDtoWithAppendedFilesAsync()
    {
        // Upload initial file
        var result = await UploadFilesystemCsv(CsvHeaders, 5, "dataset.csv");

        // Create append file
        var appendFile = CreateTestCsvFile(CsvHeaders, 3, "append.csv");

        // Append to the base file
        await _olapBusiness.AppendTabularBlob(uid, oid, pid, result.Id, 1, appendFile);

        // Retrieve updated record entity
        var record = await GetRecordEntity(result.Id);

        // Map to DTO
        var recordDto = new RecordResponseDto
        {
            Id = record.Id,
            Name = record.Name,
            Uri = record.Uri,
            OrganizationId = record.OrganizationId,
            ProjectId = record.ProjectId,
            DataSourceId = record.DataSourceId,
            FileType = record.FileType,
            ObjectStorageId = osid
        };

        return recordDto;
    }

}
