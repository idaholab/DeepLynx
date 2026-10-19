using System.Text.Json;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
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

    private readonly IOpenSearchLowLevelClient? _client;
    private readonly OpenSearchSettings _settings;
    private readonly DeeplynxContext _context;
    private readonly IProjectRolePermissionService _projectRolePermissionService;
    private readonly ISensitivityLabelService _sensitivityLabelService;
    private readonly IAdminService _adminService;
    private readonly ILogger<SearchBusiness>? _logger;

    public SearchBusiness(
        OpenSearchSettings settings,
        DeeplynxContext context,
        IProjectRolePermissionService projectRolePermissionService,
        ISensitivityLabelService sensitivityLabelService,
        IAdminService adminService,
        IOpenSearchLowLevelClient? client = null,
        ILogger<SearchBusiness>? logger = null)
    {
        _client = client;
        _settings = settings;
        _context = context;
        _projectRolePermissionService = projectRolePermissionService;
        _sensitivityLabelService = sensitivityLabelService;
        _adminService = adminService;
        _logger = logger;
    }

    public async Task<PaginatedResponse<SearchRecordResponseDto>> SearchRecords(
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
            return EmptyPage(paginated);
        }

        // Admin bypass: sysadmins and org admins always skip the label filter; a project admin
        // skips it only when they are admin on every project in scope (no partial bypass).
        var bypassLabelFilter = isSysAdmin || isOrgAdmin ||
            (isProjectAdmin && await _adminService.ProjectAdminCheck(currentUserId, organizationId, scopedProjectIds));

        List<long> authorizedLabelIds = [];
        if (!bypassLabelFilter)
        {
            authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, scopedProjectIds.ToArray(), "read record");
        }

        var pageSize = paginated.PageSize < 0 ? MaxFromPlusSize : paginated.PageSize;
        var from = (paginated.PageNumber - 1) * pageSize;
        if (from + pageSize > MaxFromPlusSize)
        {
            throw new ArgumentOutOfRangeException(nameof(paginated), "from + size exceeds the 10,000 result paging cap; use a smaller page further back.");
        }

        var query = BuildQuery(organizationId, scopedProjectIds, bypassLabelFilter, authorizedLabelIds, search);
        var body = new
        {
            query,
            from,
            size = pageSize,
            track_total_hits = true,
            timeout = $"{_settings.SearchTimeoutMs}ms",
            _source = new { excludes = new[] { "properties", "properties_text" } },
            sort = BuildSort(search)
        };

        var response = await _client!.SearchAsync<StringResponse>(
            _settings.IndexAlias, PostData.String(JsonSerializer.Serialize(body)), ctx: cancellationToken);

        if (!response.Success)
        {
            throw new InvalidOperationException($"Search request failed: {response.Body ?? string.Empty}");
        }

        LogTook(response.Body!);

        return ParseResponse(response.Body!, paginated.PageNumber, pageSize);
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

    private static object BuildQuery(
        long organizationId,
        List<long> scopedProjectIds,
        bool bypassLabelFilter,
        List<long> authorizedLabelIds,
        SearchRecordRequestDto search)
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

        if (!search.IncludeArchived)
        {
            filters.Add(new { term = new Dictionary<string, object> { ["is_archived"] = false } });
        }

        if (search.ClassIds is { Length: > 0 })
        {
            filters.Add(new { terms = new Dictionary<string, object> { ["class_id"] = search.ClassIds } });
        }

        if (search.TagIds is { Length: > 0 })
        {
            filters.Add(new { terms = new Dictionary<string, object> { ["tags.id"] = search.TagIds } });
        }

        if (!string.IsNullOrWhiteSpace(search.FileType))
        {
            filters.Add(new { term = new Dictionary<string, object> { ["file_type"] = search.FileType } });
        }

        object boolQuery;
        if (!string.IsNullOrWhiteSpace(search.UserQuery))
        {
            boolQuery = new
            {
                @bool = new
                {
                    must = new object[]
                    {
                        new
                        {
                            multi_match = new
                            {
                                query = search.UserQuery,
                                type = "best_fields",
                                tie_breaker = TieBreaker,
                                @operator = "or",
                                minimum_should_match = MinimumShouldMatch,
                                fields = MatchFields
                            }
                        }
                    },
                    should = new object[]
                    {
                        new
                        {
                            multi_match = new
                            {
                                query = search.UserQuery,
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
        else
        {
            boolQuery = new { @bool = new { filter = filters } };
        }

        return boolQuery;
    }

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
            items.Add(MapSource(source, score));
        }

        return new PaginatedResponse<SearchRecordResponseDto>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        };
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
}
