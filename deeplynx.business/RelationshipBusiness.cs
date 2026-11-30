using System.Text.Json;
using deeplynx.datalayer.Models;
using deeplynx.helpers;
using deeplynx.interfaces;
using deeplynx.interfaces.messaging;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.Logging;

namespace deeplynx.business;

public class RelationshipBusiness : IRelationshipBusiness
{
    private readonly DeeplynxContext _context;
    private readonly IEdgeBusiness _edgeBusiness;
    private readonly IEventBusiness _eventBusiness;
    private readonly ILogger<RelationshipBusiness> _logger;
    private readonly IMessagePublisher _messageBus;

    /// <summary>
    ///     Initializes a new instance of the <see cref="RelationshipBusiness" /> class.
    /// </summary>
    /// <param name="context">The database context used for the relationship operations.</param>
    /// <param name="edgeBusiness">Passed in context of edge objects.</param>
    /// <param name="eventBusiness">Used to access event operations</param>
    /// <param name="logger">Used for logging exceptions</param>
    /// <param name="messageBus">used to publish events</param>
    public RelationshipBusiness(DeeplynxContext context, IEdgeBusiness edgeBusiness,
        IEventBusiness eventBusiness, ILogger<RelationshipBusiness> logger, IMessagePublisher messageBus)
    {
        _edgeBusiness = edgeBusiness;
        _context = context;
        _eventBusiness = eventBusiness;
        _logger = logger;
        _messageBus = messageBus;
    }

    /// <summary>
    ///     Retrieves all relationships, paginated
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">(optional) The ID(s) of the project(s) to filter relationships by</param>
    /// <param name="paginatedRequestDto">Pagination parameters</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived relationships from the result</param>
    /// <returns>A paginated list of relationships</returns>
    public async Task<PaginatedResponse<RelationshipResponseDto>> GetAllRelationshipsPaginated(long organizationId,
        long[]? projectIds, PaginatedRequestDto paginatedRequestDto, bool hideArchived = true)
    {
        var query = _context.Relationships
            .Where(r => r.OrganizationId == organizationId)
            .AsQueryable();

        if (projectIds is { Length: > 0 })
            query = query.Where(r => r.ProjectId.HasValue && projectIds.Contains(r.ProjectId.Value));

        if (hideArchived) query = query.Where(r => !r.IsArchived);

        var orderedQuery = query.OrderBy(r => r.Id);

        return await orderedQuery.Select(r => RelationshipToResponse(r)).ToPaginatedAsync(paginatedRequestDto);
    }

    /// <summary>
    ///     Retrieves a specific relationship by ID
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID by which to retrieve the class</param>
    /// <param name="relationshipId">The ID of the relationship to retrieve</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived classes from the result</param>
    /// <returns>The given relationship to return</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship not found or is archived</exception>
    public async Task<RelationshipResponseDto> GetRelationship(long organizationId, long? projectId,
        long relationshipId,
        bool hideArchived)
    {
        var query = _context.Relationships
            .Where(r => r.Id == relationshipId && r.OrganizationId == organizationId)
            .AsQueryable();

        if (projectId is not null)
            query = query.Where(r => r.ProjectId == projectId);

        var relationship = await query
            .Include(r => r.Origin)
            .Include(r => r.Destination)
            .FirstOrDefaultAsync();

        if (relationship == null) throw new KeyNotFoundException($"Relationship with ID {relationshipId} not found.");

        if (hideArchived && relationship.IsArchived)
            throw new KeyNotFoundException($"Relationship with id {relationshipId} is archived");

        return new RelationshipResponseDto
        {
            Id = relationship.Id,
            Name = relationship.Name,
            Description = relationship.Description,
            Properties = relationship.Properties,
            Uuid = relationship.Uuid,
            ProjectId = relationship.ProjectId,
            OrganizationId = relationship.OrganizationId,
            LastUpdatedBy = relationship.LastUpdatedBy,
            LastUpdatedAt = relationship.LastUpdatedAt,
            IsArchived = relationship.IsArchived,
            OriginId = relationship.OriginId,
            DestinationId = relationship.DestinationId
        };
    }

    /// <summary>
    ///     Creates a new relationship based on the data transfer object supplied.
    ///     Does not allow relationship between different projects.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs</param>
    /// <param name="dto">A data transfer object with details on the new relationship to be created.</param>
    /// <returns>The new relationship which was just created.</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship or origin/destination classes not found</exception>
    public async Task<RelationshipResponseDto> CreateRelationship(long currentUserId, long organizationId,
        long? projectId,
        CreateRelationshipRequestDto dto)
    {
        ValidationHelper.ValidateModel(dto);

        if (dto.OriginId != null)
        {
            var originQuery = _context.Classes
                .Where(c =>
                    c.Id == dto.OriginId &&
                    c.OrganizationId == organizationId &&
                    c.ProjectId == projectId &&
                    !c.IsArchived)
                .AsQueryable();

            var originClass = await originQuery.FirstOrDefaultAsync();

            if (originClass == null)
                throw new KeyNotFoundException(
                    $"Origin class with ID {dto.OriginId} not found.");
        }

        if (dto.DestinationId != null)
        {
            var destinationQuery = _context.Classes
                .Where(c =>
                    c.Id == dto.DestinationId &&
                    c.OrganizationId == organizationId &&
                    c.ProjectId == projectId &&
                    !c.IsArchived)
                .AsQueryable();

            var destinationClass = await destinationQuery.FirstOrDefaultAsync();

            if (destinationClass == null)
                throw new KeyNotFoundException(
                    $"Destination class with ID {dto.DestinationId} not found.");
        }

        var relationship = new Relationship
        {
            Name = dto.Name,
            Description = dto.Description,
            Properties = dto.Properties?.ToString(),
            Uuid = string.IsNullOrWhiteSpace(dto.Uuid)
                ? Guid.NewGuid().ToString()
                : dto.Uuid.Trim(),
            OriginId = dto.OriginId,
            DestinationId = dto.DestinationId,
            OrganizationId = organizationId,
            ProjectId = projectId,
            LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified),
            LastUpdatedBy = currentUserId
        };

        _context.Relationships.Add(relationship);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" } pgEx)
        {
            if (pgEx.ConstraintName == "unique_project_relationship_origin_name_destination")
            {
                throw new InvalidOperationException(
                    $"A relationship named '{dto.Name}' already exists between these origin and destination classes in this project.");
            }

            if (pgEx.ConstraintName == "unique_project_relationship_name_no_origin_destination")
            {
                throw new InvalidOperationException(
                    $"A relationship named '{dto.Name}' with no origin/destination already exists in this project.");
            }

            throw; // some other unique violation — don't mask it as this specific error
        }

        if (dto.OriginId != null)
            await _context.Entry(relationship)
                .Reference(r => r.Origin)
                .LoadAsync();

        if (dto.DestinationId != null)
            await _context.Entry(relationship)
                .Reference(r => r.Destination)
                .LoadAsync();

        // log relationship create event
        await _eventBusiness.CreateEvent(
            currentUserId,
            organizationId,
            projectId,
            new CreateEventRequestDto
            {
                Operation = "create",
                EntityType = "relationship",
                EntityId = relationship.Id,
                EntityName = relationship.Name,
                Properties = JsonSerializer.Serialize(new { relationship.Name })
            });

        await PublishRelationshipMessage("create", currentUserId, relationship);

        return new RelationshipResponseDto
        {
            Id = relationship.Id,
            Name = relationship.Name,
            Description = relationship.Description,
            Properties = relationship.Properties,
            Uuid = relationship.Uuid,
            OrganizationId = relationship.OrganizationId,
            ProjectId = relationship.ProjectId,
            LastUpdatedBy = relationship.LastUpdatedBy,
            LastUpdatedAt = relationship.LastUpdatedAt,
            IsArchived = relationship.IsArchived,
            OriginId = relationship.OriginId,
            DestinationId = relationship.DestinationId
        };
    }

    /// <summary>
    ///     Creates a new relationship based on the data transfer object supplied.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs</param>
    /// <param name="relationships">
    ///     A list of relationship data transfer objects with details on the new relationship to be
    ///     created.
    /// </param>
    /// <returns>The new relationship which was just created.</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship or origin/destination classes not found</exception>
    public async Task<List<RelationshipResponseDto>> BulkCreateRelationships(
        long currentUserId,
        long organizationId,
        long? projectId,
        List<CreateRelationshipRequestDto> relationships)
    {

        ArgumentNullException.ThrowIfNull(relationships);


        var classIds = relationships
            .SelectMany(r => new long?[] { r.OriginId, r.DestinationId })
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var validClassIds = await _context.Classes
            .Where(c =>
                classIds.Contains(c.Id) &&
                c.OrganizationId == organizationId &&
                c.ProjectId == projectId &&
                !c.IsArchived)
            .Select(c => c.Id)
            .ToListAsync();

        var validClassIdSet = validClassIds.ToHashSet();

        foreach (var dto in relationships)
        {
            if (dto.OriginId.HasValue && !validClassIdSet.Contains(dto.OriginId.Value))
                throw new KeyNotFoundException($"Origin class with ID {dto.OriginId} not found.");

            if (dto.DestinationId.HasValue && !validClassIdSet.Contains(dto.DestinationId.Value))
                throw new KeyNotFoundException($"Destination class with ID {dto.DestinationId} not found.");

        }

        var withOriginDestination = relationships.Where(r => r.OriginId.HasValue && r.DestinationId.HasValue).ToList();
        var woOriginDestination = relationships.Where(r => !r.OriginId.HasValue && !r.DestinationId.HasValue).ToList();

        var results = new List<RelationshipResponseDto>();

        if (withOriginDestination.Count > 0)
        {
            results.AddRange(await ExecuteUpsertBatch(
                withOriginDestination, organizationId, currentUserId,
                conflictColumns: "organization_id, project_id, origin_id, name, destination_id",
                conflictFilter: "project_id IS NOT NULL AND origin_id IS NOT NULL AND destination_id IS NOT NULL", projectId));
        }

        if (woOriginDestination.Count > 0)
        {
            results.AddRange(await ExecuteUpsertBatch(
                woOriginDestination, organizationId, currentUserId,
                conflictColumns: "organization_id, project_id, name",
                conflictFilter: "project_id IS NOT NULL AND origin_id IS NULL AND destination_id IS NULL", projectId));
        }

        var createEvent = new CreateEventRequestDto
        {
            Operation = "create",
            EntityType = "relationship"
        };
        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, createEvent, results.Count);

        // external event system messages: one per relationship
        await PublishRelationshipMessages("create", currentUserId, results);

        return results;
    }

    private async Task<List<RelationshipResponseDto>> ExecuteUpsertBatch(List<CreateRelationshipRequestDto> batch, long organizationId, long currentUserId,
        string conflictColumns, string conflictFilter, long? projectId)
    {
        var sql = $@"
        INSERT INTO deeplynx.relationships (organization_id, project_id, name, description, properties,
                                uuid, origin_id, destination_id, last_updated_at, is_archived, last_updated_by)
        VALUES {{0}}
        ON CONFLICT ({conflictColumns}) WHERE {conflictFilter}
        DO UPDATE SET
            description = COALESCE(EXCLUDED.description, relationships.description),
            properties = COALESCE(EXCLUDED.properties, relationships.properties),
            uuid = COALESCE(EXCLUDED.uuid, relationships.uuid),
            last_updated_at = @now,
            last_updated_by = @lastUpdatedBy
        RETURNING *;";

        var parameters = new List<NpgsqlParameter>
        {
            new("@organizationId", organizationId),
            new("@projectId", projectId.HasValue ? projectId : DBNull.Value),
            new("@now", DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified)),
            new("@lastUpdatedBy", currentUserId)
        };

        parameters.AddRange(batch.SelectMany((dto, i) => new[]
        {
            new NpgsqlParameter($"@p{i}_name", dto.Name),
            new NpgsqlParameter($"@p{i}_desc", (object?)dto.Description ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_props", (object?)dto.Properties ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_uuid", (object?)dto.Uuid ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_origin_id", (object?)dto.OriginId ?? DBNull.Value),
            new NpgsqlParameter($"@p{i}_destination_id", (object?)dto.DestinationId ?? DBNull.Value)
        }));

        var valueTuples = string.Join(", ", batch.Select((dto, i) =>
            $"(@organizationId, @projectId, @p{i}_name, @p{i}_desc, @p{i}_props, @p{i}_uuid, @p{i}_origin_id, @p{i}_destination_id, @now, false, @lastUpdatedBy)"));

        sql = string.Format(sql, valueTuples);

        return await _context.Database
            .SqlQueryRaw<RelationshipResponseDto>(sql, parameters.ToArray())
            .ToListAsync();

    }

    /// <summary>
    ///     Updates an existing relationship by its ID.
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs.</param>
    /// <param name="relationshipId">The ID of the relationship to update.</param>
    /// <param name="dto">The relationship request data transfer object containing updated relationship details.</param>
    /// <returns>The updated relationship response DTO with its details</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship or origin/destination classes not found</exception>
    public async Task<RelationshipResponseDto> UpdateRelationship(long currentUserId, long organizationId,
        long? projectId,
        long relationshipId, UpdateRelationshipRequestDto dto)
    {
        var query = _context.Relationships
            .Where(r => r.Id == relationshipId && r.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(r => r.ProjectId == projectId);

        var relationship = await query.FirstOrDefaultAsync();
        if (relationship is null || relationship.IsArchived)
            throw new KeyNotFoundException($"Relationship with ID {relationshipId} not found.");

        var originId = dto.OriginId;
        var destinationId = dto.DestinationId;

        if (originId.HasValue)
        {
            var originClass = await _context.Classes
                .FirstOrDefaultAsync(c =>
                    c.Id == originId &&
                    c.OrganizationId == organizationId &&
                    c.ProjectId == relationship.ProjectId &&
                    !c.IsArchived);

            if (originClass == null)
                throw new KeyNotFoundException($"Origin class with ID {originId} not found.");
        }

        if (destinationId.HasValue)
        {
            var destinationClass = await _context.Classes
                .FirstOrDefaultAsync(c =>
                    c.Id == destinationId &&
                    c.OrganizationId == organizationId &&
                    c.ProjectId == relationship.ProjectId &&
                    !c.IsArchived);

            if (destinationClass == null)
                throw new KeyNotFoundException($"Destination class with ID {destinationId} not found.");
        }

        relationship.Name = dto.Name ?? relationship.Name;
        relationship.Description = dto.Description ?? relationship.Description;
        relationship.Properties = dto.Properties != null ? dto.Properties.ToString() : relationship.Properties;
        relationship.Uuid = dto.Uuid ?? relationship.Uuid;
        relationship.OriginId = dto.OriginId;
        relationship.DestinationId = dto.DestinationId;
        relationship.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        relationship.LastUpdatedBy = currentUserId;
        _context.Relationships.Update(relationship);
        await _context.SaveChangesAsync();

        // log relationship update event
        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, new CreateEventRequestDto
        {
            Operation = "update",
            EntityType = "relationship",
            EntityId = relationship.Id,
            EntityName = relationship.Name,
            Properties = JsonSerializer.Serialize(new { relationship.Name })
        });

        await PublishRelationshipMessage("update", currentUserId, relationship);

        return new RelationshipResponseDto
        {
            Id = relationship.Id,
            Name = relationship.Name,
            Description = relationship.Description,
            Properties = relationship.Properties,
            Uuid = relationship.Uuid,
            OrganizationId = organizationId,
            ProjectId = relationship.ProjectId,
            LastUpdatedBy = relationship.LastUpdatedBy,
            LastUpdatedAt = relationship.LastUpdatedAt,
            IsArchived = relationship.IsArchived,
            OriginId = relationship.OriginId,
            DestinationId = relationship.DestinationId
        };
    }

    /// <summary>
    ///     Archive a specific relationship by ID
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs.</param>
    /// <param name="relationshipId">The ID of the relationship to archive</param>
    /// <returns>Boolean true on successful archive</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship not found</exception>
    public async Task<bool> ArchiveRelationship(long currentUserId, long organizationId, long? projectId,
        long relationshipId)
    {
        var relationship = await _context.Relationships.FindAsync(relationshipId);

        if (relationship == null || relationship.ProjectId != projectId || relationship.IsArchived)
            throw new KeyNotFoundException($"Relationship with id {relationshipId} not found");

        // Run the relationship archive and its edges' archive together so a failure partway 
        // through does not leave the relationship archived while its edges remain active.
        await using var transaction = await _context.Database.BeginTransactionAsync();

        try
        {
            relationship.IsArchived = true;
            relationship.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
            relationship.LastUpdatedBy = currentUserId;
            await _context.SaveChangesAsync();

            // Archive any still-active edges that use this relationship
            var relatedEdges = await _context.Edges
                .Where(e => e.RelationshipId == relationshipId && !e.IsArchived)
                .Select(e => new { e.Id, e.ProjectId, e.OriginId, e.DestinationId })
                .ToListAsync();

            foreach (var edge in relatedEdges)
                await _edgeBusiness.ArchiveEdge(currentUserId, organizationId, edge.ProjectId, edge.Id, edge.OriginId, edge.DestinationId);

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }

        // Log relationship archive event
        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, new CreateEventRequestDto
        {
            Operation = "archive",
            EntityType = "relationship",
            EntityId = relationship.Id,
            EntityName = relationship.Name,
            DataSourceId = null,
            Properties = JsonSerializer.Serialize(new { relationship.Name })
        });

        // Emit message event so the archived relationship is removed downstream
        await PublishRelationshipMessage("delete", currentUserId, relationship);

        return true;
    }

    /// <summary>
    ///     Unarchive a specific relationship by ID
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs.</param>
    /// <param name="relationshipId">The ID of the relationship to unarchive</param>
    /// <returns>Boolean true on successful unarchive action</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship not found</exception>
    public async Task<bool> UnarchiveRelationship(long currentUserId, long organizationId, long? projectId,
        long relationshipId)
    {
        var relationship = await _context.Relationships.FindAsync(relationshipId);

        if (relationship == null || relationship.ProjectId != projectId || !relationship.IsArchived)
            throw new KeyNotFoundException($"Relationship with id {relationshipId} not found or is not archived.");

        relationship.IsArchived = false;
        relationship.LastUpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
        relationship.LastUpdatedBy = currentUserId;
        await _context.SaveChangesAsync();

        // Log relationship unarchive event
        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, new CreateEventRequestDto
        {
            Operation = "unarchive",
            EntityType = "relationship",
            EntityId = relationship.Id,
            EntityName = relationship.Name,
            DataSourceId = null,
            Properties = JsonSerializer.Serialize(new {relationship.Name}),
        });

        // Emit message event so the unarchived relationship is stored downstream again
        await PublishRelationshipMessage("create", currentUserId, relationship);

        return true;
    }

    /// <summary>
    ///     Validates that all provided relationship names exist in the database for the specified project.
    ///     Used by MetadataBusiness to enforce ontologyMutable settings.
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The project ID to search within</param>
    /// <param name="relationshipNames">List of relationship names to validate</param>
    /// <returns>List of relationships that were found</returns>
    /// <exception cref="KeyNotFoundException">Thrown if one or more relationship names not found</exception>
    /// <exception cref="ArgumentException">Thrown if relationshipNames list is null or empty</exception>
    public async Task<List<RelationshipResponseDto>> GetRelationshipsByName(long organizationId, long? projectId,
        List<string> relationshipNames)
    {
        if (relationshipNames == null || !relationshipNames.Any())
            throw new ArgumentException("Relationship names list cannot be null or empty", nameof(relationshipNames));


        var cleanRelationshipNames = relationshipNames
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct()
            .ToList();

        if (!cleanRelationshipNames.Any())
            throw new ArgumentException("No valid relationship names provided", nameof(relationshipNames));

        var existingRelationships = await _context.Relationships
            .Where(r => r.ProjectId == projectId
                        && r.IsArchived == false
                        && cleanRelationshipNames.Contains(r.Name))
            .Include(r => r.Origin)
            .Include(r => r.Destination)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.Description,
                r.Properties,
                r.Uuid,
                r.ProjectId,
                r.LastUpdatedBy,
                r.LastUpdatedAt,
                r.IsArchived,
                r.OriginId,
                r.DestinationId
            })
            .ToListAsync();

        // Check for missing relationships
        var foundRelationshipNames = existingRelationships.Select(r => r.Name).ToHashSet();
        var missingRelationshipNames =
            cleanRelationshipNames.Where(name => !foundRelationshipNames.Contains(name)).ToList();

        if (missingRelationshipNames.Any())
            throw new KeyNotFoundException(
                $"Relationships not found with names: {string.Join(", ", missingRelationshipNames)}");

        // Convert to DTOs (manual mapping to avoid infinite loop with Origin/Destination)
        return existingRelationships.Select(r => new RelationshipResponseDto
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            Properties = r.Properties,
            Uuid = r.Uuid,
            ProjectId = r.ProjectId,
            LastUpdatedBy = r.LastUpdatedBy,
            LastUpdatedAt = r.LastUpdatedAt,
            OriginId = r.OriginId,
            DestinationId = r.DestinationId,
            IsArchived = r.IsArchived
        }).ToList();
    }

    /// <summary>
    ///     Delete a specific relationship by ID
    /// </summary>
    /// <param name="currentUserId">ID of the User executing this method.</param>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectId">The ID of the project to which the relationship belongs.</param>
    /// <param name="relationshipId">The ID of the relationship to delete</param>
    /// <returns>Boolean true on successful deletion</returns>
    /// <exception cref="KeyNotFoundException">Returned if relationship not found</exception>
    public async Task<bool> DeleteRelationship(long currentUserId, long organizationId, long? projectId,
        long relationshipId)
    {
        var query = _context.Relationships
            .Where(r => r.Id == relationshipId && r.OrganizationId == organizationId);

        if (projectId.HasValue)
            query = query.Where(r => r.ProjectId == projectId);

        var relationship = await query.FirstOrDefaultAsync();

        if (relationship is null)
            throw new KeyNotFoundException($"Relationship with id {relationshipId} not found");

        // grab this to log the deletion event after successful delete
        var deletedName = relationship.Name;

        _context.Relationships.Remove(relationship);
        await _context.SaveChangesAsync();

        await _eventBusiness.CreateEvent(currentUserId, organizationId, projectId, new CreateEventRequestDto
        {
            Operation = "delete",
            EntityType = "relationship",
            EntityId = relationship.Id,
            EntityName = relationship.Name,
            Properties = JsonSerializer.Serialize(new { relationship.Name })
        });

        // Emit message event so the relationship is removed downstream
        await PublishRelationshipMessage("delete", currentUserId, relationship);

        return true;
    }

    /// <summary>
    ///     Returns a list of textual descriptors for the Relationship table to be used by Lattice.
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the relationships belong</param>
    /// <param name="projectId">The ID of the project to which the relationships belong</param>
    /// <returns>List of Relationship textual descriptor columns, including class names</returns>
    public async Task<List<LatticeRelationshipDto>> GetLatticeRelationships(long organizationId, long projectId)
    {
        var relationships = await _context.Database
            .SqlQuery<LatticeRelationshipDto>(
                $"SELECT * FROM deeplynx.get_lattice_relationships({organizationId}, {projectId})"
            ).ToListAsync();

        return relationships;
    }

    #region Deprecated

    /// <summary>
    ///     [DEPRECATED - V1 ONLY] Retrieves all relationships without pagination.
    ///     Superseded by <see cref="GetAllRelationshipsPaginated"/>. Do not call this from new controller versions;
    ///     it exists solely to back the deprecated v1 relationship controllers and should be deleted once
    ///     those v1 endpoints are sunset.
    /// </summary>
    /// <param name="organizationId">The ID of the organization to which the project belongs</param>
    /// <param name="projectIds">(optional) The ID(s) of the project(s) to filter classes by</param>
    /// <param name="hideArchived">Flag indicating whether to hide archived relationships from the result</param>
    /// <returns>A list of relationships</returns>
    [Obsolete("V1-only. Used by deprecated v1 relationship endpoints. Superseded by GetAllRelationshipsPaginated. " +
              "Remove once v1 relationship endpoints are sunset.", error: false)]
    public async Task<List<RelationshipResponseDto>> GetAllRelationships(long organizationId, long[]? projectIds,
        bool hideArchived)
    {
        // Start with base query
        var query = _context.Relationships
            .Where(r => r.OrganizationId == organizationId)
            .AsQueryable();

        // Filter by projectIds if provided and not empty
        if (projectIds is { Length: > 0 })
            query = query.Where(r => r.ProjectId.HasValue && projectIds.Contains(r.ProjectId.Value));

        // Optionally hide archived relationships
        if (hideArchived) query = query.Where(r => !r.IsArchived);

        var relationships = await query
            .Include(r => r.Origin)
            .Include(r => r.Destination)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.Description,
                r.Properties,
                r.Uuid,
                r.ProjectId,
                r.OrganizationId,
                r.LastUpdatedBy,
                r.LastUpdatedAt,
                r.IsArchived,
                r.OriginId,
                r.DestinationId
            })
            .ToListAsync();


        // Manual mapping to Relationship objects to match return type without getting infinite loop on Origin or Destination
        return relationships.Select(r => new RelationshipResponseDto
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            Properties = r.Properties,
            Uuid = r.Uuid,
            ProjectId = r.ProjectId,
            OrganizationId = r.OrganizationId,
            OriginId = r.OriginId,
            DestinationId = r.DestinationId,
            LastUpdatedBy = r.LastUpdatedBy,
            LastUpdatedAt = r.LastUpdatedAt,
            IsArchived = r.IsArchived
        }).ToList();
    }

    #endregion

    private static RelationshipResponseDto RelationshipToResponse(Relationship r)
    {
        return new RelationshipResponseDto
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            Properties = r.Properties,
            Uuid = r.Uuid,
            ProjectId = r.ProjectId,
            OrganizationId = r.OrganizationId,
            OriginId = r.OriginId,
            DestinationId = r.DestinationId,
            LastUpdatedBy = r.LastUpdatedBy,
            LastUpdatedAt = r.LastUpdatedAt,
            IsArchived = r.IsArchived
        };
    }

    /// <summary>
    ///     Publishes a <see cref="RelationshipMessage"/> for a created, updated, or deleted relationship.
    /// </summary>
    /// <param name="operation">"create", "update", or "delete".</param>
    /// <param name="currentUserId">ID of the User executing the operation.</param>
    /// <param name="relationship">The relationship the operation was performed on.</param>
    private Task PublishRelationshipMessage(string operation, long currentUserId, Relationship relationship)
    {
        return PublishRelationshipMessages(operation, currentUserId, [RelationshipToResponse(relationship)]);
    }

    /// <summary>
    ///     Publishes one <see cref="RelationshipMessage"/> per relationship. Failures are logged rather than
    ///     propagated so they never fail the relationship operation.
    /// </summary>
    /// <param name="operation">"create", "update", or "delete".</param>
    /// <param name="currentUserId">ID of the User executing the operation.</param>
    /// <param name="relationships">The relationships the operation was performed on.</param>
    private async Task PublishRelationshipMessages(string operation, long currentUserId,
        IReadOnlyCollection<RelationshipResponseDto> relationships)
    {
        foreach (var relationship in relationships)
        {
            try
            {
                await _messageBus.PublishAsync(new RelationshipMessage
                {
                    Operation = operation,
                    RelationshipId = relationship.Id,
                    OrganizationId = relationship.OrganizationId,
                    ProjectId = relationship.ProjectId,
                    UserId = currentUserId,
                    Name = relationship.Name,
                    Description = relationship.Description,
                    Properties = relationship.Properties,
                    Uuid = relationship.Uuid,
                    OriginId = relationship.OriginId,
                    DestinationId = relationship.DestinationId
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to publish relationship {Operation} event for relationship {RelationshipId}",
                    operation, relationship.Id);
            }
        }
    }
}