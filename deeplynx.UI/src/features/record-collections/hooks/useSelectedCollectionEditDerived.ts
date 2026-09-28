"use client";

import { useMemo } from "react";
import {
  QueryRecordViewResponseDto,
  RecordCollectionResponseDto,
  RecordResponseDto,
  SensitivityLabelsDto,
  TagResponseDto,
} from "@/shared/types/responseDTOs";

type Params = {
  selectedCollectionDraft: RecordCollectionResponseDto | null;
  availableLabels: SensitivityLabelsDto[];
  availableTags: TagResponseDto[];
  selectedCollectionLabelSearchTerm: string;
  selectedCollectionTagSearchTerm: string;
  recordSearchTerm: string;
  recordSearchResults: QueryRecordViewResponseDto[];
  collectionRecords: RecordResponseDto[];
};

export function useSelectedCollectionEditDerived({
  selectedCollectionDraft,
  availableLabels,
  availableTags,
  selectedCollectionLabelSearchTerm,
  selectedCollectionTagSearchTerm,
  recordSearchTerm,
  recordSearchResults,
  collectionRecords,
}: Params) {
  const unattachedLabels = useMemo(() => {
    const attachedIds = new Set(
      selectedCollectionDraft?.sensitivityLabels?.map((label) => label.id) ?? [],
    );
    return availableLabels.filter((label) => !attachedIds.has(label.id));
  }, [availableLabels, selectedCollectionDraft?.sensitivityLabels]);

  const unattachedTags = useMemo(() => {
    const attachedIds = new Set(selectedCollectionDraft?.tags?.map((tag) => tag.id) ?? []);
    return availableTags.filter((tag) => !attachedIds.has(tag.id));
  }, [availableTags, selectedCollectionDraft?.tags]);

  const filteredSelectedCollectionLabelOptions = useMemo(() => {
    const query = selectedCollectionLabelSearchTerm.trim().toLowerCase();
    return unattachedLabels.filter((label) =>
      label.name.toLowerCase().includes(query),
    );
  }, [selectedCollectionLabelSearchTerm, unattachedLabels]);

  const filteredSelectedCollectionTagOptions = useMemo(() => {
    const query = selectedCollectionTagSearchTerm.trim().toLowerCase();
    return unattachedTags.filter((tag) => tag.name.toLowerCase().includes(query));
  }, [selectedCollectionTagSearchTerm, unattachedTags]);

  const canAddTypedSelectedCollectionLabel =
    selectedCollectionLabelSearchTerm.trim().length > 0 &&
    !(selectedCollectionDraft?.sensitivityLabels ?? []).some(
      (label) =>
        label.name.toLowerCase() ===
        selectedCollectionLabelSearchTerm.trim().toLowerCase(),
    );

  const canAddTypedSelectedCollectionTag =
    selectedCollectionTagSearchTerm.trim().length > 0 &&
    !(selectedCollectionDraft?.tags ?? []).some(
      (tag) =>
        tag.name.toLowerCase() === selectedCollectionTagSearchTerm.trim().toLowerCase(),
    );

  const addableRecordResults = useMemo(() => {
    const recordsArray = Array.isArray(collectionRecords) ? collectionRecords : [];
    const existingIds = new Set(
      recordsArray
        .map((record) => record.id)
        .filter((id): id is number => typeof id === "number"),
    );

    const searchResultsArray = Array.isArray(recordSearchResults) ? recordSearchResults : [];
    return searchResultsArray.filter(
      (record) => typeof record.id === "number" && !existingIds.has(record.id),
    );
  }, [collectionRecords, recordSearchResults]);

  const collectionRecordIds = useMemo(() => {
    const recordsArray = Array.isArray(collectionRecords) ? collectionRecords : [];
    return new Set(
      recordsArray
        .map(record => record.id)
        .filter((id): id is number => typeof id === "number"),
    );
  }, [collectionRecords]);

  const isShowingRecordSearchResults =
    recordSearchTerm.trim().length > 0 || recordSearchResults.length > 0;

  const editRecordResults = useMemo(
    () =>
      isShowingRecordSearchResults ? recordSearchResults : collectionRecords,
    [collectionRecords, isShowingRecordSearchResults, recordSearchResults],
  );

  return {
    filteredSelectedCollectionLabelOptions,
    filteredSelectedCollectionTagOptions,
    canAddTypedSelectedCollectionLabel,
    canAddTypedSelectedCollectionTag,
    addableRecordResults,
    collectionRecordIds,
    isShowingRecordSearchResults,
    editRecordResults,
  };
}

export type SelectedCollectionEditDerivedState = ReturnType<
  typeof useSelectedCollectionEditDerived
>;
