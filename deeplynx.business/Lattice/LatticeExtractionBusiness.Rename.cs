using deeplynx.helpers.exceptions;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;

namespace deeplynx.business;

public partial class LatticeExtractionBusiness : ILatticeExtractionBusiness
{
    /// <summary>
    ///     Renames a staged class. Cascades automatically — records reference the class by id, not by
    ///     name, so nothing else needs to change. Blocked once the class is promoted, rejected, or already
    ///     matched to an existing ontology class (use "remap to a different class" for those instead, or
    ///     the regular class API once it's real).
    ///     Conflict detection mirrors the name-based matching <c>PromoteClasses</c> performs at promotion
    ///     time. A collision fails with <see cref="ResourceConflictException"/> unless
    ///     <paramref name="confirmMerge"/> is set, in which case the match is adopted immediately
    ///     (<see cref="ExtractionClass.OntologyClassId"/> is set and validation status flips to
    ///     <see cref="ExtractionValidationStatus.Valid"/>) rather than waiting for promotion to resolve it.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> RenameExtractionClass(
        long extractionId,
        long organizationId,
        long projectId,
        long classId,
        string newName,
        bool confirmMerge)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingClass = await _latticeContext.ExtractionClasses
                               .FirstOrDefaultAsync(c => c.Id == classId && c.ExtractionId == extractionId)
                           ?? throw new InvalidOperationException(
                               $"Class {classId} not found in extraction {extractionId}.");

        if (ClassLocked(stagingClass))
            throw new InvalidOperationException(
                $"Class '{stagingClass.Name}' (id {classId}) cannot be renamed — it is already promoted, " +
                "rejected, or matched to an existing ontology class.");

        var trimmedName = newName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new InvalidOperationException("Class name cannot be blank.");

        // Mirrors PromoteClasses's own name-based matching, so a conflict here resolves the same way it
        // would resolve at promotion time.
        var projectClasses = await _context.Classes
            .Where(c => c.OrganizationId == organizationId && c.ProjectId == projectId)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync();

        var existingMatch = projectClasses
            .FirstOrDefault(c => string.Equals(c.Name, trimmedName, StringComparison.OrdinalIgnoreCase));

        if (existingMatch != null && !confirmMerge)
            throw new ResourceConflictException(
                $"A class named '{existingMatch.Name}' (id {existingMatch.Id}) already exists in this project. " +
                "Resubmit with confirm_merge = true to merge this staged class into it, or choose a different name.");

        stagingClass.Name = trimmedName;

        if (existingMatch != null)
        {
            stagingClass.OntologyClassId = existingMatch.Id;
            stagingClass.ValidationStatus = ExtractionValidationStatus.Valid;
        }

        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }

    /// <summary>
    ///     Renames a staged relationship. Cascades automatically — edges reference the relationship by id,
    ///     not by name. Blocked once the relationship is promoted, rejected, or already matched to an
    ///     existing ontology relationship.
    ///     Conflict detection mirrors <c>PromoteRelationships</c>'s own matching key: name plus the
    ///     relationship's current origin/destination class names. A collision fails with
    ///     <see cref="ResourceConflictException"/> unless <paramref name="confirmMerge"/> is set, in which
    ///     case the match is adopted immediately.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> RenameExtractionRelationship(
        long extractionId,
        long organizationId,
        long projectId,
        long relationshipId,
        string newName,
        bool confirmMerge)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingRelationship = await _latticeContext.ExtractionRelationships
                                      .FirstOrDefaultAsync(r => r.Id == relationshipId && r.ExtractionId == extractionId)
                                  ?? throw new InvalidOperationException(
                                      $"Relationship {relationshipId} not found in extraction {extractionId}.");

        if (RelationshipLocked(stagingRelationship))
            throw new InvalidOperationException(
                $"Relationship '{stagingRelationship.Name}' (id {relationshipId}) cannot be renamed — it is " +
                "already promoted, rejected, or matched to an existing ontology relationship.");

        var trimmedName = newName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new InvalidOperationException("Relationship name cannot be blank.");

        var originClass = await _latticeContext.ExtractionClasses.FindAsync(stagingRelationship.OriginClassId);
        var destinationClass = await _latticeContext.ExtractionClasses.FindAsync(stagingRelationship.DestinationClassId);

        // Mirrors PromoteRelationships's own matching key: name + origin class name + destination class name.
        var existingRelationships = await _context.Relationships
            .Where(r => r.OrganizationId == organizationId && r.ProjectId == projectId)
            .Select(r => new
            {
                r.Id,
                r.Name,
                OriginClassName = _context.Classes.Where(c => c.Id == r.OriginId).Select(c => c.Name).FirstOrDefault(),
                DestinationClassName = _context.Classes.Where(c => c.Id == r.DestinationId).Select(c => c.Name).FirstOrDefault()
            })
            .ToListAsync();

        var existingMatch = existingRelationships.FirstOrDefault(r =>
            string.Equals(r.Name, trimmedName, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.OriginClassName, originClass?.Name, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.DestinationClassName, destinationClass?.Name, StringComparison.OrdinalIgnoreCase));

        if (existingMatch != null && !confirmMerge)
            throw new ResourceConflictException(
                $"A relationship named '{existingMatch.Name}' between '{originClass?.Name}' and " +
                $"'{destinationClass?.Name}' (id {existingMatch.Id}) already exists in this project. " +
                "Resubmit with confirm_merge = true to merge this staged relationship into it, or choose a different name.");

        stagingRelationship.Name = trimmedName;

        if (existingMatch != null)
        {
            stagingRelationship.OntologyRelationshipId = existingMatch.Id;
            stagingRelationship.ValidationStatus = ExtractionValidationStatus.Valid;
        }

        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }

    /// <summary>
    ///     Renames a staged record. No conflict check — deeplynx.records has no name-uniqueness constraint
    ///     and promotion never matches records by name. Blocked once the record is promoted, rejected, or
    ///     already matched to an existing knowledge-graph record.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> RenameExtractionRecord(
        long extractionId,
        long projectId,
        long recordId,
        string newName)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingRecord = await _latticeContext.ExtractionRecords
                                .FirstOrDefaultAsync(r => r.Id == recordId && r.ExtractionId == extractionId)
                            ?? throw new InvalidOperationException(
                                $"Record {recordId} not found in extraction {extractionId}.");

        if (RecordLocked(stagingRecord))
            throw new InvalidOperationException(
                $"Record '{stagingRecord.Name}' (id {recordId}) cannot be renamed — it is already promoted, " +
                "rejected, or matched to an existing record.");

        var trimmedName = newName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
            throw new InvalidOperationException("Record name cannot be blank.");

        stagingRecord.Name = trimmedName;
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }
}