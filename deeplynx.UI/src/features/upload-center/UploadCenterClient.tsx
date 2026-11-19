"use client";

import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import {
  cancelChunkedUpload,
  cancelCurrentUpload,
  CHUNK_THRESHOLD,
  uploadFile,
} from "@/features/upload-center/api/fileUploadServices";
import { getAllClasses } from "@/shared/api/classServices";
import { updateFile } from "@/shared/api/fileServices";
import { uploadBulkMetadata } from "@/features/upload-center/api/metadataService";
import { getAllRecords } from "@/shared/api/recordServices";
import { getAllTags } from "@/shared/api/tagServices";
import { getAllSensitivityLabelsProject } from "@/shared/api/sensitivityLabelsServices";
import { parseBackendErrors } from "@/shared/lib/errorParser";
import { createUploadToastManager } from "@/features/upload-center/lib/uploadToastManager";
import { paths } from "@/core/router/paths";
import { useEffect, useMemo, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import toast from "react-hot-toast";
import { useBulkUploadState } from "./hooks/useBulkUploadState";
import { useProjectResources } from "./hooks/useProjectResources";
import { useUploadState } from "./hooks/useUploadState";
import {
  ArrowUpOnSquareStackIcon,
  DocumentIcon,
} from "@heroicons/react/24/outline";
import type {
  ExistingFile,
  FileMetadata,
  UploadProgressEvent,
} from "@/shared/types/types";
import type {
  ClassResponseDto,
  SensitivityLabelsDto,
  TagResponseDto,
} from "@/shared/types/responseDTOs";
import AddTagModal from "@/features/records/components/AddTagModal";
import NameMultiSelect from "./components/NameMultiSelect";
import CollapsibleStepCard from "./components/CollapsibleStepCard";
import KeyValueEditor, {
  keyValuePairsToProperties,
  mergeKeyValuePairs,
  parseKeyValueJson,
} from "./components/KeyValueEditor";
import BulkRecordsTable from "./components/BulkRecordsTable";
import BulkUploadSection from "./components/BulkUploadSection";
import {
  createEmptyRecordRow,
  isRecordRowBlank,
  recordRowsToBulkRecords,
  validateRecordRows,
  type RecordRow,
} from "./lib/recordRows";
import FileUploadSection from "./components/FileUploadSection";
import ProjectResourceSelectors from "./components/ProjectResourceSelectors";
import MetadataTemplateDownload from "./components/MetadataTemplateDownload";
import RecordFieldsCard, {
  EMPTY_RECORD_FIELDS,
  isRecordFieldsComplete,
  type RecordFields,
} from "./components/MetadataRecordFields";

const MAX_CONCURRENT_FILE_UPLOADS = 5;
const MULTI_FILE_PROGRESS_TOAST_THRESHOLD = 30;

function mapRecordToExistingFile(record: {
  id?: number | string | null;
  name?: string | null;
  description?: string | null;
  lastUpdatedAt?: string | null;
  lastUpdatedBy?: string | number | null;
  dataSourceName?: string | null;
}): ExistingFile | null {
  if (record.id == null) return null;
  return {
    id: String(record.id),
    name: record.name?.trim() || String(record.id),
    description: record.description ?? undefined,
    lastUpdate: record.lastUpdatedAt ?? undefined,
    updatedBy: String(record.lastUpdatedBy) ?? undefined,
    dataSource: record.dataSourceName ?? undefined,
  };
}

function dedupeExistingFiles(files: ExistingFile[]): ExistingFile[] {
  const map = new Map<string, ExistingFile>();
  for (const file of files) {
    map.set(String(file.id), file);
  }
  return Array.from(map.values());
}

function interpolate(
  template: string,
  values: Record<string, string | number>,
): string {
  return Object.entries(values).reduce(
    (result, [key, value]) => result.replace(`{${key}}`, String(value)),
    template,
  );
}

export default function UploadCenterClient() {
  const { t } = useLanguage();
  const router = useRouter();
  const { organization } = useOrganizationSession();
  const { project: sessionProject, hasLoaded: hasLoadedProjectSession } =
    useProjectSession();
  const organizationId = organization?.organizationId;
  const numericOrganizationId =
    organizationId !== undefined ? Number(organizationId) : undefined;
  const fileTransferDisabled = !!organization?.disableFileTransfer;

  const fileUploadState = useUploadState();
  const bulkUploadState = useBulkUploadState();
  const projectResources = useProjectResources(numericOrganizationId);
  const uploadToastManager = useMemo(() => createUploadToastManager(), []);
  const { setTargetFileId } = fileUploadState;
  const {
    projectId,
    dataSourceId,
    objectStorageId,
    projects,
    dataSources,
    setProjectId,
  } = projectResources;
  const selectedFiles = fileUploadState.selectedFiles;
  const [availableFiles, setAvailableFiles] = useState<ExistingFile[]>([]);
  const [availableClasses, setAvailableClasses] = useState<ClassResponseDto[]>(
    [],
  );
  const [isLoadingClasses, setIsLoadingClasses] = useState(false);
  const [availableTags, setAvailableTags] = useState<TagResponseDto[]>([]);
  const [availableLabels, setAvailableLabels] = useState<
    SensitivityLabelsDto[]
  >([]);
  const [isLoadingTagsAndLabels, setIsLoadingTagsAndLabels] = useState(false);
  const [isTagModalOpen, setIsTagModalOpen] = useState(false);
  // Rows of the Records table (bulk mode); each row becomes one new record.
  const [recordRows, setRecordRows] = useState<RecordRow[]>(() => [
    createEmptyRecordRow(),
  ]);
  const [isUploadingRecordRows, setIsUploadingRecordRows] = useState(false);
  const [recordRowBackendErrors, setRecordRowBackendErrors] = useState<
    { message: string; suggestion?: string }[]
  >([]);
  const [recordFieldsByIndex, setRecordFieldsByIndex] = useState<
    Record<number, RecordFields>
  >({});
  const [activeFileIndex, setActiveFileIndex] = useState(0);

  // Keep the active file valid when files are removed or cleared.
  useEffect(() => {
    if (selectedFiles.length === 0) {
      setRecordFieldsByIndex({});
      setActiveFileIndex(0);
    } else if (activeFileIndex > selectedFiles.length - 1) {
      setActiveFileIndex(selectedFiles.length - 1);
    }
  }, [selectedFiles.length, activeFileIndex]);

  // Per-file record fields are keyed by index, so they must shift with the files.
  const handleRemoveFile = (idx: number) => {
    fileUploadState.removeAt(idx);
    setRecordFieldsByIndex((prev) => {
      const next: Record<number, RecordFields> = {};
      Object.entries(prev).forEach(([key, fields]) => {
        const i = Number(key);
        if (i < idx) next[i] = fields;
        if (i > idx) next[i - 1] = fields;
      });
      return next;
    });
    setActiveFileIndex((prev) => (prev > idx ? prev - 1 : prev));
  };

  const activeRecordFields =
    recordFieldsByIndex[activeFileIndex] ?? {
      ...EMPTY_RECORD_FIELDS,
      name: selectedFiles[activeFileIndex]?.name ?? "",
    };

  useEffect(() => {
    if (!organizationId || !projectId) {
      setAvailableFiles([]);
      return;
    }

    let cancelled = false;
    (async () => {
      try {
        const { items: records } = await getAllRecords(
          Number(organizationId),
          Number(projectId),
          { hideArchived: true },
        );
        if (cancelled) return;

        const mapped = dedupeExistingFiles(
          records
            .map((record) => mapRecordToExistingFile(record))
            .filter((record): record is ExistingFile => record !== null),
        );
        setAvailableFiles(mapped);
      } catch (error) {
        console.error("Error loading records for update picker:", error);
        if (!cancelled) setAvailableFiles([]);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [organizationId, projectId]);

  useEffect(() => {
    if (!projectId) {
      setAvailableClasses([]);
      setIsLoadingClasses(false);
      return;
    }

    let cancelled = false;
    setIsLoadingClasses(true);

    (async () => {
      try {
        const { items: classes } = await getAllClasses(Number(projectId), true);
        if (cancelled) return;
        setAvailableClasses(classes);
      } catch (error) {
        console.error("Error loading classes for metadata helper:", error);
        if (!cancelled) setAvailableClasses([]);
      } finally {
        if (!cancelled) setIsLoadingClasses(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [projectId]);

  useEffect(() => {
    if (!projectId) {
      setAvailableTags([]);
      setAvailableLabels([]);
      setIsLoadingTagsAndLabels(false);
      return;
    }

    let cancelled = false;
    setIsLoadingTagsAndLabels(true);

    (async () => {
      const [tagsResult, labelsResult] = await Promise.allSettled([
        getAllTags(Number(projectId), true),
        getAllSensitivityLabelsProject(Number(projectId), true),
      ]);
      if (cancelled) return;

      if (tagsResult.status === "fulfilled") {
        setAvailableTags(tagsResult.value.items);
      } else {
        console.error("Error loading tags for upload:", tagsResult.reason);
        setAvailableTags([]);
      }
      if (labelsResult.status === "fulfilled") {
        setAvailableLabels(labelsResult.value);
      } else {
        console.error(
          "Error loading sensitivity labels for upload:",
          labelsResult.reason,
        );
        setAvailableLabels([]);
      }
      setIsLoadingTagsAndLabels(false);
    })();

    return () => {
      cancelled = true;
    };
  }, [projectId]);

  useEffect(() => {
    if (projectId) return;
    if (!hasLoadedProjectSession) return;

    const sessionProjectId = sessionProject?.projectId;
    if (!sessionProjectId) return;

    const sessionProjectIdString = String(sessionProjectId);
    const existsInProjects = projects.some(
      (project) => String(project.id) === sessionProjectIdString,
    );
    if (existsInProjects) {
      setProjectId(sessionProjectIdString);
    }
  }, [
    projectId,
    hasLoadedProjectSession,
    sessionProject,
    projects,
    setProjectId,
  ]);

  // Steps 2-4 describe the attached file(s), so they stay hidden until one is attached.
  // Bulk mode has no steps: its project/data source selectors live in the Bulk Metadata card.
  const hasAttachedFiles =
    fileUploadState.uploadMode === "file" && selectedFiles.length > 0;

  const needsTarget =
    fileUploadState.uploadType === "version" ||
    fileUploadState.uploadType === "properties";
  const selectedMetadata = selectedFiles.map(
    (_, idx) => fileUploadState.filesMetadata[idx] ?? {},
  );
  const hasUpdateRecordsMissingTarget = selectedMetadata.some(
    (metadata) =>
      (metadata.recordMode ?? "new") === "update" && !metadata.targetRecordId,
  );

  // Every file needs its required record details (just the name, which is prefilled
  // from the file name for files the user hasn't opened yet).
  const firstFileMissingRequiredIndex = selectedFiles.findIndex((file, idx) => {
    if ((fileUploadState.filesMetadata[idx]?.recordMode ?? "new") === "update") {
      return false;
    }
    const fields = recordFieldsByIndex[idx] ?? {
      ...EMPTY_RECORD_FIELDS,
      name: file.name,
    };
    return !isRecordFieldsComplete(fields);
  });
  const hasFileMissingRequiredFields = firstFileMissingRequiredIndex !== -1;

  const canUpload =
    !fileTransferDisabled &&
    !hasFileMissingRequiredFields &&
    selectedFiles.length > 0 &&
    !!projectId &&
    !!dataSourceId &&
    !!objectStorageId &&
    !hasUpdateRecordsMissingTarget &&
    (!needsTarget || !!fileUploadState.targetFileId);

  // Imports a flat JSON file of key/value pairs into the active file's Step 4 rows, for
  // people who would rather not type them row by row. The rows stay editable afterwards.
  const metadataJsonInputRef = useRef<HTMLInputElement>(null);
  const handleMetadataJsonImport = async (file: File | undefined) => {
    if (metadataJsonInputRef.current) metadataJsonInputRef.current.value = "";
    if (!file) return;

    if (!file.name.toLowerCase().endsWith(".json")) {
      toast.error(t.translations.METADATA_FILE_JSON_ONLY);
      return;
    }

    const result = parseKeyValueJson(await file.text());
    if (!result.ok) {
      toast.error(
        result.reason === "nestedValue"
          ? interpolate(t.translations.UPLOAD_CENTER_IMPORT_JSON_NESTED, {
              key: result.key,
            })
          : t.translations.METADATA_FILE_INVALID_JSON_OBJECT,
      );
      return;
    }

    setRecordFieldsByIndex((prev) => {
      const current =
        prev[activeFileIndex] ?? {
          ...EMPTY_RECORD_FIELDS,
          name: selectedFiles[activeFileIndex]?.name ?? "",
        };
      return {
        ...prev,
        [activeFileIndex]: {
          ...current,
          metadataPairs: mergeKeyValuePairs(
            current.metadataPairs,
            result.pairs,
          ),
        },
      };
    });
    toast.success(
      interpolate(t.translations.UPLOAD_CENTER_IMPORT_JSON_SUCCESS, {
        count: result.pairs.length,
        name: file.name,
      }),
    );
  };

  // Clicking Upload while something required is missing jumps to the first missing field
  // (page order: project, data source, storage, then each file's name) rather than
  // leaving a dead button. The focus happens in the effect once the right file is showing.
  const [pendingFocus, setPendingFocus] = useState<{
    field: string;
    nonce: number;
  } | null>(null);

  const focusFirstMissingRequiredField = () => {
    let field: string | null = null;
    if (!projectId) field = "project";
    else if (!dataSourceId) field = "dataSource";
    else if (!objectStorageId) field = "storage";
    else if (firstFileMissingRequiredIndex !== -1) {
      field = "name";
      setActiveFileIndex(firstFileMissingRequiredIndex);
    }

    if (field) {
      toast.error(t.translations.UPLOAD_CENTER_REQUIRED_FIELD_MISSING);
      setPendingFocus({ field, nonce: Date.now() });
    } else if (hasUpdateRecordsMissingTarget) {
      toast.error(t.translations.PLEASE_SELECT_RECORD_TO_UPDATE);
    } else if (needsTarget && !fileUploadState.targetFileId) {
      toast.error(t.translations.SELECT_EXISTING_FILE);
    }
  };

  useEffect(() => {
    if (!pendingFocus) return;
    const element = document.querySelector<HTMLElement>(
      `[data-upload-field="${pendingFocus.field}"]`,
    );
    setPendingFocus(null);
    if (!element) return;
    element.scrollIntoView({ behavior: "smooth", block: "center" });
    element.focus({ preventScroll: true });
  }, [pendingFocus]);

  // Clear target file when not needed
  useEffect(() => {
    if (!needsTarget) setTargetFileId("");
  }, [needsTarget, setTargetFileId]);

  // Follow-up links for the upload success toasts. router.push is passed through so
  // the toast (rendered outside <RouterProvider />) can still navigate client-side.
  const recordToastLink = (recordId: number | string) => ({
    href: paths.record({
      orgId: organizationId ?? "",
      projectId,
      recordId,
    }),
    label: t.translations.VIEW_RECORD,
    onNavigate: router.push,
  });

  const projectDashboardToastLink = () => ({
    href: paths.project({ orgId: organizationId ?? "", projectId }),
    label: t.translations.VIEW_PROJECT_DASHBOARD,
    onNavigate: router.push,
  });

  // Translated messages used to turn raw backend errors into friendly ones.
  const backendErrorMessages = {
        objectStorageIdNotFoundInProject:
          t.translations.OBJECT_STORAGE_ID_NOT_FOUND_IN_PROJECT,
        objectStorageIdNotFoundSuggestion:
          t.translations.OBJECT_STORAGE_ID_NOT_FOUND_IN_PROJECT_SUGGESTION,
        originalIdAlreadyInUse: t.translations.ORIGINAL_ID_ALREADY_IN_USE,
        originalIdAlreadyInUseSuggestion:
          t.translations.ORIGINAL_ID_ALREADY_IN_USE_SUGGESTION,
        classIdClassNameMismatch:
          t.translations.CLASS_ID_AND_CLASS_NAME_DO_NOT_MATCH,
        classIdClassNameMismatchSuggestion:
          t.translations.CLASS_ID_AND_CLASS_NAME_MISMATCH_SUGGESTION,
        classIdNotFoundInProject:
          t.translations.CLASS_ID_DOES_NOT_EXIST_IN_PROJECT,
        classIdNotFoundSuggestion:
          t.translations.CLASS_ID_NOT_FOUND_IN_PROJECT_SUGGESTION,
        jsonDepthExceeded:
          t.translations.JSON_DEPTH_EXCEEDED,
        jsonDepthExceededSuggestion:
          t.translations.JSON_DEPTH_EXCEEDED_SUGGESTION,
        duplicateSuggestion: t.translations.DUPLICATE_RECORD_SUGGESTION,
        permissionSuggestion: t.translations.PERMISSION_REQUIRED_SUGGESTION,
        validationSuggestion: t.translations.VALIDATION_ERROR_SUGGESTION,
        relationshipSuggestion:
          t.translations.RELATIONSHIP_ID_NOT_FOUND_SUGGESTION,
        invalidSelectedDataSource: t.translations.INVALID_SELECTED_DATA_SOURCE,
        invalidSelectedDataSourceSuggestion:
          t.translations.INVALID_SELECTED_DATA_SOURCE_SUGGESTION,
  };

  // A row's class, storage, tags and labels belong to one project, so switching projects
  // clears them rather than sending ids from the old project.
  useEffect(() => {
    setRecordRows((rows) =>
      rows.map((row) => ({
        ...row,
        classId: "",
        objectStorageId: "",
        tags: [],
        labels: [],
      })),
    );
  }, [projectId]);

  const recordRowErrors = validateRecordRows(recordRows);
  const filledRecordRowCount = recordRows.filter(
    (row) => !isRecordRowBlank(row),
  ).length;
  const canUploadRecordRows =
    !fileTransferDisabled &&
    !isUploadingRecordRows &&
    !!projectId &&
    !!dataSourceId &&
    filledRecordRowCount > 0 &&
    recordRowErrors.length === 0;

  const handleRecordRowsUpload = async () => {
    if (!canUploadRecordRows || !organizationId) return;

    setIsUploadingRecordRows(true);
    setRecordRowBackendErrors([]);
    try {
      const records = recordRowsToBulkRecords(recordRows, {
        projectId: Number(projectId),
        dataSourceId: Number(dataSourceId),
        organizationId: Number(organizationId),
        defaultObjectStorageId: objectStorageId
          ? Number(objectStorageId)
          : undefined,
      });
      await uploadBulkMetadata(
        Number(organizationId),
        Number(projectId),
        Number(dataSourceId),
        records,
      );
      uploadToastManager.successWithLink(
        interpolate(t.translations.BULK_UPLOAD_SUCCESS_WITH_COUNT, {
          count: records.length,
        }),
        projectDashboardToastLink(),
      );
      setRecordRows([createEmptyRecordRow()]);
    } catch (error: unknown) {
      console.error("Record rows upload error:", error);
      const errorMessages = extractErrorMessages(
        error,
        t.translations.UNKNOWN_ERROR_OCCURRED,
        t.translations.UNKNOWN_ERROR,
      );
      setRecordRowBackendErrors(
        parseBackendErrors(errorMessages, backendErrorMessages).map(
          ({ message, suggestion }) => ({ message, suggestion }),
        ),
      );
      toast.error(
        t.translations.UPLOAD_FAILED_PLEASE_CHECK_ERROR_DETAILS_BELOW,
      );
    } finally {
      setIsUploadingRecordRows(false);
    }
  };

  // Everything the user entered in Steps 2-4 for a file. Tags are sent by name and
  // labels by id, so the selected label names are mapped back to ids. Empty values are
  // left out so they don't override the file card's name/description.
  const getRecordDetailsForFile = (fileIndex: number) => {
    const fields = recordFieldsByIndex[fileIndex];
    const labelNames = fields?.labels ?? [];
    const name = fields?.name.trim();
    const description = fields?.description.trim();
    const originalId = fields?.originalId.trim();
    const classId = fields?.classId ? Number(fields.classId) : undefined;
    return {
      ...(name && { name }),
      ...(description && { description }),
      ...(originalId && { originalId }),
      ...(classId != null && !Number.isNaN(classId) && { classId }),
      properties: keyValuePairsToProperties(fields?.metadataPairs ?? []),
      embed: fields?.aiChatEnabled ?? false,
      tags: fields?.tags ?? [],
      sensitivityLabelIds: availableLabels
        .filter((label) => labelNames.includes(label.name))
        .map((label) => label.id),
    };
  };

  const handleFileUpload = async () => {
    if (fileTransferDisabled) return;
    if (!organizationId || !projectId || selectedFiles.length === 0) {
      toast.error(t.translations.SELECT_A_PROJECT_AND_AT_LEAST_ONE_FILE);
      return;
    }

    fileUploadState.cleanUploadError(0);
    fileUploadState.setIsUploading(true);
    fileUploadState.setUploadProgress(null);

    let latestProgress: UploadProgressEvent | null = null;
    let cancelling = false;
    const selectedSingleFile = selectedFiles[0];
    const selectedMetadata = fileUploadState.filesMetadata[0];
    const showChunkedProgressToast =
      selectedFiles.length === 1 &&
      !!selectedSingleFile &&
      selectedMetadata?.recordMode !== "update" &&
      selectedSingleFile.size > CHUNK_THRESHOLD;
    const uploadContext = {
      organizationId,
      projectId,
      dataSourceId,
      objectStorageId,
    };
    const getUploadErrorMessage = (error: unknown) => {
      const errorMessages = extractErrorMessages(
        error,
        t.translations.UNKNOWN_ERROR_OCCURRED,
        t.translations.UNKNOWN_ERROR,
      );
      const [parsedError] = parseBackendErrors(errorMessages, backendErrorMessages);

      return parsedError
        ? parsedError.suggestion
          ? `${parsedError.message} ${parsedError.suggestion}`
          : parsedError.message
        : t.translations.UPLOAD_FAILED_SEE_CONSOLE_FOR_DETAILS;
    };

    if (showChunkedProgressToast) {
      uploadToastManager.show({
        title: t.translations.UPLOADING_FILE,
        message: t.translations.PREPARING_UPLOAD,
      });
    }

    const showProgressToast = (progress: UploadProgressEvent) => {
      uploadToastManager.show({
        title: t.translations.UPLOADING_FILE,
        message: t.translations.PREPARING_UPLOAD,
        percent: progress.percentComplete,
        bytesUploaded: progress.bytesUploaded,
        totalBytes: progress.totalBytes,
        speedBytesPerSec: progress.speedBytesPerSec,
        isFinalizing: progress.isFinalizing,
        isCancelling: cancelling,
        onCancel: progress.uploadId && !progress.isFinalizing ? cancelFromToast : undefined,
        cancelDisabled: cancelling,
      });
    };

    const cancelFromToast = async () => {
      if (cancelling) return;
      if (!latestProgress?.uploadId) return;

      cancelling = true;
      showProgressToast(latestProgress);
      cancelCurrentUpload();

      try {
        await cancelChunkedUpload({
          ...uploadContext,
          uploadId: latestProgress.uploadId,
        });
      } catch (err) {
        console.error("Failed to cleanup cancelled upload:", err);
      }
    };

    try {
      if (selectedFiles.length > 1) {
        const shouldShowMultiFileProgressToast =
          selectedFiles.length >= MULTI_FILE_PROGRESS_TOAST_THRESHOLD;
        const results: PromiseSettledResult<unknown>[] = Array(
          selectedFiles.length,
        );
        let completed = 0;
        let succeeded = 0;
        let failed = 0;
        let nextFileIndex = 0;

        if (shouldShowMultiFileProgressToast) {
          uploadToastManager.show({
            title: t.translations.UPLOADING_FILES,
            message: `0 / ${selectedFiles.length} ${t.translations.FILES_LABEL}`,
            percent: 0,
          });
        }

        const uploadWorker = async (): Promise<void> => {
          while (true) {
            const currentIndex = nextFileIndex++;
            if (currentIndex >= selectedFiles.length) return;

            const file = selectedFiles[currentIndex];
            const metadata = fileUploadState.filesMetadata[currentIndex] ?? {};
            fileUploadState.cleanUploadError(currentIndex);
            try {
              if ((metadata.recordMode ?? "new") === "update") {
                if (!metadata.targetRecordId) {
                  throw new Error(t.translations.PLEASE_SELECT_RECORD_TO_UPDATE);
                }
                const value = await updateFile(
                  Number(organizationId),
                  Number(projectId),
                  Number(metadata.targetRecordId),
                  file,
                );
                results[currentIndex] = { status: "fulfilled", value };
              } else {
                const value = await uploadFile({
                  ...uploadContext,
                  file,
                  name: metadata.name || file.name,
                  description: metadata.description || "",
                  metadataFile: metadata.metadataFile,
                  ...getRecordDetailsForFile(currentIndex),
                });
                results[currentIndex] = { status: "fulfilled", value };
              }
              succeeded += 1;
            } catch (reason) {
              fileUploadState.setUploadError(
                currentIndex,
                getUploadErrorMessage(reason),
              );
              results[currentIndex] = { status: "rejected", reason };
              failed += 1;
            } finally {
              completed += 1;
              if (shouldShowMultiFileProgressToast) {
                uploadToastManager.show({
                  title: t.translations.UPLOADING_FILES,
                  message: `${completed} / ${selectedFiles.length} ${t.translations.FILES_LABEL}`,
                  percent: (completed / selectedFiles.length) * 100,
                });
              }
            }
          }
        };

        const workers = Array.from(
          {
            length: Math.min(MAX_CONCURRENT_FILE_UPLOADS, selectedFiles.length),
          },
          () => uploadWorker(),
        );
        await Promise.all(workers);

        if (failed) {
          const failedFiles: File[] = [];
          const failedMetadata: Record<number, FileMetadata> = {};
          const failedErrors: Record<number, string> = {};
          const failedRecordFields: Record<number, RecordFields> = {};

          results.forEach((results, originalIndex) => {
            if (results?.status !== "rejected") return;

            const nextIndex = failedFiles.length;
            failedFiles.push(selectedFiles[originalIndex]);
            if (recordFieldsByIndex[originalIndex]) {
              failedRecordFields[nextIndex] = recordFieldsByIndex[originalIndex];
            }

            const metadata = fileUploadState.filesMetadata[originalIndex];
            if (metadata) {
              failedMetadata[nextIndex] = metadata;
            }

            const error = fileUploadState.uploadErrorByFileIndex[originalIndex];
            if (error) {
              failedErrors[nextIndex] = error;
            }
          });

          fileUploadState.setSelectedFiles(failedFiles);
          setRecordFieldsByIndex(failedRecordFields);
          setActiveFileIndex(0);
          fileUploadState.setAllFilesMetadata(failedMetadata);
          fileUploadState.setAllUploadErrors(failedErrors);

          uploadToastManager.error(
            t.translations.SOME_UPLOADS_FAILED_CHECK_FILE_CARDS,
          );

          return;
        }

        uploadToastManager.successWithLink(
          interpolate(t.translations.UPLOAD_BATCH_SUCCESS, {
            success: succeeded,
          }),
          projectDashboardToastLink(),
        );

        fileUploadState.resetFileUpload();

        return;
      }

      const file = selectedFiles[0];
      const metadata = fileUploadState.filesMetadata[0] ?? {};
      fileUploadState.cleanUploadError(0);

      if ((metadata.recordMode ?? "new") === "update") {
        if (!metadata.targetRecordId) {
          toast.error(t.translations.PLEASE_SELECT_RECORD_TO_UPDATE);
          return;
        }
        const updatedRecord = await updateFile(
          Number(organizationId),
          Number(projectId),
          Number(metadata.targetRecordId),
          file,
          metadata.metadataFile
        );
        uploadToastManager.successWithLink(
          t.translations.RECORD_FILE_UPDATED_SUCCESSFULLY,
          recordToastLink(updatedRecord?.id ?? metadata.targetRecordId),
        );
      } else {
        const createdRecord = await uploadFile({
          ...uploadContext,
          file,
          name: metadata.name || file.name,
          description: metadata.description || "",
          metadataFile: metadata.metadataFile,
          ...getRecordDetailsForFile(0),
          onProgress: (progress) => {
            latestProgress = progress;
            fileUploadState.setUploadProgress(progress);
            if (showChunkedProgressToast) showProgressToast(progress);
          },
        });

        // The link needs the new record's id; fall back to a plain toast without it.
        if (createdRecord?.id != null) {
          uploadToastManager.successWithLink(
            t.translations.FILE_UPLOADED_SUCCESSFULLY,
            recordToastLink(createdRecord.id),
          );
        } else {
          uploadToastManager.success(t.translations.FILE_UPLOADED_SUCCESSFULLY);
        }
      }

      fileUploadState.resetFileUpload();
    } catch (err) {
      if (err instanceof DOMException && err.name === "AbortError") {
        uploadToastManager.message(t.translations.UPLOAD_CANCELLED);
      } else {
        console.error("Upload error:", err);
        fileUploadState.setUploadError(0, getUploadErrorMessage(err));
        uploadToastManager.error(t.translations.UPLOAD_FAILED_CHECK_FILE_CARD);
      }
      fileUploadState.setUploadProgress(null);
    } finally {
      fileUploadState.setIsUploading(false);
    }
  };

  const handleBulkUpload = async () => {
    if (fileTransferDisabled) return;
    if (
      !bulkUploadState.validationResult ||
      !bulkUploadState.validationResult.isValid
    ) {
      toast.error(t.translations.PLEASE_FIX_VALIDATION_ERRORS_BEFORE_UPLOADING);
      return;
    }

    if (!projectId || !dataSourceId) {
      toast.error(t.translations.PLEASE_SELECT_PROJECT_AND_DATASOURCE);
      return;
    }

    if (!organizationId) {
      toast.error(t.translations.ORGANIZATION_NOT_FOUND);
      return;
    }

    bulkUploadState.setIsUploading(true);
    bulkUploadState.setBackendErrors([]);
    bulkUploadState.setUploadProgress(0);
    let progressInterval: ReturnType<typeof setInterval> | null = null;

    try {
      progressInterval = setInterval(() => {
        bulkUploadState.setUploadProgress((prev) => {
          if (prev >= 90) return prev;
          return prev + 10;
        });
      }, 200);

      await uploadBulkMetadata(
        Number(organizationId),
        Number(projectId),
        Number(dataSourceId),
        bulkUploadState.validationResult.validRecords,
      );

      bulkUploadState.setUploadProgress(100);
      await new Promise((resolve) => setTimeout(resolve, 500));

      uploadToastManager.successWithLink(
        interpolate(t.translations.BULK_UPLOAD_SUCCESS_WITH_COUNT, {
          count: bulkUploadState.validationResult.validCount,
        }),
        projectDashboardToastLink(),
      );

      bulkUploadState.resetBulkUpload();
    } catch (error: unknown) {
      console.error("Upload error:", error);

      bulkUploadState.setUploadProgress(0);
      const errorMessages = extractErrorMessages(
        error,
        t.translations.UNKNOWN_ERROR_OCCURRED,
        t.translations.UNKNOWN_ERROR,
      );
      const parsedErrors = parseBackendErrors(errorMessages, backendErrorMessages);
      bulkUploadState.setBackendErrors(parsedErrors);

      toast.error(
        t.translations.UPLOAD_FAILED_PLEASE_CHECK_ERROR_DETAILS_BELOW,
      );
    } finally {
      if (progressInterval) {
        clearInterval(progressInterval);
      }
      bulkUploadState.setIsUploading(false);
    }
  };

  if (fileTransferDisabled) {
    return (
      <main className="min-h-screen">
        <section className="border-b border-base-300/50 bg-base-100">
          <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                {t.translations.UPLOAD_MODE}
              </p>
              <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                {t.translations.UPLOAD_CENTER}
              </h1>
            </div>
          </div>
        </section>
        <section className="mx-auto flex w-full max-w-7xl flex-col gap-6 px-3 py-5 sm:px-6 lg:px-8">
          <div className="mx-auto w-full max-w-5xl">
            <div className="card border border-base-300/50 bg-card-surface shadow-sm">
              <div className="card-body items-center text-center gap-2 py-12">
                <DocumentIcon className="size-10 text-base-content/40" />
                <h2 className="text-lg font-semibold text-base-content">
                  {t.translations.UPLOAD_CENTER_DISABLED}
                </h2>
                <p className="max-w-md text-sm text-base-content/70">
                  {t.translations.UPLOAD_CENTER_DISABLED_DETAIL}
                </p>
              </div>
            </div>
          </div>
        </section>
      </main>
    );
  }

  useEffect(() => {
    let cancelling = false;

    const handleCancelUpload = async () => {
      if (cancelling) return;
      cancelling = true;

      const latestProgress = fileUploadState.uploadProgress;
      if (latestProgress?.uploadId) {
        try {
          await cancelChunkedUpload({
            organizationId: organization?.organizationId as number,
            projectId: projectId,
            dataSourceId: dataSourceId,
            objectStorageId: objectStorageId,
            uploadId: latestProgress.uploadId,
          });
        } catch (err) {
          console.error("Failed to cancel upload on unload/offline:", err);
        }
      }
    };

    const beforeUnloadListener = (event: BeforeUnloadEvent) => {
      handleCancelUpload();

      event.preventDefault();
      (event as any).returnValue = "";
    };

    const offlineListener = () => {
      handleCancelUpload();
    };

    window.addEventListener("beforeunload", beforeUnloadListener);
    window.addEventListener("offline", offlineListener);

    return () => {
      window.removeEventListener("beforeunload", beforeUnloadListener);
      window.removeEventListener("offline", offlineListener);
    };
  }, [
    fileUploadState.uploadProgress,
    organization?.organizationId,
    projectId,
    dataSourceId,
    objectStorageId,
  ]);


  return (
    <main className="min-h-screen">
      <section className="border-b border-base-300/50 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
            <h1 className="p-2 text-2xl font-bold text-base-content sm:text-3xl">
              {t.translations.UPLOAD_CENTER}
            </h1>
            <div
              role="radiogroup"
              aria-label={t.translations.UPLOAD_WORKFLOW_VIEW_ARIA}
              className="inline-flex self-start rounded-full border border-base-300/50 bg-base-200/50 p-1"
            >
              <button
                type="button"
                role="radio"
                aria-checked={fileUploadState.uploadMode === "file"}
                className={`flex items-center gap-2 rounded-full px-4 py-2 text-sm font-medium transition ${fileUploadState.uploadMode === "file"
                  ? "bg-base-100 text-base-content shadow-sm"
                  : "text-base-content/70 hover:text-base-content"
                  }`}
                onClick={() => {
                  fileUploadState.setUploadMode("file");
                  bulkUploadState.setCsvFile(null);
                }}
              >
                Files
              </button>

              <button
                type="button"
                role="radio"
                aria-checked={fileUploadState.uploadMode === "bulk"}
                className={`flex items-center gap-2 rounded-full px-4 py-2 text-sm font-medium transition ${fileUploadState.uploadMode === "bulk"
                  ? "bg-base-100 text-base-content shadow-sm"
                  : "text-base-content/70 hover:text-base-content"
                  }`}
                onClick={() => {
                  fileUploadState.setUploadMode("bulk");
                  fileUploadState.resetFileUpload();
                }}
              >
                Records
              </button>
            </div>
          </div>
        </div>
      </section>

      {/* Extra bottom padding while files are attached keeps the floating Next/Upload
          button (fixed 24px from the bottom) clear of the last step card. */}
      <section
        className={`mx-auto flex w-full max-w-7xl flex-col gap-6 px-3 pt-5 sm:px-6 lg:px-8 ${hasAttachedFiles ? "pb-24" : "pb-5"}`}
      >
        <div className="mx-auto w-full max-w-5xl">
          <section className="w-full space-y-6">
            <div className="card border border-base-300/50 bg-card-surface shadow-sm">
              <div className="card-body space-y-6">
                <div className="space-y-3">
                  <div className="flex items-center gap-2">
                    {fileUploadState.uploadMode === "file" && (
                      <span className="badge badge-sm border-transparent bg-soft-badge text-soft-badge-content uppercase">{interpolate(t.translations.UPLOAD_CENTER_STEP, { step: 1 })}</span>
                    )}
                    <h2 className="text-lg font-semibold text-base-content">
                      {fileUploadState.uploadMode === "file"
                        ? `${t.translations.UPLOAD_CENTER_DROP_FILES} *`
                        : t.translations.BULK_METADATA}
                    </h2>
                  </div>
                  <div className="space-y-3">

                    <div className="p-4">
                      {fileUploadState.uploadMode === "file" ? (
                        <FileUploadSection
                          selectedFiles={selectedFiles}
                          setSelectedFiles={fileUploadState.setSelectedFiles}
                          dropKey={fileUploadState.dropKey}
                          handleMetadataChange={
                            fileUploadState.handleMetadataChange
                          }
                          uploadErrorByFileIndex={
                            fileUploadState.uploadErrorByFileIndex
                          }
                          targetFileId={fileUploadState.targetFileId}
                          setTargetFileId={fileUploadState.setTargetFileId}
                          availableFiles={availableFiles}
                          availableClasses={availableClasses}
                          isLoadingClasses={isLoadingClasses}
                          needsTarget={needsTarget}
                          isUploading={fileUploadState.isUploading}
                          canUpload={canUpload}
                          onUpload={handleFileUpload}
                          onRemoveAt={handleRemoveFile}
                          projectId={Number(projectId)}
                          organizationId={Number(organizationId)}
                          activeFileIndex={activeFileIndex}
                          onSelectFile={setActiveFileIndex}
                          onFocusMissingField={focusFirstMissingRequiredField}
                        />
                      ) : (
                        <div className="space-y-4">
                        <ProjectResourceSelectors
                          {...projectResources}
                          hasOrganization={!!organization}
                          uploadMode={fileUploadState.uploadMode}
                        />
                        <BulkUploadSection
                          {...bulkUploadState}
                          projectId={projectId}
                          dataSourceId={dataSourceId}
                          organizationId={organizationId as number}
                          projects={projects}
                          dataSources={dataSources}
                        />
                        </div>
                      )}
                    </div>
                  </div>
                </div>
              </div>
            </div>
            {/* step 2 record details card */}
            {hasAttachedFiles && (
              <div className="card border border-base-300/50 bg-card-surface shadow-sm">
                <div className="card-body space-y-6">
                  <div className="space-y-3">
                    <div className="flex items-center gap-2">
                      <span className="badge badge-sm border-transparent bg-soft-badge text-soft-badge-content uppercase">{interpolate(t.translations.UPLOAD_CENTER_STEP, { step: 2 })}</span>
                      <h2 className="text-lg font-semibold text-base-content">
                        {t.translations.UPLOAD_CENTER_RECORD_DETAILS}
                      </h2>
                    </div>
                    <div className="p-4 space-y-4">
                      <ProjectResourceSelectors
                        {...projectResources}
                        hasOrganization={!!organization}
                        uploadMode={fileUploadState.uploadMode}
                      />

                      {hasAttachedFiles && (
                        <RecordFieldsCard
                          title={interpolate(t.translations.UPLOAD_CENTER_EDITING_FILE, {
                            name: selectedFiles[activeFileIndex]?.name ?? "",
                            index: activeFileIndex + 1,
                            total: selectedFiles.length,
                          })}
                          subtitle={t.translations.UPLOAD_CENTER_RECORD_FIELDS_SUBTITLE}
                          value={activeRecordFields}
                          onChange={(next) =>
                            setRecordFieldsByIndex((prev) => ({ ...prev, [activeFileIndex]: next }))
                          }
                          availableClasses={availableClasses}
                          isLoadingClasses={isLoadingClasses}
                        />
                      )}
                    </div>
                  </div>
                </div>
              </div>
            )}
            {/* bulk records table */}
            {fileUploadState.uploadMode === "bulk" && (
              <div className="card border border-base-300/50 bg-card-surface shadow-sm">
                <div className="card-body space-y-3">
                  <div className="flex items-center gap-2">
                    <h2 className="text-lg font-semibold text-base-content">
                      {t.translations.UPLOAD_CENTER_RECORD_BUILDER}
                    </h2>
                  </div>

                  <ProjectResourceSelectors
                    {...projectResources}
                    hasOrganization={!!organization}
                    uploadMode="bulk"
                  />

                  <BulkRecordsTable
                    rows={recordRows}
                    onChange={setRecordRows}
                    availableClasses={availableClasses}
                    isLoadingClasses={isLoadingClasses}
                    objectStorage={projectResources.objectStorage}
                    isLoadingObjectStorage={
                      projectResources.isLoadingObjectStorage
                    }
                    defaultObjectStorageId={objectStorageId}
                    availableTags={availableTags}
                    availableLabels={availableLabels}
                    isLoadingTagsAndLabels={isLoadingTagsAndLabels}
                    errors={recordRowErrors}
                    disabled={isUploadingRecordRows}
                  />

                  {recordRowErrors.length > 0 && (
                    <ul className="list-inside list-disc text-sm text-error">
                      {recordRowErrors.map((error) => (
                        <li key={`${error.row}-${error.kind}`}>
                          {error.kind === "missingName"
                            ? interpolate(
                                t.translations.UPLOAD_CENTER_ROW_INVALID,
                                { row: error.row },
                              )
                            : interpolate(
                                t.translations.UPLOAD_CENTER_ROW_DUPLICATE_ID,
                                { row: error.row, id: error.id },
                              )}
                        </li>
                      ))}
                    </ul>
                  )}

                  {recordRowBackendErrors.length > 0 && (
                    <div className="alert alert-error">
                      <div className="w-full space-y-2">
                        <h3 className="font-bold">
                          {t.translations.UPLOAD_FAILED_TITLE}
                        </h3>
                        {recordRowBackendErrors.map((error, index) => (
                          <div key={index} className="text-sm">
                            <p className="font-semibold">{error.message}</p>
                            {error.suggestion && (
                              <p className="italic">{error.suggestion}</p>
                            )}
                          </div>
                        ))}
                      </div>
                    </div>
                  )}

                  <div className="flex justify-end">
                    <button
                      type="button"
                      className={`btn btn-sm ${canUploadRecordRows ? "btn-secondary" : "btn-outline"}`}
                      disabled={!canUploadRecordRows}
                      onClick={() => void handleRecordRowsUpload()}
                    >
                      {isUploadingRecordRows ? (
                        <>
                          <span className="loading loading-spinner loading-xs"></span>
                          {t.translations.UPLOADING}
                        </>
                      ) : filledRecordRowCount > 0 ? (
                        interpolate(
                          t.translations.UPLOAD_CENTER_UPLOAD_RECORDS_COUNT,
                          { count: filledRecordRowCount },
                        )
                      ) : (
                        t.translations.UPLOAD_CENTER_UPLOAD_RECORDS
                      )}
                    </button>
                  </div>
                </div>
              </div>
            )}
            {/* tags and SLs */}
            {hasAttachedFiles && (
              <CollapsibleStepCard
                step={3}
                title={t.translations.UPLOAD_CENTER_TAGS_AND_SENSITIVITY_LABELS}
                defaultOpen={false}
              >
                <div className="p-4 space-y-4">
                  <NameMultiSelect
                    label={t.translations.TAGS}
                    options={availableTags.map((tag) => tag.name)}
                    selected={activeRecordFields.tags}
                    onChange={(tags) =>
                      setRecordFieldsByIndex((prev) => ({
                        ...prev,
                        [activeFileIndex]: { ...activeRecordFields, tags },
                      }))
                    }
                    isLoading={isLoadingTagsAndLabels}
                    disabled={!projectId}
                    emptyText={t.translations.NO_TAGS_FOUND}
                    onAddNew={() => setIsTagModalOpen(true)}
                    addNewLabel={t.translations.TAG}
                  />
                  <NameMultiSelect
                    label={t.translations.SENSITIVITY_LABELS}
                    options={availableLabels.map((label) => label.name)}
                    selected={activeRecordFields.labels}
                    onChange={(labels) =>
                      setRecordFieldsByIndex((prev) => ({
                        ...prev,
                        [activeFileIndex]: {
                          ...activeRecordFields,
                          labels,
                        },
                      }))
                    }
                    isLoading={isLoadingTagsAndLabels}
                    disabled={!projectId}
                    emptyText={t.translations.NO_LABELS_FOUND}
                  />
                </div>
              </CollapsibleStepCard>
            )}
            {/* more metadata */}
            {hasAttachedFiles && (
              <CollapsibleStepCard
                step={4}
                title={t.translations.UPLOAD_CENTER_OPTIONAL_METADATA_PROPERTIES}
                defaultOpen={false}
              >
                <div className="space-y-4 p-4">
                  <div className="flex flex-col gap-1">
                    <input
                      ref={metadataJsonInputRef}
                      type="file"
                      accept=".json,application/json"
                      className="hidden"
                      onChange={(e) =>
                        void handleMetadataJsonImport(e.target.files?.[0])
                      }
                    />
                    <button
                      type="button"
                      className="btn btn-outline btn-sm self-start"
                      onClick={() => metadataJsonInputRef.current?.click()}
                    >
                      <ArrowUpOnSquareStackIcon className="size-4" />
                      {t.translations.UPLOAD_CENTER_IMPORT_JSON}
                    </button>
                    <span className="text-xs text-base-content/60">
                      {t.translations.UPLOAD_CENTER_IMPORT_JSON_HELP}
                    </span>
                  </div>
                  <KeyValueEditor
                    pairs={activeRecordFields.metadataPairs}
                    onChange={(metadataPairs) =>
                      setRecordFieldsByIndex((prev) => ({
                        ...prev,
                        [activeFileIndex]: {
                          ...activeRecordFields,
                          metadataPairs,
                        },
                      }))
                    }
                  />
                </div>
              </CollapsibleStepCard>
            )}
          </section>
        </div >
      </section >

      {/* MODALS */}

      {projectId && (
        <AddTagModal
          projectId={Number(projectId)}
          isOpen={isTagModalOpen}
          onClose={() => setIsTagModalOpen(false)}
          onTagCreated={(newTag) => {
            setAvailableTags((prev) => [...prev, newTag]);
            setRecordFieldsByIndex((prev) => {
              const current = prev[activeFileIndex] ?? activeRecordFields;
              return {
                ...prev,
                [activeFileIndex]: {
                  ...current,
                  tags: [...current.tags, newTag.name],
                },
              };
            });
          }}
        />
      )}

      {/* Upload Confirmation Modal */}
      {
        bulkUploadState.showUploadConfirm &&
        bulkUploadState.validationResult && (
          <div className="modal modal-open">
            <div className="modal-box">
              <h3 className="font-bold text-lg">
                {t.translations.CONFIRM_BULK_UPLOAD}
              </h3>
              <p className="py-4">
                {t.translations.YOUR_ABOUT_TO_UPLOAD}{" "}
                <span className="font-bold">
                  {bulkUploadState.validationResult.validCount}{" "}
                  {t.translations.L_RECORDS}
                </span>{" "}
                {t.translations.TO_THE_SYSTEM}
              </p>
              <div className="bg-base-200 p-3 rounded text-sm space-y-1">
                <p>
                  <strong>{t.translations.PROJECT}:</strong>{" "}
                  {projects.find((p) => p.id === Number(projectId))?.name}
                </p>
                <p>
                  <strong>{t.translations.DATA_SOURCE}:</strong>{" "}
                  {dataSources.find((d) => d.id === Number(dataSourceId))?.name}
                </p>
              </div>
              <div className="modal-action">
                <button
                  className="btn btn-ghost"
                  onClick={() => bulkUploadState.setShowUploadConfirm(false)}
                  disabled={bulkUploadState.isUploading}
                >
                  {t.translations.CANCEL}
                </button>
                <button
                  className="btn btn-secondary"
                  onClick={() => {
                    bulkUploadState.setShowUploadConfirm(false);
                    handleBulkUpload();
                  }}
                  disabled={bulkUploadState.isUploading}
                >
                  {bulkUploadState.isUploading ? (
                    <>
                      <span className="loading loading-spinner loading-sm"></span>
                      {t.translations.UPLOADING}
                    </>
                  ) : (
                    t.translations.CONFIRM_UPLOAD
                  )}
                </button>
              </div>
            </div>
            <div
              className="modal-backdrop"
              onClick={() =>
                !bulkUploadState.isUploading &&
                bulkUploadState.setShowUploadConfirm(false)
              }
            />
          </div>
        )
      }
    </main >
  );
}

type ErrorResponseData = {
  errors?: unknown[];
  error?: unknown;
  message?: unknown;
};

function extractErrorMessages(
  error: unknown,
  unknownErrorOccurred: string,
  unknownError: string,
): string[] {
  const fallback = [unknownErrorOccurred];

  if (typeof error !== "object" || error === null) {
    return fallback;
  }

  const maybeError = error as {
    response?: { data?: unknown };
    message?: unknown;
  };

  const data = maybeError.response?.data;
  if (typeof data === "string") {
    return [data];
  }

  if (typeof data === "object" && data !== null) {
    const d = data as ErrorResponseData;

    if (Array.isArray(d.errors)) {
      return d.errors.map((err) => toMessage(err, unknownError));
    }

    if (d.error !== undefined) {
      return [toMessage(d.error, unknownError)];
    }

    if (typeof d.message === "string") {
      return [d.message];
    }

    return [JSON.stringify(d)];
  }

  if (typeof maybeError.message === "string") {
    return [maybeError.message];
  }

  return fallback;
}

function toMessage(value: unknown, unknownError: string): string {
  if (typeof value === "string") return value;
  if (typeof value === "object" && value !== null) {
    const maybe = value as { message?: unknown };
    if (typeof maybe.message === "string") return maybe.message;
  }
  try {
    return JSON.stringify(value);
  } catch {
    return unknownError;
  }
}