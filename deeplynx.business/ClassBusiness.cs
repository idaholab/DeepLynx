using System.Linq.Expressions;
using System.Text.Json;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.helpers.exceptions;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace deeplynx.business;

public class ClassBusiness : IClassBusiness
{
    private readonly DeeplynxContext _context;
    private readonly IEventBusiness _eventBusiness;
    private readonly IRecordBusiness _recordBusiness;
    private readonly IProjectRolePermissionService _projectRolePermissionService;
    private readonly IAdminService _adminService;
    private readonly IMessagePublisher _messageBus;
    private readonly IAiModelConfigBusiness _aiModelConfigBusiness;

    private readonly IRelationshipBusiness _relationshipBusiness;
    private readonly ILogger<ClassBusiness>? _logger;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ClassBusiness" /> class.
    /// </summary>
    /// <param name="context">The database context to be used for class operations</param>
    /// <param name="recordBusiness">Passed in context of record objects</param>
    /// <param name="relationshipBusiness">Passed in context of relationship objects</param>
    /// <param name="eventBusiness">Used for logging events during create, update, and delete Operations.</param>
    /// <param name="projectRolePermissionService">Used to get permissions allowed for a user</param>
    /// <param name="adminService">Used to check level the user is</param>
    /// <param name="messageBus">Used to publish embedding events</param>
    /// <param name="aiModelConfigBusiness">Used to resolve the default AI model configs for emitted events</param>
    /// <param name="logger">Used for uniformity in logging</param>

    public ClassBusiness(
        DeeplynxContext context,
        IRecordBusiness recordBusiness,
        IRelationshipBusiness relationshipBusiness,
        IEventBusiness eventBusiness,
        IProjectRolePermissionService projectRolePermissionService,
        IAdminService adminService,
        IMessagePublisher messageBus,
        IAiModelConfigBusiness aiModelConfigBusiness,
        ILogger<ClassBusiness>? logger = null
    )
    {
        _context = context;
        _recordBusiness = recordBusiness;
        _relationshipBusiness = relationshipBusiness;
        _eventBusiness = eventBusiness;
        _projectRolePermissionService = projectRolePermissionService;
        _adminService = adminService;
        _messageBus = messageBus;
        _aiModelConfigBusiness = aiModelConfigBusiness;
        _logger = logger;
    }

    /// <summary>
    ///     Retrieves all classes
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the classes belong</param>
    /// <param name="currentUserId">The ID of the user</param>
    /// <param name="projectIds">(optional) The ID(s) of the project(s) to filter classes by</param>
    /// <param name="paginatedRequestDto">(optional) Pagination parameters; if null, all matching classes are returned unpaginated</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived classes from the result</param>
    /// <param name="isSysAdmin">Flag indicating whether you are a system admin</param>
    /// <param name="isOrgAdmin">Flag indicating whether you are an organization admin</param>
    /// <returns>A paginated list of classes, or all classes if no pagination is specified</returns>
    public async Task<PaginatedResponse<ClassResponseDto>> GetAllClassesPaginated(
        long currentUserId,
        long organizationId,
        long[]? projectIds,
        PaginatedRequestDto paginatedRequestDto,
        bool hideArchived = true,
        bool isSysAdmin = false,
        bool isOrgAdmin = false)
    {
        var userProjectAdminStatus = new Dictionary<long, bool>();

        if (projectIds?.Length > 0)
        {
            var adminProjectIds = await _context.ProjectMembers
                .Where(pm =>
                    pm.IsProjectAdmin &&
                    projectIds.Contains(pm.ProjectId) &&
                    (
                        (pm.UserId != null && pm.UserId == currentUserId) ||
                        pm.Group!.Users.Any(u => u.Id == currentUserId)
                    ))
                .Select(pm => pm.ProjectId)
                .Distinct()
                .ToHashSetAsync();

            foreach (var projectId in projectIds)
            {
                userProjectAdminStatus[projectId] = adminProjectIds.Contains(projectId);
            }
        }

        var authorizedProjectIds = new List<long>();
        foreach (var projectId in projectIds ?? [])
        {
            if (isSysAdmin || isOrgAdmin || userProjectAdminStatus.GetValueOrDefault(projectId, false))
            {
                authorizedProjectIds.Add(projectId);
                continue;
            }

            var hasPermission = await _projectRolePermissionService.PermissionInProject(
                currentUserId, projectId, "read", "class");

            if (hasPermission)
                authorizedProjectIds.Add(projectId);
        }

        if (projectIds != null && authorizedProjectIds.Count == 0)
        {
            return new PaginatedResponse<ClassResponseDto>
            {
                Items = [],
                PageNumber = paginatedRequestDto.PageNumber,
                PageSize = paginatedRequestDto.PageSize,
                TotalCount = 0
            };
        }

        var query = _context.Classes
            .Where(c => c.OrganizationId == organizationId)
            .AsQueryable();

        if (projectIds != null && projectIds.Length > 0)
        {
            query = query.Where(c =>
                (c.ProjectId.HasValue && authorizedProjectIds.Contains(c.ProjectId.Value)) ||
                !c.ProjectId.HasValue);
        }
        else
        {
            query = query.Where(c => c.ProjectId == null);
        }

        if (hideArchived)
            query = query.Where(c => !c.IsArchived);

        var orderedQuery = query.OrderBy(c => c.Id);

        return await orderedQuery.Select(c => ClassToResponse(c)).ToPaginatedAsync(paginatedRequestDto);
    }

    /// <summary>
    ///     Retrieves a specific class by ID
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">The ID by which to retrieve the class</param>
    /// <param name="classId">The ID of the class to retrieve</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived classes from the result</param>
    /// <returns>The given class to return</returns>
    /// <exception cref="KeyNotFoundException">Returned if class not found or is archived</exception>
    public async Task<ClassResponseDto> GetClass(
        long organizationId,
        long? projectId,
        long classId,
        bool hideArchived)
    {
        var query = _context.Classes
            .Where(c => c.Id == classId && c.OrganizationId == organizationId)
            .AsQueryable();

        if (projectId is not null)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();
        if (returnedClass is null)
            throw new KeyNotFoundException($"Class with id {classId} not found");
        if (hideArchived && returnedClass.IsArchived)
            throw new KeyNotFoundException($"Class with id {classId} is archived");

        return new ClassResponseDto
        {
            Id = returnedClass.Id,
            Name = returnedClass.Name,
            Description = returnedClass.Description,
            Properties = returnedClass.Properties,
            Uuid = returnedClass.Uuid,
            ProjectId = returnedClass.ProjectId,
            OrganizationId = returnedClass.OrganizationId,
            LastUpdatedAt = returnedClass.LastUpdatedAt,
            LastUpdatedBy = returnedClass.LastUpdatedBy,
            IsArchived = returnedClass.IsArchived
        };
    }

    /// <summary>
    ///     Creates a new class based on the data transfer object supplied.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">The ID of the project to which the class belongs</param>
    /// <param name="dto">A data transfer object with details on the new class to be created.</param>
    /// <returns>The new class which was just created.</returns>
    /// <exception cref="KeyNotFoundException">Returned if class not found</exception>
    /// <exception cref="Exception">Returned if class already exists</exception>
    public async Task<ClassResponseDto> CreateClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        CreateClassRequestDto dto)
    {
        ValidationHelper.ValidateModel(dto);

        var newClass = new Class
        {
            OrganizationId = organizationId,
            ProjectId = projectId,
            Name = dto.Name,
            Description = dto.Description,
            Properties = dto.Properties?.ToString(),
            Uuid = string.IsNullOrWhiteSpace(dto.Uuid)
                ? Guid.NewGuid().ToString()
                : dto.Uuid.Trim(),
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = currentUserId,
            IsArchived = false
        };

        _context.Classes.Add(newClass);
        await _context.SaveChangesAsync();

        if (projectId.HasValue)
        {
            await ProjectBusiness.InvalidateProjectStatsCache(projectId.Value, _logger);
        }

        // log event with class create details
        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "create",
                EntityType = "class",
                EntityId = newClass.Id,
                EntityName = newClass.Name,
                DataSourceId = null,
                Properties = JsonSerializer.Serialize(new { newClass.Name })
            });

        // external event system embedding message
        await PublishClassEventMessage("create", currentUserId, newClass);

        return new ClassResponseDto
        {
            Id = newClass.Id,
            Name = newClass.Name,
            Description = newClass.Description,
            Properties = newClass.Properties,
            Uuid = newClass.Uuid,
            OrganizationId = newClass.OrganizationId,
            ProjectId = newClass.ProjectId,
            LastUpdatedAt = newClass.LastUpdatedAt,
            LastUpdatedBy = newClass.LastUpdatedBy,
            IsArchived = newClass.IsArchived
        };
    }

    /// <summary>
    ///     Bulk creates new classes based on the data transfer objects supplied.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the classes belong</param>
    /// <param name="projectId">The ID of the project to which the classes belong</param>
    /// <param name="classes">A list of class data transfer object with details on the new class to be created.</param>
    /// <returns>The new classes which were just created.</returns>
    /// <exception cref="Exception">Returned if classes already exist</exception>
    public async Task<List<ClassResponseDto>> BulkCreateClasses(
        long currentUserId,
        long organizationId,
        long? projectId,
        List<CreateClassRequestDto> classes)
    {
        foreach (var dto in classes)
            ValidationHelper.ValidateModel(dto);

        // Bulk insert into classes; if there is a name collision, update the description and uuid if present
        var sql = projectId.HasValue
            ? @"
            INSERT INTO deeplynx.classes (
                organization_id, project_id, name, description, 
                properties, uuid, last_updated_at, is_archived, last_updated_by)
            VALUES {0}
            ON CONFLICT (organization_id, project_id, name) WHERE project_id IS NOT NULL 
            DO UPDATE SET
                description = COALESCE(EXCLUDED.description, classes.description),
                properties = COALESCE(EXCLUDED.properties, classes.properties),
                uuid = COALESCE(EXCLUDED.uuid, classes.uuid),
                last_updated_at = @now,
                last_updated_by = @lastUpdatedBy
           RETURNING id, project_id, organization_id, name, description, properties,
                uuid, last_updated_at, last_updated_by, is_archived;"
            : @"
            INSERT INTO deeplynx.classes (
                organization_id, project_id, name, description,
                properties, uuid, last_updated_at, is_archived, last_updated_by)
            VALUES {0}
            ON CONFLICT (organization_id, name) WHERE project_id IS NULL 
            DO UPDATE SET
                description = COALESCE(EXCLUDED.description, classes.description),
                properties = COALESCE(EXCLUDED.properties, classes.properties),
                uuid = COALESCE(EXCLUDED.uuid, classes.uuid),
                last_updated_at = @now,
                last_updated_by = @lastUpdatedBy
           RETURNING id, project_id, organization_id, name, description, properties,
                uuid, last_updated_at, last_updated_by, is_archived;";

        // establish "constant" parameters
        var parameters = new List<NpgsqlParameter>
        {
            new("@organizationId", organizationId),
            new("@projectId", projectId.HasValue ? projectId.Value : DBNull.Value),
            new("@now", DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)),
            new("@lastUpdatedBy", currentUserId)
        };

        // establish "dynamic" parameters (new for each dto in the list)
        parameters.AddRange(classes.SelectMany((dto, i) => new[]
        {
            new NpgsqlParameter($"@p{i}_name", dto.Name),
            new NpgsqlParameter($"@p{i}_desc", (object?)dto.Description ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_props", (object?)dto.Properties ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_uuid", (object?)dto.Uuid ?? DBNull.Value)
        }));

        // stringify the params and comma separate them
        var valueTuples = string.Join(", ", classes.Select((dto, i) =>
            $"(@organizationId, @projectId, @p{i}_name, @p{i}_desc, @p{i}_props, @p{i}_uuid, @now, false, @lastUpdatedBy)"));

        // put everything together and execute the query
        sql = string.Format(sql, valueTuples);

        // returns the resulting upserted classes
        var result = await _context.Database
            .SqlQueryRaw<ClassResponseDto>(sql, parameters.ToArray())
            .ToListAsync();

        if (projectId.HasValue)
        {
            await ProjectBusiness.InvalidateProjectStatsCache(projectId.Value, _logger);
        }

        var createEvent = new CreateEventRequestDto
        {
            Operation = "create",
            EntityType = "class",
            DataSourceId = null
        };
        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, createEvent, result.Count);

        // external event system embedding messages: one per class, model configs resolved once for the batch
        await PublishClassEventMessages("create", currentUserId, organizationId, projectId, result);

        return result;
    }

    /// <summary>
    ///     Updates an existing class by its ID.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">The ID of the project to which the class belongs.</param>
    /// <param name="classId">The ID of the class to update.</param>
    /// <param name="dto">The class request data transfer object containing updated class details.</param>
    /// <returns>The updated class response DTO with its details</returns>
    /// <exception cref="KeyNotFoundException">Returned if class not found or if ids missing</exception>
    public async Task<ClassResponseDto> UpdateClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        long classId,
        UpdateClassRequestDto dto)
    {
        ValidationHelper.ValidateModel(dto);

        var query = _context.Classes
            .Where(c => c.Id == classId && c.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();
        if (returnedClass is null || returnedClass.IsArchived)
            throw new KeyNotFoundException($"Class with id {classId} not found");

        returnedClass.Name = dto.Name ?? returnedClass.Name;
        returnedClass.Description = dto.Description ?? returnedClass.Description;
        returnedClass.Properties = dto.Properties != null ? dto.Properties.ToString() : returnedClass.Properties;
        returnedClass.Uuid = dto.Uuid ?? returnedClass.Uuid;
        returnedClass.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        returnedClass.LastUpdatedBy = currentUserId;

        _context.Classes.Update(returnedClass);
        await _context.SaveChangesAsync();

        // log event with class update details
        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "update",
                EntityType = "class",
                EntityId = returnedClass.Id,
                EntityName = returnedClass.Name,
                DataSourceId = null,
                Properties = JsonSerializer.Serialize(new { returnedClass.Name })
            });

        await PublishClassEventMessage("update", currentUserId, returnedClass);

        return new ClassResponseDto
        {
            Id = returnedClass.Id,
            Name = returnedClass.Name,
            Description = returnedClass.Description,
            Properties = returnedClass.Properties,
            Uuid = returnedClass.Uuid,
            OrganizationId = returnedClass.OrganizationId,
            ProjectId = returnedClass.ProjectId,
            LastUpdatedAt = returnedClass.LastUpdatedAt,
            LastUpdatedBy = returnedClass.LastUpdatedBy,
            IsArchived = returnedClass.IsArchived
        };
    }

    /// <summary>
    ///     Delete a class by id.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">ID of the project to which the class belongs.</param>
    /// <param name="classId">ID of the class to delete.</param>
    /// <returns>Boolean true on successful deletion.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if class is not found.</exception>
    public async Task<bool> DeleteClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        long classId)
    {
        var query = _context.Classes
            .Where(c => c.Id == classId && c.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();

        if (returnedClass is null)
            throw new KeyNotFoundException($"Class with id {classId} not found");

        // grab this to log the deletion event after successful delete
        var deletedName = returnedClass.Name;

        _context.Classes.Remove(returnedClass);
        await _context.SaveChangesAsync();

        if (projectId.HasValue)
        {
            await ProjectBusiness.InvalidateProjectStatsCache(projectId.Value, _logger);
        }

        // log event with class delete details
        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "delete",
                EntityType = "class",
                EntityId = classId,
                EntityName = deletedName,
                DataSourceId = null,
                Properties = JsonSerializer.Serialize(new { deletedName })
            }
        );

        // delete embedding for this class
        await PublishClassDeleteEventMessage(currentUserId, returnedClass);

        return true;
    }

    /// <summary>
    ///     Archive (soft delete) a class by id. This also archives downstream dependents.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">ID of the project to which the class belongs.</param>
    /// <param name="classId">ID of the class to archive.</param>
    /// <returns>Boolean true on successful archival.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if class is not found.</exception>
    /// <exception cref="DependencyDeletionException">Thrown if archival fails.</exception>
    public async Task<bool> ArchiveClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        long classId)
    {
        var query = _context.Classes
            .Where(c => c.Id == classId && c.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();

        if (returnedClass is null || returnedClass.IsArchived)
            throw new KeyNotFoundException($"Class with id {classId} not found or is already archived");

        // set lastUpdatedAt timestamp
        var lastUpdatedAt = DateTime.UtcNow;

        // run archive procedure in a transaction to roll back any errors
        using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            try
            {
                // run the archive class procedure, which archives this class
                // and all child objects with class_id as a foreign key
                var archived = await _context.Database.ExecuteSqlRawAsync(
                    "CALL deeplynx.archive_class({0}::INTEGER, {1}::TIMESTAMP WITHOUT TIME ZONE,  {2}::INTEGER)",
                    classId, lastUpdatedAt, currentUserId
                );

                if (archived == 0) // if 0 records were updated, assume a failure
                    throw new DependencyDeletionException(
                        $"unable to archive class {classId} or its downstream dependents.");

                await transaction.CommitAsync();
            }
            catch (Exception exc)
            {
                await transaction.RollbackAsync();
                throw new DependencyDeletionException(
                    $"unable to archive class {classId} or its downstream dependents: {exc}");
            }
        }

        if (projectId.HasValue)
        {
            await ProjectBusiness.InvalidateProjectStatsCache(projectId.Value, _logger);
        }

        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "archive",
                EntityType = "class",
                EntityId = returnedClass.Id,
                EntityName = returnedClass.Name,
                DataSourceId = null,
                Properties = JsonSerializer.Serialize(new { returnedClass.Name })
            });

        // Delete class embeddings on archive
        await PublishClassDeleteEventMessage(currentUserId, returnedClass);

        return true;
    }


    /// <summary>
    ///     Unarchive a class by id. This also unarchives downstream dependents.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">ID of the project to which the class belongs.</param>
    /// <param name="classId">ID of the class to unarchive.</param>
    /// <returns>Boolean true on successful unarchive.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if class is not found.</exception>
    /// <exception cref="DependencyDeletionException">Thrown if unarchive action fails.</exception>
    public async Task<bool> UnarchiveClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        long classId)
    {
        var query = _context.Classes
            .Where(c => c.Id == classId && c.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();

        if (returnedClass is null || !returnedClass.IsArchived)
            throw new KeyNotFoundException($"Class with id {classId} not found or is not archived");

        // set lastUpdatedAt timestamp
        var lastUpdatedAt = DateTime.UtcNow;

        // run archive procedure in a transaction to roll back any errors
        using (var transaction = await _context.Database.BeginTransactionAsync())
        {
            try
            {
                // run the archive class procedure, which archives this class
                // and all child objects with class_id as a foreign key
                var archived = await _context.Database.ExecuteSqlRawAsync(
                    "CALL deeplynx.unarchive_class({0}::INTEGER, {1}::TIMESTAMP WITHOUT TIME ZONE,  {2}::INTEGER)",
                    classId, lastUpdatedAt, currentUserId
                );

                if (archived == 0) // if 0 records were updated, assume a failure
                    throw new DependencyDeletionException(
                        $"unable to unarchive class {classId} or its downstream dependents.");

                await transaction.CommitAsync();
            }
            catch (Exception exc)
            {
                await transaction.RollbackAsync();
                throw new DependencyDeletionException(
                    $"unable to unarchive class {classId} or its downstream dependents: {exc}");
            }
        }

        if (projectId.HasValue)
        {
            await ProjectBusiness.InvalidateProjectStatsCache(projectId.Value, _logger);
        }

        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "unarchive",
                EntityType = "class",
                EntityId = returnedClass.Id,
                EntityName = returnedClass.Name,
                DataSourceId = null,
                Properties = JsonSerializer.Serialize(new { returnedClass.Name })
            }
        );
        
        // Embed class when unarchived
        await PublishClassEventMessage("create", currentUserId, returnedClass);

        return true;
    }

    /// <summary>
    ///     App-internal function to create a class by the given name if not exists,
    ///     or return a class by the given name if exists.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the class belongs</param>
    /// <param name="projectId">The ID of the project we are searching</param>
    /// <param name="className"> The name of the project class to search for</param>
    /// <returns>Class DTO of the found or created class</returns>
    public async Task<ClassResponseDto> GetOrCreateClass(
        long currentUserId,
        long organizationId,
        long? projectId,
        string className)
    {
        var query = _context.Classes
            .Where(c => c.Name == className && c.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(c => c.ProjectId == projectId);

        var returnedClass = await query.FirstOrDefaultAsync();

        if (returnedClass is null || returnedClass.IsArchived)
            return await CreateClass(currentUserId, organizationId, projectId,
                new CreateClassRequestDto { Name = className });

        return new ClassResponseDto
        {
            Id = returnedClass.Id,
            Name = returnedClass.Name
        };
    }

    /// <summary>
    ///     Returns a list of textual descriptors for the Class table to be used by Lattice.
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the classes belong</param>
    /// <param name="projectId">The ID of the project to which the classes belong</param>
    /// <returns>List of class textual descriptor columns</returns>
    public async Task<List<LatticeClassDto>> GetLatticeClasses(long organizationId, long projectId)
    {
        var classes = await _context.Database
            .SqlQuery<LatticeClassDto>(
                $"SELECT * FROM deeplynx.get_lattice_classes({organizationId}, {projectId})"
            ).ToListAsync();

        return classes;
    }

    #region Deprecated

    /// <summary>
    ///     [DEPRECATED - V1 ONLY] Retrieves all classes without pagination.
    ///     Superseded by <see cref="GetAllClassesPaginated"/>. Do not call this from new controller versions;
    ///     it exists solely to back the deprecated v1 class controllers and should be deleted once
    ///     those v1 endpoints are sunset.
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the classes belong</param>
    /// <param name="currentUserId">The ID of the user</param>
    /// <param name="projectIds">(optional) The ID(s) of the project(s) to filter classes by</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived classes from the result</param>
    /// <param name="isSysAdmin">Flag indicating whether you are a system admin</param>
    /// <param name="isOrgAdmin">Flag indicating whether you are an organization admin</param>
    /// <returns>A list of classes</returns>
    [Obsolete("V1-only. Used by deprecated v1 class endpoints. Superseded by GetAllClassesPaginated. " +
              "Remove once v1 class endpoints are sunset.", error: false)]
    public async Task<List<ClassResponseDto>> GetAllClasses(
        long currentUserId,
        long organizationId,
        long[]? projectIds,
        bool hideArchived = true,
        bool isSysAdmin = false,
        bool isOrgAdmin = false)
    {
        var userProjectAdminStatus = new Dictionary<long, bool>();

        if (projectIds?.Length > 0)
        {
            var adminProjectIds = await _context.ProjectMembers
                .Where(pm =>
                    pm.IsProjectAdmin &&
                    projectIds.Contains(pm.ProjectId) &&
                    (
                    (
                        (pm.UserId != null && pm.UserId == currentUserId) ||
                        pm.Group!.Users.Any(u => u.Id == currentUserId)
                    )
                    ))
                    .Select(pm => pm.ProjectId)
                    .Distinct()
                    .ToHashSetAsync();

            foreach (var projectId in projectIds)
            {
                userProjectAdminStatus[projectId] = adminProjectIds.Contains(projectId);
            }
        }

        var authorizedProjectIds = new List<long>();
        foreach (var projectId in projectIds ?? [])
        {
            if (isSysAdmin || isOrgAdmin || userProjectAdminStatus.GetValueOrDefault(projectId, false))
            {
                authorizedProjectIds.Add(projectId);
                continue;
            }

            var hasPermission = await _projectRolePermissionService.PermissionInProject(
                currentUserId, projectId, "read", "class");

            if (hasPermission)
                authorizedProjectIds.Add(projectId);
        }

        if (projectIds != null && authorizedProjectIds.Count == 0)
        {
            return [];
        }

        var query = _context.Classes
            .Where(c => c.OrganizationId == organizationId)
            .AsQueryable();

        if (projectIds != null && projectIds.Length > 0)
        {
            query = query.Where(c =>
                (c.ProjectId.HasValue && authorizedProjectIds.Contains(c.ProjectId.Value)) ||
                !c.ProjectId.HasValue);
        }
        else
        {
            query = query.Where(c => c.ProjectId == null);
        }

        if (hideArchived)
            query = query.Where(c => !c.IsArchived);

        return await query
            .Select(c => new ClassResponseDto
            {
                Id = c.Id,
                Name = c.Name,
                Description = c.Description,
                Properties = c.Properties,
                Uuid = c.Uuid,
                ProjectId = c.ProjectId,
                OrganizationId = c.OrganizationId,
                LastUpdatedAt = c.LastUpdatedAt,
                LastUpdatedBy = c.LastUpdatedBy,
                IsArchived = c.IsArchived
            })
            .ToListAsync();
    }

    #endregion

    private static ClassResponseDto ClassToResponse(Class c)
    {
        return new ClassResponseDto
        {
            Id = c.Id,
            Name = c.Name,
            Description = c.Description,
            Uuid = c.Uuid,
            Properties = c.Properties,
            ProjectId = c.ProjectId,
            OrganizationId = c.OrganizationId,
            LastUpdatedAt = c.LastUpdatedAt,
            LastUpdatedBy = c.LastUpdatedBy,
            IsArchived = c.IsArchived
        };
    }

    /// <summary>
    ///     Publishes one <see cref="EmbedClassMessage"/> 
    /// </summary>
    private Task PublishClassEventMessage(string operation, long currentUserId, Class c)
    {
        return PublishClassEventMessages(operation, currentUserId, c.OrganizationId, c.ProjectId,
            [ClassToResponse(c)]);
    }

    /// <summary>
    ///     Publishes one <see cref="EmbedClassMessage"/> per class. The default VLM and embedding model configs are
    ///     resolved once for the whole batch
    /// </summary>
    /// <param name="operation">"create" or "update".</param>
    /// <param name="currentUserId">ID of the User executing the operation. Used to resolve model tokens.</param>
    /// <param name="organizationId">The organization the classes belong to.</param>
    /// <param name="projectId">The project the classes belong to.</param>
    /// <param name="classes">The persisted classes.</param>
    private async Task PublishClassEventMessages(string operation, long currentUserId, long organizationId,
        long? projectId, IReadOnlyCollection<ClassResponseDto> classes)
    {
        if (classes.Count == 0) return;

        AiModelConfigResponseDto.WithToken vlmConfig;
        AiModelConfigResponseDto.WithToken embeddingConfig;
        try
        {
            vlmConfig = await _aiModelConfigBusiness.GetDefaultAiModelConfigWithToken(
                currentUserId, organizationId, projectId, "vlm");
            embeddingConfig = await _aiModelConfigBusiness.GetDefaultAiModelConfigWithToken(
                currentUserId, organizationId, projectId, "embedding");

            if ((vlmConfig.RequiresToken && string.IsNullOrWhiteSpace(vlmConfig.Token)) ||
                (embeddingConfig.RequiresToken && string.IsNullOrWhiteSpace(embeddingConfig.Token)))
            {
                _logger?.LogWarning(
                    "Skipping class {Operation} embedding events for {Count} class(es): a default model config requires a token that was not found for user {UserId}",
                    operation, classes.Count, currentUserId);
                return;
            }
        }
        catch (KeyNotFoundException ex)
        {
            _logger?.LogWarning(ex,
                "Skipping class {Operation} embedding events for {Count} class(es): no default VLM/embedding model config found",
                operation, classes.Count);
            return;
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex,
                "Failed to resolve model configs for class {Operation} embedding events for {Count} class(es)",
                operation, classes.Count);
            return;
        }

        foreach (var c in classes)
        {
            try
            {
                await _messageBus.PublishAsync(new EmbedClassMessage
                {
                    Operation = operation,
                    ClassId = c.Id,
                    OrganizationId = c.OrganizationId,
                    ProjectId = c.ProjectId,
                    UserId = currentUserId,
                    Name = c.Name,
                    Description = c.Description,
                    Properties = c.Properties,
                    Uuid = c.Uuid,
                    VlmServerUrl = vlmConfig.ServerUrl,
                    VlmName = vlmConfig.ModelName,
                    VlmToken = vlmConfig.Token,
                    EmbeddingServerUrl = embeddingConfig.ServerUrl,
                    EmbeddingModelName = embeddingConfig.ModelName,
                    EmbeddingModelToken = embeddingConfig.Token
                });
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to publish class {Operation} embedding event for class {ClassId}",
                    operation, c.Id);
            }
        }
    }

    private async Task PublishClassDeleteEventMessage(long currentUserId, Class c)
    {
        try
        {
            await _messageBus.PublishAsync(new DeleteClassEmbeddingMessage
            {
                ClassId = c.Id,
                OrganizationId = c.OrganizationId,
                ProjectId = c.ProjectId,
                UserId = currentUserId
            });
        } catch (Exception ex)
        {
            _logger?.LogError(ex, "Failed to publish delete class embedding event for class {ClassId}", c.Id);
        }
    }
}