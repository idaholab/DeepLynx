using deeplynx.models;

namespace deeplynx.interfaces;

public interface ILatticeExtractionBusiness
{
    Task<ExtractionResponseDto> ProcessInsightCallback(
        long organizationId,
        long projectId,
        long dataSourceId,
        long extractionId,
        InsightExtractionCallbackDto dto);

    Task<bool> ProcessExtractionProgress(
        long projectId,
        long extractionId,
        InsightExtractionProgressCombinedDto progressDto);

    Task MarkExtractionFailed(long extractionId, long organizationId, long projectId, string? errorMessage = null);

    Task<ExtractionStagingResponseDto> GetExtractionStaging(long extractionId);

    Task<ExtractionStagingResponseDto> GetExtractionStaging(long extractionId, long organizationId, long projectId);

    Task<ExtractionResponseDto> PromoteExtraction(
        long currentUserId,
        long organizationId,
        long projectId,
        long extractionId,
        PromoteExtractionRequestDto request);

    Task<ExtractionResponseDto> RejectExtraction(long extractionId, RejectExtractionRequestDto request);

    Task<EmbeddingStatusResponseDto> GetEmbeddingStatus(long projectId);

    [Obsolete("V1-only. Used by deprecated v1 lattice extraction endpoints. Superseded by ListExtractionsByProjectPaginated. " +
              "Remove once v1 lattice extraction endpoints are sunset.", error: false)]
    Task<List<ExtractionListItemDto>> ListExtractionsByProject(long projectId);
    Task<PaginatedResponse<ExtractionListItemDto>> ListExtractionsByProjectPaginated(
        long projectId,
        PaginatedRequestDto paginatedRequestDto);
    

    Task<long> TriggerLatticeExtraction(
        long currentUserId,
        long organizationId,
        long projectId,
        long recordId,
        string mode,
        double? confidenceThreshold = null);

    // --- Staging edits (rename + properties) ---
    // All of these are blocked once the targeted item is promoted, rejected, or (for
    // classes/relationships/records) already matched to something real in deeplynx — at that point the
    // item isn't a proposal anymore, and the edit belongs on the regular class/relationship/record APIs
    // instead.

    /// <summary>
    ///     Renames a staged class. Cascades to every record referencing it for free (records link by id).
    ///     Throws <see cref="deeplynx.helpers.exceptions.ResourceConflictException"/> if the new name
    ///     collides with an existing project class, unless <paramref name="confirmMerge"/> is set.
    /// </summary>
    Task<ExtractionStagingResponseDto> RenameExtractionClass(
        long extractionId,
        long organizationId,
        long projectId,
        long classId,
        string newName,
        bool confirmMerge);

    /// <summary>
    ///     Renames a staged relationship. Cascades to every edge referencing it for free (edges link by
    ///     id). Throws <see cref="deeplynx.helpers.exceptions.ResourceConflictException"/> if the new name
    ///     collides with an existing project relationship sharing the same origin/destination classes,
    ///     unless <paramref name="confirmMerge"/> is set.
    /// </summary>
    Task<ExtractionStagingResponseDto> RenameExtractionRelationship(
        long extractionId,
        long organizationId,
        long projectId,
        long relationshipId,
        string newName,
        bool confirmMerge);

    /// <summary>
    ///     Renames a staged record. No conflict check — record names aren't unique in deeplynx.
    /// </summary>
    Task<ExtractionStagingResponseDto> RenameExtractionRecord(
        long extractionId,
        long projectId,
        long recordId,
        string newName);

    /// <summary>Replaces (full overwrite) a staged class's free-form properties.</summary>
    Task<ExtractionStagingResponseDto> UpdateExtractionClassProperties(
        long extractionId,
        long projectId,
        long classId,
        string? properties);

    /// <summary>Replaces (full overwrite) a staged relationship's free-form properties.</summary>
    Task<ExtractionStagingResponseDto> UpdateExtractionRelationshipProperties(
        long extractionId,
        long projectId,
        long relationshipId,
        string? properties);

    /// <summary>Replaces (full overwrite) a staged record's attributes.</summary>
    Task<ExtractionStagingResponseDto> UpdateExtractionRecordProperties(
        long extractionId,
        long projectId,
        long recordId,
        string? properties);
    
    /// <summary>
    ///     Removes one or more inherited sensitivity labels from a staged record. Only removal is
    ///     supported — a label id not already inherited from the source record is rejected.
    /// </summary>
    Task<ExtractionStagingResponseDto> UpdateExtractionRecordLabels(
        long extractionId,
        long projectId,
        long recordId,
        List<long> labelIds);

    /// <summary>Replaces (full overwrite) a staged edge's free-form properties.</summary>
    Task<ExtractionStagingResponseDto> UpdateExtractionEdgeProperties(
        long extractionId,
        long projectId,
        long edgeId,
        string? properties);
}