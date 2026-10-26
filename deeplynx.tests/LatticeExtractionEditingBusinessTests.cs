using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers.exceptions;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;

namespace deeplynx.tests;

/// <summary>
///     Tests for the staging-edit surface added to <see cref="LatticeExtractionBusiness"/>: renaming
///     staged classes/relationships/records, and replacing free-form properties on staged
///     classes/relationships/records/edges. Kept separate from <see cref="LatticeExtractionBusinessTests"/>
///     since none of these paths touch tags or record creation, which lets the fixture here be
///     considerably lighter (mocked <see cref="ITagBusiness"/>/<see cref="IRecordBusiness"/> instead of
///     the full real wiring that file needs for promotion).
/// </summary>
[Collection("Test Suite Collection")]
public class LatticeExtractionEditingBusinessTests : IntegrationTestBase
{
    private readonly TestSuiteFixture _fixture;

    private LatticeExtractionBusiness _business = null!;
    private LatticeContext _latticeCtx = null!;
    private Mock<IInsightBusiness> _mockInsight = null!;
    private Mock<HttpMessageHandler> _mockHandler = null!;
    private InsightServiceClient _client = null!;
    private Mock<IProvenanceBusiness> _mockProvenance = null!;
    private Mock<ILogger<LatticeExtractionBusiness>> _mockLogger = null!;

    private const long NotFoundId = 99_999L;

    public long uid, oid, pid, dsid;
    public long cid1, cid2, relid1;
    public long completeExtractionId;
    public long runningExtractionId;

    public LatticeExtractionEditingBusinessTests(TestSuiteFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    public override async Task InitializeAsync()
    {
        _latticeCtx = new LatticeContext(
            new DbContextOptionsBuilder<LatticeContext>()
                .UseNpgsql(_fixture.PostgresDataSource)
                .Options);

        await CleanLatticeDatabaseAsync();

        await base.InitializeAsync();

        _mockInsight = new Mock<IInsightBusiness>();
        _mockHandler = new Mock<HttpMessageHandler>();
        Environment.SetEnvironmentVariable("INSIGHT_FASTAPI_URL", "http://localhost:5000");
        _client = new InsightServiceClient(new HttpClient(_mockHandler.Object));
        _mockLogger = new Mock<ILogger<LatticeExtractionBusiness>>();
        _mockProvenance = new Mock<IProvenanceBusiness>();

        // Rename/properties methods never touch tags or create records, so these can stay as bare mocks
        // instead of the real TagBusiness/RecordBusiness wiring LatticeExtractionBusinessTests needs.
        var mockTagBusiness = new Mock<ITagBusiness>();
        var mockRecordBusiness = new Mock<IRecordBusiness>();

        _business = new LatticeExtractionBusiness(
            Context, _latticeCtx,
            _mockInsight.Object, _client, _mockProvenance.Object, _mockLogger.Object,
            mockTagBusiness.Object, mockRecordBusiness.Object);
    }

    public override async Task DisposeAsync()
    {
        await _latticeCtx.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task CleanLatticeDatabaseAsync()
    {
        var edges = await _latticeCtx.ExtractionEdges.ToListAsync();
        _latticeCtx.ExtractionEdges.RemoveRange(edges);
        await _latticeCtx.SaveChangesAsync();

        var records = await _latticeCtx.ExtractionRecords.ToListAsync();
        _latticeCtx.ExtractionRecords.RemoveRange(records);
        await _latticeCtx.SaveChangesAsync();

        var relationships = await _latticeCtx.ExtractionRelationships.ToListAsync();
        _latticeCtx.ExtractionRelationships.RemoveRange(relationships);
        await _latticeCtx.SaveChangesAsync();

        var classes = await _latticeCtx.ExtractionClasses.ToListAsync();
        _latticeCtx.ExtractionClasses.RemoveRange(classes);
        await _latticeCtx.SaveChangesAsync();
    }

    protected override async Task SeedTestDataAsync()
    {
        await base.SeedTestDataAsync();

        var user = new User { Name = "Editing User", Email = "editing@test.com", Password = "pw", IsArchived = false };
        Context.Users.Add(user);
        await Context.SaveChangesAsync();
        uid = user.Id;

        var org = new Organization { Name = "Editing Org", LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.Organizations.Add(org);
        await Context.SaveChangesAsync();
        oid = org.Id;

        var proj = new Project { Name = "Editing Project", OrganizationId = oid, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.Projects.Add(proj);
        await Context.SaveChangesAsync();
        pid = proj.Id;

        var ds = new DataSource { Name = "Editing DS", ProjectId = pid, OrganizationId = oid, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.DataSources.Add(ds);
        await Context.SaveChangesAsync();
        dsid = ds.Id;

        var c1 = new Class { Name = "Pump", ProjectId = pid, OrganizationId = oid, IsArchived = false, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        var c2 = new Class { Name = "Valve", ProjectId = pid, OrganizationId = oid, IsArchived = false, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.Classes.AddRange(c1, c2);
        await Context.SaveChangesAsync();
        cid1 = c1.Id; cid2 = c2.Id;

        var rel = new Relationship { Name = "feeds", OriginId = cid1, DestinationId = cid2, ProjectId = pid, OrganizationId = oid, IsArchived = false, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.Relationships.Add(rel);
        await Context.SaveChangesAsync();
        relid1 = rel.Id;

        var complete = new Extraction { CreatedBy = uid, Status = ExtractionStatus.Complete, Mode = ExtractionMode.Discovery, ProjectId = pid };
        var running = new Extraction { CreatedBy = uid, Status = ExtractionStatus.Running, Mode = ExtractionMode.Discovery, ProjectId = pid };
        Context.Extractions.AddRange(complete, running);
        await Context.SaveChangesAsync();
        completeExtractionId = complete.Id;
        runningExtractionId = running.Id;
    }

    private static DateTime UnspecifiedNow() =>
        DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

    // -------------------------------------------------------------------------
    // Seed helpers — each defaults to a plain, unmatched/unpromoted/unrejected item
    // -------------------------------------------------------------------------

    private async Task<long> SeedClassAsync(
        long exId, string name,
        long? ontologyClassId = null, long? promotedId = null, bool rejected = false)
    {
        var c = new ExtractionClass
        {
            ExtractionId = exId,
            Name = name,
            OrganizationId = oid,
            ProjectId = pid,
            ValidationStatus = ontologyClassId.HasValue ? ExtractionValidationStatus.Valid : ExtractionValidationStatus.InvalidSchema,
            OntologyClassId = ontologyClassId,
            PromotedId = promotedId,
            Rejected = rejected
        };
        _latticeCtx.ExtractionClasses.Add(c);
        await _latticeCtx.SaveChangesAsync();
        return c.Id;
    }

    private async Task<long> SeedRelationshipAsync(
        long exId, long originClassId, long destinationClassId, string name,
        long? ontologyRelationshipId = null, long? promotedId = null, bool rejected = false)
    {
        var r = new ExtractionRelationship
        {
            ExtractionId = exId,
            OriginClassId = originClassId,
            DestinationClassId = destinationClassId,
            Name = name,
            OrganizationId = oid,
            ProjectId = pid,
            ValidationStatus = ontologyRelationshipId.HasValue ? ExtractionValidationStatus.Valid : ExtractionValidationStatus.InvalidSchema,
            OntologyRelationshipId = ontologyRelationshipId,
            PromotedId = promotedId,
            Rejected = rejected
        };
        _latticeCtx.ExtractionRelationships.Add(r);
        await _latticeCtx.SaveChangesAsync();
        return r.Id;
    }

    private async Task<long> SeedRecordAsync(
        long exId, long classId, string name,
        long? deeplynxRecordId = null, long? promotedId = null, bool rejected = false, string? attributes = null,
        List<long>? labelIds = null)
    {
        var r = new ExtractionRecord
        {
            ExtractionId = exId,
            ExtractionClassId = classId,
            Name = name,
            OrganizationId = oid,
            ProjectId = pid,
            DataSourceId = dsid,
            ValidationStatus = ExtractionValidationStatus.InvalidSchema,
            Frequency = 1,
            LlmScore = 0.9,
            DeeplynxRecordId = deeplynxRecordId,
            PromotedId = promotedId,
            Rejected = rejected,
            Attributes = attributes,
            LabelIds = labelIds != null ? JsonSerializer.Serialize(labelIds) : null
        };
        _latticeCtx.ExtractionRecords.Add(r);
        await _latticeCtx.SaveChangesAsync();
        return r.Id;
    }
    
    private async Task<long> SeedSensitivityLabelAsync(string name)
    {
        var label = new SensitivityLabel
        {
            Name = name,
            OrganizationId = oid,
            ProjectId = pid,
            IsArchived = false,
            LastUpdatedAt = UnspecifiedNow(),
            LastUpdatedBy = uid
        };
        Context.SensitivityLabels.Add(label);
        await Context.SaveChangesAsync();
        return label.Id;
    }

    private async Task<long> SeedEdgeAsync(
        long exId, long relationshipId, long originRecordId, long destinationRecordId,
        long? promotedId = null, bool rejected = false)
    {
        var e = new ExtractionEdge
        {
            ExtractionId = exId,
            ExtractionRelationshipId = relationshipId,
            OriginRecordId = originRecordId,
            DestinationRecordId = destinationRecordId,
            OrganizationId = oid,
            ProjectId = pid,
            DataSourceId = dsid,
            ValidationStatus = ExtractionValidationStatus.InvalidSchema,
            Frequency = 1,
            LlmScore = 0.9,
            PromotedId = promotedId,
            Rejected = rejected
        };
        _latticeCtx.ExtractionEdges.Add(e);
        await _latticeCtx.SaveChangesAsync();
        return e.Id;
    }

    // =========================================================================
    // RenameExtractionClass
    // =========================================================================

    #region RenameExtractionClass Tests

    [Fact]
    public async Task RenameExtractionClass_UpdatesName_AndCascadesToRecordsWithoutTouchingThem()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pumpp");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1");

        await _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "Centrifugal Pump", false);

        var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
        var stagedClass = staging.Classes.Single(c => c.Id == classId);
        var stagedRecord = staging.Records.Single(r => r.Id == recordId);

        Assert.Equal("Centrifugal Pump", stagedClass.Name);
        Assert.Equal("Centrifugal Pump", stagedRecord.ClassName);
        Assert.Equal("Pump 1", stagedRecord.Name); // record row itself is untouched
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenAlreadyMatched()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenAlreadyPromoted()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Novel Pump", promotedId: cid1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenAlreadyRejected()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Novel Pump", rejected: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenNameBlank()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Novel Pump");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "   ", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenClassNotFound()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, NotFoundId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenExtractionStatusIsNotEditable()
    {
        var classId = await SeedClassAsync(runningExtractionId, "Novel Pump");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(runningExtractionId, oid, pid, classId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_WhenScopedToWrongProject()
    {
        var otherProj = new Project { Name = "Other Project", OrganizationId = oid, LastUpdatedAt = UnspecifiedNow(), LastUpdatedBy = uid };
        Context.Projects.Add(otherProj);
        await Context.SaveChangesAsync();

        var classId = await SeedClassAsync(completeExtractionId, "Novel Pump");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, otherProj.Id, classId, "New Name", false));
    }

    [Fact]
    public async Task RenameExtractionClass_Throws_ResourceConflict_WhenNameCollidesWithExistingClass_AndNotConfirmed()
    {
        var classId = await SeedClassAsync(completeExtractionId, "New Pump");

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "Pump", false));

        _latticeCtx.ChangeTracker.Clear();
        var stagingClass = await _latticeCtx.ExtractionClasses.FindAsync(classId);
        Assert.Equal("New Pump", stagingClass!.Name);
        Assert.Null(stagingClass.OntologyClassId);
    }

    [Fact]
    public async Task RenameExtractionClass_ResolvesMatch_WhenNameCollidesWithExistingClass_AndConfirmed()
    {
        var classId = await SeedClassAsync(completeExtractionId, "New Pump");

        await _business.RenameExtractionClass(completeExtractionId, oid, pid, classId, "Pump", true);

        _latticeCtx.ChangeTracker.Clear();
        var stagingClass = await _latticeCtx.ExtractionClasses.FindAsync(classId);
        Assert.Equal("Pump", stagingClass!.Name);
        Assert.Equal(cid1, stagingClass.OntologyClassId);
        Assert.Equal(ExtractionValidationStatus.Valid, stagingClass.ValidationStatus);
    }

    #endregion

    // =========================================================================
    // RenameExtractionRelationship
    // =========================================================================

    #region RenameExtractionRelationship Tests

    [Fact]
    public async Task RenameExtractionRelationship_UpdatesName_AndCascadesToEdgesWithoutTouchingThem()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump");
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve");
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "connects to");
        var sr1 = await SeedRecordAsync(completeExtractionId, sc1, "Pump 1");
        var sr2 = await SeedRecordAsync(completeExtractionId, sc2, "Valve 1");
        var edgeId = await SeedEdgeAsync(completeExtractionId, relId, sr1, sr2);

        await _business.RenameExtractionRelationship(completeExtractionId, oid, pid, relId, "flows into", false);

        var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
        Assert.Equal("flows into", staging.Relationships.Single(r => r.Id == relId).Name);
        Assert.Equal("flows into", staging.Edges.Single(e => e.Id == edgeId).RelationshipName);
    }

    [Fact]
    public async Task RenameExtractionRelationship_Throws_WhenAlreadyMatched()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve", ontologyClassId: cid2);
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "feeds", ontologyRelationshipId: relid1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionRelationship(completeExtractionId, oid, pid, relId, "new name", false));
    }

    [Fact]
    public async Task RenameExtractionRelationship_Throws_ResourceConflict_WhenCollidesWithExistingRelationship_AndNotConfirmed()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve", ontologyClassId: cid2);
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "hauls");

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            _business.RenameExtractionRelationship(completeExtractionId, oid, pid, relId, "feeds", false));
    }

    [Fact]
    public async Task RenameExtractionRelationship_ResolvesMatch_WhenCollidesWithExistingRelationship_AndConfirmed()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve", ontologyClassId: cid2);
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "hauls");

        await _business.RenameExtractionRelationship(completeExtractionId, oid, pid, relId, "feeds", true);

        _latticeCtx.ChangeTracker.Clear();
        var stagingRel = await _latticeCtx.ExtractionRelationships.FindAsync(relId);
        Assert.Equal("feeds", stagingRel!.Name);
        Assert.Equal(relid1, stagingRel.OntologyRelationshipId);
        Assert.Equal(ExtractionValidationStatus.Valid, stagingRel.ValidationStatus);
    }

    #endregion

    // =========================================================================
    // RenameExtractionRecord
    // =========================================================================

    #region RenameExtractionRecord Tests

    [Fact]
    public async Task RenameExtractionRecord_UpdatesName()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1");

        await _business.RenameExtractionRecord(completeExtractionId, pid, recordId, "Pump 1A");

        _latticeCtx.ChangeTracker.Clear();
        var stagingRecord = await _latticeCtx.ExtractionRecords.FindAsync(recordId);
        Assert.Equal("Pump 1A", stagingRecord!.Name);
    }

    [Fact]
    public async Task RenameExtractionRecord_Throws_WhenAlreadyMatchedToKgRecord()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1", deeplynxRecordId: 123L);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionRecord(completeExtractionId, pid, recordId, "Pump 1A"));
    }

    [Fact]
    public async Task RenameExtractionRecord_Throws_WhenNameBlank()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.RenameExtractionRecord(completeExtractionId, pid, recordId, ""));
    }

    #endregion

    // =========================================================================
    // UpdateExtractionClassProperties
    // =========================================================================

    #region UpdateExtractionClassProperties Tests

    [Fact]
    public async Task UpdateExtractionClassProperties_ReplacesProperties()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");

        await _business.UpdateExtractionClassProperties(completeExtractionId, pid, classId, "{\"manufacturer\":\"Acme\"}");

        _latticeCtx.ChangeTracker.Clear();
        var stagingClass = await _latticeCtx.ExtractionClasses.FindAsync(classId);
        Assert.Contains("Acme", stagingClass!.Properties);

        // Round-trips through the staging response too, not just the raw row — this is what the
        // StagedClassDto.Properties field exists to guarantee.
        var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
        Assert.Contains("Acme", staging.Classes.Single(c => c.Id == classId).Properties);
    }

    [Fact]
    public async Task UpdateExtractionClassProperties_NormalizesNullToEmptyObject()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");

        await _business.UpdateExtractionClassProperties(completeExtractionId, pid, classId, null);

        _latticeCtx.ChangeTracker.Clear();
        var stagingClass = await _latticeCtx.ExtractionClasses.FindAsync(classId);
        Assert.Equal("{}", stagingClass!.Properties);
    }

    [Fact]
    public async Task UpdateExtractionClassProperties_Throws_WhenNotAJsonObject()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionClassProperties(completeExtractionId, pid, classId, "[1,2,3]"));
    }

    [Fact]
    public async Task UpdateExtractionClassProperties_Throws_WhenMalformedJson()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionClassProperties(completeExtractionId, pid, classId, "{not json"));
    }

    [Fact]
    public async Task UpdateExtractionClassProperties_Throws_WhenAlreadyMatched()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionClassProperties(completeExtractionId, pid, classId, "{}"));
    }

    #endregion

    // =========================================================================
    // UpdateExtractionRelationshipProperties
    // =========================================================================

    #region UpdateExtractionRelationshipProperties Tests

    [Fact]
    public async Task UpdateExtractionRelationshipProperties_ReplacesProperties()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump");
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve");
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "connects to");

        await _business.UpdateExtractionRelationshipProperties(completeExtractionId, pid, relId, "{\"rating\":\"150psi\"}");

        _latticeCtx.ChangeTracker.Clear();
        var stagingRel = await _latticeCtx.ExtractionRelationships.FindAsync(relId);
        Assert.Contains("150psi", stagingRel!.Properties);

        var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
        Assert.Contains("150psi", staging.Relationships.Single(r => r.Id == relId).Properties);
    }

    [Fact]
    public async Task UpdateExtractionRelationshipProperties_Throws_WhenAlreadyMatched()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump", ontologyClassId: cid1);
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve", ontologyClassId: cid2);
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "feeds", ontologyRelationshipId: relid1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionRelationshipProperties(completeExtractionId, pid, relId, "{}"));
    }

    #endregion

    // =========================================================================
    // UpdateExtractionRecordProperties
    // =========================================================================

    #region UpdateExtractionRecordProperties Tests

    [Fact]
    public async Task UpdateExtractionRecordProperties_ReplacesAttributes()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1", attributes: "{\"old\":true}");

        await _business.UpdateExtractionRecordProperties(completeExtractionId, pid, recordId, "{\"flowRate\":\"200gpm\"}");

        _latticeCtx.ChangeTracker.Clear();
        var stagingRecord = await _latticeCtx.ExtractionRecords.FindAsync(recordId);
        Assert.Contains("200gpm", stagingRecord!.Attributes);
        Assert.DoesNotContain("old", stagingRecord.Attributes);
    }

    [Fact]
    public async Task UpdateExtractionRecordProperties_Throws_WhenAlreadyMatchedToKgRecord()
    {
        var classId = await SeedClassAsync(completeExtractionId, "Pump");
        var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1", deeplynxRecordId: 123L);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionRecordProperties(completeExtractionId, pid, recordId, "{}"));
    }

    #endregion

    // =========================================================================
    // UpdateExtractionEdgeProperties
    // =========================================================================

    #region UpdateExtractionEdgeProperties Tests

    [Fact]
    public async Task UpdateExtractionEdgeProperties_ReplacesProperties()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump");
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve");
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "connects to");
        var sr1 = await SeedRecordAsync(completeExtractionId, sc1, "Pump 1");
        var sr2 = await SeedRecordAsync(completeExtractionId, sc2, "Valve 1");
        var edgeId = await SeedEdgeAsync(completeExtractionId, relId, sr1, sr2);

        await _business.UpdateExtractionEdgeProperties(completeExtractionId, pid, edgeId, "{\"length_ft\":12}");

        _latticeCtx.ChangeTracker.Clear();
        var stagingEdge = await _latticeCtx.ExtractionEdges.FindAsync(edgeId);
        Assert.Contains("length_ft", stagingEdge!.Properties);

        var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
        Assert.Contains("length_ft", staging.Edges.Single(e => e.Id == edgeId).Properties);
    }

    [Fact]
    public async Task UpdateExtractionEdgeProperties_Throws_WhenAlreadyPromoted()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump");
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve");
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "connects to");
        var sr1 = await SeedRecordAsync(completeExtractionId, sc1, "Pump 1");
        var sr2 = await SeedRecordAsync(completeExtractionId, sc2, "Valve 1");
        var edgeId = await SeedEdgeAsync(completeExtractionId, relId, sr1, sr2, promotedId: 1L);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionEdgeProperties(completeExtractionId, pid, edgeId, "{}"));
    }

    [Fact]
    public async Task UpdateExtractionEdgeProperties_Throws_WhenMalformedJson()
    {
        var sc1 = await SeedClassAsync(completeExtractionId, "Pump");
        var sc2 = await SeedClassAsync(completeExtractionId, "Valve");
        var relId = await SeedRelationshipAsync(completeExtractionId, sc1, sc2, "connects to");
        var sr1 = await SeedRecordAsync(completeExtractionId, sc1, "Pump 1");
        var sr2 = await SeedRecordAsync(completeExtractionId, sc2, "Valve 1");
        var edgeId = await SeedEdgeAsync(completeExtractionId, relId, sr1, sr2);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _business.UpdateExtractionEdgeProperties(completeExtractionId, pid, edgeId, "{not json"));
    }

    #endregion
    
    // =========================================================================
    // UpdateExtractionRecordLabels
    // =========================================================================

    #region UpdateExtractionRecordLabels Tests

[Fact]
public async Task UpdateExtractionRecordLabels_RemovesALabel_AndReflectsInStagingResponse()
{
    var confidentialId = await SeedSensitivityLabelAsync("Confidential");
    var piiId = await SeedSensitivityLabelAsync("PII");
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1",
        labelIds: new List<long> { confidentialId, piiId });

    await _business.UpdateExtractionRecordLabels(completeExtractionId, pid, recordId, new List<long> { confidentialId });

    _latticeCtx.ChangeTracker.Clear();
    var stagingRecord = await _latticeCtx.ExtractionRecords.FindAsync(recordId);
    Assert.Equal(JsonSerializer.Serialize(new List<long> { confidentialId }), stagingRecord!.LabelIds);

    var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
    var stagedLabels = staging.Records.Single(r => r.Id == recordId).Labels;
    Assert.Single(stagedLabels);
    Assert.Equal("Confidential", stagedLabels[0].Name);
}

[Fact]
public async Task UpdateExtractionRecordLabels_RemovesAllLabels_WhenEmptyListSubmitted()
{
    var confidentialId = await SeedSensitivityLabelAsync("Confidential");
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1",
        labelIds: new List<long> { confidentialId });

    await _business.UpdateExtractionRecordLabels(completeExtractionId, pid, recordId, new List<long>());

    var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
    Assert.Empty(staging.Records.Single(r => r.Id == recordId).Labels);
}

[Fact]
public async Task GetExtractionStaging_ReturnsEmptyLabels_WhenRecordWasNeverSeededAnyLabels()
{
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1");

    var staging = await _business.GetExtractionStaging(completeExtractionId, oid, pid);
    Assert.Empty(staging.Records.Single(r => r.Id == recordId).Labels);
}

[Fact]
public async Task UpdateExtractionRecordLabels_Throws_WhenRequestedIdWasNotInherited()
{
    var confidentialId = await SeedSensitivityLabelAsync("Confidential");
    var piiId = await SeedSensitivityLabelAsync("PII");
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1",
        labelIds: new List<long> { confidentialId });

    // piiId was never inherited by this record — only removal of already-inherited ids is allowed.
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        _business.UpdateExtractionRecordLabels(completeExtractionId, pid, recordId, new List<long> { confidentialId, piiId }));

    _latticeCtx.ChangeTracker.Clear();
    var stagingRecord = await _latticeCtx.ExtractionRecords.FindAsync(recordId);
    Assert.Equal(JsonSerializer.Serialize(new List<long> { confidentialId }), stagingRecord!.LabelIds);
}

[Fact]
public async Task UpdateExtractionRecordLabels_Throws_WhenAddingALabelTheRecordNeverHad()
{
    var piiId = await SeedSensitivityLabelAsync("PII");
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1");

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        _business.UpdateExtractionRecordLabels(completeExtractionId, pid, recordId, new List<long> { piiId }));
}

[Fact]
public async Task UpdateExtractionRecordLabels_Throws_WhenAlreadyMatchedToKgRecord()
{
    var confidentialId = await SeedSensitivityLabelAsync("Confidential");
    var classId = await SeedClassAsync(completeExtractionId, "Pump");
    var recordId = await SeedRecordAsync(completeExtractionId, classId, "Pump 1",
        deeplynxRecordId: 123L, labelIds: new List<long> { confidentialId });

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        _business.UpdateExtractionRecordLabels(completeExtractionId, pid, recordId, new List<long>()));
}

[Fact]
public async Task UpdateExtractionRecordLabels_Throws_WhenRecordNotFound()
{
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        _business.UpdateExtractionRecordLabels(completeExtractionId, pid, NotFoundId, new List<long>()));
}

[Fact]
public async Task UpdateExtractionRecordLabels_Throws_WhenExtractionStatusIsNotEditable()
{
    var confidentialId = await SeedSensitivityLabelAsync("Confidential");
    var classId = await SeedClassAsync(runningExtractionId, "Pump");
    var recordId = await SeedRecordAsync(runningExtractionId, classId, "Pump 1",
        labelIds: new List<long> { confidentialId });

    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        _business.UpdateExtractionRecordLabels(runningExtractionId, pid, recordId, new List<long>()));
}

#endregion
}