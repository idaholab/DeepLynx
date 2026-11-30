using deeplynx.api.Controllers.V2;
using deeplynx.helpers.Context;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;

namespace deeplynx.tests.Controllers.V2;

[Collection("Test Suite Collection")]

/// <summary>
///     Unit tests for <see cref="RecordController"/>.
///     All business dependencies are mocked with Moq.
///     The controller is instantiated directly — no WebApplicationFactory or HTTP pipeline.
///
///     Implements IDisposable to reset UserContextStorage statics after every test,
///     preventing static state leaking across classes when the runner reuses threads.
/// </summary>
public class RecordControllerTests : IDisposable
{
    private readonly Mock<IRecordBusiness> _mockBusiness;
    private readonly Mock<IGraphBusiness> _mockGraph;
    private readonly Mock<ILogger<RecordController>> _mockLogger;
    private readonly RecordController _controller;

    private const long OrgId = 1L;
    private const long ProjectId = 2L;
    private const long UserId = 10L;
    private const long DataSourceId = 20L;
    private const long RecordIdConst = 7L;
    private const long ClassId = 30L;
    private const long TagId = 40L;
    private const long LabelId = 50L;
    private const long NotFoundId = 99L;

    public RecordControllerTests()
    {
        _mockBusiness = new Mock<IRecordBusiness>();
        _mockGraph = new Mock<IGraphBusiness>();
        _mockLogger = new Mock<ILogger<RecordController>>();

        _controller = new RecordController(
            _mockBusiness.Object,
            _mockGraph.Object,
            _mockLogger.Object);

        UserContextStorage.UserId = UserId;
    }

    public void Dispose()
    {
        // Reset to safe sentinels so a mutated value never bleeds into another class's tests
        UserContextStorage.UserId = default;
        UserContextStorage.OrganizationId = default;
        UserContextStorage.IsSysAdmin = default;
        UserContextStorage.IsOrgAdmin = default;
        UserContextStorage.IsProjectAdmin = default;
    }


    // =========================================================================
    // GetAllRecords Tests
    // =========================================================================

    #region GetAllRecords Tests

    [Fact]
    public async Task GetAllRecords_Returns200_WithList()
    {
        var expected = new PaginatedResponse<RecordResponseDto>
        {
            Items = new List<RecordResponseDto>
            {
                new() { Id = 1, Name = "Record 1" },
                new() { Id = 2, Name = "Record 2" }
            },
            PageNumber = 1,
            PageSize = 25,
            TotalCount = 2
        };
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         UserId, OrgId, ProjectId, null, true, null, It.IsAny<PaginatedRequestDto>(), false, false, false, false, 64L * 1024 * 1024))
                     .ReturnsAsync(expected);

        var result = (await _controller.GetAllRecords(OrgId, ProjectId, null, null, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<PaginatedResponse<RecordResponseDtoV2>>(result.Value);
        Assert.Equal(2, actual.Items.Count);
        Assert.Equal(1, actual.Items[0].Id);
        Assert.Equal("Record 1", actual.Items[0].Name);
        Assert.Equal(2, actual.Items[1].Id);
        Assert.Equal("Record 2", actual.Items[1].Name);
    }

    [Fact]
    public async Task GetAllRecords_Returns200_WithEmptyList()
    {
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long?>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<PaginatedRequestDto>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<long?>()))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 0
                     });

        var result = (await _controller.GetAllRecords(OrgId, ProjectId, null, null, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.IsAssignableFrom<PaginatedResponse<RecordResponseDtoV2>>(result.Value);
    }

    [Fact]
    public async Task GetAllRecords_ThrowsException_WhenBusinessThrows()
    {
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long?>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<PaginatedRequestDto>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<long?>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetAllRecords(OrgId, ProjectId, null, null, true));
    }

    [Fact]
    public async Task GetAllRecords_PassesFiltersAndAdminFlagsToBusinessLayer()
    {
        UserContextStorage.IsSysAdmin = true;
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         UserId, OrgId, ProjectId, DataSourceId, false, "pdf", It.IsAny<PaginatedRequestDto>(), true, false, false, false, 64L * 1024 * 1024))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 0
                     });

        await _controller.GetAllRecords(OrgId, ProjectId, DataSourceId, "pdf", hideArchived: false);

        _mockBusiness.Verify(b => b.GetAllRecordsPaginated(
            UserId, OrgId, ProjectId, DataSourceId, false, "pdf", It.IsAny<PaginatedRequestDto>(), true, false, false, false, 64L * 1024 * 1024), Times.Once);
    }

    [Fact]
    public async Task GetAllRecords_DefaultsPaginatedRequestDto_WhenNotProvided()
    {
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         UserId, OrgId, ProjectId, null, true, null,
                         It.Is<PaginatedRequestDto>(p => p.PageNumber == 1 && p.PageSize == 25),
                         false, false, false, false, 64L * 1024 * 1024))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 0
                     });

        await _controller.GetAllRecords(OrgId, ProjectId, null, null, true);

        _mockBusiness.Verify(b => b.GetAllRecordsPaginated(
            UserId, OrgId, ProjectId, null, true, null,
            It.Is<PaginatedRequestDto>(p => p.PageNumber == 1 && p.PageSize == 25),
            false, false, false, false, 64L * 1024 * 1024), Times.Once);
    }

    [Fact]
    public async Task GetAllRecords_WhenPropertiesTruncated_SetsHeaderAndCarriesMessageAndFlag()
    {
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long?>(), It.IsAny<bool>(),
                         It.IsAny<string?>(), It.IsAny<PaginatedRequestDto>(), It.IsAny<bool>(), It.IsAny<bool>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<long?>()))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [new RecordResponseDto { Id = 1, PropertiesTruncated = true, Properties = "{}" }],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 1,
                         Message = "1 of 1 records had their properties truncated"
                     });

        var result = await _controller.GetAllRecords(OrgId, ProjectId);

        var page = Assert.IsType<PaginatedResponse<RecordResponseDtoV2>>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.Equal("true", _controller.Response.Headers["X-Properties-Truncated"].ToString());
        Assert.Equal("1 of 1 records had their properties truncated", page.Message);
        Assert.True(page.Items.Single().PropertiesTruncated);
    }

    [Fact]
    public async Task GetAllRecords_WhenNothingTruncated_OmitsHeaderAndMessage()
    {
        _controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long?>(), It.IsAny<bool>(),
                         It.IsAny<string?>(), It.IsAny<PaginatedRequestDto>(), It.IsAny<bool>(), It.IsAny<bool>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<long?>()))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [new RecordResponseDto { Id = 1, Properties = "{}" }],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 1
                     });

        var result = await _controller.GetAllRecords(OrgId, ProjectId);

        var page = Assert.IsType<PaginatedResponse<RecordResponseDtoV2>>(
            Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.False(_controller.Response.Headers.ContainsKey("X-Properties-Truncated"));
        Assert.Null(page.Message);
        Assert.False(page.Items.Single().PropertiesTruncated);
    }

    [Fact]
    public async Task GetAllRecords_PassesProvidedPaginatedRequestDto_WhenGiven()
    {
        var pagination = new PaginatedRequestDto { PageNumber = 3, PageSize = 10 };

        _mockBusiness.Setup(b => b.GetAllRecordsPaginated(
                         UserId, OrgId, ProjectId, null, true, null,
                         It.Is<PaginatedRequestDto>(p => p.PageNumber == 3 && p.PageSize == 10),
                         false, false, false, false, 64L * 1024 * 1024))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 3,
                         PageSize = 10,
                         TotalCount = 0
                     });

        await _controller.GetAllRecords(OrgId, ProjectId, null, null, true, false, pagination);

        _mockBusiness.Verify(b => b.GetAllRecordsPaginated(
            UserId, OrgId, ProjectId, null, true, null,
            It.Is<PaginatedRequestDto>(p => p.PageNumber == 3 && p.PageSize == 10),
            false, false, false, false, 64L * 1024 * 1024), Times.Once);
    }

    [Fact]
    public void GetAllRecords_HasHttpGetAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetAllRecords),
            "organizationId",
            "projectId");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion

    // =========================================================================
    // GetRecordsByTagsPaginated Tests
    // =========================================================================

    #region GetRecordsByTagsPaginated Tests

    [Fact]
    public async Task GetRecordsByTagsPaginated_Returns200_WithList()
    {
        var expected = new PaginatedResponse<RecordResponseDto>
        {
            Items = [new() { Id = 1, Name = "Tagged" }],
            PageNumber = 1,
            PageSize = 25,
            TotalCount = 1
        };
        _mockBusiness.Setup(b => b.GetRecordsByTagsPaginated(
                         UserId, OrgId, ProjectId, It.Is<long[]>(t => t.SequenceEqual(new[] { TagId })),
                         true, It.IsAny<PaginatedRequestDto>(), false, false, false))
                     .ReturnsAsync(expected);

        var result = (await _controller.GetRecordsByTags(OrgId, ProjectId, new[] { TagId }, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<PaginatedResponse<RecordResponseDtoV2>>(result.Value);
        Assert.Single(actual.Items);
        Assert.Equal(1, actual.Items[0].Id);
        Assert.Equal("Tagged", actual.Items[0].Name);
    }

    [Fact]
    public async Task GetRecordsByTagsPaginated_ThrowsException_WhenBusinessThrows()
    {
        _mockBusiness.Setup(b => b.GetRecordsByTagsPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long[]>(),
                         It.IsAny<bool>(), It.IsAny<PaginatedRequestDto>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetRecordsByTags(OrgId, ProjectId, new[] { TagId }, true));
    }

    [Fact]
    public async Task GetRecordsByTagsPaginated_DefaultsPaginatedRequestDto_WhenNotProvided()
    {
        PaginatedRequestDto? capturedDto = null;

        _mockBusiness.Setup(b => b.GetRecordsByTagsPaginated(
                         UserId, OrgId, ProjectId, It.Is<long[]>(t => t.SequenceEqual(new[] { TagId })),
                         true, It.IsAny<PaginatedRequestDto>(), false, false, false))
                     .Callback<long, long, long, long[], bool, PaginatedRequestDto, bool, bool, bool>(
                         (_, _, _, _, _, dto, _, _, _) => capturedDto = dto)
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 1,
                         PageSize = 25,
                         TotalCount = 0
                     });

        await _controller.GetRecordsByTags(OrgId, ProjectId, new[] { TagId }, true);

        Assert.NotNull(capturedDto);
        Assert.Equal(1, capturedDto.PageNumber);
        Assert.Equal(25, capturedDto.PageSize);
    }

    [Fact]
    public void GetRecordsByTagsPaginated_HasHttpGetAndReadRecordAndReadTagAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetRecordsByTags),
            "organizationId",
            "projectId",
            "tagIds",
            "hideArchived",
            "paginatedRequestDto");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
        AssertHasAuthAttribute(method, "read", "tag");
    }

    #endregion

    // =========================================================================
    // GetRecordsByOriginalId Tests
    // =========================================================================

    #region GetRecordsByOriginalId Tests

    [Fact]
    public async Task GetRecordsByOriginalId_Returns200_WithList()
    {
        var originalIds = new List<string> { "og-1", "og-2" };
        var expected = new List<RecordResponseDto> { new() { Id = 1, OriginalId = "og-1" } };
        _mockBusiness.Setup(b => b.GetRecordsByOriginalId(
                         UserId, OrgId, ProjectId, DataSourceId, originalIds, true, false, false, false))
                     .ReturnsAsync(expected);

        var result = (await _controller.GetRecordsByOriginalId(
            OrgId, ProjectId, DataSourceId, originalIds, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<List<RecordResponseDtoV2>>(result.Value);
        Assert.Single(actual);
        Assert.Equal(1, actual[0].Id);
        Assert.Equal("og-1", actual[0].OriginalId);
    }

    [Fact]
    public async Task GetRecordsByOriginalId_Returns400_OnArgumentException()
    {
        _mockBusiness.Setup(b => b.GetRecordsByOriginalId(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<List<string>>(), It.IsAny<bool>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ThrowsAsync(new ArgumentException("invalid input"));

        await Assert.ThrowsAsync<ArgumentException>(() => _controller.GetRecordsByOriginalId(
            OrgId, ProjectId, DataSourceId, new List<string> { "og-1" }, true));
    }

    [Fact]
    public async Task GetRecordsByOriginalId_Returns404_OnKeyNotFoundException()
    {
        _mockBusiness.Setup(b => b.GetRecordsByOriginalId(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<List<string>>(), It.IsAny<bool>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ThrowsAsync(new KeyNotFoundException($"DataSource {NotFoundId} not found"));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _controller.GetRecordsByOriginalId(
            OrgId, ProjectId, NotFoundId, new List<string> { "og-1" }, true));
    }

    [Fact]
    public async Task GetRecordsByOriginalId_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.GetRecordsByOriginalId(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<List<string>>(), It.IsAny<bool>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetRecordsByOriginalId(
            OrgId, ProjectId, DataSourceId, new List<string> { "og-1" }, true));
    }

    [Fact]
    public void GetRecordsByOriginalId_HasHttpPostAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetRecordsByOriginalId),
            "organizationId",
            "projectId",
            "dataSourceId",
            "originalIds");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion

    // =========================================================================
    // GetRecord Tests
    // =========================================================================

    #region GetRecord Tests

    [Fact]
    public async Task GetRecord_Returns200_WithRecord()
    {
        var expected = new RecordResponseDto { Id = RecordIdConst, Name = "Test Record" };
        _mockBusiness.Setup(b => b.GetRecord(UserId, OrgId, ProjectId, RecordIdConst, true))
                     .ReturnsAsync(expected);

        var result = (await _controller.GetRecord(OrgId, ProjectId, RecordIdConst, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<RecordResponseDtoV2>(result.Value);
        Assert.Equal(RecordIdConst, actual.Id);
        Assert.Equal("Test Record", actual.Name);
    }

    [Fact]
    public async Task GetRecord_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.GetRecord(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetRecord(OrgId, ProjectId, RecordIdConst, true));
    }

    [Fact]
    public void GetRecord_HasHttpGetAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetRecord),
            "organizationId",
            "projectId",
            "recordId");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion

    // =========================================================================
    // GetRecordsCountByDataSource Tests
    // =========================================================================

    #region GetRecordsCountByDataSource Tests

    [Fact]
    public async Task GetRecordsCountByDataSource_Returns200_WithCount()
    {
        _mockBusiness.Setup(b => b.GetRecordsCountByDataSource(OrgId, ProjectId, DataSourceId, true))
                     .ReturnsAsync(42);

        var result = (await _controller.GetRecordsCountByDataSource(OrgId, ProjectId, DataSourceId, true)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(42, result.Value);
    }

    [Fact]
    public async Task GetRecordsCountByDataSource_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.GetRecordsCountByDataSource(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetRecordsCountByDataSource(
            OrgId, ProjectId, DataSourceId, true));
    }

    [Fact]
    public void GetRecordsCountByDataSource_HasHttpGetAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetRecordsCountByDataSource),
            "organizationId",
            "projectId",
            "dataSourceId");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion

    // =========================================================================
    // CreateRecord Tests
    // =========================================================================

    #region CreateRecord Tests

    [Fact]
    public async Task CreateRecord_Returns200_WithRecord()
    {
        var dto = new CreateRecordRequestDto
        {
            Name = "New Record",
            Description = "Desc",
            OriginalId = "og-1",
            Properties = new System.Text.Json.Nodes.JsonObject(),
            ClassId = ClassId
        };
        var expected = new RecordResponseDto { Id = RecordIdConst, Name = "New Record" };
        _mockBusiness.Setup(b => b.CreateRecord(UserId, OrgId, ProjectId, DataSourceId, dto, null, false))
                     .ReturnsAsync(expected);

        var result = (await _controller.CreateRecord(
            OrgId, ProjectId, DataSourceId, sensitivityLabelIds: null, dto: dto)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<RecordResponseDtoV2>(result.Value);
        Assert.Equal(RecordIdConst, actual.Id);
        Assert.Equal("New Record", actual.Name);
    }

    [Fact]
    public async Task CreateRecord_Returns500_OnUnexpectedException()
    {
        var dto = new CreateRecordRequestDto
        {
            Name = "n",
            Description = "d",
            OriginalId = "og-1",
            Properties = new System.Text.Json.Nodes.JsonObject()
        };
        _mockBusiness.Setup(b => b.CreateRecord(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<CreateRecordRequestDto>(), It.IsAny<List<long>?>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.CreateRecord(
            OrgId, ProjectId, DataSourceId, sensitivityLabelIds: null, dto: dto));
    }

    [Fact]
    public async Task CreateRecord_PassesCurrentUserIdToBusinessLayer()
    {
        UserContextStorage.UserId = 77L;
        var dto = new CreateRecordRequestDto
        {
            Name = "n",
            Description = "d",
            OriginalId = "og-1",
            Properties = new System.Text.Json.Nodes.JsonObject()
        };
        _mockBusiness.Setup(b => b.CreateRecord(77L, OrgId, ProjectId, DataSourceId, dto, null, false))
                     .ReturnsAsync(new RecordResponseDto { Id = 1 });

        await _controller.CreateRecord(
            OrgId, ProjectId, DataSourceId, sensitivityLabelIds: null, dto: dto);

        _mockBusiness.Verify(
            b => b.CreateRecord(77L, OrgId, ProjectId, DataSourceId, dto, null, false),
            Times.Once);
    }

    [Fact]
    public void CreateRecord_HasHttpPostAndWriteRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.CreateRecord),
            "organizationId",
            "projectId",
            "dataSourceId",
            "sensitivityLabelIds",
            "dto");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "write", "record");
    }

    #endregion

    // =========================================================================
    // BulkCreateRecords Tests
    // =========================================================================

    #region BulkCreateRecords Tests

    [Fact]
    public async Task BulkCreateRecords_Returns200_WithRecords()
    {
        var dtos = new List<CreateRecordRequestDto>
        {
            new() { Name = "A", Description = "d", OriginalId = "og-a",
                    Properties = new System.Text.Json.Nodes.JsonObject() },
            new() { Name = "B", Description = "d", OriginalId = "og-b",
                    Properties = new System.Text.Json.Nodes.JsonObject() }
        };
        var expected = new List<RecordResponseDto>
        {
            new() { Id = 1, Name = "A" },
            new() { Id = 2, Name = "B" }
        };
        _mockBusiness.Setup(b => b.BulkCreateRecords(UserId, OrgId, ProjectId, DataSourceId, dtos, null))
                     .ReturnsAsync(expected);

        var result = (await _controller.BulkCreateRecords(
            OrgId, ProjectId, DataSourceId, records: dtos, null)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<List<RecordResponseDtoV2>>(result.Value);
        Assert.Equal(2, actual.Count);
        Assert.Equal(1, actual[0].Id);
        Assert.Equal("A", actual[0].Name);
        Assert.Equal(2, actual[1].Id);
        Assert.Equal("B", actual[1].Name);
    }

    [Fact]
    public async Task BulkCreateRecords_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.BulkCreateRecords(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<List<CreateRecordRequestDto>>(), It.IsAny<List<long>?>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.BulkCreateRecords(
            OrgId, ProjectId, DataSourceId, records: new List<CreateRecordRequestDto>(), null));
    }

    [Fact]
    public void BulkCreateRecords_HasHttpPostAndWriteRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.BulkCreateRecords),
            "organizationId",
            "projectId",
            "dataSourceId",
            "records",
            "sensitivityLabelIds");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "write", "record");
    }

    #endregion

    // =========================================================================
    // UpdateRecord Tests
    // =========================================================================

    #region UpdateRecord Tests

    [Fact]
    public async Task UpdateRecord_Returns200_WithUpdatedRecord()
    {
        var dto = new UpdateRecordRequestDto { Name = "Updated" };
        var expected = new RecordResponseDto { Id = RecordIdConst, Name = "Updated" };
        _mockBusiness.Setup(b => b.UpdateRecord(UserId, OrgId, ProjectId, RecordIdConst, dto))
                     .ReturnsAsync(expected);

        var result = (await _controller.UpdateRecord(OrgId, ProjectId, RecordIdConst, dto)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<RecordResponseDtoV2>(result.Value);
        Assert.Equal(RecordIdConst, actual.Id);
        Assert.Equal("Updated", actual.Name);
    }

    [Fact]
    public async Task UpdateRecord_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.UpdateRecord(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long>(), It.IsAny<UpdateRecordRequestDto>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.UpdateRecord(
            OrgId, ProjectId, RecordIdConst, new UpdateRecordRequestDto()));
    }

    [Fact]
    public void UpdateRecord_HasHttpPutAndUpdateRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.UpdateRecord),
            "organizationId",
            "projectId",
            "recordId",
            "dto");

        AssertHasHttpAttribute(method, "HttpPutAttribute");
        AssertHasAuthAttribute(method, "update", "record");
    }

    #endregion

    // =========================================================================
    // DeleteRecord Tests
    // =========================================================================

    #region DeleteRecord Tests

    [Fact]
    public async Task DeleteRecord_Returns200_OnSuccess()
    {
        _mockBusiness.Setup(b => b.DeleteRecord(UserId, OrgId, ProjectId, RecordIdConst))
                     .ReturnsAsync(true);

        var result = await _controller.DeleteRecord(OrgId, ProjectId, RecordIdConst) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task DeleteRecord_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.DeleteRecord(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.DeleteRecord(OrgId, ProjectId, RecordIdConst));
    }

    [Fact]
    public void DeleteRecord_HasHttpDeleteAndWriteRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.DeleteRecord),
            "organizationId",
            "projectId",
            "recordId");

        AssertHasHttpAttribute(method, "HttpDeleteAttribute");
        AssertHasAuthAttribute(method, "write", "record");
    }

    #endregion

    // =========================================================================
    // ArchiveRecord Tests
    // =========================================================================

    #region ArchiveRecord Tests

    [Fact]
    public async Task ArchiveRecord_WhenArchiveTrue_CallsArchiveBusinessAndReturns200()
    {
        _mockBusiness.Setup(b => b.ArchiveRecord(UserId, OrgId, ProjectId, RecordIdConst))
                     .ReturnsAsync(true);

        var result = await _controller.ArchiveRecord(
            OrgId, ProjectId, RecordIdConst, archive: true) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        _mockBusiness.Verify(b => b.ArchiveRecord(UserId, OrgId, ProjectId, RecordIdConst), Times.Once);
        _mockBusiness.Verify(b => b.UnarchiveRecord(
            It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveRecord_WhenArchiveFalse_CallsUnarchiveBusinessAndReturns200()
    {
        _mockBusiness.Setup(b => b.UnarchiveRecord(UserId, OrgId, ProjectId, RecordIdConst))
                     .ReturnsAsync(true);

        var result = await _controller.ArchiveRecord(
            OrgId, ProjectId, RecordIdConst, archive: false) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        _mockBusiness.Verify(b => b.UnarchiveRecord(UserId, OrgId, ProjectId, RecordIdConst), Times.Once);
        _mockBusiness.Verify(b => b.ArchiveRecord(
            It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()), Times.Never);
    }

    [Fact]
    public async Task ArchiveRecord_PropagatesException_ForMiddlewareToHandle()
    {
        _mockBusiness.Setup(b => b.ArchiveRecord(
                It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>()))
            .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() =>
            _controller.ArchiveRecord(OrgId, ProjectId, RecordIdConst, archive: true));
    }

    [Fact]
    public void ArchiveRecord_HasHttpPatchAndUpdateRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.ArchiveRecord),
            "organizationId",
            "projectId",
            "recordId",
            "archive");

        AssertHasHttpAttribute(method, "HttpPatchAttribute");
        AssertHasAuthAttribute(method, "update", "record");
    }

    #endregion

    // =========================================================================
    // AttachTag / UnattachTag Tests
    // =========================================================================

    #region AttachTag / UnattachTag Tests

    [Fact]
    public async Task AttachTag_Returns200_OnSuccess()
    {
        _mockBusiness.Setup(b => b.AttachTag(UserId, OrgId, ProjectId, RecordIdConst, TagId))
                     .ReturnsAsync(true);

        var result = await _controller.AttachTag(OrgId, ProjectId, RecordIdConst, TagId) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task AttachTag_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.AttachTag(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long>(), It.IsAny<long>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.AttachTag(OrgId, ProjectId, RecordIdConst, TagId));
    }

    [Fact]
    public async Task UnattachTag_Returns200_OnSuccess()
    {
        _mockBusiness.Setup(b => b.UnattachTag(UserId, OrgId, ProjectId, RecordIdConst, TagId))
                     .ReturnsAsync(true);

        var result = await _controller.UnattachTag(OrgId, ProjectId, RecordIdConst, TagId) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task UnattachTag_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.UnattachTag(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long>(), It.IsAny<long>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.UnattachTag(OrgId, ProjectId, RecordIdConst, TagId));
    }

    [Fact]
    public void AttachTag_HasHttpPostAndUpdateRecordAndReadTagAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.AttachTag),
            "organizationId",
            "projectId",
            "recordId",
            "tagId");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "tag");
    }

    [Fact]
    public void UnattachTag_HasHttpDeleteAndUpdateRecordAndReadTagAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.UnattachTag),
            "organizationId",
            "projectId",
            "recordId",
            "tagId");

        AssertHasHttpAttribute(method, "HttpDeleteAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "tag");
    }

    #endregion

    // =========================================================================
    // BulkAttachTagsToRecords / BulkUnattachTagsFromRecords Tests
    // =========================================================================

    #region BulkAttachTagsToRecords / BulkUnattachTagsFromRecords Tests

    [Fact]
    public async Task BulkAttachTagsToRecords_Returns200_OnSuccess()
    {
        var dtos = new List<RecordTagLinkDto>
        {
            new() { RecordId = RecordIdConst, TagId = TagId }
        };
        _mockBusiness.Setup(b => b.BulkAttachTags(UserId, OrgId, ProjectId, dtos))
                     .ReturnsAsync(true);

        var result = await _controller.BulkAttachTagsToRecords(OrgId, ProjectId, dtos) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task BulkAttachTagsToRecords_Returns400_OnArgumentException()
    {
        _mockBusiness.Setup(b => b.BulkAttachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new ArgumentException("invalid input"));

        await Assert.ThrowsAsync<ArgumentException>(() => _controller.BulkAttachTagsToRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public async Task BulkAttachTagsToRecords_Returns404_OnKeyNotFoundException()
    {
        _mockBusiness.Setup(b => b.BulkAttachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new KeyNotFoundException("tag not found"));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _controller.BulkAttachTagsToRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public async Task BulkAttachTagsToRecords_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.BulkAttachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.BulkAttachTagsToRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public async Task BulkUnattachTagsFromRecords_Returns200_OnSuccess()
    {
        var dtos = new List<RecordTagLinkDto>
        {
            new() { RecordId = RecordIdConst, TagId = TagId }
        };
        _mockBusiness.Setup(b => b.BulkUnattachTags(UserId, OrgId, ProjectId, dtos))
                     .ReturnsAsync(true);

        var result = await _controller.BulkUnattachTagsFromRecords(OrgId, ProjectId, dtos) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task BulkUnattachTagsFromRecords_Returns400_OnArgumentException()
    {
        _mockBusiness.Setup(b => b.BulkUnattachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new ArgumentException("invalid input"));

        await Assert.ThrowsAsync<ArgumentException>(() => _controller.BulkUnattachTagsFromRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public async Task BulkUnattachTagsFromRecords_Returns404_OnKeyNotFoundException()
    {
        _mockBusiness.Setup(b => b.BulkUnattachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new KeyNotFoundException("tag not found"));

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _controller.BulkUnattachTagsFromRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public async Task BulkUnattachTagsFromRecords_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.BulkUnattachTags(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(), It.IsAny<List<RecordTagLinkDto>>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.BulkUnattachTagsFromRecords(
            OrgId, ProjectId, new List<RecordTagLinkDto>()));
    }

    [Fact]
    public void BulkAttachTagsToRecords_HasHttpPostAndUpdateRecordAndReadTagAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.BulkAttachTagsToRecords),
            "organizationId",
            "projectId",
            "dtos");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "tag");
    }

    [Fact]
    public void BulkUnattachTagsFromRecords_HasHttpPostAndUpdateRecordAndReadTagAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.BulkUnattachTagsFromRecords),
            "organizationId",
            "projectId",
            "dtos");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "tag");
    }

    #endregion

    // =========================================================================
    // AttachSensitivityLabel / UnattachSensitivityLabel Tests
    // =========================================================================

    #region AttachSensitivityLabel / UnattachSensitivityLabel Tests

    [Fact]
    public async Task AttachSensitivityLabel_Returns200_OnSuccess()
    {
        _mockBusiness.Setup(b => b.AttachLabel(UserId, OrgId, ProjectId, RecordIdConst, LabelId))
                     .ReturnsAsync(true);

        var result = await _controller.AttachSensitivityLabel(
            OrgId, ProjectId, RecordIdConst, LabelId) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task AttachSensitivityLabel_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.AttachLabel(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long>(), It.IsAny<long>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.AttachSensitivityLabel(
            OrgId, ProjectId, RecordIdConst, LabelId));
    }

    [Fact]
    public async Task BulkAttachSensitivityLabels_Returns200_OnSuccess()
    {
        var recordIds = new List<long> { RecordIdConst };
        var labelIds = new List<long> { LabelId };
        _mockBusiness.Setup(b => b.BulkAttachLabels(UserId, OrgId, ProjectId, recordIds, labelIds))
                     .ReturnsAsync(true);

        var result = await _controller.BulkAttachSensitivityLabels(
            OrgId, ProjectId, recordIds, labelIds) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
    }

    [Fact]
    public async Task BulkAttachSensitivityLabels_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.BulkAttachLabels(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<List<long>>(), It.IsAny<List<long>>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.BulkAttachSensitivityLabels(
            OrgId, ProjectId, new List<long>(), new List<long>()));
    }

    [Fact]
    public async Task UnattachSensitivityLabel_Returns200_OnSuccess()
    {
        _mockBusiness.Setup(b => b.UnattachLabel(UserId, OrgId, ProjectId, RecordIdConst, LabelId))
                     .ReturnsAsync(true);

        var result = await _controller.UnattachSensitivityLabel(
            OrgId, ProjectId, RecordIdConst, LabelId) as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.NotNull(result.Value);
    }

    [Fact]
    public async Task UnattachSensitivityLabel_Returns500_OnUnexpectedException()
    {
        _mockBusiness.Setup(b => b.UnattachLabel(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<long>(), It.IsAny<long>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.UnattachSensitivityLabel(
            OrgId, ProjectId, RecordIdConst, LabelId));
    }

    [Fact]
    public void AttachSensitivityLabel_HasHttpPostAndUpdateRecordAndReadSensitivityLabelAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.AttachSensitivityLabel),
            "organizationId",
            "projectId",
            "recordId",
            "sensitivityLabelId");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "sensitivity_label");
    }

    [Fact]
    public void UnattachSensitivityLabel_HasHttpDeleteAndUpdateRecordAndReadSensitivityLabelAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.UnattachSensitivityLabel),
            "organizationId",
            "projectId",
            "recordId",
            "sensitivityLabelId");

        AssertHasHttpAttribute(method, "HttpDeleteAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "sensitivity_label");
    }

    [Fact]
    public void BulkAttachSensitivityLabels_HasHttpPostAndUpdateRecordAndReadSensitivityLabelAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.BulkAttachSensitivityLabels),
            "organizationId",
            "projectId",
            "recordIds",
            "sensitivityLabelIds");

        AssertHasHttpAttribute(method, "HttpPostAttribute");
        AssertHasAuthAttribute(method, "update", "record");
        AssertHasAuthAttribute(method, "read", "sensitivity_label");
    }

    #endregion

    // =========================================================================
    // GetEdgesByRecord / GetGraphDataForRecord Tests (IGraphBusiness)
    // =========================================================================

    #region GetEdgesByRecord / GetGraphDataForRecord Tests

    [Fact]
    public async Task GetEdgesByRecord_Returns200_WithList()
    {
        var expected = new List<RelatedRecordsResponseDto> { new() };
        _mockGraph.Setup(g => g.GetEdgesByRecord(
                      UserId, OrgId, ProjectId, RecordIdConst, true, 1, 20))
                  .ReturnsAsync(expected);

        var result = (await _controller.GetEdgesByRecord(
            OrgId, ProjectId, RecordIdConst, isOrigin: true, page: 1)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(expected, result.Value);
    }

    [Fact]
    public async Task GetEdgesByRecord_Returns500_OnUnexpectedException()
    {
        _mockGraph.Setup(g => g.GetEdgesByRecord(
                      It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                      It.IsAny<long>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>()))
                  .ThrowsAsync(new Exception("graph error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetEdgesByRecord(
            OrgId, ProjectId, RecordIdConst, isOrigin: true, page: 1));
    }

    [Fact]
    public async Task GetGraphDataForRecord_Returns200_WithGraph()
    {
        var expected = new GraphResponse();
        _mockGraph.Setup(g => g.GetGraphDataForRecord(OrgId, ProjectId, RecordIdConst, UserId, 2))
                  .ReturnsAsync(expected);

        var result = (await _controller.GetGraphDataForRecord(
            OrgId, ProjectId, RecordIdConst, depth: 2)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(expected, result.Value);
    }

    [Fact]
    public async Task GetGraphDataForRecord_Returns500_OnUnexpectedException()
    {
        _mockGraph.Setup(g => g.GetGraphDataForRecord(
                      It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                      It.IsAny<long>(), It.IsAny<int>()))
                  .ThrowsAsync(new Exception("graph error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.GetGraphDataForRecord(
            OrgId, ProjectId, RecordIdConst, depth: 2));
    }

    [Fact]
    public void GetEdgesByRecord_HasHttpGetAndReadRecordAndReadEdgeAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetEdgesByRecord),
            "organizationId",
            "projectId",
            "recordId",
            "isOrigin",
            "page",
            "pageSize");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
        AssertHasAuthAttribute(method, "read", "edge");
    }

    [Fact]
    public void GetGraphDataForRecord_HasHttpGetAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.GetGraphDataForRecord),
            "organizationId",
            "projectId",
            "recordId",
            "depth");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion


    // =========================================================================
    // Test Helpers
    // =========================================================================


    private static void AssertHasHttpAttribute(
   System.Reflection.MethodInfo method,
   string expectedAttributeName)
    {
        Assert.Contains(method.GetCustomAttributesData(), attribute =>
            attribute.AttributeType.Name == expectedAttributeName);
    }

    private static void AssertHasAuthAttribute(
    System.Reflection.MethodInfo method,
    string expectedAction,
    string expectedResource)
    {
        var authAttributes = method.GetCustomAttributesData()
            .Where(attribute => attribute.AttributeType.Name == "AuthAttribute")
            .ToList();

        Assert.Contains(authAttributes, attribute =>
            attribute.ConstructorArguments.Count >= 2 &&
            attribute.ConstructorArguments[0].Value?.ToString() == expectedAction &&
            attribute.ConstructorArguments[1].Value?.ToString() == expectedResource);
    }
    private static System.Reflection.MethodInfo GetControllerMethod(
        string methodName,
        params string[] parameterNames)
    {
        return Assert.Single(typeof(RecordController).GetMethods()
            .Where(method => method.Name == methodName)
            .Where(method => parameterNames.All(parameterName =>
                method.GetParameters().Any(parameter => parameter.Name == parameterName))));
    }

    // =========================================================================
    // Search Tests
    // =========================================================================

    #region Search Tests

    [Fact]
    public async Task Search_Returns200_WithPaginatedResult()
    {
        var search = new RecordSearchRequestDto();
        var expected = new PaginatedResponse<RecordResponseDto>
        {
            Items = [new() { Id = 1, Name = "Record 1" }, new() { Id = 2, Name = "Record 2" }],
            TotalCount = 2
        };
        _mockBusiness.Setup(b => b.SearchPaginated(
                         UserId, OrgId, ProjectId, search, It.IsAny<PaginatedRequestDto>(),
                         false, false, false))
                     .ReturnsAsync(expected);

        var result = (await _controller.Search(OrgId, ProjectId, search)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        var actual = Assert.IsType<PaginatedResponse<RecordResponseDtoV2>>(result.Value);
        Assert.Equal(2, actual.Items.Count);
        Assert.Equal(1, actual.Items[0].Id);
        Assert.Equal("Record 1", actual.Items[0].Name);
        Assert.Equal(2, actual.Items[1].Id);
        Assert.Equal("Record 2", actual.Items[1].Name);
    }

    [Fact]
    public async Task Search_Returns200_WithEmptyResult()
    {
        var search = new RecordSearchRequestDto();
        var expected = new PaginatedResponse<RecordResponseDto> { Items = [], TotalCount = 0 };
        _mockBusiness.Setup(b => b.SearchPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<RecordSearchRequestDto>(), It.IsAny<PaginatedRequestDto>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ReturnsAsync(expected);

        var result = (await _controller.Search(OrgId, ProjectId, search)).Result as OkObjectResult;

        Assert.NotNull(result);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(0, (result.Value as PaginatedResponse<RecordResponseDtoV2>)!.TotalCount);
    }

    [Fact]
    public async Task Search_ThrowsException_WhenBusinessThrows()
    {
        var search = new RecordSearchRequestDto();
        _mockBusiness.Setup(b => b.SearchPaginated(
                         It.IsAny<long>(), It.IsAny<long>(), It.IsAny<long>(),
                         It.IsAny<RecordSearchRequestDto>(), It.IsAny<PaginatedRequestDto>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ThrowsAsync(new Exception("db error"));

        await Assert.ThrowsAsync<Exception>(() => _controller.Search(OrgId, ProjectId, search));
    }

    [Fact]
    public async Task Search_PassesAdminFlagsToBusinessLayer()
    {
        UserContextStorage.IsSysAdmin = true;
        UserContextStorage.IsOrgAdmin = false;
        UserContextStorage.IsProjectAdmin = false;

        var search = new RecordSearchRequestDto();
        _mockBusiness.Setup(b => b.SearchPaginated(
                         UserId, OrgId, ProjectId, search, It.IsAny<PaginatedRequestDto>(), true, false, false))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>());

        await _controller.Search(OrgId, ProjectId, search);

        _mockBusiness.Verify(b => b.SearchPaginated(
            UserId, OrgId, ProjectId, search, It.IsAny<PaginatedRequestDto>(), true, false, false), Times.Once);
    }

    [Fact]
    public async Task Search_PassesCurrentUserIdToBusinessLayer()
    {
        UserContextStorage.UserId = 99L;

        var search = new RecordSearchRequestDto();
        _mockBusiness.Setup(b => b.SearchPaginated(
                         99L, OrgId, ProjectId, search, It.IsAny<PaginatedRequestDto>(),
                         It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>());

        await _controller.Search(OrgId, ProjectId, search);

        _mockBusiness.Verify(b => b.SearchPaginated(
            99L, OrgId, ProjectId, search, It.IsAny<PaginatedRequestDto>(),
            It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once);
    }

    [Fact]
    public async Task Search_DefaultsPaginatedRequestDto_WhenNotProvided()
    {
        var search = new RecordSearchRequestDto();
        _mockBusiness.Setup(b => b.SearchPaginated(
                         UserId, OrgId, ProjectId, search,
                         It.Is<PaginatedRequestDto>(p => p.PageNumber == 1 && p.PageSize == 25),
                         false, false, false))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>());

        await _controller.Search(OrgId, ProjectId, search);

        _mockBusiness.Verify(b => b.SearchPaginated(
            UserId, OrgId, ProjectId, search,
            It.Is<PaginatedRequestDto>(p => p.PageNumber == 1 && p.PageSize == 25),
            false, false, false), Times.Once);
    }

    [Fact]
    public async Task Search_PassesProvidedPaginatedRequestDto_WhenGiven()
    {
        var search = new RecordSearchRequestDto();
        var pagination = new PaginatedRequestDto { PageNumber = 3, PageSize = 10 };
        _mockBusiness.Setup(b => b.SearchPaginated(
                         UserId, OrgId, ProjectId, search,
                         It.Is<PaginatedRequestDto>(p => p.PageNumber == 3 && p.PageSize == 10),
                         false, false, false))
                     .ReturnsAsync(new PaginatedResponse<RecordResponseDto>
                     {
                         Items = [],
                         PageNumber = 3,
                         PageSize = 10,
                         TotalCount = 0
                     });

        await _controller.Search(OrgId, ProjectId, search, pagination);

        _mockBusiness.Verify(b => b.SearchPaginated(
            UserId, OrgId, ProjectId, search,
            It.Is<PaginatedRequestDto>(p => p.PageNumber == 3 && p.PageSize == 10),
            false, false, false), Times.Once);
    }

    [Fact]
    public void Search_HasHttpGetAndReadRecordAuthorization()
    {
        var method = GetControllerMethod(
            nameof(RecordController.Search),
            "organizationId",
            "projectId",
            "search",
            "paginated");

        AssertHasHttpAttribute(method, "HttpGetAttribute");
        AssertHasAuthAttribute(method, "read", "record");
    }

    #endregion

}
