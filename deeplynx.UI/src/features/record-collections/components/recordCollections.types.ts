import {
  QueryRecordViewResponseDto,
  RecordResponseDto,
} from "@/shared/types/responseDTOs";

export type CollectionSortOption =
  | "updatedDesc"
  | "updatedAsc"
  | "alphabeticalAsc"
  | "alphabeticalDesc"
  | "recordCountDesc"
  | "recordCountAsc";

export type NewCollectionStep = "Records" | "Metadata" | "Modify" | "Review";

export type MetadataRow = {
  label: string;
  value: string;
};

export type FacetOption = {
  id?: number;
  label: string;
  count: number;
};

export type NewCollectionSelectedRecord = QueryRecordViewResponseDto & {
  fullRecord?: RecordResponseDto;
};

export type PendingRecordChanges = {
  added: number[];
  removed: number[];
};

export type SelectionState = "none" | "some" | "all";

export type RecordMutationStatus = "adding" | "removing";

export type RecordMutationStatusById = Record<number, RecordMutationStatus>;
