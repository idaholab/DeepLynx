using System.Linq.Expressions;
using System.Text.Json.Nodes;
using deeplynx.datalayer.Models;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.Logging;

namespace deeplynx.business;

public partial class LatticeExtractionBusiness : ILatticeExtractionBusiness
{
    /// <summary>
    ///     Builds the four rejection ID sets from the request. Handles all three selection modes:
    ///     reject-all-remaining, by-status, and explicit IDs (which may be combined).
    /// </summary>
    private static (HashSet<long> ClassIds, HashSet<long> RecordIds, HashSet<long> RelIds, HashSet<long> EdgeIds)
        ResolveRejectionIds(
            RejectExtractionRequestDto request,
            List<ExtractionClass> stagingClasses,
            List<ExtractionRecord> stagingRecords,
            List<ExtractionRelationship> stagingRelationships,
            List<ExtractionEdge> stagingEdges)
    {
        if (request.RejectAllRemaining)
            return (
                stagingClasses.Where(ClassPending).Select(c => c.Id).ToHashSet(),
                stagingRecords.Where(RecordPending).Select(r => r.Id).ToHashSet(),
                stagingRelationships.Where(RelPending).Select(r => r.Id).ToHashSet(),
                stagingEdges.Where(EdgePending).Select(e => e.Id).ToHashSet()
            );

        var recordIds = (request.RecordIds ?? []).ToHashSet();
        var classIds = (request.ClassIds ?? []).ToHashSet();
        var relIds = (request.RelationshipIds ?? []).ToHashSet();
        var edgeIds = (request.EdgeIds ?? []).ToHashSet();
        var byStatus = (request.RejectByStatus ?? []).ToHashSet();

        if (byStatus.Count > 0)
        {
            foreach (var c in stagingClasses.Where(c => ClassPending(c) && byStatus.Contains(c.ValidationStatus!)))
                classIds.Add(c.Id);
            foreach (var r in stagingRecords.Where(r => RecordPending(r) && byStatus.Contains(r.ValidationStatus!)))
                recordIds.Add(r.Id);
            foreach (var r in stagingRelationships.Where(r => RelPending(r) && byStatus.Contains(r.ValidationStatus!)))
                relIds.Add(r.Id);
            foreach (var e in stagingEdges.Where(e => EdgePending(e) && byStatus.Contains(e.ValidationStatus!)))
                edgeIds.Add(e.Id);
        }

        if (classIds.Count == 0 && recordIds.Count == 0 && relIds.Count == 0 && edgeIds.Count == 0)
            throw new InvalidOperationException("No staged items were selected for rejection.");

        return (classIds, recordIds, relIds, edgeIds);
    }

    /// <summary>
    ///     Throws if rejecting the selected items would strand pending dependents that were not also selected.
    ///     Computes the full required closure and reports anything the caller omitted.
    /// </summary>
    private static void ValidateRejectionClosure(
        List<ExtractionRecord> stagingRecords,
        List<ExtractionRelationship> stagingRelationships,
        List<ExtractionEdge> stagingEdges,
        HashSet<long> rejectClassIds,
        HashSet<long> rejectRecordIds,
        HashSet<long> rejectRelIds,
        HashSet<long> rejectEdgeIds)
    {
        var reqRecords = new HashSet<long>(rejectRecordIds);
        var reqRels = new HashSet<long>(rejectRelIds);
        var reqEdges = new HashSet<long>(rejectEdgeIds);

        foreach (var r in stagingRecords.Where(RecordPending))
            if (rejectClassIds.Contains(r.ExtractionClassId))
                reqRecords.Add(r.Id);
        foreach (var r in stagingRelationships.Where(RelPending))
            if (rejectClassIds.Contains(r.OriginClassId) || rejectClassIds.Contains(r.DestinationClassId))
                reqRels.Add(r.Id);
        foreach (var e in stagingEdges.Where(EdgePending))
            if (reqRecords.Contains(e.OriginRecordId) || reqRecords.Contains(e.DestinationRecordId) ||
                reqRels.Contains(e.ExtractionRelationshipId))
                reqEdges.Add(e.Id);

        var recordById = stagingRecords.ToDictionary(r => r.Id);
        var relById = stagingRelationships.ToDictionary(r => r.Id);
        var missing = reqRecords.Where(id => !rejectRecordIds.Contains(id))
            .Select(id => $"record '{recordById[id].Name}' (id {id})")
            .Concat(reqRels.Where(id => !rejectRelIds.Contains(id))
                .Select(id => $"relationship '{relById[id].Name}' (id {id})"))
            .Concat(reqEdges.Where(id => !rejectEdgeIds.Contains(id))
                .Select(id => $"edge (id {id})"))
            .ToList();

        if (missing.Count > 0)
            throw new InvalidOperationException(
                "Cannot reject the selected items because items that depend on them were not included:\n" +
                string.Join("\n", missing));
    }

    /// <summary>
    ///     Expands status-based bulk approval into concrete IDs. Only items that are neither
    ///     already promoted nor rejected are eligible.
    /// </summary>
    private static void ExpandBulkSelections(
        IEnumerable<string> approveByStatus,
        List<ExtractionClass> stagingClasses,
        List<ExtractionRecord> stagingRecords,
        List<ExtractionRelationship> stagingRelationships,
        List<ExtractionEdge> stagingEdges,
        HashSet<long> selectedClassIds,
        HashSet<long> selectedRecordIds,
        HashSet<long> selectedRelIds,
        HashSet<long> selectedEdgeIds)
    {
        var bulkStatuses = approveByStatus.ToHashSet();
        if (bulkStatuses.Count == 0) return;

        foreach (var c in stagingClasses.Where(c =>
                     !c.PromotedId.HasValue && !c.Rejected && bulkStatuses.Contains(c.ValidationStatus!)))
            selectedClassIds.Add(c.Id);
        foreach (var r in stagingRecords.Where(r =>
                     !r.PromotedId.HasValue && !r.Rejected && bulkStatuses.Contains(r.ValidationStatus!)))
            selectedRecordIds.Add(r.Id);
        foreach (var r in stagingRelationships.Where(r =>
                     !r.PromotedId.HasValue && !r.Rejected && bulkStatuses.Contains(r.ValidationStatus!)))
            selectedRelIds.Add(r.Id);
        foreach (var e in stagingEdges.Where(e =>
                     !e.PromotedId.HasValue && !e.Rejected && bulkStatuses.Contains(e.ValidationStatus!)))
            selectedEdgeIds.Add(e.Id);
    }

    /// <summary>
    ///     Throws if any explicitly selected item was previously rejected.
    ///     A rejected item can never be promoted.
    /// </summary>
    private static void ValidateRejectedNotSelected(
        List<ExtractionClass> stagingClasses,
        List<ExtractionRecord> stagingRecords,
        List<ExtractionRelationship> stagingRelationships,
        List<ExtractionEdge> stagingEdges,
        HashSet<long> selectedClassIds,
        HashSet<long> selectedRecordIds,
        HashSet<long> selectedRelIds,
        HashSet<long> selectedEdgeIds)
    {
        var rejectedSelections = stagingClasses.Where(c => c.Rejected && selectedClassIds.Contains(c.Id))
            .Select(c => $"class '{c.Name}' (id {c.Id})")
            .Concat(stagingRecords.Where(r => r.Rejected && selectedRecordIds.Contains(r.Id))
                .Select(r => $"record '{r.Name}' (id {r.Id})"))
            .Concat(stagingRelationships.Where(r => r.Rejected && selectedRelIds.Contains(r.Id))
                .Select(r => $"relationship '{r.Name}' (id {r.Id})"))
            .Concat(stagingEdges.Where(e => e.Rejected && selectedEdgeIds.Contains(e.Id))
                .Select(e => $"edge (id {e.Id})"))
            .ToList();

        if (rejectedSelections.Count > 0)
            throw new InvalidOperationException(
                "Cannot promote items that were previously rejected:\n" + string.Join("\n", rejectedSelections));
    }

    /// <summary>
    ///     Throws if any selected item's required ancestor (class/record/relationship) is neither
    ///     already satisfied in nexus nor included in the current selection.
    ///     An ancestor is "satisfied" if it matched an existing ontology entity, was promoted in a
    ///     prior round, or is being promoted in this same round.
    /// </summary>
    private async Task ValidateDependencies(
        List<ExtractionClass> stagingClasses,
        List<ExtractionRecord> stagingRecords,
        List<ExtractionRelationship> stagingRelationships,
        List<ExtractionEdge> stagingEdges,
        HashSet<long> selectedClassIds,
        HashSet<long> selectedRecordIds,
        HashSet<long> selectedRelIds,
        HashSet<long> selectedEdgeIds)
    {
        try
        {
            var classById = stagingClasses.ToDictionary(c => c.Id);
            var recordById = stagingRecords.ToDictionary(r => r.Id);
            var relById = stagingRelationships.ToDictionary(r => r.Id);
            var edgeById = stagingEdges.ToDictionary(e => e.Id);

            bool ClassSatisfied(long id)
            {
                return classById.TryGetValue(id, out var c) && !c.Rejected &&
                    (c.OntologyClassId.HasValue || c.PromotedId.HasValue || selectedClassIds.Contains(id));
            }

            bool RecordSatisfied(long id)
            {
                return recordById.TryGetValue(id, out var r) && !r.Rejected &&
                    (r.PromotedId.HasValue || selectedRecordIds.Contains(id));
            }

            bool RelSatisfied(long id)
            {
                return relById.TryGetValue(id, out var r) && !r.Rejected &&
                    (r.OntologyRelationshipId.HasValue || r.PromotedId.HasValue || selectedRelIds.Contains(id));
            }

            var errors = new List<string>();

            await ValidateEdgesAsync(stagingEdges, recordById, relById, selectedEdgeIds, errors);

            foreach (var id in selectedRecordIds)
                if (recordById.TryGetValue(id, out var r) && !ClassSatisfied(r.ExtractionClassId))
                    errors.Add($"Record '{r.Name}' (id {id}) requires its class to be approved or already promoted.");

            foreach (var id in selectedRelIds)
                if (relById.TryGetValue(id, out var rel) &&
                    (!ClassSatisfied(rel.OriginClassId) || !ClassSatisfied(rel.DestinationClassId)))
                    errors.Add($"Relationship '{rel.Name}' (id {id}) requires its origin and destination classes to be approved or already promoted.");

            foreach (var id in selectedEdgeIds)
            {
                if (!edgeById.TryGetValue(id, out var edge)) continue;

                var missing = new List<string>();

                recordById.TryGetValue(edge.OriginRecordId, out var originExtractionRecord);
                var originPromotedId = originExtractionRecord?.PromotedId;

                recordById.TryGetValue(edge.DestinationRecordId, out var destExtractionRecord);
                var destPromotedId = destExtractionRecord?.PromotedId;

                relById.TryGetValue(edge.ExtractionRelationship!.Id, out var relExtractionRecord);
                var relPromotedId = relExtractionRecord?.PromotedId;

                if (originPromotedId == null && !RecordSatisfied(edge.OriginRecordId))
                {
                    missing.Add(originExtractionRecord != null
                        ? $"origin record '{originExtractionRecord.Name}' (extraction id {edge.OriginRecordId})"
                        : $"origin record (extraction id {edge.OriginRecordId})");
                }

                if (destPromotedId == null && !RecordSatisfied(edge.DestinationRecordId))
                {
                    missing.Add(destExtractionRecord != null
                        ? $"destination record '{destExtractionRecord.Name}' (extraction id {edge.DestinationRecordId})"
                        : $"destination record (extraction id {edge.DestinationRecordId})");
                }

                if (relPromotedId == null && !RelSatisfied(edge.ExtractionRelationshipId) && relExtractionRecord!.OntologyRelationshipId == null)
                {
                    missing.Add(relExtractionRecord != null ?
                    $"relationship '{relExtractionRecord.Name}' (extraction id {edge.ExtractionRelationshipId})"
                        : $"relationship (extraction id {edge.ExtractionRelationshipId})");
                }

                if (missing.Count > 0)
                    errors.Add($"Edge (id {id}) requires its {string.Join(", ", missing)} to be approved or already promoted.");
            }

            var promotedRecordIds = stagingRecords
                .Where(r => r.PromotedId.HasValue)
                .Select(r => r.PromotedId!.Value)
                .ToHashSet();

            var existingRecords = await _context.Records
                .Where(r => promotedRecordIds.Contains(r.Id))
                .Select(r => new { r.Id, r.Name })
                .ToListAsync();

            var existingRecordIds = existingRecords.Select(r => r.Id).ToHashSet();

            ValidateMissingRecords(promotedRecordIds, existingRecordIds, selectedRecordIds, stagingRecords, errors);

            var promotedRecordIdsUsedByEdges = stagingEdges
                .Where(e => selectedEdgeIds.Contains(e.Id))
                .SelectMany(e => new[] { e.OriginRecordId, e.DestinationRecordId })
                .Distinct()
                .Select(id => stagingRecords.FirstOrDefault(r => r.Id == id)?.PromotedId)
                .Where(pid => pid.HasValue)
                .Select(pid => pid!.Value)
                .ToHashSet();


            var missingEdgeRecordIds = promotedRecordIdsUsedByEdges.Except(existingRecordIds).ToList();

            if (missingEdgeRecordIds.Count != 0)
            {
                foreach (var missingRecordId in missingEdgeRecordIds)
                {
                    var missingRecord = existingRecords.FirstOrDefault(r => r.Id == missingRecordId);
                    var stagedRecord = stagingRecords.FirstOrDefault(r => r.PromotedId == missingRecordId);
                    var missingRecordName = stagedRecord?.Name ?? "(unknown)";
                    var stagedRecordId = stagedRecord?.Id ?? 0;

                    var referencingEdges = stagingEdges
                        .Where(e => selectedEdgeIds.Contains(e.Id) &&
                                    (e.OriginRecordId == stagedRecordId || e.DestinationRecordId == stagedRecordId))
                        .ToList();

                    foreach (var edge in referencingEdges)
                    {
                        var originName = recordById.TryGetValue(edge.OriginRecordId, out var oRec) ? oRec?.Name : "(unknown)";
                        var destName = recordById.TryGetValue(edge.DestinationRecordId, out var dRec) ? dRec?.Name : "(unknown)";
                        var relName = relById.TryGetValue(edge.ExtractionRelationshipId, out var rel) ? rel?.Name : "(unknown)";

                        errors.Add(
                            $"Edge (id {edge.Id}) references record '{missingRecordName}' (id {missingRecordId}) that is not in the database.");
                    }
                }
            }

            var promotedRelIdsUsedByEdges = stagingEdges
                .Where(e => selectedEdgeIds.Contains(e.Id))
                .Select(e => e.ExtractionRelationshipId)
                .Distinct()
                .Select(id => stagingRelationships.FirstOrDefault(r => r.Id == id)?.PromotedId)
                .Where(pid => pid.HasValue)
                .Select(pid => pid!.Value)
                .ToHashSet();

            var existingRelationships = await _context.Relationships
                .Where(r => promotedRelIdsUsedByEdges.Contains(r.Id))
                .Select(r => new { r.Id, r.Name })
                .ToListAsync();

            var existingRelationshipIds = existingRelationships.Select(r => r.Id).ToHashSet();

            ValidateMissingRelationships(
             promotedRecordIdsUsedByEdges,
             existingRelationshipIds,
             stagingRelationships,
             stagingEdges,
             selectedEdgeIds,
             recordById,
             errors);

            if (errors.Count > 0)
                throw new InvalidOperationException(
                    "Cannot promote the selected items because some dependencies were not included:\n" +
                    string.Join("\n", errors));
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error during dependency validation.");
            throw new InvalidOperationException("An unexpected error occurred during dependency validation.", ex);
        }
    }

    private static void ValidateMissingRelationships(
        HashSet<long> promotedRelIdsUsedByEdges,
        HashSet<long> existingRelationshipIds,
        List<ExtractionRelationship> stagingRelationships,
        List<ExtractionEdge> stagingEdges,
        HashSet<long> selectedEdgeIds,
        Dictionary<long, ExtractionRecord> recordById,
        List<string> errors)
    {
        var missingRelationshipIds = promotedRelIdsUsedByEdges.Except(existingRelationshipIds).ToList();

        if (missingRelationshipIds.Count > 0)
        {
            foreach (var missingRelId in missingRelationshipIds)
            {
                var stagedRel = stagingRelationships.FirstOrDefault(r => r.PromotedId == missingRelId);
                var stagedRelId = stagedRel?.Id ?? 0;

                var referencingEdges = stagingEdges
                    .Where(e => selectedEdgeIds.Contains(e.Id) && e.ExtractionRelationshipId == stagedRelId)
                    .ToList();

                foreach (var edge in referencingEdges)
                {
                    var originName = recordById.TryGetValue(edge.OriginRecordId, out var oRec) ? oRec?.Name : "(unknown)";
                    var destName = recordById.TryGetValue(edge.DestinationRecordId, out var dRec) ? dRec?.Name : "(unknown)";

                    errors.Add(
                        $"Edge (id {edge.Id}) references relationship '{stagedRel?.Name ?? "(unknown)"}' (id {missingRelId}) that is not in the database.");
                }
            }
        }
    }

    private static void ValidateMissingRecords(
        HashSet<long> promotedRecordIds,
        HashSet<long> existingRecordIds,
        HashSet<long> selectedRecordIds,
        List<ExtractionRecord> stagingRecords,
        List<string> errors)
    {
        var missingRecordIds = promotedRecordIds.Except(existingRecordIds).ToList();

        var missingSelectedRecordIds = missingRecordIds
            .Where(id => selectedRecordIds.Contains(stagingRecords.FirstOrDefault(sr => sr.PromotedId == id)?.Id ?? 0))
            .ToList();

        if (missingSelectedRecordIds.Count > 0)
        {
            var missingDetails = missingSelectedRecordIds.Select(id =>
            {
                var rec = stagingRecords.FirstOrDefault(r => r.PromotedId == id);
                return rec != null ? $"'{rec.Name}' (id {id})" : $"(id {id})";
            });

            errors.Add($"Missing promoted records in database: {string.Join(", ", missingDetails)}");
        }
    }

    private async Task ValidateEdgesAsync(
        List<ExtractionEdge> stagingEdges,
        Dictionary<long, ExtractionRecord> recordById,
        Dictionary<long, ExtractionRelationship> relById,
        HashSet<long> selectedEdgeIds,
        List<string> errors)
    {
        var edgeById = stagingEdges.ToDictionary(e => e.Id);

        foreach (var edgeId in selectedEdgeIds)
        {
            if (!edgeById.TryGetValue(edgeId, out var edge)) continue;

            if (edge.OriginRecordId == edge.DestinationRecordId)
            {
                edge.PromotedId = -1;
                continue;
            }

            var originRecord = recordById.TryGetValue(edge.OriginRecordId, out var oRec) ? oRec : null;
            var destRecord = recordById.TryGetValue(edge.DestinationRecordId, out var dRec) ? dRec : null;
            var relationship = relById.TryGetValue(edge.ExtractionRelationshipId, out var rel) ? rel : null;

            var originPromotedId = originRecord?.PromotedId;
            var destPromotedId = destRecord?.PromotedId;
            var relPromotedId = relationship?.PromotedId;
            var relOntologyRelationshipId = relationship?.OntologyRelationshipId;

            if (originPromotedId == null || destPromotedId == null ||
                (relPromotedId == null && relOntologyRelationshipId == null))
                continue;

            var query = _context.Edges.Where(e =>
                e.ProjectId == edge.ProjectId &&
                e.OriginId == originPromotedId.Value &&
                e.DestinationId == destPromotedId.Value);

            if (relPromotedId.HasValue && relOntologyRelationshipId.HasValue)
            {
                query = query.Where(e =>
                    e.RelationshipId == relPromotedId.Value ||
                    e.RelationshipId == relOntologyRelationshipId.Value);
            }
            else if (relPromotedId.HasValue)
            {
                query = query.Where(e => e.RelationshipId == relPromotedId.Value);
            }
            else if (relOntologyRelationshipId.HasValue)
            {
                query = query.Where(e => e.RelationshipId == relOntologyRelationshipId.Value);
            }
            else
            {
                continue;
            }

            var existingEdge = await query.FirstOrDefaultAsync();

            if (existingEdge != null)
            {
                edge.PromotedId = existingEdge.Id;
            }
        }
    }

    /// <summary>
    ///     Promotes novel_discovery and invalid_schema classes that have no existing ontology match into deeplynx.classes.
    ///     Valid classes already exist in the ontology and are not re-created.
    ///     Returns a map of ExtractionClass.Id → deeplynx Class id for use in downstream steps.
    /// </summary>
    private async Task<Dictionary<long, long?>> PromoteClasses(
        List<ExtractionClass> stagingClasses,
        HashSet<long> selectedClassIds,
        long organizationId, long projectId, long extractionId,
        long currentUserId, DateTime now)
    {
        var pendingIds = stagingClasses
            .Where(c => c.PromotedId.HasValue && c.OntologyClassId == null)
            .Select(c => c.PromotedId!.Value)
            .ToList();

        if (pendingIds.Count > 0)
        {
            var validIds = (await _context.Classes
                .Where(c => pendingIds.Contains(c.Id))
                .Select(c => c.Id)
                .ToListAsync()).ToHashSet();
            foreach (var sc in stagingClasses.Where(c =>
                         c.PromotedId.HasValue && !validIds.Contains(c.PromotedId!.Value)))
                sc.PromotedId = null;
        }

        var namesToCreate = stagingClasses
            .Where(c => (c.ValidationStatus == ExtractionValidationStatus.NovelDiscovery ||
                         c.ValidationStatus == ExtractionValidationStatus.InvalidSchema) &&
                        c.OntologyClassId == null && c.PromotedId == null)
            .Select(c => c.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var existingClassByName = namesToCreate.Count > 0
            ? (await _context.Classes
                .Where(c => c.ProjectId == projectId && namesToCreate.Contains(c.Name))
                .Select(c => new { c.Id, c.Name })
                .ToListAsync())
            .ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        var toProcess = stagingClasses.Where(c =>
            selectedClassIds.Contains(c.Id) &&
            (c.ValidationStatus == ExtractionValidationStatus.NovelDiscovery ||
             c.ValidationStatus == ExtractionValidationStatus.InvalidSchema) &&
            c.OntologyClassId == null &&
            c.PromotedId == null).ToList();

        // Assign IDs for classes that already exist in the project
        foreach (var sc in toProcess.Where(sc => existingClassByName.ContainsKey(sc.Name)))
            sc.PromotedId = existingClassByName[sc.Name];

        // Batch-create remaining new classes, deduplicated by name
        var newClasses = toProcess
            .Where(sc => !sc.PromotedId.HasValue)
            .GroupBy(sc => sc.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new Class
            {
                Name = g.Key,
                Properties = g.First().Properties,
                OrganizationId = organizationId,
                ProjectId = projectId,
                IsArchived = false,
                LastUpdatedAt = now,
                LastUpdatedBy = currentUserId,
                ExtractionId = extractionId
            })
            .ToList();

        if (newClasses.Count > 0)
        {
            _context.Classes.AddRange(newClasses);
            await _context.SaveChangesAsync();

            var nameToNewClassId = newClasses.ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var sc in toProcess.Where(sc => !sc.PromotedId.HasValue))
                sc.PromotedId = nameToNewClassId[sc.Name];
        }

        await _latticeContext.SaveChangesAsync();

        return stagingClasses.ToDictionary(c => c.Id, c => c.OntologyClassId ?? c.PromotedId);
    }

    /// <summary>
    ///     Promotes extraction records into deeplynx.records.
    ///     Records already matched to a KG entity (deeplynx_record_id set) are linked rather than re-created;
    ///     their Properties are left untouched since they predate this extraction.
    ///     Newly created records have their Properties JSONB stamped with "extractionId" (the extraction
    ///     that created them) and, when SourceRecordId is available, "originId" for provenance tracking.
    ///     These values are authoritative and overwrite any LLM-produced keys of the same name.
    ///     Returns a map of ExtractionRecord.Id → deeplynx Record id, the set of promoted ids that were
    ///     newly created, and the count of newly created records.
    /// </summary>
    private async Task<(Dictionary<long, long> RecordIdMap, HashSet<long> NewlyCreatedPromotedIds, int NewRecordCount, List<RecordTagLinkDto> RecordTagLinks)> PromoteRecords(
        List<ExtractionRecord> stagingRecords,
        HashSet<long> selectedRecordIds,
        Dictionary<long, long?> classIdMap,
        long organizationId, long projectId, long extractionId,
        long currentUserId, DateTime now)
    {
        var selected = stagingRecords.Where(r => selectedRecordIds.Contains(r.Id)).ToList();

        var recordTagLinks = new List<RecordTagLinkDto>();

        // Link records that already exist in the KG — no creation needed
        foreach (var sr in selected.Where(r => r.DeeplynxRecordId.HasValue))
            sr.PromotedId = sr.DeeplynxRecordId!.Value;

        // Batch-create new records
        var toCreate = selected.Where(r => !r.DeeplynxRecordId.HasValue).ToList();
        var extractedTags = new List<Tag>();
        if (toCreate.Count > 0)
        {
            var labelIdsByRecord = toCreate.ToDictionary(sr => sr.Id, sr => DeserializeLabelIds(sr.LabelIds));
            var allLabelIds = labelIdsByRecord.Values.SelectMany(ids => ids).Distinct().ToList();
            var labelsById = allLabelIds.Count > 0 ? (await _context.SensitivityLabels
            .Where(l => allLabelIds.Contains(l.Id))
            .ToListAsync())
            .ToDictionary(l => l.Id) : new Dictionary<long, SensitivityLabel>();
            
            var newRecords = toCreate.Select(sr =>
            {
                classIdMap.TryGetValue(sr.ExtractionClassId, out var resolvedClassId);

                // Inject originId and extractionId into Properties for provenance tracking.
                // Parse the LLM-produced attributes into a mutable object, set the provenance keys 
                // (overwriting any LLM-produced values — ours are authoritative), then serialize back.
                var sProperties = sr.Attributes;
                var jsonObj = string.IsNullOrWhiteSpace(sProperties)
                    ? []
                    : JsonNode.Parse(sProperties)?.AsObject() ?? [];

                if (sr.SourceRecordId.HasValue)
                {
                    jsonObj["originId"] = sr.SourceRecordId.Value;
                    var tagsNode = jsonObj["tags"];
                    if (tagsNode is JsonArray tagsArray)
                    {
                        foreach (var tag in tagsArray)
                        {
                            extractedTags.Add(new Tag
                            {
                                Name = tag!.ToString(),
                                ProjectId = projectId,
                                OrganizationId = organizationId,
                                LastUpdatedAt = now,
                                LastUpdatedBy = currentUserId
                            });
                        }
                        jsonObj.Remove("tags");
                    }
                }

                jsonObj["extractionId"] = extractionId;
                sProperties = jsonObj.ToJsonString();

                return (sr, new Record
                {
                    Name = sr.Name,
                    OriginalId = Guid.NewGuid().ToString(),
                    Description = sr.Description ?? string.Empty,
                    Properties = sProperties,
                    ClassId = resolvedClassId,
                    DataSourceId = sr.DataSourceId,
                    ProjectId = projectId,
                    OrganizationId = organizationId,
                    IsArchived = false,
                    Embedded = false,
                    LastUpdatedAt = now,
                    LastUpdatedBy = currentUserId,
                    ExtractionId = extractionId,
                    Labels = labelIdsByRecord[sr.Id]
                                            .Where(labelsById.ContainsKey)
                                            .Select(id => labelsById[id])
                                            .ToList()
                });
            }).ToList();

            _context.Records.AddRange(newRecords.Select(x => x.Item2));
            await _context.SaveChangesAsync();

            foreach (var (sr, newRecord) in newRecords)
            {
                if (newRecord.Id <= 0)
                {
                    throw new InvalidOperationException($"New record id not assigned for record '{sr.Name}'.");
                }
                sr.PromotedId = newRecord.Id;
            }

            var distinctTags = extractedTags.Distinct().ToList();
            var tagsToInsert = distinctTags.Select(t => new CreateTagRequestDto { Name = t.Name }).ToList();

            var tagMap = await BulkUpsertTags(organizationId, currentUserId, projectId, tagsToInsert);

            foreach (var (sr, newRecord) in newRecords)
            {
                var recordTags = distinctTags
                    .Where(tag => tagMap.ContainsKey(tag.Name))
                    .Select(tag => new RecordTagLinkDto
                    {
                        RecordId = sr.PromotedId!.Value,
                        TagId = tagMap[tag.Name].Id
                    });

                recordTagLinks.AddRange(recordTags);
            }
        }

        await _latticeContext.SaveChangesAsync();

        var recordIdMap = stagingRecords
            .Where(r => r.PromotedId.HasValue)
            .ToDictionary(r => r.Id, r => r.PromotedId!.Value);

        var newlyCreatedPromotedIds = toCreate
            .Where(sr => sr.PromotedId.HasValue)
            .Select(sr => sr.PromotedId!.Value)
            .ToHashSet();

        return (recordIdMap, newlyCreatedPromotedIds, toCreate.Count, recordTagLinks);
    }

    /// <summary>
    /// Promotes novel_discovery and invalid_schema relationships that have no existing ontology match
    /// into deeplynx.relationships. Valid relationships already exist in the ontology and are not re-created.
    /// Returns a map of ExtractionRelationship.Id → deeplynx Relationship id for use in edge promotion.
    /// </summary>
    private async Task<Dictionary<long, long?>> PromoteRelationships(
    List<ExtractionRelationship> stagingRelationships,
    HashSet<long> selectedRelIds,
    Dictionary<long, long?> classIdMap,
    long organizationId, long projectId, long extractionId,
    long currentUserId, DateTime now)
    {
        var existingRelationships = await _context.Relationships
            .Where(r => r.ProjectId == projectId)
            .Select(r => new
            {
                r.Id,
                r.Name,
                r.OriginId,
                r.DestinationId,
                OriginClassName = _context.Classes.Where(c => c.Id == r.OriginId).Select(c => c.Name).FirstOrDefault(),
                DestinationClassName = _context.Classes.Where(c => c.Id == r.DestinationId).Select(c => c.Name).FirstOrDefault()
            })
            .ToListAsync();


        var existingRelByKey = existingRelationships.ToDictionary(
            r => $"{r.Name.ToLower()}|{(r.OriginClassName ?? string.Empty).ToLower()}|{(r.DestinationClassName ?? string.Empty).ToLower()}",
            r => r.Id
        );


        var toProcessRels = stagingRelationships.Where(r =>
            selectedRelIds.Contains(r.Id) &&
            (r.ValidationStatus == ExtractionValidationStatus.NovelDiscovery ||
             r.ValidationStatus == ExtractionValidationStatus.InvalidSchema) &&
            r.OntologyRelationshipId == null &&
            r.PromotedId == null).ToList();

        foreach (var sr in toProcessRels)
        {
            var key = $"{sr.Name.ToLower()}|{sr.OriginClass!.Name.ToLower()}|{sr.DestinationClass!.Name.ToLower()}";
            if (existingRelByKey.TryGetValue(key, out var existingRelId))
            {
                sr.PromotedId = existingRelId;
            }
        }

        var newRels = toProcessRels
            .Where(sr => !sr.PromotedId.HasValue)
            .GroupBy(sr => $"{sr.Name.ToLower()}|{sr.OriginClass!.Name.ToLower()}|{sr.DestinationClass!.Name.ToLower()}")
            .Select(g =>
            {
                var first = g.First();
                classIdMap.TryGetValue(first.OriginClassId, out var originClassId);
                classIdMap.TryGetValue(first.DestinationClassId, out var destClassId);
                return new Relationship
                {
                    Name = first.Name,
                    Properties = first.Properties,
                    OriginId = originClassId,
                    DestinationId = destClassId,
                    OrganizationId = organizationId,
                    ProjectId = projectId,
                    IsArchived = false,
                    LastUpdatedAt = now,
                    LastUpdatedBy = currentUserId,
                    ExtractionId = extractionId
                };
            })
            .ToList();

        if (newRels.Count > 0)
        {
            _context.Relationships.AddRange(newRels);
            await _context.SaveChangesAsync();

            var newlyAddedRelationships = await _context.Relationships
                .Where(r => r.ProjectId == projectId &&
                            newRels.Select(nr => nr.Name.ToLower()).Contains(r.Name.ToLower()) &&
                            newRels.Select(nr => nr.OriginId).Contains(r.OriginId) &&
                            newRels.Select(nr => nr.DestinationId).Contains(r.DestinationId))
                .Select(r => new
                {
                    r.Id,
                    r.Name,
                    r.OriginId,
                    r.DestinationId,
                    OriginClassName = _context.Classes.Where(c => c.Id == r.OriginId).Select(c => c.Name).FirstOrDefault(),
                    DestinationClassName = _context.Classes.Where(c => c.Id == r.DestinationId).Select(c => c.Name).FirstOrDefault()
                })
                .ToListAsync();

            var nameToNewRelId = newlyAddedRelationships.ToDictionary(
                r => $"{r.Name.ToLower()}|{(r.OriginClassName ?? string.Empty).ToLower()}|{(r.DestinationClassName ?? string.Empty).ToLower()}",
                r => r.Id
            );

            foreach (var sr in toProcessRels.Where(sr => !sr.PromotedId.HasValue))
            {
                var key = $"{sr.Name.ToLower()}|{sr.OriginClass!.Name.ToLower()}|{sr.DestinationClass!.Name.ToLower()}";
                if (nameToNewRelId.TryGetValue(key, out var newRelId))
                {
                    sr.PromotedId = newRelId;
                }
            }
        }

        foreach (var sr in stagingRelationships.Where(r => r.PromotedId.HasValue))
        {
            _latticeContext.Entry(sr).State = EntityState.Modified;
        }
        await _context.SaveChangesAsync();

        await _latticeContext.SaveChangesAsync();

        return stagingRelationships.ToDictionary(r => r.Id, r => r.OntologyRelationshipId ?? r.PromotedId);
    }

    /// <summary>
    ///     Promotes extraction edges into deeplynx.edges.
    ///     Edges whose origin or destination record was excluded (invalid_schema) are skipped.
    ///     Returns the count of edges created.
    /// </summary>
    private async Task<int> PromoteEdges(
        List<ExtractionEdge> stagingEdges,
        HashSet<long> selectedEdgeIds,
        Dictionary<long, long> recordIdMap,
        Dictionary<long, long?> relIdMap,
        long organizationId, long projectId, long extractionId,
        long currentUserId, DateTime now)
    {
        var edgePairs = new List<(ExtractionEdge Staging, Edge Promoted)>();

        foreach (var se in stagingEdges.Where(e => selectedEdgeIds.Contains(e.Id)))
        {
            // Skip edges that already have been promoted
            if (se.PromotedId.HasValue)
                continue;

            // Skip edges where either endpoint was not promoted
            if (!recordIdMap.TryGetValue(se.OriginRecordId, out var originRecordId)) continue;
            if (!recordIdMap.TryGetValue(se.DestinationRecordId, out var destRecordId)) continue;
            relIdMap.TryGetValue(se.ExtractionRelationshipId, out var relId);

            try
            {
                var existingEdge = await _context.Edges.FirstOrDefaultAsync(e =>
                    e.ProjectId == projectId &&
                    e.OriginId == originRecordId &&
                    e.DestinationId == destRecordId &&
                    e.RelationshipId == relId);

                if (existingEdge != null)
                {
                    _logger.LogWarning(
                        "Duplicate edge detected while promoting edge ID {EdgeId}: " +
                        "OriginId={OriginId}, DestinationId={DestinationId}, RelationshipId={RelationshipId}. " +
                        "Existing edge ID in DB: {ExistingEdgeId}",
                        se.Id, originRecordId, destRecordId, relId, existingEdge.Id);

                    se.PromotedId = existingEdge.Id;
                    continue;
                }

                var newEdge = new Edge
                {
                    OriginId = originRecordId,
                    DestinationId = destRecordId,
                    RelationshipId = relId,
                    Properties = se.Properties,
                    DataSourceId = se.DataSourceId,
                    ProjectId = projectId,
                    OrganizationId = organizationId,
                    IsArchived = false,
                    LastUpdatedAt = now,
                    LastUpdatedBy = currentUserId,
                    ExtractionId = extractionId
                };

                _context.Edges.Add(newEdge);
                edgePairs.Add((se, newEdge));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Exception while processing edge ID {EdgeId} with OriginId={OriginId}, DestinationId={DestinationId}, RelationshipId={RelationshipId}",
                    se.Id, se.OriginRecordId, se.DestinationRecordId, se.ExtractionRelationshipId);
                throw;
            }
        }

        await _context.SaveChangesAsync();

        foreach (var (se, newEdge) in edgePairs)
            se.PromotedId = newEdge.Id;

        await _latticeContext.SaveChangesAsync();

        return edgePairs.Count;
    }

    private static bool ClassPending(ExtractionClass c)
    {
        return !c.PromotedId.HasValue && !c.Rejected;
    }

    private static bool RecordPending(ExtractionRecord r)
    {
        return !r.PromotedId.HasValue && !r.Rejected;
    }

    private static bool RelPending(ExtractionRelationship r)
    {
        return !r.PromotedId.HasValue && !r.Rejected;
    }

    private static bool EdgePending(ExtractionEdge e)
    {
        return !e.PromotedId.HasValue && !e.Rejected;
    }

    private async Task<Dictionary<string, TagResponseDto>> BulkUpsertTags(
        long organizationId,
        long currentUserId,
        long projectId,
        List<CreateTagRequestDto> tags)
    {
        var tagNames = tags.Select(t => t.Name).ToList();
        var existingTags = await _context.Tags
            .Where(t => t.ProjectId == projectId && tagNames.Contains(t.Name))
            .ToDictionaryAsync(t => t.Name, t => new TagResponseDto
            {
                Id = t.Id,
                Name = t.Name
            });

        var tagsToCreate = tags
            .Where(t => !existingTags.ContainsKey(t.Name))
            .ToList();

        if (tagsToCreate.Count != 0)
        {
            var inserted = await _tagBusiness.BulkCreateTags(organizationId, currentUserId, projectId, tagsToCreate);

            foreach (var newTag in inserted)
            {
                existingTags[newTag.Name] = newTag;
            }
        }

        return existingTags;
    }

}