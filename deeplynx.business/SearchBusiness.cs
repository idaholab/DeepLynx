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
    private const int SensitivityLookupTimeoutMs = 3000;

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
            var authorized = await TryGetAuthorizedLabelIdsAsync(
                currentUserId, organizationId, scopedProjectIds, cancellationToken);
            if (authorized is null)
            {
                // Return zero results rather than unfiltered results
                return EmptyPage(paginated);
            }

            authorizedLabelIds = authorized;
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
            sort = new object[]
            {
                new Dictionary<string, object> { [SortField(search.SortField)] = new { order = search.SortDescending ? "desc" : "asc" } }
            }
        };

        var response = await _client!.SearchAsync<StringResponse>(
            _settings.IndexAlias, PostData.String(JsonSerializer.Serialize(body)), ctx: cancellationToken);

        if (!response.Success)
        {
            throw new InvalidOperationException($"Search request failed: {response.Body ?? string.Empty}");
        }

        return ParseResponse(response.Body!, paginated.PageNumber, pageSize);
    }

    /// <summary>
    /// Resolves the user's authorized sensitivity labels, bounded by SensitivityLookupTimeoutMs.
    /// Returns null on timeout or any lookup failure.
    /// </summary>
    private async Task<List<long>?> TryGetAuthorizedLabelIdsAsync(
        long currentUserId, long organizationId, List<long> scopedProjectIds, CancellationToken cancellationToken)
    {
        try
        {
            var lookupTask = _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, scopedProjectIds.ToArray(), "read record");
            var timeoutTask = Task.Delay(SensitivityLookupTimeoutMs, cancellationToken);

            var completed = await Task.WhenAny(lookupTask, timeoutTask);
            if (completed == timeoutTask)
            {
                _logger?.LogWarning(
                    "Sensitivity label authorization lookup timed out after {TimeoutMs}ms for user {UserId}; failing search closed.",
                    SensitivityLookupTimeoutMs, currentUserId);
                return null;
            }

            return await lookupTask;
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(
                ex, "Sensitivity label authorization lookup failed for user {UserId}; failing search closed.", currentUserId);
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
                                fields = new[] { "name", "description", "class_name", "properties" }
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

    private static string SortField(string field) => field switch
    {
        "name" => "name.keyword",
        "id" => "id",
        _ => "last_updated_at"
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
            items.Add(MapSource(source));
        }

        return new PaginatedResponse<SearchRecordResponseDto>
        {
            Items = items,
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalCount = totalCount
        };
    }

    private static SearchRecordResponseDto MapSource(JsonElement source)
    {
        return new SearchRecordResponseDto
        {
            Id = source.GetProperty("id").GetInt64(),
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
