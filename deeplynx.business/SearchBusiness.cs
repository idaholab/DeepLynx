using System.Text.Json;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.exceptions;
using deeplynx.helpers.Clients;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using OpenSearch.Net;

namespace deeplynx.business;

/// <summary>
/// Executes record searches against the OpenSearch records alias. Authorization filters
/// (organization, project scope, sensitivity label all-or-nothing rule, archived) are always
/// added server-side as `bool.filter` clauses the caller cannot override — see Phase 6 of
/// `documentation/opensearch-sync-plan.md`.
/// </summary>
public class SearchBusiness : ISearchBusiness
{
    private const int SuggestionMinimumCharacters = 2;
    private const int SuggestionLimit = 8;
    private const int MaxFromPlusSize = 10_000;

    // Field weights for the free-text query. Grouped here so relevance tuning is a one-line
    // change, validated by the relevance test suite (see documentation/opensearch-local-development.md).
    private const string MatchFieldsSpec =
        "name^4,name.english^3,original_id^3,class_name^2,class_name.english^1.5," +
        "tags.name^2,description^1,description.english^0.8," +
        "properties_text^1,properties_text.english^0.8";
    private static readonly string[] MatchFields = MatchFieldsSpec.Split(',');
    private const string PhraseFieldsSpec = "name^3,description^1";
    private static readonly string[] PhraseFields = PhraseFieldsSpec.Split(',');
    private const string MinimumShouldMatch = "3<75%";
    private const double TieBreaker = 0.3;
    private const int PhraseSlop = 2;
    private const double PhraseBoost = 2;

    // Highlighting uses private-use sentinels instead of HTML tags so record text can never be
    // mistaken for markup; the UI splits on these and renders <mark> itself.
    internal const string HighlightPreTag = "\uE000";
    internal const string HighlightPostTag = "\uE001";
    private const int HighlightMaxAnalyzerOffset = 1_000_000;
    private const int DescriptionSnippetSize = 200;

    private readonly IOpenSearchLowLevelClient? _client;
    private readonly OpenSearchSettings _settings;
    private readonly DeeplynxContext _context;
    private readonly IProjectRolePermissionService _projectRolePermissionService;
    private readonly ISensitivityLabelService _sensitivityLabelService;
    private readonly IAdminService _adminService;
    private readonly ILogger<SearchBusiness>? _logger;
    private readonly SearchFuzzyOptions _fuzzy;

    public SearchBusiness(
        OpenSearchSettings settings,
        DeeplynxContext context,
        IProjectRolePermissionService projectRolePermissionService,
        ISensitivityLabelService sensitivityLabelService,
        IAdminService adminService,
        IOpenSearchLowLevelClient? client = null,
        ILogger<SearchBusiness>? logger = null,
        SearchFuzzyOptions? fuzzy = null)
    {
        _fuzzy = fuzzy ?? SearchFuzzyOptions.Default;
        _client = client;
        _settings = settings;
        _context = context;
        _projectRolePermissionService = projectRolePermissionService;
        _sensitivityLabelService = sensitivityLabelService;
        _adminService = adminService;
        _logger = logger;
    }

    public async Task<SearchRecordSearchResponseDto> SearchRecords(
        long currentUserId,
        long organizationId,
        SearchRecordRequestDto search,
        PaginatedRequestDto paginated,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled)
        {
            throw new InvalidOperationException("Search sync is not enabled (ENABLE_SEARCH_SYNC is not 'true').");
        }

        var accessibleProjectIds = await ResolveAccessibleProjectIdsAsync(currentUserId, organizationId, isSysAdmin, isOrgAdmin, cancellationToken);

        var scopedProjectIds = search.ProjectIds is { Length: > 0 }
            ? accessibleProjectIds.Intersect(search.ProjectIds).ToList()
            : accessibleProjectIds;

        if (scopedProjectIds.Count == 0)
        {
            return new SearchRecordSearchResponseDto { Results = EmptyPage(paginated) };
        }

        // Admin bypass: sysadmins and org admins always skip the label filter; a project admin
        // skips it only when they are admin on every project in scope (no partial bypass).
        var bypassLabelFilter = isSysAdmin || isOrgAdmin ||
            (isProjectAdmin && await _adminService.ProjectAdminCheck(currentUserId, organizationId, scopedProjectIds));

        List<long> authorizedLabelIds = [];
        if (!bypassLabelFilter)
        {
            var authorized = await TryGetAuthorizedLabelIdsAsync(
                currentUserId, organizationId, scopedProjectIds, cancellationToken);
            if (authorized is null)
            {
                // Return zero results rather than unfiltered results
                return new SearchRecordSearchResponseDto { Results = EmptyPage(paginated) };
            }

            authorizedLabelIds = authorized;
        }

        var pageSize = paginated.PageSize < 0 ? MaxFromPlusSize : paginated.PageSize;
        var from = (paginated.PageNumber - 1) * pageSize;
        if (from + pageSize > MaxFromPlusSize)
        {
            throw new InvalidRequestException("from + size exceeds the 10,000 result paging cap; use a smaller page further back.");
        }

        var mandatoryFilters = BuildMandatoryFilters(organizationId, scopedProjectIds, bypassLabelFilter, authorizedLabelIds);
        var optionalFilters = BuildOptionalFilters(search);

        var query = BuildQuery(mandatoryFilters, optionalFilters, search.UserQuery, _fuzzy);
        var body = new Dictionary<string, object>
        {
            ["query"] = query,
            ["from"] = from,
            ["size"] = pageSize,
            ["track_total_hits"] = true,
            ["timeout"] = $"{_settings.SearchTimeoutMs}ms",
            ["_source"] = new { excludes = new[] { "properties", "properties_text" } },
            ["sort"] = BuildSort(search)
        };

        if (!string.IsNullOrWhiteSpace(search.UserQuery))
        {
            body["highlight"] = BuildHighlight();
        }

        if (search.IncludeFacets)
        {
            body["aggs"] = BuildFacetAggregations(mandatoryFilters, optionalFilters, search.UserQuery, _fuzzy);
        }

        var response = await _client!.SearchAsync<StringResponse>(
            _settings.IndexAlias, PostData.String(JsonSerializer.Serialize(body)), ctx: cancellationToken);

        if (!response.Success)
        {
            throw new InvalidOperationException($"Search request failed: {response.Body ?? string.Empty}");
        }

        LogTook(response.Body!);

        return new SearchRecordSearchResponseDto
        {
            Results = ParseResponse(response.Body!, paginated.PageNumber, pageSize),
            Facets = search.IncludeFacets ? ParseFacets(response.Body!) : null
        };
    }

    public async Task<SearchSuggestionsResponseDto> SearchSuggestions(
        long currentUserId,
        long organizationId,
        SearchRecordRequestDto search,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false,
        CancellationToken cancellationToken = default)
    {
        var userQuery = search.UserQuery?.Trim();
        if (string.IsNullOrWhiteSpace(userQuery) || userQuery.Length < SuggestionMinimumCharacters)
        {
            return new SearchSuggestionsResponseDto();
        }

        if (!_settings.Enabled)
        {
            throw new InvalidOperationException("Search sync is not enabled (ENABLE_SEARCH_SYNC is not 'true').");
        }

        var accessibleProjectIds = await ResolveAccessibleProjectIdsAsync(
            currentUserId, organizationId, isSysAdmin, isOrgAdmin, cancellationToken);
        var scopedProjectIds = search.ProjectIds is { Length: > 0 }
            ? accessibleProjectIds.Intersect(search.ProjectIds).ToList()
            : accessibleProjectIds;

        if (scopedProjectIds.Count == 0)
        {
            return new SearchSuggestionsResponseDto();
        }

        var bypassLabelFilter = isSysAdmin || isOrgAdmin ||
            (isProjectAdmin && await _adminService.ProjectAdminCheck(
                currentUserId, organizationId, scopedProjectIds));

        List<long> authorizedLabelIds = [];
        if (!bypassLabelFilter)
        {
            var authorized = await TryGetAuthorizedLabelIdsAsync(
                currentUserId, organizationId, scopedProjectIds, cancellationToken);
            if (authorized is null)
            {
                return new SearchSuggestionsResponseDto();
            }

            authorizedLabelIds = authorized;
        }

        var filters = BuildMandatoryFilters(
            organizationId, scopedProjectIds, bypassLabelFilter, authorizedLabelIds);
        filters.Add(new { term = new Dictionary<string, object> { ["is_archived"] = false } });

        var body = new Dictionary<string, object>
        {
            ["query"] = new
            {
                @bool = new
                {
                    must = new object[]
                    {
                        new
                        {
                            multi_match = new
                            {
                                query = userQuery,
                                type = "bool_prefix",
                                fields = new[] { "name", "name._2gram", "name._3gram" }
                            }
                        }
                    },
                    filter = filters
                }
            },
            ["size"] = SuggestionLimit,
            ["track_total_hits"] = false,
            ["timeout"] = $"{_settings.SearchTimeoutMs}ms",
            ["_source"] = new[] { "name" },
            ["sort"] = new object[]
            {
                new Dictionary<string, object> { ["_score"] = new { order = "desc" } },
                new Dictionary<string, object> { ["name.keyword"] = new { order = "asc" } }
            }
        };

        var response = await _client!.SearchAsync<StringResponse>(
            _settings.IndexAlias,
            PostData.String(JsonSerializer.Serialize(body)),
            ctx: cancellationToken);

        if (!response.Success)
        {
            throw new InvalidOperationException($"Search suggestions request failed: {response.Body ?? string.Empty}");
        }

        return ParseSuggestionsResponse(response.Body!);
    }

    /// <summary>
    /// Resolves the user's authorized sensitivity labels. Returns null if the lookup fails,
    /// so the caller can fail closed instead of returning unfiltered results.
    /// </summary>
    private async Task<List<long>?> TryGetAuthorizedLabelIdsAsync(
        long currentUserId, long organizationId, List<long> scopedProjectIds, CancellationToken cancellationToken)
    {
        try
        {
            return await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, scopedProjectIds.ToArray(), "read record", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Throw on DB-level failure
            throw;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(
                ex, "Sensitivity label authorization lookup failed for user {UserId}.", currentUserId);
            return null;
        }
    }

    private async Task<List<long>> ResolveAccessibleProjectIdsAsync(
        long currentUserId, long organizationId, bool isSysAdmin, bool isOrgAdmin, CancellationToken cancellationToken)
    {
        if (isSysAdmin || isOrgAdmin)
        {
            return await _context.Projects
                .Where(p => p.OrganizationId == organizationId)
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);
        }

        var permittedProjectIds = await _projectRolePermissionService.GetPermittedProjectIdsAsync(currentUserId, "read", "record");
        if (permittedProjectIds.Count == 0)
        {
            return [];
        }

        // GetPermittedProjectIdsAsync is not organization-scoped; intersect with this org's projects.
        return await _context.Projects
            .Where(p => p.OrganizationId == organizationId && permittedProjectIds.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// Builds filters that the caller can never override that are included in every query.
    /// </summary>
    private static List<object> BuildMandatoryFilters(
        long organizationId,
        List<long> scopedProjectIds,
        bool bypassLabelFilter,
        List<long> authorizedLabelIds)
    {
        var filters = new List<object>
        {
            new { term = new Dictionary<string, object> { ["organization_id"] = organizationId } },
            new { terms = new Dictionary<string, object> { ["project_id"] = scopedProjectIds } }
        };

        if (!bypassLabelFilter)
        {
            filters.Add(new
            {
                @bool = new
                {
                    should = new object[]
                    {
                        new { term = new Dictionary<string, object> { ["label_count"] = 0 } },
                        new
                        {
                            terms_set = new Dictionary<string, object>
                            {
                                ["label_ids"] = new
                                {
                                    terms = authorizedLabelIds,
                                    minimum_should_match_field = "label_count"
                                }
                            }
                        }
                    },
                    minimum_should_match = 1
                }
            });
        }

        return filters;
    }

    /// <summary>
    /// Builds user-chosen, optional filters.
    /// </summary>
    private static Dictionary<string, object> BuildOptionalFilters(SearchRecordRequestDto search)
    {
        var filters = new Dictionary<string, object>();

        if (!search.IncludeArchived)
        {
            filters["archived"] = new { term = new Dictionary<string, object> { ["is_archived"] = false } };
        }

        if (search.ClassIds is { Length: > 0 })
        {
            filters["class"] = new { terms = new Dictionary<string, object> { ["class_id"] = search.ClassIds } };
        }

        if (search.TagIds is { Length: > 0 })
        {
            filters["tag"] = new { terms = new Dictionary<string, object> { ["tags.id"] = search.TagIds } };
        }

        if (!string.IsNullOrWhiteSpace(search.FileType))
        {
            filters["fileType"] = new { term = new Dictionary<string, object> { ["file_type"] = search.FileType } };
        }

        if (search.LastUpdatedFrom.HasValue || search.LastUpdatedTo.HasValue)
        {
            var range = new Dictionary<string, object>();
            if (search.LastUpdatedFrom.HasValue) range["gte"] = search.LastUpdatedFrom.Value;
            if (search.LastUpdatedTo.HasValue) range["lte"] = search.LastUpdatedTo.Value;
            filters["dateRange"] = new { range = new Dictionary<string, object> { ["last_updated_at"] = range } };
        }

        return filters;
    }

    /// <summary>
    /// The free-text `must` clause shared by the hits query and the facet aggregations, so facet
    /// counts always describe the same set of records as the hits. With fuzzy enabled it is
    /// `bool.should[exact, fuzzy]` (at least one); records matching both score higher than
    /// fuzzy-only ones because the fuzzy clause is boosted below 1.
    /// </summary>
    private static object BuildFreeTextMustClause(string userQuery, SearchFuzzyOptions fuzzy)
    {
        var exact = new
        {
            multi_match = new
            {
                query = userQuery,
                type = "best_fields",
                tie_breaker = TieBreaker,
                @operator = "or",
                minimum_should_match = MinimumShouldMatch,
                fields = MatchFields
            }
        };

        if (!fuzzy.Enabled)
        {
            return exact;
        }

        var fuzzyClause = new
        {
            multi_match = new
            {
                query = userQuery,
                type = "best_fields",
                tie_breaker = TieBreaker,
                @operator = "or",
                minimum_should_match = MinimumShouldMatch,
                fields = fuzzy.Fields,
                fuzziness = fuzzy.Fuzziness,
                prefix_length = fuzzy.PrefixLength,
                max_expansions = fuzzy.MaxExpansions,
                fuzzy_transpositions = fuzzy.Transpositions,
                boost = fuzzy.Boost
            }
        };

        // The fuzzy clause excludes records the exact clause already matches, so exact matches keep
        // precisely their original scores and fuzzy only adds records that would otherwise be missed.
        var fuzzyOnly = new
        {
            @bool = new
            {
                must = new object[] { fuzzyClause },
                must_not = new object[] { exact }
            }
        };

        return new
        {
            @bool = new
            {
                should = new object[] { exact, fuzzyOnly },
                minimum_should_match = 1
            }
        };
    }

    private static object BuildQuery(
        List<object> mandatoryFilters,
        Dictionary<string, object> optionalFilters,
        string? userQuery,
        SearchFuzzyOptions fuzzy)
    {
        var filters = new List<object>(mandatoryFilters);
        filters.AddRange(optionalFilters.Values);

        if (!string.IsNullOrWhiteSpace(userQuery))
        {
            return new
            {
                @bool = new
                {
                    must = new object[] { BuildFreeTextMustClause(userQuery, fuzzy) },

                    should = new object[]
                    {
                        new
                        {
                            multi_match = new
                            {
                                query = userQuery,
                                type = "phrase",
                                slop = PhraseSlop,
                                boost = PhraseBoost,
                                fields = PhraseFields
                            }
                        }
                    },
                    filter = filters
                }
            };
        }

        return new { @bool = new { filter = filters } };
    }

    /// <summary>
    /// The free-text match clause shared between the hits query and every facet aggregation's
    /// own re-filter, so a document counted as a hit is always counted in facet buckets too.
    /// </summary>
    private static object BuildUserQueryMatch(string userQuery) => new
    {
        multi_match = new
        {
            query = userQuery,
            type = "best_fields",
            tie_breaker = TieBreaker,
            @operator = "or",
            minimum_should_match = MinimumShouldMatch,
            fields = MatchFields
        }
    };

    /// <summary>
    /// Resolves <see cref="SearchRecordRequestDto.SortField"/> to an OpenSearch sort clause.
    /// "relevance" (and no explicit field, when a query is present) sorts by `_score desc` with
    /// `id asc` as a stable tiebreak; `SortDescending` is ignored for relevance, since score
    /// order is always descending. "relevance" with no query falls back to `last_updated_at`.
    /// </summary>
    private static object[] BuildSort(SearchRecordRequestDto search)
    {
        var hasQuery = !string.IsNullOrWhiteSpace(search.UserQuery);
        var field = search.SortField;

        if (string.IsNullOrWhiteSpace(field))
        {
            field = hasQuery ? "relevance" : "last_updated_at";
        }

        if (field == "relevance" && !hasQuery)
        {
            field = "last_updated_at";
        }

        if (field == "relevance")
        {
            return
            [
                new Dictionary<string, object> { ["_score"] = new { order = "desc" } },
                new Dictionary<string, object> { ["id"] = new { order = "asc" } }
            ];
        }

        var resolvedField = field switch
        {
            "name" => "name.keyword",
            "id" => "id",
            _ => "last_updated_at"
        };

        return
        [
            new Dictionary<string, object> { [resolvedField] = new { order = search.SortDescending ? "desc" : "asc" } }
        ];
    }

    private void LogTook(string body)
    {
        if (_logger is null) return;

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("took", out var tookElement))
            {
                _logger.LogDebug("OpenSearch query took {TookMs}ms", tookElement.GetInt32());
            }
        }
        catch (JsonException)
        {
            // Response body already parsed successfully once by ParseResponse's caller path;
            // if this second parse somehow fails, logging the duration just isn't worth retrying.
        }
    }

    private static object BuildHighlight() => new Dictionary<string, object>
    {
        ["pre_tags"] = new[] { HighlightPreTag },
        ["post_tags"] = new[] { HighlightPostTag },
        ["number_of_fragments"] = 0,
        ["require_field_match"] = false,
        ["max_analyzer_offset"] = HighlightMaxAnalyzerOffset,
        // Name and class name are short, so return them whole. Description can be long, so return
        // one snippet around the best match instead of the start of the text.
        ["fields"] = new Dictionary<string, object>
        {
            ["name"] = new { },
            ["class_name"] = new { },
            ["description"] = new Dictionary<string, object>
            {
                ["number_of_fragments"] = 1,
                ["fragment_size"] = DescriptionSnippetSize
            }
        }
    };

    private static PaginatedResponse<SearchRecordResponseDto> ParseResponse(string body, int pageNumber, int pageSize)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var totalCount = root.GetProperty("hits").GetProperty("total").GetProperty("value").GetInt32();
        var hits = root.GetProperty("hits").GetProperty("hits");

        var items = new List<SearchRecordResponseDto>();
        foreach (var hit in hits.EnumerateArray())
        {
            var source = hit.GetProperty("_source");
            var score = hit.TryGetProperty("_score", out var scoreElement) && scoreElement.ValueKind == JsonValueKind.Number
                ? scoreElement.GetDouble()
                : (double?)null;
            var item = MapSource(source, score);
            item.Highlight = MapHighlight(hit, item);
            items.Add(item);
        }

        return new PaginatedResponse<SearchRecordResponseDto>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    private static SearchSuggestionsResponseDto ParseSuggestionsResponse(string body)
    {
        using var document = JsonDocument.Parse(body);
        var suggestions = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (!document.RootElement.TryGetProperty("hits", out var hits) ||
            !hits.TryGetProperty("hits", out var hitItems))
        {
            return new SearchSuggestionsResponseDto();
        }

        foreach (var hit in hitItems.EnumerateArray())
        {
            if (!hit.TryGetProperty("_source", out var source) ||
                !source.TryGetProperty("name", out var nameElement) ||
                nameElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var name = nameElement.GetString()?.Trim();
            if (suggestions.Count >= SuggestionLimit)
            {
                break;
            }

            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
            {
                suggestions.Add(name);
            }
        }

        return new SearchSuggestionsResponseDto { Suggestions = suggestions };
    }

    private static SearchRecordResponseDto MapSource(JsonElement source, double? score)
    {
        return new SearchRecordResponseDto
        {
            Id = source.GetProperty("id").GetInt64(),
            Score = score,
            OriginalId = GetStringOrNull(source, "original_id"),
            Name = GetStringOrNull(source, "name"),
            Description = GetStringOrNull(source, "description"),
            ClassId = GetNullableInt64(source, "class_id"),
            ClassName = GetStringOrNull(source, "class_name"),
            ProjectId = source.GetProperty("project_id").GetInt64(),
            ProjectName = source.GetProperty("project_name").GetString()!,
            OrganizationId = source.GetProperty("organization_id").GetInt64(),
            FileType = GetStringOrNull(source, "file_type"),
            Tags = MapRefs(source, "tags"),
            Labels = MapRefs(source, "labels"),
            LastUpdatedAt = source.GetProperty("last_updated_at").GetDateTime(),
            LastUpdatedBy = GetNullableInt64(source, "last_updated_by"),
            IsArchived = source.GetProperty("is_archived").GetBoolean()
        };
    }

    private static SearchRecordHighlightDto? MapHighlight(JsonElement hit, SearchRecordResponseDto item)
    {
        // Strip sentinels from the plain values so record text can't forge a highlight; a field
        // whose source text contained one gets no server highlight.
        var nameForged = ContainsSentinel(item.Name);
        var descriptionForged = ContainsSentinel(item.Description);
        var classNameForged = ContainsSentinel(item.ClassName);
        item.Name = StripSentinels(item.Name);
        item.Description = StripSentinels(item.Description);
        item.ClassName = StripSentinels(item.ClassName);

        if (!hit.TryGetProperty("highlight", out var highlight) || highlight.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var result = new SearchRecordHighlightDto
        {
            Name = nameForged ? null : FirstFragment(highlight, "name"),
            Description = descriptionForged ? null : MatchedFragmentOrNull(FirstFragment(highlight, "description")),
            ClassName = classNameForged ? null : FirstFragment(highlight, "class_name")
        };

        return result.Name is null && result.Description is null && result.ClassName is null ? null : result;
    }

    private static string? MatchedFragmentOrNull(string? fragment)
        => fragment is not null && fragment.Contains(HighlightPreTag) ? fragment : null;

    private static string? FirstFragment(JsonElement highlight, string field)
        => highlight.TryGetProperty(field, out var fragments)
           && fragments.ValueKind == JsonValueKind.Array
           && fragments.GetArrayLength() > 0
           && fragments[0].ValueKind == JsonValueKind.String
            ? fragments[0].GetString()
            : null;

    private static bool ContainsSentinel(string? value)
        => value is not null && (value.Contains(HighlightPreTag) || value.Contains(HighlightPostTag));

    private static string? StripSentinels(string? value)
        => ContainsSentinel(value) ? value!.Replace(HighlightPreTag, "").Replace(HighlightPostTag, "") : value;

    private static List<SearchRecordRefResponseDto> MapRefs(JsonElement source, string propertyName)
    {
        if (!source.TryGetProperty(propertyName, out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var refs = new List<SearchRecordRefResponseDto>();
        foreach (var item in array.EnumerateArray())
        {
            refs.Add(new SearchRecordRefResponseDto
            {
                Id = item.GetProperty("id").GetInt64(),
                Name = item.GetProperty("name").GetString()!
            });
        }

        return refs;
    }

    private static string? GetStringOrNull(JsonElement source, string propertyName)
        => source.TryGetProperty(propertyName, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetString()
            : null;

    private static long? GetNullableInt64(JsonElement source, string propertyName)
        => source.TryGetProperty(propertyName, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.GetInt64()
            : null;

    private static PaginatedResponse<SearchRecordResponseDto> EmptyPage(PaginatedRequestDto paginated)
        => new()
        {
            Items = [],
            PageNumber = paginated.PageNumber,
            PageSize = paginated.PageSize < 0 ? MaxFromPlusSize : paginated.PageSize,
            TotalCount = 0
        };

    private static readonly (string AggName, string Dimension, string Field, int Size)[] FacetDefinitions =
    [
        ("class_facet", "class", "class_id", 100),
        ("file_type_facet", "fileType", "file_type", 100),
        ("tag_facet", "tag", "tags.id", 200),
        ("archived_facet", "archived", "is_archived", 2)
    ];

    /// <summary>
    /// Builds one global aggregation per facet dimension, each re-applying the mandatory
    /// filters, the free-text query (if any), and every optional filter except its own
    /// dimension — so facet counts match the same relevance/filter set as the hits query.
    /// </summary>
    private static object BuildFacetAggregations(
        List<object> mandatoryFilters,
        Dictionary<string, object> optionalFilters,
        string? userQuery,
        SearchFuzzyOptions fuzzy)
    {
        var aggs = new Dictionary<string, object>();

        foreach (var (aggName, dimension, field, size) in FacetDefinitions)
        {
            var filters = new List<object>(mandatoryFilters);
            filters.AddRange(optionalFilters.Where(kv => kv.Key != dimension).Select(kv => kv.Value));

            object boolFilter = !string.IsNullOrWhiteSpace(userQuery)
                ? new
                {
                    @bool = new
                    {
                        must = new object[] { BuildFreeTextMustClause(userQuery, fuzzy) },
                        filter = filters
                    }
                }
                : new { @bool = new { filter = filters } };

            aggs[aggName] = new
            {
                global = new { },
                aggs = new Dictionary<string, object>
                {
                    ["filtered"] = new
                    {
                        filter = boolFilter,
                        aggs = new Dictionary<string, object>
                        {
                            ["buckets"] = new { terms = new { field, size } }
                        }
                    }
                }
            };
        }

        return aggs;
    }

    private static SearchFacetsDto ParseFacets(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;

        var facets = new SearchFacetsDto();
        if (!root.TryGetProperty("aggregations", out var aggregations))
        {
            return facets;
        }

        facets.ClassId = ReadFacetBuckets(aggregations, "class_facet");
        facets.FileType = ReadFacetBuckets(aggregations, "file_type_facet");
        facets.TagId = ReadFacetBuckets(aggregations, "tag_facet");
        facets.IsArchived = ReadFacetBuckets(aggregations, "archived_facet");

        return facets;
    }

    private static List<FacetBucketDto> ReadFacetBuckets(JsonElement aggregations, string aggName)
    {
        if (!aggregations.TryGetProperty(aggName, out var agg) ||
            !agg.TryGetProperty("filtered", out var filtered) ||
            !filtered.TryGetProperty("buckets", out var buckets) ||
            !buckets.TryGetProperty("buckets", out var bucketArray) ||
            bucketArray.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var results = new List<FacetBucketDto>();
        foreach (var bucket in bucketArray.EnumerateArray())
        {
            var value = bucket.TryGetProperty("key_as_string", out var keyAsString)
                ? keyAsString.GetString()!
                : bucket.GetProperty("key").ToString();

            results.Add(new FacetBucketDto
            {
                Value = value,
                Count = bucket.GetProperty("doc_count").GetInt64()
            });
        }

        return results;
    }
}
