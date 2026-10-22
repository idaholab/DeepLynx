using System.Text.Json;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace deeplynx.business;

/// <summary>
///     Filter record request
/// </summary>
public class QueryBusiness : IQueryBusiness
{
    /// <summary>Largest total counted exactly by the paginated query; beyond this the total is reported as approximate.</summary>
    internal const int MaxExactBrowseCount = 1_000;

    private readonly DeeplynxContext _context;
    private readonly ISensitivityLabelService _sensitivityLabelService;
    private readonly IProjectRolePermissionService? _projectRolePermissionService;

    /// <summary>
    ///     Filter record request
    /// </summary>
    /// <param name="context">The database context to be used for filter operations.</param>
    /// <param name="sensitivityLabelService">Helper service for Sensitivity Label Authorization.</param>
    public QueryBusiness(DeeplynxContext context, ISensitivityLabelService sensitivityLabelService, IProjectRolePermissionService? projectRolePermissionService = null)
    {
        _context = context;
        _sensitivityLabelService = sensitivityLabelService;
        _projectRolePermissionService = projectRolePermissionService;
    }

    /// <summary>
    ///     Build a paginated query
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="request">Array of query component dtos, initial connector string will be null</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">Project ids that a user has access to</param>
    /// <param name="paginated">Pagination details</param>
    /// <param name="textSearch">Full text search phrase</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <returns>A paginated list of record response dtos from the query view that match provided filters</returns>
    public async Task<PaginatedResponse<QueryRecordViewResponseDto>> QueryBuilderPaginated(
        long currentUserId,
        CustomQueryDtos.CustomQueryRequestDto[] request,
        long organizationId,
        long[] projectIds,
        PaginatedRequestDto paginated,
        string? textSearch = null,
        bool isSysAdmin = false,
        bool isOrgAdmin = false)
    {
        if (request == null) throw new ArgumentException("Custom query request dto cannot be null");
        try
        {
            var auth = await ResolveQueryAuthorization(
                currentUserId, organizationId, projectIds, isSysAdmin, isOrgAdmin);
            if (auth == null) return new PaginatedResponse<QueryRecordViewResponseDto>();

            var authorizedProjectIds = auth.AuthorizedProjectIds;
            var nonAdminProjects = auth.NonAdminProjects;
            var authorizedLabelIds = auth.AuthorizedLabelIds;
            var userProjectAdminStatus = auth.ProjectAdminStatus;
            var BuildAuthorizationFilter = auth.BuildAuthorizationFilter;

            var authorizationFilter = BuildAuthorizationFilter("qr");

            var sql = $@"
            {QueryRecordSelectSql}
            WHERE qr.is_archived = false
            AND qr.project_id = ANY(@authorizedProjectIds)
            AND qr.organization_id = @organizationId
            {authorizationFilter}";

            var NewBaseParameters = auth.NewBaseParameters;

            var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
                _sensitivityLabelService,
                currentUserId,
                organizationId,
                authorizedProjectIds.ToArray(),
                isSysAdmin || isOrgAdmin || userProjectAdminStatus.Values.Any(x => x));

            var fastPathConditions = TryBuildRecordsTableConditions(request, textSearch, paginated);
            if (fastPathConditions != null)
            {
                return await QueryBuilderPageFromRecordsTable(
                    fastPathConditions, BuildAuthorizationFilter("r"), NewBaseParameters, paginated, isUriAuthorized);
            }

            var parameters = NewBaseParameters();

            // Handle dynamic query-building logic (filters, text search, etc.)
            var conditions = new List<string>();
            if (request?.Length > 0)
            {
                for (var i = 0; i < request.Length; i++)
                {
                    var query = request[i];

                    // Validate filter against the allowed columns
                    // before it's ever used, to prevent SQL injection.
                    if (string.IsNullOrWhiteSpace(query.Filter) || !AllowedQueryRecordFilterColumns.Contains(query.Filter))
                    {
                        throw new ArgumentException(
                            $"Invalid filter field: '{query.Filter}'. Filter must be one of the allowed query_records columns.");
                    }

                    if (string.IsNullOrWhiteSpace(query.Value) && query.Operator != "KEY_VALUE")
                        throw new ArgumentException("Value cannot be null or empty.");

                    var condition = "";
                    var paramName = $"param{i}";

                    if (query.Operator == "KEY_VALUE")
                    {
                        condition = $"(LOWER(({query.Filter})::jsonb::text)::jsonb @> LOWER(@{paramName}::jsonb::text)::jsonb)";
                        parameters.Add(new NpgsqlParameter(paramName, query.Json));
                    }
                    else if (query.Operator == "LIKE")
                    {
                        // Check if this is a JSONB column that needs special handling
                        var jsonbColumns = new[] { "properties", "tags" };

                        if (jsonbColumns.Contains(query.Filter.ToLower()))
                        {
                            if (query.Filter.ToLower() == "tags")
                                // Tags are an array of objects - flatten and search only the name values
                                condition =
                                    $"EXISTS (SELECT 1 FROM jsonb_array_elements(qr.{query.Filter}) elem WHERE elem->>'name' ILIKE @{paramName})";
                            else
                                // Properties is a flat object already - we can just search the values
                                condition =
                                    $"EXISTS (SELECT 1 FROM jsonb_each_text(qr.{query.Filter}) WHERE value ILIKE @{paramName})";
                        }
                        else
                        {
                            condition = $"qr.{query.Filter} ILIKE @{paramName}";
                        }

                        parameters.Add(new NpgsqlParameter(paramName, $"%{query.Value}%"));
                    }
                    else if (query.Operator == "=")
                    {
                        // Check if this is a JSONB column that needs special handling
                        var jsonbColumns = new[] { "properties", "tags" };

                        if (jsonbColumns.Contains(query.Filter.ToLower()))
                        {
                            if (query.Filter.ToLower() == "tags")
                            {
                                condition = $"EXISTS (SELECT 1 FROM jsonb_array_elements(qr.{query.Filter}) elem WHERE elem->>'name' = @{paramName})";
                                parameters.Add(new NpgsqlParameter(paramName, query.Value));
                            }
                            else
                            {
                                condition = $"jsonb_pretty(qr.{query.Filter}) ILIKE @{paramName}";
                                parameters.Add(new NpgsqlParameter(paramName, $"%{query.Value}%"));
                            }
                        }
                        else
                        {
                            condition = $"qr.{query.Filter}::text = @{paramName}";
                            parameters.Add(new NpgsqlParameter(paramName, query.Value));
                        }
                    }
                    else if (query.Operator == ">")
                    {
                        condition = $"qr.{query.Filter} > @{paramName}";
                        parameters.Add(new NpgsqlParameter(paramName, query.Value));
                    }
                    else if (query.Operator == "<")
                    {
                        condition = $"qr.{query.Filter} < @{paramName}";
                        parameters.Add(new NpgsqlParameter(paramName, query.Value));
                    }
                    else
                    {
                        throw new ArgumentException("Invalid operator in query.");
                    }

                    if (!string.IsNullOrEmpty(condition))
                        conditions.Add(condition);
                }
            }

            if (conditions.Any())
            {
                sql += " AND (" + string.Join(" AND ", conditions) + ")";
            }

            if (!string.IsNullOrWhiteSpace(textSearch))
            {
                var processedQuery = string.Join(" & ",
                    textSearch.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(word => word.Trim() + ":*"));
                parameters.Add(new NpgsqlParameter("processedQuery", processedQuery));
                parameters.Add(new NpgsqlParameter("originalQuery", textSearch));

                sql += @"
                AND (
                    to_tsvector('english',
                            coalesce(name, '') || ' ' ||
                            coalesce(description, '') || ' ' ||
                            coalesce(class_name, '') || ' ' ||
                            coalesce(uri, '') || ' ' ||
                            coalesce(original_id, '') || ' ' ||
                            coalesce(data_source_name, '') || ' ' ||
                            coalesce(project_name, '') || ' ' ||
                            coalesce(properties::text, '') || ' ' ||
                            coalesce(tags::text, '')
                        ) @@ to_tsquery('english', @processedQuery)
                    OR qr.name ILIKE '%' || @originalQuery || '%'
                    OR qr.description ILIKE '%' || @originalQuery || '%'
                    OR qr.original_id ILIKE '%' || @originalQuery || '%'
                    OR qr.data_source_name ILIKE '%' || @originalQuery || '%'
                    OR qr.project_name ILIKE '%' || @originalQuery || '%'
                    OR qr.class_name ILIKE '%' || @originalQuery || '%'
                )";
            }

            sql += " ORDER BY qr.id, qr.last_updated_at DESC";

            var queryRecordResults = _context.QueryRecords.FromSqlRaw(sql, parameters.ToArray());

            var records = queryRecordResults.Select(r => QueryRecordToResponse(r, isUriAuthorized(r)));

            return await records.ToCappedPaginatedAsync(paginated, MaxExactBrowseCount);
        }
        catch (PostgresException ex) when (ex.SqlState == "42703")
        {
            throw new ArgumentException(
                "Invalid column name in query. Please check your filter fields against the query_records view structure.",
                ex);
        }
        catch (PostgresException ex) when (ex.SqlState == "42601")
        {
            throw new ArgumentException("Invalid query syntax. Please check your operators and values.", ex);
        }
        catch (PostgresException ex) when (ex.SqlState == "22P02")
        {
            throw new ArgumentException(
                "Invalid data type in query. Please check that your values match the expected column data types.", ex);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"Invalid JSON format in KEY_VALUE operation: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new ArgumentException($"Error executing query: {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     Full text records search
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="userQuery">String query</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">Project ids that a user has access to</param>
    /// <param name="paginatedRequestDto">(optional) Pagination parameters; if null, all matching projects are returned unpaginated</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived records from the result</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>A paginated list of record response dtos from the query view that match provided query parameters</returns>
    public async Task<PaginatedResponse<QueryRecordViewResponseDto>> SearchPaginated(
        long currentUserId, string userQuery, long organizationId, long[] projectIds, PaginatedRequestDto paginatedRequestDto,
        bool hideArchived = true, bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (string.IsNullOrWhiteSpace(userQuery))
            throw new Exception("Search query is required.");

        var authorizedProjectIds = await GetAuthorizedProjectIds(
            currentUserId,
            projectIds,
            isSysAdmin,
            isOrgAdmin,
            isProjectAdmin);
        if (!authorizedProjectIds.Any())
        {
            return new PaginatedResponse<QueryRecordViewResponseDto>
            {
                Items = [],
                PageNumber = paginatedRequestDto.PageNumber,
                PageSize = paginatedRequestDto.PageSize,
                TotalCount = 0
            };
        }

        // if user is not admin, filter out unauthorized labels
        var authorizedLabelIds = new List<long>();
        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                    currentUserId, organizationId, authorizedProjectIds, "read record");
        }

        var processedQuery = string.Join(" & ",
            userQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(word => word.Trim() + ":*"));

        var authorizationFilter = (!isSysAdmin && !isOrgAdmin && !isProjectAdmin) ? @"
            AND (
                NOT EXISTS (
                    SELECT 1
                    FROM deeplynx.record_labels rl
                    WHERE rl.record_id = qr.id
                )
                OR
                NOT EXISTS (
                    SELECT 1
                    FROM deeplynx.record_labels rl2
                    WHERE rl2.record_id = qr.id
                    AND rl2.label_id != ALL(@authorized_label_ids)
                )
            )" : "";

        var hideArchivedFilter = hideArchived ? @"
            AND qr.is_archived = false
            " : "";

        var sql = $@"
            SELECT
            qr.*,
            qr.class_id as ClassId,
            qr.class_name as ClassName,
            qr.original_id as OriginalId,
            qr.data_source_name as DataSourceName,
            qr.data_source_id as DataSourceId,
            qr.project_name as ProjectName,
            qr.project_id as ProjectId,
            qr.last_updated_at as LastUpdatedAt,
            qr.last_updated_by as LastUpdatedBy,
            qr.object_storage_name as ObjectStorageName,
            qr.object_storage_id as ObjectStorageId,
            qr.id as RecordId,
            qr.is_archived as IsArchived
        FROM deeplynx.query_records qr
        WHERE qr.project_id = ANY(@project_ids)
        AND qr.organization_id = @organization_id
        {hideArchivedFilter}
        {authorizationFilter}
        AND (
            to_tsvector('english',
                    coalesce(name, '') || ' ' ||
                    coalesce(description, '') || ' ' ||
                    coalesce(class_name, '') || ' ' ||
                    coalesce(uri, '') || ' ' ||
                    coalesce(original_id, '') || ' ' ||
                    coalesce(data_source_name, '') || ' ' ||
                    coalesce(project_name, '') || ' ' ||
                    coalesce(properties::text, '') || ' ' ||
                    coalesce(tags::text, '')
                ) @@ to_tsquery('english', @processed_query)
            OR qr.name ILIKE '%' || @original_query || '%'
            OR qr.description ILIKE '%' || @original_query || '%'
            OR qr.original_id ILIKE '%' || @original_query || '%'
            OR qr.data_source_name ILIKE '%' || @original_query || '%'
            OR qr.project_name ILIKE '%' || @original_query || '%'
            OR qr.class_name ILIKE '%' || @original_query || '%'
        )
        ORDER BY qr.id, qr.last_updated_at DESC";

        var parameters = new List<NpgsqlParameter>
        {
            new NpgsqlParameter("processed_query", processedQuery),
            new NpgsqlParameter("original_query", userQuery),
            new NpgsqlParameter("project_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = authorizedProjectIds },
            new NpgsqlParameter("organization_id", organizationId)
        };

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            parameters.Add(new NpgsqlParameter("authorized_label_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint)
            {
                Value = authorizedLabelIds.ToArray()
            });
        }

        var entityQuery = _context.QueryRecords.FromSqlRaw(sql, parameters.ToArray());

        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService, currentUserId, organizationId, authorizedProjectIds,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        if (paginatedRequestDto.PageSize == -1)
        {
            var all = await entityQuery.ToListAsync();
            var allItems = all.Select(r => QueryRecordToResponse(r, isUriAuthorized(r))).ToList();
            return new PaginatedResponse<QueryRecordViewResponseDto>
            {
                Items = allItems,
                PageNumber = 1,
                PageSize = allItems.Count,
                TotalCount = allItems.Count,
            };
        }

        var totalCount = await entityQuery.CountAsync();

        var page = await entityQuery
            .OrderBy(r => r.Id)
            .Skip((paginatedRequestDto.PageNumber - 1) * paginatedRequestDto.PageSize)
            .Take(paginatedRequestDto.PageSize)
            .ToListAsync();

        var items = page.Select(r => QueryRecordToResponse(r, isUriAuthorized(r))).ToList();

        return new PaginatedResponse<QueryRecordViewResponseDto>
        {
            Items = items,
            PageNumber = paginatedRequestDto.PageNumber,
            PageSize = paginatedRequestDto.PageSize,
            TotalCount = totalCount,
        };
    }

    #region Deprecated

    /// <summary>
    ///     Full text records search
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="userQuery">String query</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">Project ids that a user has access to</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived records from the result</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>A list of record response dtos from the query view that match provided query parameters</returns>
    public async Task<IEnumerable<QueryRecordViewResponseDto>> Search(
        long currentUserId, string userQuery, long organizationId, long[] projectIds,
        bool hideArchived = true, bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (string.IsNullOrWhiteSpace(userQuery))
            throw new Exception("Search query is required.");

        // if user is not admin, filter out unauthorized labels
        var authorizedLabelIds = new List<long>();
        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                    currentUserId, organizationId, projectIds, "read record");
        }

        var processedQuery = string.Join(" & ",
            userQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(word => word.Trim() + ":*"));

        var authorizationFilter = (!isSysAdmin && !isOrgAdmin && !isProjectAdmin) ? @"
            AND (
                NOT EXISTS (
                    SELECT 1
                    FROM deeplynx.record_labels rl
                    WHERE rl.record_id = qr.id
                )
                OR
                NOT EXISTS (
                    SELECT 1
                    FROM deeplynx.record_labels rl2
                    WHERE rl2.record_id = qr.id
                    AND rl2.label_id != ALL(@authorized_label_ids)
                )
            )" : "";

        var hideArchivedFilter = hideArchived ? @"
            AND qr.is_archived = false
            " : "";

        var sql = $@"
            SELECT
            qr.*,
            qr.class_id as ClassId,
            qr.class_name as ClassName,
            qr.original_id as OriginalId,
            qr.data_source_name as DataSourceName,
            qr.data_source_id as DataSourceId,
            qr.project_name as ProjectName,
            qr.project_id as ProjectId,
            qr.last_updated_at as LastUpdatedAt,
            qr.last_updated_by as LastUpdatedBy,
            qr.object_storage_name as ObjectStorageName,
            qr.object_storage_id as ObjectStorageId,
            qr.id as RecordId,
            qr.is_archived as IsArchived
        FROM deeplynx.query_records qr
        WHERE qr.project_id = ANY(@project_ids)
        AND qr.organization_id = @organization_id
        {hideArchivedFilter}
        {authorizationFilter}
        AND (
            to_tsvector('english',
                    coalesce(name, '') || ' ' ||
                    coalesce(description, '') || ' ' ||
                    coalesce(class_name, '') || ' ' ||
                    coalesce(uri, '') || ' ' ||
                    coalesce(original_id, '') || ' ' ||
                    coalesce(data_source_name, '') || ' ' ||
                    coalesce(project_name, '') || ' ' ||
                    coalesce(properties::text, '') || ' ' ||
                    coalesce(tags::text, '')
                ) @@ to_tsquery('english', @processed_query)
            OR qr.name ILIKE '%' || @original_query || '%'
            OR qr.description ILIKE '%' || @original_query || '%'
            OR qr.original_id ILIKE '%' || @original_query || '%'
            OR qr.data_source_name ILIKE '%' || @original_query || '%'
            OR qr.project_name ILIKE '%' || @original_query || '%'
            OR qr.class_name ILIKE '%' || @original_query || '%'
        )
        ORDER BY qr.id, qr.last_updated_at DESC";

        var parameters = new List<NpgsqlParameter>
        {
            new NpgsqlParameter("processed_query", processedQuery),
            new NpgsqlParameter("original_query", userQuery),
            new NpgsqlParameter("project_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = projectIds },
            new NpgsqlParameter("organization_id", organizationId)
        };

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            parameters.Add(new NpgsqlParameter("authorized_label_ids", NpgsqlDbType.Array | NpgsqlDbType.Bigint)
            {
                Value = authorizedLabelIds.ToArray()
            });
        }

        var queryRecordsResults =
            _context.QueryRecords.FromSqlRaw(sql, parameters.ToArray());

        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService,
            currentUserId,
            organizationId,
            projectIds,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        return await queryRecordsResults.Select(r => QueryRecordToResponse(r, isUriAuthorized(r))).ToListAsync();
    }

    #endregion

    /// <summary>
    ///     Retrieves current records for projects, ordered by last_updated_at first
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">An array of project ids</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>An array of records</returns>
    public async Task<IEnumerable<QueryRecordViewResponseDto>> GetRecentlyAddedRecords(
        long currentUserId, long organizationId, long[] projectIds,
        bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (projectIds.Length == 0)
            return new List<QueryRecordViewResponseDto>();

        var query = _context.QueryRecords
            .Where(r => r.OrganizationId == organizationId && !r.IsArchived)
            .Where(r => projectIds.Contains(r.ProjectId));

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            var authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, projectIds, "read record");

            var authorizedRecordIds = _context.Records
                .Where(rec => rec.OrganizationId == organizationId && projectIds.Contains(rec.ProjectId))
                .WithAuthorizedLabels(authorizedLabelIds)
                .Select(rec => rec.Id);

            query = query.Where(r => authorizedRecordIds.Contains(r.Id));
        }

        var records = await query.ToListAsync();

        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService,
            currentUserId,
            organizationId,
            projectIds,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        return records.Select(r => QueryRecordToResponse(r, isUriAuthorized(r)));
    }

    /// <summary>
    ///     Retrieves current paginated records for projects, ordered as specified
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">An array of project ids</param>
    /// <param name="sortBy">The sorting method</param>
    /// <param name="paginated">Pagination details</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>Paginated records</returns>
    public async Task<PaginatedResponse<QueryRecordViewResponseDto>> GetRecordsPaginated(
        long currentUserId, long organizationId, SortRecordsRequestDto sortBy, PaginatedRequestDto paginated,
        long[] projectId, bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (projectId.Length == 0)
            return new PaginatedResponse<QueryRecordViewResponseDto> { Items = [], PageSize = paginated.PageSize, PageNumber = paginated.PageNumber };

        var authorizedProjectIds = await GetAuthorizedProjectIds(
            currentUserId,
            projectId,
            isSysAdmin,
            isOrgAdmin,
            isProjectAdmin);
        if (!authorizedProjectIds.Any())
        {
            return new PaginatedResponse<QueryRecordViewResponseDto>
            {
                Items = [],
                PageNumber = paginated.PageNumber,
                PageSize = paginated.PageSize,
                TotalCount = 0
            };
        }

        var query = _context.QueryRecords
            .Where(r => r.OrganizationId == organizationId && !r.IsArchived)
            .Where(r => authorizedProjectIds.Contains(r.ProjectId));

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            var authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, authorizedProjectIds, "read record");

            var authorizedRecordIds = _context.Records
                .Where(rec => rec.OrganizationId == organizationId && authorizedProjectIds.Contains(rec.ProjectId))
                .WithAuthorizedLabels(authorizedLabelIds)
                .Select(rec => rec.Id);

            query = query.Where(r => authorizedRecordIds.Contains(r.Id));
        }

        query = sortBy switch
        {
            SortRecordsRequestDto.NameAZ => query.OrderBy(r => (r.Name ?? "").ToLower()).ThenBy(r => r.Id),
            SortRecordsRequestDto.NameZA => query.OrderByDescending(r => (r.Name ?? "").ToLower()).ThenBy(r => r.Id),
            SortRecordsRequestDto.DateNew => query.OrderByDescending(r => r.LastUpdatedAt).ThenBy(r => r.Id),
            SortRecordsRequestDto.DateOld => query.OrderBy(r => r.LastUpdatedAt).ThenBy(r => r.Id),
            _ => query.OrderByDescending(r => r.LastUpdatedAt).ThenBy(r => r.Id), // Sorts date by default
        };


        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService,
            currentUserId,
            organizationId,
            authorizedProjectIds,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        var records = query.Select(r => QueryRecordToResponse(r, isUriAuthorized(r)));

        return await records.ToPaginatedAsync(paginated);
    }

    static private QueryRecordViewResponseDto QueryRecordToResponse(
        QueryRecord r, bool exposeUri)
    {
        return new QueryRecordViewResponseDto
        {
            Id = r.Id,
            Uri = exposeUri ? r.Uri : null,
            Properties = r.Properties,
            OriginalId = r.OriginalId,
            Name = r.Name,
            ClassId = r.ClassId,
            ClassName = r.ClassName,
            DataSourceId = r.DataSourceId,
            DataSourceName = r.DataSourceName,
            ProjectId = r.ProjectId,
            ProjectName = r.ProjectName,
            Tags = r.Tags,
            Labels = r.Labels,
            Description = r.Description,
            LastUpdatedBy = r.LastUpdatedBy,
            IsArchived = r.IsArchived,
            LastUpdatedAt = r.LastUpdatedAt
        };
    }

    /// <summary>
    ///     Retrieves all records for multiple projects.
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="organizationId"> Organization Id of projects</param>
    /// <param name="projects">Array of project ids whose records are to be retrieved</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived records from the result</param>
    /// <param name="paginatedRequestDto">Pagination parameters; if null, all matching edges are returned unpaginated</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>A list of records based on the applied filters.</returns>
    public async Task<PaginatedResponse<QueryRecordViewResponseDto>> GetMultiProjectRecordsPaginated(
        long currentUserId,
        long organizationId,
        long[] projects,
        bool hideArchived,
        PaginatedRequestDto paginatedRequestDto,
        bool isSysAdmin = false,
        bool isOrgAdmin = false,
        bool isProjectAdmin = false)
    {
        if (projects.Length == 0)
        {
            return new PaginatedResponse<QueryRecordViewResponseDto>
            {
                Items = [],
                PageNumber = paginatedRequestDto.PageNumber,
                PageSize = paginatedRequestDto.PageSize,
                TotalCount = 0
            };
        }

        var authorizedProjects = await GetAuthorizedProjectIds(
            currentUserId,
            projects,
            isSysAdmin,
            isOrgAdmin,
            isProjectAdmin);
        if (!authorizedProjects.Any())
        {
            return new PaginatedResponse<QueryRecordViewResponseDto>
            {
                Items = [],
                PageNumber = paginatedRequestDto.PageNumber,
                PageSize = paginatedRequestDto.PageSize,
                TotalCount = 0
            };
        }

        var projectSet = new HashSet<long>(authorizedProjects);

        var recordQuery = _context.QueryRecords
            .Where(r => projectSet.Contains(r.ProjectId) && r.OrganizationId == organizationId)
            .AsQueryable();

        if (hideArchived)
            recordQuery = recordQuery.Where(r => !r.IsArchived);

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            var authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, authorizedProjects, "read record");

            var authorizedRecordIds = _context.Records
                .Where(rec => rec.OrganizationId == organizationId && authorizedProjects.Contains(rec.ProjectId))
                .WithAuthorizedLabels(authorizedLabelIds)
                .Select(rec => rec.Id);

            recordQuery = recordQuery.Where(r => authorizedRecordIds.Contains(r.Id));
        }

        var orderedQuery = recordQuery.OrderBy(r => r.Id);

        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService,
            currentUserId,
            organizationId,
            authorizedProjects,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        return await orderedQuery
            .Select(r => QueryRecordToResponse(r, isUriAuthorized(r)))
            .ToPaginatedAsync(paginatedRequestDto);
    }

    private sealed record QueryAuthorization(
        List<long> AuthorizedProjectIds,
        long[] NonAdminProjects,
        List<long> AuthorizedLabelIds,
        Dictionary<long, bool> ProjectAdminStatus,
        long OrganizationId,
        bool IsSysAdminOrOrgAdmin)
    {
        public string BuildAuthorizationFilter(string alias) => IsSysAdminOrOrgAdmin
            ? ""
            : $@"
                AND (
                    {alias}.project_id = ANY(@adminProjects)
                    OR (
                        {alias}.project_id = ANY(@nonAdminProjects)
                        AND (
                            NOT EXISTS (
                                SELECT 1 FROM deeplynx.record_labels rl WHERE rl.record_id = {alias}.id
                            )
                            OR
                            NOT EXISTS (
                                SELECT 1 FROM deeplynx.record_labels rl2 WHERE rl2.record_id = {alias}.id AND rl2.label_id != ALL(@authorizedLabelIds)
                            )
                        )
                    )
                )";

        public List<NpgsqlParameter> NewBaseParameters() =>
        [
            new NpgsqlParameter("authorizedProjectIds", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = AuthorizedProjectIds.ToArray() },
            new NpgsqlParameter("organizationId", OrganizationId),
            new NpgsqlParameter("adminProjects", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = AuthorizedProjectIds.Where(p => ProjectAdminStatus.GetValueOrDefault(p)).ToArray() },
            new NpgsqlParameter("nonAdminProjects", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = NonAdminProjects },
            new NpgsqlParameter("authorizedLabelIds", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = AuthorizedLabelIds.ToArray() }
        ];
    }

    /// <summary>
    ///     Works out which of the requested projects the user may read and which sensitivity labels they may see.
    ///     Returns null when the user can read none of them (or permission checks are unavailable).
    /// </summary>
    private async Task<QueryAuthorization?> ResolveQueryAuthorization(
        long currentUserId, long organizationId, long[] projectIds, bool isSysAdmin, bool isOrgAdmin)
    {
        if (_projectRolePermissionService == null)
        {
            Console.WriteLine("ProjectRolePermissionService is not available, skipping permission check.");
            return null;
        }

        // Batch fetch admin project IDs
        var adminProjectIds = await _context.ProjectMembers
            .Where(pm =>
                pm.IsProjectAdmin &&
                projectIds.Contains(pm.ProjectId) &&
                (
                    (pm.UserId != null && pm.UserId == currentUserId) ||
                    pm.Group.Users.Any(u => u.Id == currentUserId)
                ))
            .Select(pm => pm.ProjectId)
            .Distinct()
            .ToHashSetAsync();

        var userProjectAdminStatus = projectIds.ToDictionary(pid => pid, adminProjectIds.Contains);

        var authorizedProjectIds = new List<long>();
        authorizedProjectIds.AddRange(
            projectIds.Where(p => isSysAdmin || isOrgAdmin || userProjectAdminStatus.GetValueOrDefault(p)));

        var nonAdminProjects = projectIds.Except(authorizedProjectIds).ToArray();

        if (nonAdminProjects.Any())
        {
            var permittedProjects = await _projectRolePermissionService.PermissionsInProjects(
                currentUserId, nonAdminProjects, "read", "record");

            authorizedProjectIds.AddRange(permittedProjects);
        }

        if (!authorizedProjectIds.Any())
        {
            Console.WriteLine($"User {currentUserId} has no access to any requested projects.");
            return null;
        }

        var authorizedLabelIds = new List<long>();
        if (nonAdminProjects.Any() && !isSysAdmin && !isOrgAdmin)
        {
            authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, nonAdminProjects, "read record");
        }

        return new QueryAuthorization(
            authorizedProjectIds, nonAdminProjects, authorizedLabelIds, userProjectAdminStatus,
            organizationId, isSysAdmin || isOrgAdmin);
    }

    /// <summary>
    ///     Exact total for the plain browse shape that <see cref="QueryBuilderPaginated"/> serves from the
    ///     <c>records</c> table. The paginated call caps its count to stay fast; this lets a client fetch the
    ///     exact number afterwards without blocking the first page.
    /// </summary>
    /// <returns>
    ///     The exact count, or <see cref="QueryRecordCountResponseDto.IsExact"/> false when the request is not a
    ///     shape that can be counted cheaply (text search, LIKE, other columns). Callers keep the capped count then.
    /// </returns>
    public async Task<QueryRecordCountResponseDto> QueryBuilderCount(
        long currentUserId,
        CustomQueryDtos.CustomQueryRequestDto[] request,
        long organizationId,
        long[] projectIds,
        string? textSearch = null,
        bool isSysAdmin = false,
        bool isOrgAdmin = false)
    {
        if (request == null) throw new ArgumentException("Custom query request dto cannot be null");

        var conditions = TryBuildRecordsTableConditions(request, textSearch, new PaginatedRequestDto { PageNumber = 1, PageSize = 1 });
        if (conditions == null) return new QueryRecordCountResponseDto { TotalCount = 0, IsExact = false };

        var auth = await ResolveQueryAuthorization(currentUserId, organizationId, projectIds, isSysAdmin, isOrgAdmin);
        if (auth == null) return new QueryRecordCountResponseDto { TotalCount = 0, IsExact = true };

        var resolved = await ResolveRecordsTableConditions(conditions);
        var parameters = auth.NewBaseParameters();
        parameters.AddRange(resolved.Select(c => c.NewParameter()));

        var count = await _context.Database
            .SqlQueryRaw<long>(
                "SELECT count(*) AS \"Value\" " + BuildRecordsTableFrom(resolved, auth.BuildAuthorizationFilter("r")),
                parameters.ToArray())
            .SingleAsync();

        return new QueryRecordCountResponseDto { TotalCount = count, IsExact = true };
    }

    private static string BuildRecordsTableFrom(List<ResolvedRecordsTableCondition> conditions, string authorizationFilter)
    {
        var sql = $@"
            FROM deeplynx.records r
            WHERE r.is_archived = false
            AND r.project_id = ANY(@authorizedProjectIds)
            AND r.organization_id = @organizationId
            {authorizationFilter}";
        if (conditions.Count > 0)
            sql += " AND (" + string.Join(" AND ", conditions.Select(c => c.Sql)) + ")";
        return sql;
    }

    private const string QueryRecordSelectSql = @"
            SELECT
                qr.*,
                qr.class_id as ClassId,
                qr.class_name as ClassName,
                qr.original_id as OriginalId,
                qr.data_source_name as DataSourceName,
                qr.data_source_id as DataSourceId,
                qr.project_name as ProjectName,
                qr.project_id as ProjectId,
                qr.last_updated_at as LastUpdatedAt,
                qr.last_updated_by as LastUpdatedBy,
                qr.object_storage_name as ObjectStorageName,
                qr.object_storage_id as ObjectStorageId,
                qr.id as RecordId,
                qr.is_archived as IsArchived
            FROM deeplynx.query_records qr";

    /// <summary>
    ///     A browse filter on the <c>records</c> table. When <see cref="IdLookupSql"/> is set, the name in
    ///     <see cref="Value"/> is first resolved to ids and <see cref="Sql"/> filters with <c>= ANY(ids)</c>.
    ///     Filtering by id lets Postgres use <c>idx_records_class_id</c> / <c>record_tags</c>; a name subquery
    ///     makes it walk the primary key and check every row, which is slow on large tables.
    /// </summary>
    private sealed record RecordsTableCondition(string Sql, string ParameterName, List<string> Values, string? IdLookupSql = null);

    private sealed record ResolvedRecordsTableCondition(string Sql, NpgsqlParameter Parameter)
    {
        public NpgsqlParameter NewParameter() => new(Parameter.ParameterName, Parameter.NpgsqlDbType) { Value = Parameter.Value };
    }

    private async Task<List<ResolvedRecordsTableCondition>> ResolveRecordsTableConditions(
        List<RecordsTableCondition> conditions)
    {
        var resolved = new List<ResolvedRecordsTableCondition>();
        foreach (var condition in conditions)
        {
            if (condition.IdLookupSql == null)
            {
                resolved.Add(new ResolvedRecordsTableCondition(
                    condition.Sql, new NpgsqlParameter(condition.ParameterName, condition.Values.ToArray())));
                continue;
            }

            var ids = await _context.Database
                .SqlQueryRaw<long>(condition.IdLookupSql, new NpgsqlParameter("lookup", condition.Values.ToArray()))
                .ToArrayAsync();
            resolved.Add(new ResolvedRecordsTableCondition(
                condition.Sql,
                new NpgsqlParameter(condition.ParameterName, NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = ids }));
        }

        return resolved;
    }

    /// <summary>
    ///     Translates a plain browse request into conditions on the <c>records</c> table, so the page ids and the
    ///     count can use the table's indexes instead of aggregating the <c>query_records</c> view first.
    ///     Returns null (use the general view query) for text search, "all" page size, or any filter that is not
    ///     an <c>=</c> on class_name, tags, last_updated_by or is_archived (repeated values joined by OR are any-of).
    /// </summary>
    private static List<RecordsTableCondition>? TryBuildRecordsTableConditions(
        CustomQueryDtos.CustomQueryRequestDto[]? request, string? textSearch, PaginatedRequestDto paginated)
    {
        if (!string.IsNullOrWhiteSpace(textSearch) || paginated.PageSize <= 0) return null;

        // Consecutive entries for the same filter with an OR connector form one group (any value matches);
        // groups are ANDed, matching how the All Records page builds its multi-select filters.
        var groups = new List<(string Filter, List<string> Values)>();
        for (var i = 0; i < (request?.Length ?? 0); i++)
        {
            var query = request![i];
            if (query.Operator != "=" || string.IsNullOrWhiteSpace(query.Value) ||
                string.IsNullOrWhiteSpace(query.Filter))
                return null;

            var filter = query.Filter.ToLowerInvariant();
            if (string.Equals(query.Connector, "OR", StringComparison.OrdinalIgnoreCase))
            {
                // An OR across different filters isn't something this path expresses; use the general query.
                if (groups.Count == 0 || groups[^1].Filter != filter) return null;
                groups[^1].Values.Add(query.Value);
            }
            else
            {
                groups.Add((filter, [query.Value]));
            }
        }

        var conditions = new List<RecordsTableCondition>();
        for (var i = 0; i < groups.Count; i++)
        {
            var (filter, values) = groups[i];
            var paramName = $"fast{i}";
            var sql = filter switch
            {
                "class_name" => $"r.class_id = ANY(@{paramName})",
                "tags" =>
                    $"EXISTS (SELECT 1 FROM deeplynx.record_tags rt WHERE rt.record_id = r.id AND rt.tag_id = ANY(@{paramName}))",
                "last_updated_by" => $"r.last_updated_by::text = ANY(@{paramName})",
                "is_archived" => $"r.is_archived::text = ANY(@{paramName})",
                _ => null
            };
            if (sql == null) return null;

            var lookupSql = filter switch
            {
                "class_name" => "SELECT c.id AS \"Value\" FROM deeplynx.classes c WHERE c.name = ANY(@lookup)",
                "tags" => "SELECT t.id AS \"Value\" FROM deeplynx.tags t WHERE t.name = ANY(@lookup)",
                _ => null
            };

            conditions.Add(new RecordsTableCondition(sql, paramName, values, lookupSql));
        }

        return conditions;
    }

    private async Task<PaginatedResponse<QueryRecordViewResponseDto>> QueryBuilderPageFromRecordsTable(
        List<RecordsTableCondition> conditions,
        string authorizationFilter,
        Func<List<NpgsqlParameter>> newBaseParameters,
        PaginatedRequestDto paginated,
        Func<QueryRecord, bool> isUriAuthorized)
    {
        var resolvedConditions = await ResolveRecordsTableConditions(conditions);

        // Same semantics as the view query: filters are ANDed together (the connector is ignored).
        var where = BuildRecordsTableFrom(resolvedConditions, authorizationFilter);

        // Parameter objects can't be shared between commands, so build a fresh set per query.
        NpgsqlParameter[] NewParameters()
        {
            var parameters = newBaseParameters();
            parameters.AddRange(resolvedConditions.Select(c => c.NewParameter()));
            return parameters.ToArray();
        }

        var offset = (long)(paginated.PageNumber - 1) * paginated.PageSize;
        var pageIds = await _context.Database
            .SqlQueryRaw<long>(
                $"SELECT r.id AS \"Value\" {where} ORDER BY r.id OFFSET {offset} LIMIT {paginated.PageSize}",
                NewParameters())
            .ToListAsync();

        var counted = await _context.Database
            .SqlQueryRaw<int>(
                $"SELECT count(*)::int AS \"Value\" FROM (SELECT 1 {where} LIMIT {MaxExactBrowseCount + 1}) capped",
                NewParameters())
            .SingleAsync();
        var approximate = counted > MaxExactBrowseCount;

        var items = new List<QueryRecordViewResponseDto>();
        if (pageIds.Count > 0)
        {
            var rows = await _context.QueryRecords
                .FromSqlRaw(
                    QueryRecordSelectSql + " WHERE qr.id = ANY(@pageIds) ORDER BY qr.id",
                    new NpgsqlParameter("pageIds", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = pageIds.ToArray() })
                .ToListAsync();
            items = rows.Select(r => QueryRecordToResponse(r, isUriAuthorized(r))).ToList();
        }

        return new PaginatedResponse<QueryRecordViewResponseDto>
        {
            Items = items,
            PageNumber = paginated.PageNumber,
            PageSize = paginated.PageSize,
            TotalCount = approximate ? MaxExactBrowseCount : counted,
            TotalCountIsApproximate = approximate,
        };
    }

    // validate a query_records filter column
    private static readonly HashSet<string> AllowedQueryRecordFilterColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "uri", "properties", "original_id", "name", "description",
        "class_id", "class_name", "data_source_id", "data_source_name",
        "object_storage_id", "object_storage_name", "project_id", "project_name",
        "organization_id", "file_type", "file_size", "tags", "labels",
        "last_updated_at", "last_updated_by", "is_archived"
    };

    #region Deprecated

    /// <summary>
    ///     [DEPRECATED - V1 ONLY]Build a query
    ///     Superseded by <see cref="QueryBuilderPaginated"/>. Do not call this from new controller versions;
    ///     it exists solely to back the deprecated v1 query controllers and should be deleted once
    ///     those v1 endpoints are sunset.
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="request">Array of query component dtos, initial connector string will be null</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="textSearch">Full text search phrase</param>
    /// <param name="projectIds">Project ids that a user has access to</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>A list of record response dtos from the query view that match provided filters</returns>
    [Obsolete("V1-only. Used by deprecated v1 query endpoints. Superseded by QueryBuilderPaginated. " +
              "Remove once v1 query endpoints are sunset.", error: false)]
    public async Task<IEnumerable<QueryRecordViewResponseDto>> QueryBuilder(
        long currentUserId, CustomQueryDtos.CustomQueryRequestDto[] request, long organizationId, long[] projectIds,
        string? textSearch = null, bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (request == null) throw new ArgumentException("Custom query request dto cannot be null");
        try
        {
            var authorizedLabelIds = new List<long>();
            if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
            {
                authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                    currentUserId, organizationId, projectIds, "read record");
            }

            var authorizationFilter = (!isSysAdmin && !isOrgAdmin && !isProjectAdmin) ? @"
                AND (
                    NOT EXISTS (
                        SELECT 1
                        FROM deeplynx.record_labels rl
                        WHERE rl.record_id = qr.id
                    )
                    OR
                    NOT EXISTS (
                        SELECT 1
                        FROM deeplynx.record_labels rl2
                        WHERE rl2.record_id = qr.id
                        AND rl2.label_id != ALL(@authorizedLabelIds)
                    )
                )" : "";

            var sql = $@"
                SELECT
                    qr.*,
                    qr.class_id as ClassId,
                    qr.class_name as ClassName,
                    qr.original_id as OriginalId,
                    qr.data_source_name as DataSourceName,
                    qr.data_source_id as DataSourceId,
                    qr.project_name as ProjectName,
                    qr.project_id as ProjectId,
                    qr.last_updated_at as LastUpdatedAt,
                    qr.last_updated_by as LastUpdatedBy,
                    qr.object_storage_name as ObjectStorageName,
                    qr.object_storage_id as ObjectStorageId,
                    qr.id as RecordId,
                    qr.is_archived as IsArchived
                FROM deeplynx.query_records qr
                WHERE qr.is_archived = false
                AND qr.project_id = ANY(@projectIds)
                AND qr.organization_id = @organizationId
                {authorizationFilter}";

            var parameters = new List<NpgsqlParameter>
            {
                new NpgsqlParameter("projectIds", NpgsqlDbType.Array | NpgsqlDbType.Bigint) { Value = projectIds },
                new NpgsqlParameter("organizationId", organizationId)
            };

            if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
            {
                parameters.Add(new NpgsqlParameter("authorizedLabelIds", NpgsqlDbType.Array | NpgsqlDbType.Bigint)
                {
                    Value = authorizedLabelIds.ToArray()
                });
            }

            // Build individual conditions
            var conditions = new List<string>();
            if (request?.Length > 0)
                for (var i = 0; i < request.Length; i++)
                {
                    var query = request[i];

                    //  verify filter belongs to one of valid filter columns
                    if (string.IsNullOrWhiteSpace(query.Filter) || !AllowedQueryRecordFilterColumns.Contains(query.Filter))
                    {
                        throw new ArgumentException(
                            $"Invalid filter field: '{query.Filter}'. Filter must be one of the allowed query_records columns.");
                    }

                    if (string.IsNullOrWhiteSpace(query.Value) && query.Operator != "KEY_VALUE")
                        throw new ArgumentException("Value cannot be null or empty.");
                    var condition = "";
                    var paramName = $"param{i}";

                    // Build the individual condition
                    if (query.Operator == "KEY_VALUE")
                    {
                        condition = $"({query.Filter}::jsonb @> @{paramName}::jsonb)";
                        parameters.Add(new NpgsqlParameter(paramName, query.Json));
                    }
                    else if (query.Operator == "LIKE")
                    {
                        // Check if this is a JSONB column that needs special handling
                        var jsonbColumns = new[] { "properties", "tags" };

                        if (jsonbColumns.Contains(query.Filter.ToLower()))
                        {
                            if (query.Filter.ToLower() == "tags")
                                // Tags are an array of objects - flatten and search only the name values
                                condition =
                                    $"EXISTS (SELECT 1 FROM jsonb_array_elements(qr.{query.Filter}) elem WHERE elem->>'name' ILIKE @{paramName})";
                            else
                                // Properties is a flat object already - we can just search the values
                                condition =
                                    $"EXISTS (SELECT 1 FROM jsonb_each_text(qr.{query.Filter}) WHERE value ILIKE @{paramName})";
                        }
                        else
                        {
                            condition = $"qr.{query.Filter} ILIKE @{paramName}";
                        }

                        parameters.Add(new NpgsqlParameter(paramName, $"%{query.Value}%"));
                    }
                    else if (query.Operator == "=")
                    {
                        // Check if this is a JSONB column that needs special handling
                        var jsonbColumns = new[] { "properties", "tags" };

                        if (jsonbColumns.Contains(query.Filter.ToLower()))
                        {
                            if (query.Filter.ToLower() == "tags")
                            {
                                condition = $"EXISTS (SELECT 1 FROM jsonb_array_elements(qr.{query.Filter}) elem WHERE elem->>'name' = @{paramName})";
                                parameters.Add(new NpgsqlParameter(paramName, query.Value));
                            }
                            else
                            {
                                condition = $"jsonb_pretty(qr.{query.Filter}) ILIKE @{paramName}";
                                parameters.Add(new NpgsqlParameter(paramName, $"%{query.Value}%"));
                            }
                        }
                        else
                        {
                            condition = $"qr.{query.Filter} = @{paramName}";
                            if (int.TryParse(query.Value, out var intVal))
                                parameters.Add(new NpgsqlParameter(paramName, intVal));
                            else if (DateTime.TryParse(query.Value, out var dateVal))
                            {
                                var startOfDay = dateVal.Date;
                                var startOfNextDay = dateVal.Date.AddDays(1);
                                var paramName2 = $"p{parameters.Count + 1}";
                                condition = $"qr.{query.Filter} >= @{paramName} AND qr.{query.Filter} < @{paramName2}";
                                parameters.Add(new NpgsqlParameter(paramName, startOfDay));
                                parameters.Add(new NpgsqlParameter(paramName2, startOfNextDay));
                            }
                            else
                                parameters.Add(new NpgsqlParameter(paramName, query.Value));
                        }
                    }
                    else if (query.Operator == ">")
                    {

                        condition = $"qr.{query.Filter} > @{paramName}";

                        if (DateTime.TryParse(query.Value, out var dateVal))
                            parameters.Add(new NpgsqlParameter(paramName, dateVal));
                        else
                            parameters.Add(new NpgsqlParameter(paramName, query.Value));
                    }
                    else if (query.Operator == "<")
                    {
                        condition = $"qr.{query.Filter} < @{paramName}";

                        if (DateTime.TryParse(query.Value, out var dateVal))
                            parameters.Add(new NpgsqlParameter(paramName, dateVal));
                        else
                            parameters.Add(new NpgsqlParameter(paramName, query.Value));
                    }
                    else
                    {
                        throw new ArgumentException("Invalid operator in query.");
                    }

                    if (!string.IsNullOrEmpty(condition)) conditions.Add(condition);
                }

            if (conditions.Any())
            {
                sql += " AND (";

                for (var i = 0; i < conditions.Count; i++)
                {
                    if (i > 0)
                    {
                        var connector = request[i].Connector?.ToUpper() == "OR" ? " OR " : " AND ";
                        sql += connector;
                    }

                    sql += conditions[i];
                }

                sql += ")";
            }

            if (!string.IsNullOrWhiteSpace(textSearch))
            {
                // Split query into words and add :* to each for prefix matching
                var processedQuery = string.Join(" & ",
                    textSearch.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(word => word.Trim() + ":*"));
                var processedQueryParam = new NpgsqlParameter("processedQuery", processedQuery);
                var originalQueryParam = new NpgsqlParameter("originalQuery", textSearch);
                parameters.Add(processedQueryParam);
                parameters.Add(originalQueryParam);

                var textSearchCondition = @"
                    AND (
                        to_tsvector('english',
                                coalesce(name, '') || ' ' ||
                                coalesce(description, '') || ' ' ||
                                coalesce(class_name, '') || ' ' ||
                                coalesce(uri, '') || ' ' ||
                                coalesce(original_id, '') || ' ' ||
                                coalesce(data_source_name, '') || ' ' ||
                                coalesce(project_name, '') || ' ' ||
                                coalesce(properties::text, '') || ' ' ||
                                coalesce(tags::text, '')
                            )@@ to_tsquery('english', @processedQuery)
                        OR qr.name ILIKE '%' || @originalQuery || '%'
                        OR qr.description ILIKE '%' || @originalQuery || '%'
                        OR qr.original_id ILIKE '%' || @originalQuery || '%'
                        OR qr.data_source_name ILIKE '%' || @originalQuery || '%'
                        OR qr.project_name ILIKE '%' || @originalQuery || '%'
                        OR qr.class_name ILIKE '%' || @originalQuery || '%'
                    )";

                sql += textSearchCondition;
            }

            // Add ORDER BY
            sql += " ORDER BY qr.id, qr.last_updated_at DESC";

            // Execute the query with parameters
            var queryRecordResults = _context.QueryRecords.FromSqlRaw(sql, parameters.ToArray());

            var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
                _sensitivityLabelService,
                currentUserId,
                organizationId,
                projectIds,
                isSysAdmin || isOrgAdmin || isProjectAdmin);

            return await queryRecordResults.Select(r => QueryRecordToResponse(r, isUriAuthorized(r))).ToListAsync();
        }
        catch (PostgresException ex) when (ex.SqlState == "42703") // undefined_column
        {
            throw new ArgumentException(
                "Invalid column name in query. Please check your filter fields against the query_records view structure.",
                ex);
        }
        catch (PostgresException ex) when (ex.SqlState == "42601") // syntax_error
        {
            throw new ArgumentException("Invalid query syntax. Please check your operators and values.", ex);
        }
        catch (PostgresException ex) when (ex.SqlState == "22P02")
        {
            throw new ArgumentException(
                "Invalid data type in query. Please check that your values match the expected column data types.", ex);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"Invalid JSON format in KEY_VALUE operation: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new ArgumentException($"Error executing query: {ex.Message}", ex);
        }
    }

    /// <summary>
    ///     [DEPRECATED - V1 ONLY] Retrieves all specified records without pagination.
    ///     Superseded by <see cref="GetMultiProjectRecordsPaginated"/>. Do not call this from new controller versions;
    ///     it exists solely to back the deprecated v1 query controllers and should be deleted once
    ///     those v1 endpoints are sunset.
    /// </summary>
    /// <param name="currentUserId">The ID of current user</param>
    /// <param name="organizationId"> Organization Id of projects</param>
    /// <param name="projects">Array of project ids whose records are to be retrieved</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived records from the result</param>
    /// <param name="isSysAdmin">Optional param determining if the requesting user is a system admin</param>
    /// <param name="isOrgAdmin">Optional param determining if the requesting user is an organization admin</param>
    /// <param name="isProjectAdmin">Optional param determining if the requesting user is a project admin</param>
    /// <returns>A list of records based on the applied filters.</returns>
    [Obsolete("V1-only. Used by deprecated v1 query endpoints. Superseded by GetMultiProjectRecordsPaginated. " +
              "Remove once v1 query endpoints are sunset.", error: false)]
    public async Task<IEnumerable<QueryRecordViewResponseDto>> GetMultiProjectRecords(
        long currentUserId, long organizationId, long[] projects, bool hideArchived,
        bool isSysAdmin = false, bool isOrgAdmin = false, bool isProjectAdmin = false)
    {
        if (projects.Length == 0)
            return new List<QueryRecordViewResponseDto>();

        var projectSet = new HashSet<long>(projects);

        var recordQuery = _context.QueryRecords
            .Where(r => projectSet.Contains(r.ProjectId) && r.OrganizationId == organizationId);

        if (hideArchived) recordQuery = recordQuery.Where(r => !r.IsArchived);

        if (!isSysAdmin && !isOrgAdmin && !isProjectAdmin)
        {
            var authorizedLabelIds = await _sensitivityLabelService.GetAuthorizedSensitivityLabels(
                currentUserId, organizationId, projects, "read record");

            var authorizedRecordIds = _context.Records
                .Where(rec => rec.OrganizationId == organizationId && projects.Contains(rec.ProjectId))
                .WithAuthorizedLabels(authorizedLabelIds)
                .Select(rec => rec.Id);

            recordQuery = recordQuery.Where(r => authorizedRecordIds.Contains(r.Id));
        }

        var records = await recordQuery.ToListAsync();

        var isUriAuthorized = await ExposeUriHelper.GetQueryRecordUriExposer(
            _sensitivityLabelService,
            currentUserId,
            organizationId,
            projects,
            isSysAdmin || isOrgAdmin || isProjectAdmin);

        return records.Select(r => QueryRecordToResponse(r, isUriAuthorized(r)));
    }

    private async Task<long[]> GetAuthorizedProjectIds(
        long currentUserId,
        long[] projectIds,
        bool isSysAdmin,
        bool isOrgAdmin,
        bool isProjectAdmin)
    {
        if (isSysAdmin || isOrgAdmin || isProjectAdmin)
            return projectIds;

        if (_projectRolePermissionService == null)
            return [];

        var permittedProjects = await _projectRolePermissionService.PermissionsInProjects(
            currentUserId, projectIds, "read", "record");

        return permittedProjects.ToArray();
    }

    #endregion
}
