using deeplynx.datalayer.Models;
using deeplynx.interfaces;
using deeplynx.models;

namespace deeplynx.business;

public partial class LatticeExtractionBusiness : ILatticeExtractionBusiness
{
    /// <summary>
    ///     Loads an extraction for a rename/properties edit, verifying it belongs to the project and is in
    ///     a status where staged items can still be changed (<see cref="ExtractionStatus.Complete"/> or
    ///     <see cref="ExtractionStatus.PartiallyPromoted"/>).
    /// </summary>
    private async Task<Extraction> LoadExtractionForEditing(long extractionId, long projectId)
    {
        var extraction = await _context.Extractions.FindAsync(extractionId)
                         ?? throw new InvalidOperationException($"Extraction {extractionId} not found.");
        EnsureExtractionInProject(extraction, projectId);

        if (extraction.Status != ExtractionStatus.Complete &&
            extraction.Status != ExtractionStatus.PartiallyPromoted)
            throw new InvalidOperationException(
                $"Extraction {extractionId} cannot be edited — status is '{extraction.Status}', " +
                $"expected '{ExtractionStatus.Complete}' or '{ExtractionStatus.PartiallyPromoted}'.");

        return extraction;
    }

    /// <summary>
    ///     A staged class is locked from editing once it's promoted, rejected, or already matched to an
    ///     existing ontology class — at that point it's no longer just a proposal.
    /// </summary>
    private static bool ClassLocked(ExtractionClass c) =>
        c.PromotedId.HasValue || c.Rejected || c.OntologyClassId.HasValue;

    /// <summary>Same rule as <see cref="ClassLocked"/>, for relationships.</summary>
    private static bool RelationshipLocked(ExtractionRelationship r) =>
        r.PromotedId.HasValue || r.Rejected || r.OntologyRelationshipId.HasValue;

    /// <summary>Same rule as <see cref="ClassLocked"/>, for records (matched = linked to an existing KG record).</summary>
    private static bool RecordLocked(ExtractionRecord r) =>
        r.PromotedId.HasValue || r.Rejected || r.DeeplynxRecordId.HasValue;

    /// <summary>
    ///     Edges have no "matched" concept, so the only lock conditions are promoted/rejected.
    /// </summary>
    private static bool EdgeLocked(ExtractionEdge e) =>
        e.PromotedId.HasValue || e.Rejected;
}