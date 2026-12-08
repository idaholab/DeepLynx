using System.Text.Json;
using System.Text.Json.Nodes;
using deeplynx.interfaces;
using deeplynx.models;
using Microsoft.EntityFrameworkCore;

namespace deeplynx.business;

public partial class LatticeExtractionBusiness : ILatticeExtractionBusiness
{
    /// <summary>
    ///     Validates that the submitted properties string parses as a JSON object and returns it in
    ///     canonical form. A null/blank input normalizes to an empty object. These are full-replace
    ///     semantics — the returned value is meant to overwrite whatever was previously stored, not merge
    ///     into it.
    /// </summary>
    private static string ValidateAndNormalizeProperties(string? properties)
    {
        if (string.IsNullOrWhiteSpace(properties))
            return "{}";

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(properties);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Properties must be valid JSON: {ex.Message}");
        }

        if (parsed is not JsonObject)
            throw new InvalidOperationException("Properties must be a JSON object.");

        return parsed.ToJsonString();
    }
    
    /// <summary>Deserializes a staged record's label-ids JSON column. Null/blank yields an empty list.</summary>
    private static List<long> DeserializeLabelIds(string? labelIds) => string.IsNullOrWhiteSpace(labelIds) ? [] : JsonSerializer.Deserialize<List<long>>(labelIds) ?? [];
    
    /// <summary>Serializes a set of label ids back to the JSON form stored on ExtractionRecord.LabelIds.</summary>
    private static string SerializeLabelIds(IEnumerable<long> labelIds) => JsonSerializer.Serialize(labelIds.ToList());

    /// <summary>
    ///     Replaces a staged class's free-form properties. Unlike rename, this never conflicts with
    ///     anything, but is still blocked once the class is promoted, rejected, or already matched to an
    ///     existing ontology class — <c>PromoteClasses</c> only writes properties onto classes it newly
    ///     creates, so the edit would have nowhere to land in that case.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> UpdateExtractionClassProperties(
        long extractionId,
        long projectId,
        long classId,
        string? properties)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingClass = await _latticeContext.ExtractionClasses
                               .FirstOrDefaultAsync(c => c.Id == classId && c.ExtractionId == extractionId)
                           ?? throw new InvalidOperationException(
                               $"Class {classId} not found in extraction {extractionId}.");

        if (ClassLocked(stagingClass))
            throw new InvalidOperationException(
                $"Class '{stagingClass.Name}' (id {classId}) cannot be edited — it is already promoted, " +
                "rejected, or matched to an existing ontology class.");

        stagingClass.Properties = ValidateAndNormalizeProperties(properties);
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }

    /// <summary>Replaces a staged relationship's free-form properties. Same rules as class properties.</summary>
    public async Task<ExtractionStagingResponseDto> UpdateExtractionRelationshipProperties(
        long extractionId,
        long projectId,
        long relationshipId,
        string? properties)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingRelationship = await _latticeContext.ExtractionRelationships
                                      .FirstOrDefaultAsync(r => r.Id == relationshipId && r.ExtractionId == extractionId)
                                  ?? throw new InvalidOperationException(
                                      $"Relationship {relationshipId} not found in extraction {extractionId}.");

        if (RelationshipLocked(stagingRelationship))
            throw new InvalidOperationException(
                $"Relationship '{stagingRelationship.Name}' (id {relationshipId}) cannot be edited — it is " +
                "already promoted, rejected, or matched to an existing ontology relationship.");

        stagingRelationship.Properties = ValidateAndNormalizeProperties(properties);
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }

    /// <summary>
    ///     Replaces a staged record's attributes (reusing the existing <c>Attributes</c> column, which
    ///     already flows through to the promoted record's properties). Blocked once the record is
    ///     promoted, rejected, or already matched to an existing knowledge-graph record.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> UpdateExtractionRecordProperties(
        long extractionId,
        long projectId,
        long recordId,
        string? properties)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingRecord = await _latticeContext.ExtractionRecords
                                .FirstOrDefaultAsync(r => r.Id == recordId && r.ExtractionId == extractionId)
                            ?? throw new InvalidOperationException(
                                $"Record {recordId} not found in extraction {extractionId}.");

        if (RecordLocked(stagingRecord))
            throw new InvalidOperationException(
                $"Record '{stagingRecord.Name}' (id {recordId}) cannot be edited — it is already promoted, " +
                "rejected, or matched to an existing record.");

        stagingRecord.Attributes = ValidateAndNormalizeProperties(properties);
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }
    
    /// <summary>
    ///     Removes one or more inherited sensitivity labels from a staged record. Labels are seeded from
    ///     the extraction's source document when the record is first staged and can only be narrowed here
    ///     — a label id the record didn't already carry is rejected, since staged records can't be
    ///     assigned sensitivity labels that didn't come from their source. Blocked once the record is
    ///     promoted, rejected, or already matched to an existing knowledge-graph record.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> UpdateExtractionRecordLabels(
        long extractionId,
        long projectId,
        long recordId,
        List<long> labelIds)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingRecord = await _latticeContext.ExtractionRecords
                                .FirstOrDefaultAsync(r => r.Id == recordId && r.ExtractionId == extractionId)
                            ?? throw new InvalidOperationException(
                                $"Record {recordId} not found in extraction {extractionId}.");

        if (RecordLocked(stagingRecord))
            throw new InvalidOperationException(
                $"Record '{stagingRecord.Name}' (id {recordId}) cannot be edited — it is already promoted, " +
                "rejected, or matched to an existing record.");

        var currentLabelIds = DeserializeLabelIds(stagingRecord.LabelIds);
        var requestedLabelIds = (labelIds ?? []).Distinct().ToList();

        var notInherited = requestedLabelIds.Except(currentLabelIds).ToList();
        if (notInherited.Count > 0)
            throw new InvalidOperationException(
                "Cannot add sensitivity labels to a staged record — only removing an already-inherited " +
                $"label is allowed. Label id(s) {string.Join(", ", notInherited)} were not inherited from " +
                "the source record.");

        stagingRecord.LabelIds = SerializeLabelIds(requestedLabelIds);
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }
    
    /// <summary>
    ///     Replaces a staged edge's free-form properties. Edges have no "matched" concept, so the only
    ///     guard is that the edge isn't already promoted or rejected.
    /// </summary>
    public async Task<ExtractionStagingResponseDto> UpdateExtractionEdgeProperties(
        long extractionId,
        long projectId,
        long edgeId,
        string? properties)
    {
        var extraction = await LoadExtractionForEditing(extractionId, projectId);

        var stagingEdge = await _latticeContext.ExtractionEdges
                             .FirstOrDefaultAsync(e => e.Id == edgeId && e.ExtractionId == extractionId)
                         ?? throw new InvalidOperationException(
                             $"Edge {edgeId} not found in extraction {extractionId}.");

        if (EdgeLocked(stagingEdge))
            throw new InvalidOperationException(
                $"Edge (id {edgeId}) cannot be edited — it is already promoted or rejected.");

        stagingEdge.Properties = ValidateAndNormalizeProperties(properties);
        await _latticeContext.SaveChangesAsync();

        return await GetExtractionStaging(extraction);
    }
}