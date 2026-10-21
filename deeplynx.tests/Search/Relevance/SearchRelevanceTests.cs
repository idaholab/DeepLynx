using System.Diagnostics;
using System.Text;
using System.Text.Json;
using deeplynx.business;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.Search;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Moq;
using OpenSearch.Net;
using Xunit.Abstractions;
using Record = deeplynx.datalayer.Models.Record;

namespace deeplynx.tests.Search.Relevance;

/// <summary>
/// Validates relevance ranking and query performance against a fixed corpus/query set, running
/// the real <see cref="SearchBusiness.SearchRecords"/> against a real OpenSearch container (not
/// the mocked client used by <see cref="deeplynx.tests.SearchBusinessTests"/>).
/// </summary>
[Collection("Search Relevance Collection")]
public class SearchRelevanceTests : IAsyncLifetime
{
    private const double HitRateThreshold = 0.90;
    private const double MrrThreshold = 0.80;
    private const int P95TookMsThreshold = 300;

    // Locked 5 points below the measured values (hit@N 100%, MRR 1.00 over 15 single-edit queries,
    // 30-record corpus, 2026-10-19). See documentation/opensearch-fuzzy-matching-plan.md.
    private const double MisspelledSingleEditHitRateThreshold = 0.95;
    private const double MisspelledSingleEditMrrThreshold = 0.95;
    private const double MaxMrrDropForCorrectSpelling = 0.02;
    // properties-text is a known limitation: property values hold serial numbers and codes, so they are not fuzzed.
    private static readonly HashSet<string> ReportOnlyCategories = ["short-term", "multi-edit", "properties-text"];

    private readonly OpenSearchRelevanceFixture _fixture;
    private readonly ITestOutputHelper _output;
    private List<CorpusRecord> _corpus = null!;
    private List<RelevanceQuery> _queries = null!;
    private List<RelevanceQuery> _misspelledQueries = null!;
    private SearchBusiness _searchBusiness = null!;
    private Mock<IProjectRolePermissionService> _permissionService = null!;
    private Mock<IAdminService> _adminService = null!;
    private long _organizationId;
    private long _projectId;
    private Dictionary<string, long> _classIdByName = null!;
    private Dictionary<string, long> _tagIdByName = null!;

    public SearchRelevanceTests(OpenSearchRelevanceFixture fixture, ITestOutputHelper output)
    {
        _fixture = fixture;
        _output = output;
    }

    public async Task InitializeAsync()
    {
        _corpus = LoadFixture<List<CorpusRecord>>("corpus.json");
        _queries = LoadFixture<List<RelevanceQuery>>("queries.json");

        await SeedCorpusAsync();

        _misspelledQueries = LoadFixture<List<RelevanceQuery>>("misspelled-queries.json");
        _searchBusiness = CreateSearchBusiness(fuzzy: null);
    }

    private SearchBusiness CreateSearchBusiness(SearchFuzzyOptions? fuzzy)
    {
        var permissionService = new Mock<IProjectRolePermissionService>();
        var sensitivityLabelService = new SensitivityLabelService(_fixture.Context);
        _adminService = new Mock<IAdminService>();

        return new SearchBusiness(
            _fixture.Settings,
            _fixture.Context,
            _permissionService.Object,
            sensitivityLabelService,
            adminService.Object,
            _fixture.Client,
            logger: null,
            fuzzy: fuzzy);

    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static T LoadFixture<T>(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Search", "Relevance", fileName);
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    private async Task SeedCorpusAsync()
    {
        var runId = Guid.NewGuid().ToString("N")[..8];
        var organization = new Organization { Name = $"Relevance Test Org {runId}" };
        _fixture.Context.Organizations.Add(organization);
        await _fixture.Context.SaveChangesAsync();
        _organizationId = organization.Id;

        var now = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        var project = new Project
        {
            Name = $"Relevance Test Project {runId}",
            Description = "project for relevance tests",
            LastUpdatedAt = now,
            OrganizationId = _organizationId
        };
        _fixture.Context.Projects.Add(project);
        await _fixture.Context.SaveChangesAsync();
        _projectId = project.Id;

        var dataSource = new DataSource
        {
            Name = "Relevance Test Data Source",
            Description = "data source for relevance tests",
            ProjectId = _projectId,
            LastUpdatedAt = now,
            OrganizationId = _organizationId
        };
        _fixture.Context.DataSources.Add(dataSource);
        await _fixture.Context.SaveChangesAsync();

        var classNamesById = new Dictionary<string, Class>();
        foreach (var className in _corpus.Select(c => c.ClassName).Distinct())
        {
            var cls = new Class
            {
                Name = className,
                ProjectId = _projectId,
                OrganizationId = _organizationId,
                LastUpdatedAt = now
            };
            _fixture.Context.Classes.Add(cls);
            classNamesById[className] = cls;
        }
        await _fixture.Context.SaveChangesAsync();
        _classIdByName = classNamesById.ToDictionary(kv => kv.Key, kv => kv.Value.Id);

        var tagsByName = new Dictionary<string, Tag>();
        foreach (var tagName in _corpus.SelectMany(c => c.Tags).Distinct())
        {
            var tag = new Tag { Name = tagName, ProjectId = _projectId, OrganizationId = _organizationId, LastUpdatedAt = now };
            _fixture.Context.Tags.Add(tag);
            tagsByName[tagName] = tag;
        }
        await _fixture.Context.SaveChangesAsync();
        _tagIdByName = tagsByName.ToDictionary(kv => kv.Key, kv => kv.Value.Id);

        var records = new List<Record>();
        var idMap = new Dictionary<int, long>();
        foreach (var item in _corpus)
        {
            // Backdate corpus id 20 to filter based on LastUpdatedFrom/To. All others stay at "now".
            var lastUpdatedAt = item.Id == 20 ? now.AddDays(-90) : now;

            var record = new Record
            {
                OriginalId = item.Id.ToString(),
                Name = item.Name,
                Description = item.Description,
                Properties = JsonSerializer.Serialize(item.Properties ?? new Dictionary<string, object>()),
                ClassId = classNamesById[item.ClassName].Id,
                DataSourceId = dataSource.Id,
                ProjectId = _projectId,
                OrganizationId = _organizationId,
                LastUpdatedAt = lastUpdatedAt,
                IsArchived = false
            };
            foreach (var tagName in item.Tags)
            {
                record.Tags.Add(tagsByName[tagName]);
            }
            records.Add(record);
        }

        _fixture.Context.Records.AddRange(records);
        await _fixture.Context.SaveChangesAsync();

        for (var i = 0; i < _corpus.Count; i++)
        {
            idMap[_corpus[i].Id] = records[i].Id;
        }
        _corpusIdToRecordId = idMap;

        await IndexCorpusAsync(records.Select(r => r.Id).ToList());
    }

    private Dictionary<int, long> _corpusIdToRecordId = null!;

    private async Task IndexCorpusAsync(List<long> recordIds)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_fixture.PostgresConnectionString);
        await connection.OpenAsync();
        var documents = await SearchRecordReader.ReadAsync(connection, recordIds);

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

    private async Task<List<long>> SearchTopIdsAsync(string userQuery, int size, SearchBusiness? business = null)
    {
        var result = await (business ?? _searchBusiness).SearchRecords(
            currentUserId: 0,
            organizationId: _organizationId,
            search: new SearchRecordRequestDto { UserQuery = userQuery },
            paginated: new PaginatedRequestDto { PageNumber = 1, PageSize = size },
            isSysAdmin: true);

        return result.Results.Items.Select(i => i.Id).ToList();
    }

    [Fact]
    public async Task RelevanceSuite_MeetsHitRateAndMrrThresholds()
    {
        var failures = new List<string>();
        var hits = 0;
        var reciprocalRanks = new List<double>();

        foreach (var query in _queries)
        {
            var expectedRecordIds = query.ExpectedIds.Select(id => _corpusIdToRecordId[id]).ToHashSet();
            var topIds = await SearchTopIdsAsync(query.Query, Math.Max(query.TopN, 10));
            var topN = topIds.Take(query.TopN).ToList();

            var hit = topN.Any(expectedRecordIds.Contains);
            if (hit) hits++;

            var firstMatchRank = topIds.FindIndex(expectedRecordIds.Contains);
            reciprocalRanks.Add(firstMatchRank >= 0 ? 1.0 / (firstMatchRank + 1) : 0.0);

            if (!hit)
            {
                failures.Add($"query='{query.Query}' expected one of [{string.Join(",", query.ExpectedIds)}] " +
                             $"within top {query.TopN}, got top5 corpus ids " +
                             $"[{string.Join(",", topIds.Take(5).Select(ReverseMap))}]");
            }
        }

        var hitRate = (double)hits / _queries.Count;
        var mrr = reciprocalRanks.Average();

        if (failures.Count > 0)
        {
            _output.WriteLine("Relevance failures:\n" + string.Join("\n", failures));
        }

        Assert.True(hitRate >= HitRateThreshold, $"Hit rate {hitRate:P0} below threshold {HitRateThreshold:P0}");
        Assert.True(mrr >= MrrThreshold, $"MRR {mrr:F2} below threshold {MrrThreshold:F2}");
    }

    private async Task<(double HitRate, double Mrr, List<string> Failures, List<long> Top1)> EvaluateAsync(
        IReadOnlyList<RelevanceQuery> queries, SearchBusiness business)
    {
        var hits = 0;
        var reciprocalRanks = new List<double>();
        var failures = new List<string>();
        var top1 = new List<long>();

        foreach (var query in queries)
        {
            var expectedRecordIds = query.ExpectedIds.Select(id => _corpusIdToRecordId[id]).ToHashSet();
            var topIds = await SearchTopIdsAsync(query.Query, Math.Max(query.TopN, 10), business);
            top1.Add(topIds.FirstOrDefault());

            var hit = topIds.Take(query.TopN).Any(expectedRecordIds.Contains);
            if (hit) hits++;

            var firstMatchRank = topIds.FindIndex(expectedRecordIds.Contains);
            reciprocalRanks.Add(firstMatchRank >= 0 ? 1.0 / (firstMatchRank + 1) : 0.0);

            if (!hit)
            {
                failures.Add($"[{query.Category}] query='{query.Query}' expected one of [{string.Join(",", query.ExpectedIds)}] " +
                             $"within top {query.TopN}, got top5 corpus ids [{string.Join(",", topIds.Take(5).Select(ReverseMap))}]");
            }
        }

        return ((double)hits / queries.Count, reciprocalRanks.Average(), failures, top1);
    }

    [Fact]
    public async Task MisspelledSuite_SingleEditQueries_MeetHitRateAndMrrThresholds()
    {
        var singleEdit = _misspelledQueries.Where(q => !ReportOnlyCategories.Contains(q.Category ?? "")).ToList();
        var reportOnly = _misspelledQueries.Where(q => ReportOnlyCategories.Contains(q.Category ?? "")).ToList();

        var result = await EvaluateAsync(singleEdit, _searchBusiness);
        var reported = await EvaluateAsync(reportOnly, _searchBusiness);

        _output.WriteLine($"Single-edit: hit@N {result.HitRate:P0}, MRR {result.Mrr:F2} over {singleEdit.Count} queries");
        _output.WriteLine($"Report-only (short-term, multi-edit, properties-text): hit@N {reported.HitRate:P0}, MRR {reported.Mrr:F2} over {reportOnly.Count} queries");
        if (result.Failures.Count > 0 || reported.Failures.Count > 0)
        {
            _output.WriteLine("Misspelled failures:\n" + string.Join("\n", result.Failures.Concat(reported.Failures)));
        }

        Assert.True(result.HitRate >= MisspelledSingleEditHitRateThreshold,
            $"Single-edit hit rate {result.HitRate:P0} below threshold {MisspelledSingleEditHitRateThreshold:P0}");
        Assert.True(result.Mrr >= MisspelledSingleEditMrrThreshold,
            $"Single-edit MRR {result.Mrr:F2} below threshold {MisspelledSingleEditMrrThreshold:F2}");
    }

    [Fact]
    public async Task Fuzzy_DoesNotDegradeCorrectlySpelledQueries()
    {
        var disabled = CreateSearchBusiness(SearchFuzzyOptions.Disabled);
        var enabled = CreateSearchBusiness(SearchFuzzyOptions.Default);

        var without = await EvaluateAsync(_queries, disabled);
        var with = await EvaluateAsync(_queries, enabled);

        _output.WriteLine($"Correct spelling without fuzzy: hit@N {without.HitRate:P0}, MRR {without.Mrr:F3}");
        _output.WriteLine($"Correct spelling with fuzzy:    hit@N {with.HitRate:P0}, MRR {with.Mrr:F3}");

        var changedTop1 = _queries
            .Select((q, i) => (q.Query, Before: without.Top1[i], After: with.Top1[i]))
            .Where(x => x.Before != x.After)
            .Select(x => $"'{x.Query}': {ReverseMap(x.Before)} -> {ReverseMap(x.After)}")
            .ToList();

        Assert.True(without.Mrr - with.Mrr <= MaxMrrDropForCorrectSpelling,
            $"MRR dropped from {without.Mrr:F3} to {with.Mrr:F3}, more than {MaxMrrDropForCorrectSpelling}");
        Assert.True(changedTop1.Count == 0, "Top-1 changed for correctly spelled queries: " + string.Join("; ", changedTop1));
    }

    [Fact]
    public async Task Fuzzy_CodeLikeQueries_DoNotMatchDifferentRecord()
    {
        // FT-4001 belongs to record 1; FT-4002 is one edit away but is not a real serial number.
        var topIds = await SearchTopIdsAsync("FT-4002", 10);

        Assert.DoesNotContain(_corpusIdToRecordId[1], topIds);
    }

    [Fact]
    public async Task Fuzzy_HeavilyGarbledQuery_ReturnsNothing()
    {
        var topIds = await SearchTopIdsAsync("xqzvbnw", 10);

        Assert.Empty(topIds);
    }

    [Fact]
    public async Task Highlight_MisspelledQuery_MarksTheCorrectlySpelledWord()
    {
        var result = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "Centrifugel Pump Model 400" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 5 }, isSysAdmin: true);

        var top = result.Results.Items.First();
        Assert.Equal(_corpusIdToRecordId[1], top.Id);
        Assert.NotNull(top.Highlight?.Name);
        Assert.Contains("\uE000Centrifugal\uE001", top.Highlight!.Name);
        Assert.Contains("\uE000Pump\uE001", top.Highlight.Name);
        Assert.Equal("Centrifugal Pump Model 400", top.Name);
    }

    [Fact]
    public async Task Highlight_StemmedQuery_MarksTheMatchingForm()
    {
        var result = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "pumps" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 25 }, isSysAdmin: true);

        Assert.Contains(result.Results.Items, i =>
            (i.Highlight?.Name ?? "").Contains("\uE000Pump\uE001"));
    }

    [Fact]
    public async Task Highlight_LongDescription_ReturnsSnippetAroundMatchNotStartOfText()
    {
        var filler = string.Join(" ", Enumerable.Repeat("Routine maintenance notes for the facility.", 40));
        var longDescription = $"{filler} The zirconium gasket was replaced during the outage. {filler}";
        var recordId = _corpusIdToRecordId[1];
        var record = await _fixture.Context.Records.FindAsync(recordId);
        record!.Description = longDescription;
        await _fixture.Context.SaveChangesAsync();
        await IndexCorpusAsync(new List<long> { recordId });
        await _fixture.Client.Indices.RefreshAsync<StringResponse>(_fixture.Settings.IndexAlias);

        var result = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "zirconium gasket" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 5 }, isSysAdmin: true);

        var snippet = result.Results.Items.Single(i => i.Id == recordId).Highlight?.Description;
        Assert.NotNull(snippet);
        Assert.Contains("\uE000zirconium\uE001", snippet);
        Assert.Contains("\uE000gasket\uE001", snippet);
        Assert.True(snippet!.Length < longDescription.Length / 2, "Expected a snippet, not the whole description");
    }

    [Fact]
    public async Task Fuzzy_FacetCountsMatchHits_ForMisspelledQuery()
    {
        var result = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "Equipmnet", IncludeFacets = true },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 50 }, isSysAdmin: true);

        Assert.True(result.Results.TotalCount > 0, "Expected the misspelled class name to return hits");
        Assert.NotNull(result.Facets);
        Assert.Equal(result.Results.TotalCount, result.Facets!.ClassId.Sum(b => b.Count));
    }

    [Fact]
    public async Task RelevanceSort_DiffersFromLastUpdatedAtSort_ForAmbiguousQuery()
    {
        // "mechanical" matches many records; relevance order should not match a plain
        // last_updated_at sort, which proves the score is actually driving the ordering.
        var relevanceResult = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "mechanical" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 10 }, isSysAdmin: true);

        var recencyResult = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "mechanical", SortField = "last_updated_at" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 10 }, isSysAdmin: true);

        var relevanceOrder = relevanceResult.Results.Items.Select(i => i.Id).ToList();
        var recencyOrder = recencyResult.Results.Items.Select(i => i.Id).ToList();

        Assert.NotEqual(relevanceOrder, recencyOrder);
    }

    [Fact]
    public async Task RelevanceSuite_ZeroResultQuery_ReturnsNoHits()
    {
        // Nothing in the corpus matches this made-up term; `minimum_should_match = "3<75%"`
        // must not loosen enough to return unrelated records for a term that matches nothing.
        var topIds = await SearchTopIdsAsync("xenocryst thermowidget zyzzyx", 10);

        Assert.Empty(topIds);
    }

    [Fact]
    public async Task RelevanceSuite_StopWordOnlyQuery_DoesNotReturnEntireCorpus()
    {
        // A query of only common stop words should not degrade into "match everything".
        var topIds = await SearchTopIdsAsync("the a of", _corpus.Count);

        Assert.True(topIds.Count < _corpus.Count,
            $"expected a stop-word-only query to return fewer than the full corpus ({_corpus.Count}), got {topIds.Count}");
    }

    [Fact]
    public async Task RelevanceSuite_PropertiesTextOnlyMatch_FindsRecordByPropertyValueAlone()
    {
        // "Yokogawa" (id 13's manufacturer) appears only inside properties, so a hit here proves the
        // properties_text field is actually searched, not just name/description.
        var expectedRecordId = _corpusIdToRecordId[13];

        var topIds = await SearchTopIdsAsync("Yokogawa", 5);

        Assert.Contains(expectedRecordId, topIds);
    }

    [Fact]
    public async Task RelevanceSuite_PluralQuery_MatchesSingularNameViaEnglishStemming()
    {
        // Corpus id 3 is named "Heat Exchanger Unit 12" (singular "exchanger"); searching the
        // plural form should still surface it, not just an exact/substring match on `name`.
        var expectedRecordId = _corpusIdToRecordId[3];

        var topIds = await SearchTopIdsAsync("heat exchangers", 5);

        Assert.Contains(expectedRecordId, topIds);
    }

    [Fact]
    public async Task RelevanceSuite_ExactPhraseQuery_OutranksSameTermsOutOfOrder()
    {
        // "Backup Water Pump Assembly" (id 2) and "Backup Generator Unit" (id 12) both match individual words 
        // of this query via the best_fields multi_match, but only id 2 matches the query as a contiguous phrase. 
        // This must put the exact-phrase record ahead of the merely word-overlapping one.
        var expectedTopRecordId = _corpusIdToRecordId[2];

        var topIds = await SearchTopIdsAsync("Backup Water Pump", 5);

        Assert.NotEmpty(topIds);
        Assert.Equal(expectedTopRecordId, topIds[0]);
    }

    [Fact]
    public async Task RelevanceSuite_ClassFilterCombinedWithQuery_NarrowsWithoutBreakingRanking()
    {
        // "pumps" alone matches records across multiple classes. Scoping to class "Equipment" must remove
        // every non-Equipment hit while keeping the remaining Equipment hits relevance-ordered.
        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(0, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var equipmentClassId = _classIdByName["Equipment"];
        var result = await _searchBusiness.SearchRecords(
            0, _organizationId,
            new SearchRecordRequestDto { UserQuery = "pumps", ClassIds = new[] { equipmentClassId } },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 },
            isSysAdmin: true);

        Assert.NotEmpty(result.Results.Items);
        Assert.All(result.Results.Items, item => Assert.Equal(equipmentClassId, item.ClassId));

        // Score order must still be descending within the filtered set.
        var scores = result.Results.Items.Select(i => i.Score ?? 0).ToList();
        Assert.Equal(scores.OrderDescending(), scores);
    }

    [Fact]
    public async Task RelevanceSuite_TagFilterCombinedWithQuery_OnlyReturnsTaggedRecords()
    {
        // "pumps" matches both tagged and untagged records; scoping to the "spare" tag must
        // only return records that actually carry it.
        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(0, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var spareTagId = _tagIdByName["spare"];
        var expectedIds = new[] { 2, 14, 26, 30 }.Select(id => _corpusIdToRecordId[id]).ToHashSet();

        var result = await _searchBusiness.SearchRecords(
            0, _organizationId,
            new SearchRecordRequestDto { UserQuery = "pumps", TagIds = new[] { spareTagId } },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 },
            isSysAdmin: true);

        Assert.NotEmpty(result.Results.Items);
        Assert.All(result.Results.Items, item => Assert.Contains(expectedIds, id => id == item.Id));
    }

    [Fact]
    public async Task RelevanceSuite_DateRangeFilterCombinedWithQuery_ExcludesRecordsOutsideRange()
    {
        // Corpus id 20 ("Maintenance Work Order 2055") is seeded 90 days in the past while every other record is 
        // seeded "now". A LastUpdatedFrom of 7 days ago combined with the "maintenance" query must exclude id 20 
        // while still matching id 19, which is otherwise an equally good text match seeded at "now".
        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(0, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var excludedRecordId = _corpusIdToRecordId[20];
        var retainedRecordId = _corpusIdToRecordId[19];

        var result = await _searchBusiness.SearchRecords(
            0, _organizationId,
            new SearchRecordRequestDto { UserQuery = "maintenance", LastUpdatedFrom = DateTime.UtcNow.AddDays(-7) },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 },
            isSysAdmin: true);

        var resultIds = result.Results.Items.Select(i => i.Id).ToList();
        Assert.DoesNotContain(excludedRecordId, resultIds);
        Assert.Contains(retainedRecordId, resultIds);
    }

    [Fact]
    public async Task RelevanceSuite_FacetsRequestedFilterOnly_CountsMatchFilteredHitsAgainstRealOpenSearch()
    {
        // Exercises the real aggregation shape against actual OpenSearch.
        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(0, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var equipmentClassId = _classIdByName["Equipment"];
        var result = await _searchBusiness.SearchRecords(
            0, _organizationId,
            new SearchRecordRequestDto { ClassIds = new[] { equipmentClassId }, IncludeFacets = true },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 },
            isSysAdmin: true);

        Assert.NotNull(result.Facets);

        // archived_facet's own dimension is not excluded from itself by IncludeArchived (it has
        // no corresponding optional filter key here), so it reports both buckets across the
        // whole class-filtered set, independent of the hits page.
        var totalFacetedArchived = result.Facets!.IsArchived.Sum(b => b.Count);
        Assert.Equal(result.Results.TotalCount, totalFacetedArchived);
    }

    [Fact]
    public async Task RelevanceSuite_FacetAggregation_TextQueryMatchesHitsExactly()
    {
        // "pump" must produce the same total document count on both the hits side and the
        // archived_facet side (summed across its buckets) for an identical query.
        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(0, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var result = await _searchBusiness.SearchRecords(
            0, _organizationId,
            new SearchRecordRequestDto { UserQuery = "pump", IncludeFacets = true },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 },
            isSysAdmin: true);

        Assert.NotNull(result.Facets);
        Assert.True(result.Results.TotalCount > 0, "expected the hits query to match records");

        var totalFacetedArchived = result.Facets!.IsArchived.Sum(b => b.Count);
        Assert.Equal(result.Results.TotalCount, totalFacetedArchived);
    }

    [Fact]
    public async Task RelevanceSuite_NonAdminWithLabelGrant_SeesLabeledRecord_ViaRealOpenSearchLabelFilter()
    {
        // This test runs as a non-admin so the label_count and label_ids is proven to work end-to-end.
        var user = new User { Name = "Relevance Label User", Email = $"relevance_label_{Guid.NewGuid():N}@example.com", IsArchived = false };
        _fixture.Context.Users.Add(user);
        await _fixture.Context.SaveChangesAsync();

        var label = new SensitivityLabel
        {
            Name = $"Relevance Label {Guid.NewGuid():N}",
            OrganizationId = _organizationId,
            ProjectId = _projectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        _fixture.Context.SensitivityLabels.Add(label);
        await _fixture.Context.SaveChangesAsync();

        // Label record id 1 ("Centrifugal Pump Model 400"); leave id 2 ("Backup Water Pump
        // Assembly") unlabeled so an unauthorized grant can be told apart from "no labels exist".
        var labeledRecordId = _corpusIdToRecordId[1];
        var unlabeledRecordId = _corpusIdToRecordId[2];
        var labeledRecord = await _fixture.Context.Records.FindAsync(labeledRecordId);
        labeledRecord!.Labels.Add(label);
        await _fixture.Context.SaveChangesAsync();

        await IndexCorpusAsync(new List<long> { labeledRecordId });

        var readAction = await _fixture.Context.SensitivityLabelPermissionActions.FirstAsync(a => a.Name == "read record");
        _fixture.Context.SensitivityLabelGrants.Add(new SensitivityLabelGrant
        {
            UserId = user.Id,
            LabelId = label.Id,
            LabelPermissionId = readAction.Id,
            GrantedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)
        });
        await _fixture.Context.SaveChangesAsync();

        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(user.Id, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var result = await _searchBusiness.SearchRecords(
            user.Id, _organizationId,
            new SearchRecordRequestDto { UserQuery = "pump" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 });

        var resultIds = result.Results.Items.Select(i => i.Id).ToList();
        Assert.Contains(labeledRecordId, resultIds);
        Assert.Contains(unlabeledRecordId, resultIds);
    }

    [Fact]
    public async Task RelevanceSuite_NonAdminWithoutLabelGrant_CannotSeeLabeledRecord_ViaRealOpenSearchLabelFilter()
    {
        // Mirror of the grant test above, with no grant issued: proves the real OpenSearch
        // terms_set clause actually excludes the labeled record, not just that a grant makes it visible.
        var user = new User { Name = "Relevance No-Label User", Email = $"relevance_nolabel_{Guid.NewGuid():N}@example.com", IsArchived = false };
        _fixture.Context.Users.Add(user);
        await _fixture.Context.SaveChangesAsync();

        var label = new SensitivityLabel
        {
            Name = $"Relevance Label {Guid.NewGuid():N}",
            OrganizationId = _organizationId,
            ProjectId = _projectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            IsArchived = false
        };
        _fixture.Context.SensitivityLabels.Add(label);
        await _fixture.Context.SaveChangesAsync();

        var labeledRecordId = _corpusIdToRecordId[1];
        var unlabeledRecordId = _corpusIdToRecordId[2];
        var labeledRecord = await _fixture.Context.Records.FindAsync(labeledRecordId);
        labeledRecord!.Labels.Add(label);
        await _fixture.Context.SaveChangesAsync();

        await IndexCorpusAsync(new List<long> { labeledRecordId });

        _permissionService
            .Setup(s => s.GetPermittedProjectIdsAsync(user.Id, "read", "record"))
            .ReturnsAsync(new List<long> { _projectId });

        var result = await _searchBusiness.SearchRecords(
            user.Id, _organizationId,
            new SearchRecordRequestDto { UserQuery = "pump" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 20 });

        var resultIds = result.Results.Items.Select(i => i.Id).ToList();
        Assert.DoesNotContain(labeledRecordId, resultIds);
        Assert.Contains(unlabeledRecordId, resultIds);
    }

    [Fact]
    public async Task RelevanceSuite_SecondPage_ContinuesScoreOrderWithStableIdTiebreak()
    {
        // "Equipment" matches a dozen records, fetching two pages of 5 and comparing to a single page of 10 
        // proves paging doesn't disturb the score descending, id ascending ordering at a page boundary.
        var fullPage = await SearchTopIdsAsync("Equipment", 10);

        var page1 = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "Equipment" },
            new PaginatedRequestDto { PageNumber = 1, PageSize = 5 }, isSysAdmin: true);
        var page2 = await _searchBusiness.SearchRecords(
            0, _organizationId, new SearchRecordRequestDto { UserQuery = "Equipment" },
            new PaginatedRequestDto { PageNumber = 2, PageSize = 5 }, isSysAdmin: true);

        var paged = page1.Results.Items.Concat(page2.Results.Items).Select(i => i.Id).ToList();

        Assert.Equal(fullPage, paged);
    }

    [Fact]
    public async Task Performance_P95TookMs_MeetsThreshold()
    {
        var warmupQueries = _queries.Take(5).Select(q => q.Query).ToList();
        foreach (var query in warmupQueries)
        {
            await SearchTopIdsAsync(query, 10);
        }

        var tookMsSamples = new List<long>();
        var wallClockSamples = new List<long>();

        foreach (var query in _queries)
        {
            for (var i = 0; i < 10; i++)
            {
                var stopwatch = Stopwatch.StartNew();
                var took = await ExecuteAndCaptureTookAsync(query.Query);
                stopwatch.Stop();

                tookMsSamples.Add(took);
                wallClockSamples.Add(stopwatch.ElapsedMilliseconds);
            }
        }

        var p95Took = Percentile(tookMsSamples, 0.95);
        var p95WallClock = Percentile(wallClockSamples, 0.95);

        _output.WriteLine(
            $"p95 OpenSearch took: {p95Took}ms, p95 wall-clock: {p95WallClock}ms (not asserted, container overhead varies in CI)");

        Assert.True(p95Took <= P95TookMsThreshold, $"p95 took {p95Took}ms exceeds threshold {P95TookMsThreshold}ms");
    }

    [Fact]
    public async Task Performance_FuzzyQuery_P95TookMs_MeetsThreshold()
    {
        var fuzzy = SearchFuzzyOptions.Default;
        var tookMsSamples = new List<long>();

        foreach (var query in _misspelledQueries)
        {
            for (var i = 0; i < 10; i++)
            {
                var body = new
                {
                    query = new
                    {
                        @bool = new
                        {
                            must = new object[]
                            {
                                new
                                {
                                    multi_match = new
                                    {
                                        query = query.Query,
                                        type = "best_fields",
                                        fields = fuzzy.Fields,
                                        fuzziness = fuzzy.Fuzziness,
                                        prefix_length = fuzzy.PrefixLength,
                                        max_expansions = fuzzy.MaxExpansions,
                                        fuzzy_transpositions = fuzzy.Transpositions
                                    }
                                }
                            },
                            filter = new object[]
                            {
                                new { term = new Dictionary<string, object> { ["organization_id"] = _organizationId } }
                            }
                        }
                    },
                    size = 10
                };

                var response = await _fixture.Client.SearchAsync<StringResponse>(
                    _fixture.Settings.IndexAlias, PostData.String(JsonSerializer.Serialize(body)));
                using var document = JsonDocument.Parse(response.Body!);
                tookMsSamples.Add(document.RootElement.GetProperty("took").GetInt64());
            }
        }

        var p95Took = Percentile(tookMsSamples, 0.95);
        _output.WriteLine($"Fuzzy p95 OpenSearch took: {p95Took}ms over {tookMsSamples.Count} samples");

        Assert.True(p95Took <= P95TookMsThreshold, $"Fuzzy p95 took {p95Took}ms exceeds threshold {P95TookMsThreshold}ms");
    }

    private async Task<long> ExecuteAndCaptureTookAsync(string userQuery)
    {
        var filters = new object[]
        {
            new { term = new Dictionary<string, object> { ["organization_id"] = _organizationId } }
        };

        var body = new
        {
            query = new
            {
                @bool = new
                {
                    must = new object[]
                    {
                        new { multi_match = new { query = userQuery, type = "best_fields", fields = new[] { "name^4", "description^1" } } }
                    },
                    filter = filters
                }
            },
            size = 10
        };

        var response = await _fixture.Client.SearchAsync<StringResponse>(
            _fixture.Settings.IndexAlias, PostData.String(JsonSerializer.Serialize(body)));

        using var document = JsonDocument.Parse(response.Body!);
        return document.RootElement.GetProperty("took").GetInt64();
    }

    private static long Percentile(List<long> samples, double percentile)
    {
        var sorted = samples.OrderBy(x => x).ToList();
        var index = (int)Math.Ceiling(percentile * sorted.Count) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Count - 1)];
    }

    private int ReverseMap(long recordId)
        => _corpusIdToRecordId.FirstOrDefault(kv => kv.Value == recordId).Key;

    private class CorpusRecord
    {
        public int Id { get; set; }
        public string Name { get; set; } = null!;
        public string Description { get; set; } = null!;
        public string ClassName { get; set; } = null!;
        public List<string> Tags { get; set; } = [];
        public Dictionary<string, object>? Properties { get; set; }
    }

    private class RelevanceQuery
    {
        public string Query { get; set; } = null!;
        public List<int> ExpectedIds { get; set; } = [];
        public int TopN { get; set; }
        public string? Category { get; set; }
    }
}
