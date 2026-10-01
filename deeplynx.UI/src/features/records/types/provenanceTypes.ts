import { ProvenanceRecordResponseDto } from "@/shared/types/responseDTOs";

/**
 * A single node in a W3C PROV-O JSON-LD graph.
 */
export type ProvenanceGraphNode = {
  "@id": string;
  "@type": string;
} & Record<string, unknown>;

/**
 * A ProvenanceRecordResponseDto with provenanceJson parsed from its
 * JSON-LD string into the PROV-O graph nodes it describes.
 */
export type ParsedProvenanceRecord = Omit<
  ProvenanceRecordResponseDto,
  "provenanceJson"
> & {
  provenanceJson: ProvenanceGraphNode[];
};

/** Result of fetching a record's full provenance history. */
export type ProvenanceHistoryResult = {
  message: string | null;
  records: ParsedProvenanceRecord[];
};
