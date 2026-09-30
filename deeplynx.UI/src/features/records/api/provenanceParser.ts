import {
  ParsedProvenanceRecord,
  ProvenanceGraphNode,
} from "@/features/records/types/provenanceTypes";
import { ProvenanceRecordResponseDto } from "@/shared/types/responseDTOs";

/**
 * Parse a provenance record's JSON-LD string into the PROV-O graph nodes it describes.
 */
export function parseProvenanceGraph(provenanceJson: string): ProvenanceGraphNode[] {
  const parsed = JSON.parse(provenanceJson);

  const graph = (parsed as { "@graph"?: unknown })?.["@graph"];
  if (!Array.isArray(graph)) {
    throw new Error("Provenance record's JSON-LD document is missing a @graph array");
  }

  return graph as ProvenanceGraphNode[];
}

/**
 * Converts record to one with a parsed provenance graph.
 */
export function toParsedProvenanceRecord(
  dto: ProvenanceRecordResponseDto
): ParsedProvenanceRecord {
  return {
    ...dto,
    provenanceJson: parseProvenanceGraph(dto.provenanceJson),
  };
}
