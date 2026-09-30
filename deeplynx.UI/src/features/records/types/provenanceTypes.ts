import { ProvenanceRecordResponseDto } from "@/shared/types/responseDTOs";

/**
 * A single node in a W3C PROV-O JSON-LD graph (an entity, activity, or
 * agent). Every node has an @id and @type, plus namespaced properties
 * (nexus:*, prov:*) whose shape depends on the node's type - see
 * ProvenanceBusiness.BuildProvenanceRecord for the exact nodes emitted.
 */
export type ProvenanceGraphNode = {
  "@id": string;
  "@type": string;
} & Record<string, unknown>;

/**
 * A ProvenanceRecordResponseDto with provenanceJson parsed from its
 * JSON-LD string into the PROV-O graph nodes it describes (the @graph
 * array), rather than left as raw text.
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

/**
 * Thrown when the API returns a 404 (KeyNotFoundException) for a
 * provenance or historical-record lookup.
 */
export class ProvenanceRecordNotFoundError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "ProvenanceRecordNotFoundError";
  }
}

/**
 * Thrown for any other failed provenance or historical-record request
 * (e.g. a 500), or when a provenance record's JSON-LD can't be parsed.
 */
export class ProvenanceServiceError extends Error {
  constructor(
    message: string,
    public readonly status?: number
  ) {
    super(message);
    this.name = "ProvenanceServiceError";
  }
}
