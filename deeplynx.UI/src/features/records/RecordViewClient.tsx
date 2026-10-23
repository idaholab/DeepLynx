// src/features/records/RecordViewClient.tsx

"use client";
import Tabs from "@/shared/components/Tabs";
import { BetaBadge } from "@/shared/components/BetaBadge";
import {
  ArrowTopRightOnSquareIcon,
  PencilIcon,
  PlusIcon,
  SparklesIcon,
} from "@heroicons/react/24/outline";
import Link from "next/link";
import React, {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
} from "react";
import { redirect, useRouter } from "next/navigation";
import toast from "react-hot-toast";
import {
  HistoricalRecordResponseDto,
  SensitivityLabelsDto,
  TagResponseDto,
} from "@/shared/types/responseDTOs";
import PropertyTable, { uriPermission } from "@/shared/components/PropertyTable";
import RecordLoading from "./RecordLoading";

// Components
import ConfirmationModal from "@/features/records/components/ConfirmationModal";
import RelatedRecordsCard, {
  CardColumn,
} from "./components/RelatedRecordsCard";
import ArchiveDelete from "@/shared/components/ArchiveDelete";

// Types & Context
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { paths } from "@/core/router/paths";
import {
  createClass,
  getAllClasses,
  getClass,
} from "@/shared/api/classServices";
import {
  archiveRecord,
  getHistoricalRecord,
  getRecord,
  unattachSensitivityLabelFromRecord,
  unattachTagFromRecord,
  updateRecord,
} from "@/shared/api/recordServices";
import { getAllSensitivityLabelsProject } from "@/shared/api/sensitivityLabelsServices";
import { getAllTags } from "@/shared/api/tagServices";
import { formatLocalDateTime } from "@/shared/lib/dateTime";
import { isInsightSupportedFileType } from "@/shared/lib/insightFileSupport";
import GraphClientPage from "@/shared/graph/GraphClientPage";
import { ClassResponseDto } from "@/shared/types/responseDTOs";
import AddEdgeModal from "./components/AddEdgeModal";
import AdditionalPropertiesEditor from "@/shared/components/AdditionalPropertiesEditor";
import ClassSelectorModal from "./components/ClassSelectorModal";
import ProvenanceTab from "./components/ProvenanceTab";
import RecordCollectionsTab from "./components/RecordCollectionsTab";
import PlotTab from "./components/PlotTab";
import RecordInsightChat from "./components/RecordInsightChat";
import RecordTagsPanel from "./components/RecordTagsPanel";
import {
  RelatedRecordViewModel,
  useRecordRelationships,
} from "./hooks/useRecordRelationships";
import RelatedRecordsCardSkeleton from "./skeletons/RelatedRecordsSkeleton";
import {
  triggerLatticeExtraction,
  getEmbeddingStatus,
  queueOntologyEmbeddings,
} from "@/shared/api/latticeServices";
import { EmbeddingStatusResponseDTO } from "@/shared/types/latticeDTOs";
import {
  fetchInsightEndpointHealth,
  fetchInsightIngestionStatus,
  fetchInsightPipelineStatus,
  queueInsightUpload,
  type InsightEndpointHealthByRole,
  type InsightModelHealthState,
} from "@/shared/api/insightServices";
import { isInsightHidden } from "@/shared/lib/featureFlags";
import { useInsightModelSelection } from "@/shared/components/insight/useInsightModelSelection";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { getProject } from "@/shared/api/projectsServices";

// ============= HELPER FUNCTIONS =============
interface PropertyRow {
  label: string;
  value: React.ReactNode;
  editable?: boolean;
  onEdit?: (newValue: string) => void;
  isNested?: boolean;
  nestedRows?: PropertyRow[];
}

type MinimalSelectionItem = { id: number | null };

function parseMaybeJsonArray<T>(value?: string | T[] | null): T[] {
  if (!value) return [];
  return typeof value === "string" ? JSON.parse(value) : value;
}

function mapSelectedIds(items: MinimalSelectionItem[]): string[] {
  return items.filter((item) => item.id != null).map((item) => String(item.id));
}

function parseNestedProperties(
  obj: JSON,
  organizationId: number | null,
  projectId: number,
  viewRecordLabel: string,
): PropertyRow[] {
  if (!obj || typeof obj !== "object") {
    return [];
  }

  const originId = (obj as unknown as Record<string, unknown>).originId;

  return Object.entries(obj).map(([key, value]) => {
    const label = key
      .split("_")
      .map((word) => word.charAt(0).toUpperCase() + word.slice(1))
      .join(" ");

    const isNestedObject =
      value !== null && typeof value === "object" && !Array.isArray(value);

    if (isNestedObject) {
      return {
        label,
        value: "",
        isNested: true,
        nestedRows: parseNestedProperties(value, organizationId, projectId, viewRecordLabel),
      };
    } else {
      const displayValue = Array.isArray(value)
        ? JSON.stringify(value)
        : String(value);

      if (
        key.toLowerCase() === "source_page" &&
        (typeof originId === "number" || typeof originId === "string") &&
        originId !== ""
      ) {
        return {
          label,
          value: (
            <span className="inline-flex items-center gap-2">
              <span>{displayValue}</span>
              <Link
                href={paths.record({
                  orgId: organizationId ?? "",
                  projectId,
                  recordId: originId,
                })}
                className="text-blue-600 underline hover:text-blue-800 text-sm whitespace-nowrap"
              >
                {viewRecordLabel}
              </Link>
            </span>
          ),
          isNested: false,
        };
      }

      return {
        label,
        value: displayValue,
        isNested: false,
      };
    }
  });
}

const EMPTY_HEALTH_STATE: InsightModelHealthState = {
  isChecking: false,
  response: null,
  error: null,
};

const EMPTY_ENDPOINT_HEALTH: InsightEndpointHealthByRole = {
  query: EMPTY_HEALTH_STATE,
  upload: EMPTY_HEALTH_STATE,
  embedding: EMPTY_HEALTH_STATE,
};

// ============= TYPE DEFINITIONS =============
interface Props {
  projectId: number;
  recordId: number;
}

// ============= MAIN COMPONENT =============
export default function RecordViewClient({ projectId, recordId }: Props) {
  const { t } = useLanguage();
  const { organization, hasLoaded } = useOrganizationSession();
  const router = useRouter();

  const organizationId =
    organization?.organizationId !== undefined
      ? Number(organization.organizationId)
      : null;

  const { selectedInsightModels, setSelectedInsightModels } = useInsightModelSelection(
    organizationId,
    projectId,
  );

  // ============= STATE MANAGEMENT =============
  // Record & Tags State
  const [record, setRecord] = useState<HistoricalRecordResponseDto | null>(
    null,
  );
  const [recordFileType, setRecordFileType] = useState<string | null>(null);
  const [recordClass, setRecordClass] = useState<ClassResponseDto | null>(null);
  const [tags, setTags] = useState<TagResponseDto[]>([]);
  const [selectedTags, setSelectedTags] = useState<TagResponseDto[]>([]);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [labels, setLabels] = useState<SensitivityLabelsDto[]>([]);
  const [selectedLabels, setSelectedLabels] = useState<SensitivityLabelsDto[]>(
    [],
  );
  const [selectedLabelIds, setSelectedLabelIds] = useState<string[]>([]);

  // UI State
  const { project, setProject } = useProjectSession();
  const [activeTab, setActiveTab] = useState(0);
  const [selectedId, setSelectedId] = useState<number | null>(null);

  const [isPropertiesEditorOpen, setIsPropertiesEditorOpen] = useState(false);
  const [isSavingProperties, setIsSavingProperties] = useState(false);

  const [isClassModalOpen, setIsClassModalOpen] = useState(false);
  const [availableClasses, setAvailableClasses] = useState<ClassResponseDto[]>(
    [],
  );
  const [isLoadingClasses, setIsLoadingClasses] = useState(false);
  const [isTriggeringLatticeExtraction, setIsTriggeringLatticeExtraction] =
    useState(false);
  const [isCheckingLatticeReadiness, setIsCheckingLatticeReadiness] =
    useState(false);
  const [isRecordInsightEmbedded, setIsRecordInsightEmbedded] = useState(false);
  const [isRecordInsightEmbedding, setIsRecordInsightEmbedding] = useState(false);
  const [insightEmbedPollTrigger, setInsightEmbedPollTrigger] = useState(0);
  const [endpointHealth, setEndpointHealth] = useState<InsightEndpointHealthByRole>(EMPTY_ENDPOINT_HEALTH);
  const isQueryModelUnavailable =
    endpointHealth.query.response !== null
      ? !endpointHealth.query.response.reachable ||
      !endpointHealth.query.response.model_available
      : Boolean(endpointHealth.query.error);
  const isUploadModelUnavailable =
    endpointHealth.upload.response !== null
      ? !endpointHealth.upload.response.reachable ||
      !endpointHealth.upload.response.model_available
      : Boolean(endpointHealth.upload.error);
  const isEmbeddingModelUnavailable =
    endpointHealth.embedding.response !== null
      ? !endpointHealth.embedding.response.reachable ||
      !endpointHealth.embedding.response.model_available
      : Boolean(endpointHealth.embedding.error);
  const isChatUnavailable = isQueryModelUnavailable || isEmbeddingModelUnavailable;
  const isIngestionUnavailable = isUploadModelUnavailable || isEmbeddingModelUnavailable;
  const [hasCheckedInsightHealth, setHasCheckedInsightHealth] = useState(false);
  const [isQueuingInsightUpload, setIsQueuingInsightUpload] = useState(false);
  const [latticeMode, setLatticeMode] = useState<"strict" | "discovery">(
    "discovery",
  );
  const [isThresholdEnabled, setIsThresholdEnabled] = useState(false);
  const [confidenceThreshold, setConfidenceThreshold] = useState(50);
  const [ontologyStatus, setOntologyStatus] =
    useState<EmbeddingStatusResponseDTO | null>(null);
  const [isLoadingOntologyStatus, setIsLoadingOntologyStatus] = useState(false);
  const [isQueuingOntologyEmbeddings, setIsQueuingOntologyEmbeddings] =
    useState(false);
  const [ontologyPollTrigger, setOntologyPollTrigger] = useState(0);
  const ontologyPollRef = useRef<ReturnType<typeof setInterval> | null>(null);
  const [showConfirmDialog, setShowConfirmDialog] = useState(false);


  const {
    originPage,
    destinationPage,
    hasMoreOrigins,
    hasMoreDestinations,
    originRecords,
    destinationRecords,
    isLoadingOrigins,
    isLoadingDestinations,
    modal,
    handleCloseModal,
    handleConfirmUnlink,
    isAddEdgeModalOpen,
    setIsAddEdgeModalOpen,
    edgeDirection,
    edgeRelationship,
    handleSearchRecords,
    handleCreateRelationships,
    resetRelationshipState,
    loadMoreOrigins,
    loadMoreDestinations,
    openAddEdgeModal,
  } = useRecordRelationships({
    organizationId: organization?.organizationId,
    projectId,
    recordId,
    recordName: record?.name,
    recordDataSourceId: record?.dataSourceId,
    translations: t.translations,
  });

  // ============= Loaded Project ==============
  useEffect(() => {
    if (project?.projectId === projectId) return;
    let cancelled = false;
    const loadProject = async () => {
      const recordProject = await getProject(Number(organizationId), projectId);
      if (cancelled) return;
      setProject({ projectId, projectName: recordProject.name })
    };
    loadProject();
    return () => {
      cancelled = true;
    }
  }, [organizationId, setProject, projectId]);

  // ============= RECORD UPDATE HANDLERS =============
  const handleUpdateRecord = useCallback(
    async (field: string, value: string, successMessage: string) => {
      if (!organization?.organizationId) return;

      try {
        const update = await updateRecord(
          organization.organizationId as number,
          projectId,
          recordId,
          { [field]: value },
        );
        setRecord((prev) => {
          if (!prev) return prev;

          return {
            ...prev,
            name: update.name ?? prev.name,
            description: update.description ?? prev.description,
            uri: update.uri ?? prev.uri,
            originalId: update.originalId ?? prev.originalId,
            classId: update.classId ?? prev.classId,
            dataSourceId: update.dataSourceId ?? prev.dataSourceId,
            projectId: update.projectId ?? prev.projectId,
            lastUpdatedAt: update.lastUpdatedAt ?? prev.lastUpdatedAt,
            lastUpdatedBy: update.lastUpdatedBy ?? prev.lastUpdatedBy,
            isArchived: update.isArchived ?? prev.isArchived,
            objectStorageId: update.objectStorageId ?? prev.objectStorageId,
          };
        });
        toast.success(successMessage);
      } catch (error) {
        toast.error(`${t.translations.FAILED_TO_UPDATE} ${field}`);
      }
    },
    [
      organization?.organizationId,
      projectId,
      recordId,
      t.translations.FAILED_TO_UPDATE,
    ],
  );

  const resetAllState = useCallback(() => {
    setRecord(null);
    setRecordFileType(null);
    setEndpointHealth(EMPTY_ENDPOINT_HEALTH);
    setHasCheckedInsightHealth(false);
    setSelectedTags([]);
    setSelectedIds([]);
    setSelectedLabels([]);
    setSelectedLabelIds([]);
    resetRelationshipState();
  }, [resetRelationshipState]);

  const handleSaveProperties = useCallback(
    async (newProperties: any) => {
      if (!organization?.organizationId) return;

      try {
        setIsSavingProperties(true);

        const update = await updateRecord(
          organization.organizationId as number,
          projectId,
          recordId,
          { properties: newProperties },
        );

        setRecord((prev) => {
          if (!prev) return prev;
          return {
            ...prev,
            properties:
              typeof update.properties === "string"
                ? update.properties
                : JSON.stringify(update.properties),
          };
        });

        toast.success(t.translations.PROPERTIES_UPDATED_SUCCESSFULLY);
        setIsPropertiesEditorOpen(false);
      } catch (error) {
        console.error("Error updating properties:", error);
        toast.error(t.translations.FAILED_TO_UPDATE_PROPERTIES);
      } finally {
        setIsSavingProperties(false);
      }
    },
    [
      organization?.organizationId,
      projectId,
      recordId,
      t.translations.PROPERTIES_UPDATED_SUCCESSFULLY,
      t.translations.FAILED_TO_UPDATE_PROPERTIES,
    ],
  );

  // ============= TAG/LABEL SELECTION HANDLERS =============
  const handleTagSelectionChange = (selected: string[]) => {
    const newTags = tags.filter((tag) => selected.includes(tag.id.toString()));
    setSelectedTags(newTags);
    setSelectedIds(selected);
  };

  const handleLabelSelectionChange = (selected: string[]) => {
    const newLabels = labels.filter((label) =>
      selected.includes(label.id.toString()),
    );
    setSelectedLabels(newLabels);
    setSelectedLabelIds(selected);
  };

  // ============= CLASS HANDLERS =============
  const handleClassUpdate = async (class_id: number) => {
    if (!organization?.organizationId) return;

    try {
      const update = await updateRecord(
        organization.organizationId as number,
        projectId,
        recordId,
        { class_id },
      );

      setRecord((prev) => {
        if (!prev) return prev;
        return {
          ...prev,
          classId: update.classId ?? prev.classId,
        };
      });

      toast.success(t.translations.CLASS_UPDATED_SUCCESSFULLY);
    } catch (error) {
      console.error("Error updating class: ", error);
      toast.error(t.translations.FAILED_TO_UPDATE_CLASS);
    }
  };

  const handleCreateClass = async (name: string, description?: string) => {
    if (!organization?.organizationId) return;

    try {
      const newClass = await createClass(projectId, {
        name,
        description: description ?? "",
      });

      setAvailableClasses((prev) => [...prev, newClass]);

      await handleClassUpdate(newClass.id);

      toast.success(t.translations.CLASS_CREATED_AND_APPLIED);
      setIsClassModalOpen(false);
    } catch (error) {
      console.error("Error creating class: ", error);
      toast.error(t.translations.FAILED_TO_CREATE_CLASS);
      throw error;
    }
  };

  // ============= INITIAL/RESET EFFECTS =============
  useEffect(() => {
    resetAllState();
  }, [recordId, resetAllState]);

  useEffect(() => {
    setActiveTab(0);
  }, [recordId]);

  // ============= DATA LOADING EFFECTS =============
  useEffect(() => {
    const fetchRecord = async () => {
      if (!recordId || !projectId || !organization?.organizationId) return;

      try {
        const data = await getHistoricalRecord(
          organization.organizationId as number,
          projectId,
          recordId,
          null,
          true,
        );
        setRecord(data);
        const historicalTags = parseMaybeJsonArray<{
          id: number | null;
          name: string;
        }>(data.tags);
        const historicalLabels = parseMaybeJsonArray<{
          id: number | null;
          name: string;
        }>(data.labels);
        setSelectedIds(mapSelectedIds(historicalTags));
        setSelectedLabelIds(mapSelectedIds(historicalLabels));

        // Pull live record attachments as source of truth for current tag/label links.
        const liveRecord = await getRecord(
          organization.organizationId as number,
          projectId,
          recordId,
          true,
        );

        setRecordFileType(liveRecord.fileType ?? null);
        setSelectedIds(mapSelectedIds(liveRecord.tags ?? []));
        setSelectedLabelIds(mapSelectedIds(liveRecord.sensitivityLabels ?? []));
      } catch (error: any) {
        if (error?.status === 403) {
        throw redirect(paths.project({ orgId: organizationId ?? "", projectId: projectId ?? "" }));
        return;
      }
        console.error("Error fetching record:", error);
        toast.error(t.translations.FAILED_TO_FETCH_RECORD);
      }
    };

    fetchRecord();
  }, [
    recordId,
    projectId,
    organization?.organizationId,
    t.translations.FAILED_TO_FETCH_RECORD,
  ]);

  useEffect(() => {
    if (!record?.classId || !projectId) {
      setRecordClass(null);
      return;
    }

    if (record.classId === null) {
      setRecordClass(null);
      return;
    }

    let cancelled = false;

    const timeout = (ms: number) =>
      new Promise<never>((_, reject) =>
        setTimeout(() => reject(new Error("Timeout")), ms),
      );

    const fetchClass = async () => {
      try {
        const data = await Promise.race([
          getClass(projectId, Number(record.classId), true),
          timeout(5000),
        ]);
        if (!cancelled) setRecordClass(data as ClassResponseDto);
      } catch (error) {
        if (cancelled) return;
        console.error("Error fetching class or fetch timeout:", error);
        setRecordClass(null);
      }
    };

    fetchClass();

    return () => {
      cancelled = true;
    };
  }, [record?.classId, projectId]);


  useEffect(() => {
    const fetchTags = async () => {
      if (!projectId || !organization?.organizationId) return;

      try {
        const data = await getAllTags(projectId);
        setTags(data.items);
      } catch (error) {
        console.error("Error fetching tags:", error);
      }
    };

    fetchTags();
  }, [projectId, organization?.organizationId]);

  // ============= DERIVED SELECTION STATE =============
  useEffect(() => {
    setSelectedTags(
      tags.filter((tag) => selectedIds.includes(tag.id.toString())),
    );
  }, [tags, selectedIds]);

  useEffect(() => {
    const fetchLabels = async () => {
      if (!projectId || !organization?.organizationId) return;

      try {
        const data = await getAllSensitivityLabelsProject(projectId, true);
        setLabels(data);
      } catch (error) {
        console.error("Error fetching labels:", error);
      }
    };

    fetchLabels();
  }, [projectId, organization?.organizationId]);

  useEffect(() => {
    setSelectedLabels(
      labels.filter((label) => selectedLabelIds.includes(label.id.toString())),
    );
  }, [labels, selectedLabelIds]);

  useEffect(() => {
    const fetchClass = async () => {
      if (!projectId || !organization?.organizationId) return;

      try {
        setIsLoadingClasses(true);
        const { items: data } = await getAllClasses(projectId, true);
        setAvailableClasses(data);
      } catch (error) {
        console.error("Error fetching classes: ", error);
        toast.error(t.translations.FAILED_TO_FETCH_CLASSES);
      } finally {
        setIsLoadingClasses(false);
      }
    };

    fetchClass();
  }, [
    projectId,
    organization?.organizationId,
    t.translations.FAILED_TO_FETCH_CLASSES,
  ]);

  // helper function to format file size
  const formatFileSize = (bytes: number | null | undefined): string => {
    if (bytes == null) return "-";
    if (bytes === 0) return "0 bytes";
    const k = 1024;
    const sizes = ["Bytes", "KB", "MB", "GB", "TB"];
    const i = Math.floor(Math.log(bytes) / Math.log(k));
    return `${parseFloat((bytes / Math.pow(k, i)).toFixed(2))} ${sizes[i]}`;
  };

  // ============= MEMOIZED VALUES =============
  const systemPropertiesRows = useMemo(() => {
    if (!record) return [];

    const uriType = uriPermission(record.uri, !organization?.disableFileTransfer);
    const isDownloadable = (uriType === "download");
    const isRedirectable = (uriType === "redirect");

    return [
      { label: t.translations.RECORD_ID, value: record.id },
      {
        label: t.translations.RECORD_NAME,
        value: record.name,
        editable: true,
        onEdit: (value: string) =>
          handleUpdateRecord("name", value, t.translations.RECORD_NAME_UPDATED),
        maxCharacterLimit: 100,
      },
      {
        label: t.translations.RECORD_DESCRIPTION,
        value: record.description,
        editable: true,
        onEdit: (value: string) =>
          handleUpdateRecord(
            "description",
            value,
            t.translations.RECORD_NAME_UPDATED,
          ),
        maxCharacterLimit: 250,
      },
      {
        label: t.translations.URI,
        value: record.uri,
        copyValue: record.uri ?? undefined,
        copyTooltipLabel: t.translations.COPY_URI,
        copyAriaLabel: t.translations.COPY_RECORD_URI,
        idleIconClassName: "size-6 text-base-content/70",
        copiedIconClassName: "size-6 text-success",
        isLink: isRedirectable,
      },
      {
        label: t.translations.ORIGINAL_ID,
        value: record.originalId,
        editable: true,
        onEdit: (value: string) =>
          handleUpdateRecord(
            "original_id",
            value,
            t.translations.ORIGINAL_ID_UPDATED,
          ),
      },
      // {
      //   label: t.translations.FILE_SIZE,
      //   value: formatFileSize(record.fileSize)
      // },

      ...(recordFileType
        ? [
          {
            label: t.translations.FILE_TYPE || "File Type",
            value: recordFileType,
          },
        ]
        : []),

      ...(isDownloadable
        ? [
          {
            label: t.translations.FILE_SIZE || "File Size",
            value: formatFileSize(record.fileSize),
          },
        ]
        : []),
      {
        label: t.translations.LAST_UPDATED_AT,
        value: formatLocalDateTime(record.lastUpdatedAt),
      },
      {
        label: t.translations.DATA_SOURCE,
        value: record.dataSourceName,
      },
      {
        label: t.translations.DATA_SOURCE_ID,
        value: record.dataSourceId,
      },
      {
        label: t.translations.OBJECT_STORAGE_ID,
        value: record.objectStorageId,
      },
    ];
  }, [
    record,
    recordFileType,
    handleUpdateRecord,
    t.translations,
    organization?.disableFileTransfer,
  ]);

  const additionalPropertiesRows = useMemo(() => {
    if (!record?.properties) return [];

    const parsedProperties =
      typeof record.properties === "string"
        ? JSON.parse(record.properties)
        : record.properties;

    return parseNestedProperties(
      parsedProperties,
      organizationId,
      projectId,
      t.translations.VIEW_RECORD,
    );
  }, [record?.properties, organizationId, projectId, t.translations.VIEW_RECORD]);

  const relatedRecordsColumns: CardColumn<RelatedRecordViewModel>[] = [
    {
      key: "relationshipName",
      label: t.translations.RELATIONSHIP,
      render: (row) => <span>{row.relationshipName || "-"}</span>,
    },
    {
      key: "relatedRecordName",
      label: t.translations.RECORD_NAME,
      render: (row) =>
        row.relatedRecordId ? (
          <Link
            href={paths.record({ orgId: organizationId ?? "", projectId, recordId: row.relatedRecordId })}
            className="text-primary hover:text-primary-content hover:underline"
          >
            {row.relatedRecordName ||
              `${t.translations.RECORD_} ${row.relatedRecordId}`}
          </Link>
        ) : (
          <span>{row.relatedRecordName || t.translations.UNKNOWN}</span>
        ),
    },
    { key: "actions", label: t.translations.ACTIONS },
  ];

  const handleRemoveTag = async (tagId: number) => {
    if (!organization?.organizationId) return;

    try {
      await unattachTagFromRecord(
        organization.organizationId as number,
        projectId,
        recordId,
        tagId,
      );

      setSelectedTags((prev) => prev.filter((t) => t.id !== tagId));
      setSelectedIds((prev) => prev.filter((id) => id !== String(tagId)));

      toast.success(t.translations.TAGS_REMOVED);
    } catch (error) {
      console.error("Error removing tag:", error);
      toast.error(t.translations.FAILED_TO_UPDATE_TAGS);
    }
  };

  const handleRemoveLabel = async (labelId: number) => {
    if (!organization?.organizationId) return;

    try {
      await unattachSensitivityLabelFromRecord(
        organization.organizationId as number,
        projectId,
        recordId,
        labelId,
      );

      setSelectedLabels((prev) => prev.filter((l) => l.id !== labelId));
      setSelectedLabelIds((prev) =>
        prev.filter((id) => id !== String(labelId)),
      );

      toast.success(t.translations.SENSITIVITY_LABEL_REMOVED);
    } catch (error) {
      console.error("Error removing sensitivity label:", error);
      toast.error(t.translations.FAILED_TO_UPDATE_SENSITIVITY_LABELS);
    }
  };

  const handleTriggerLatticeExtraction = useCallback(async () => {
    if (!organization?.organizationId || !record?.dataSourceId) {
      toast.error(t.translations.LATTICE_UNABLE_TO_START_ANALYSIS);
      return;
    }

    if (latticeMode === "strict" && !isRecordInsightEmbedded) {
      toast.error(t.translations.LATTICE_STRICT_REQUIRES_EMBEDDING);
      return;
    }

    try {
      setIsTriggeringLatticeExtraction(true);

      const result = await triggerLatticeExtraction(
        organization.organizationId as number,
        projectId,
        recordId,
        {
          data_source_id: record.dataSourceId,
          mode: latticeMode,
          confidence_threshold: isThresholdEnabled
            ? confidenceThreshold / 100
            : undefined,
        },
      );

      handleSelect(Number(result))
      router.push(paths.latticeDecisions({ orgId: organization.organizationId, projectId }));
    } catch (error: any) {
      if (error?.response?.status === 400) {
        toast(t.translations.LATTICE_EMBEDDINGS_GENERATING, { icon: "⏳" });
      } else {
        console.error("Error triggering Lattice extraction:", error);
        toast.error(t.translations.LATTICE_FAILED_TO_START_ANALYSIS);
      }
    } finally {
      setIsTriggeringLatticeExtraction(false);
    }
  }, [
    organization?.organizationId,
    projectId,
    recordId,
    record?.dataSourceId,
    isRecordInsightEmbedded,
    latticeMode,
    isThresholdEnabled,
    confidenceThreshold,
    router,
  ]);

  const onClickTriggerExtraction = async () => {

    var originalRecord = await getRecord(organizationId as number, projectId, record?.id as number)

    if (originalRecord?.extractionId != null) {
      setShowConfirmDialog(true);
    } else {
      handleTriggerLatticeExtraction();
    }
  };

  const handleSelect = (id: number) => {
    setSelectedId(id);
    if (projectId) localStorage.setItem(storageKey(projectId), String(id));
  };

  const handleQueueInsightUpload = useCallback(async () => {
    if (isIngestionUnavailable) return;

    const uri = record?.uri?.trim();
    if (!uri || !organization?.organizationId) return;
    setIsQueuingInsightUpload(true);
    try {
      await queueInsightUpload({
        organizationId: organization.organizationId as number,
        projectId,
        fileInfo: [{ fileId: recordId, fileUri: uri }],
        vlmModelConfigId: selectedInsightModels.uploadModelConfigId ?? undefined,
        embeddingModelConfigId: selectedInsightModels.embeddingModelConfigId ?? undefined,
      });
      toast.success(t.translations.LATTICE_QUEUED_SUCCESS);
      setIsRecordInsightEmbedding(true);
      lastQueuedRecordIdRef.current = recordId;
      setInsightEmbedPollTrigger((n) => n + 1);
    } catch {
      toast.error(t.translations.LATTICE_QUEUE_FAILED);
    } finally {
      setIsQueuingInsightUpload(false);
    }
  }, [organization?.organizationId, projectId, record?.uri, recordId, isIngestionUnavailable, selectedInsightModels.uploadModelConfigId, selectedInsightModels.embeddingModelConfigId,]);

  const handleQueueOntologyEmbeddings = useCallback(async () => {
    if (isEmbeddingModelUnavailable) return;

    if (!organization?.organizationId) return;
    setIsQueuingOntologyEmbeddings(true);
    try {
      await queueOntologyEmbeddings(
        organization.organizationId as number,
        projectId,
      );
      toast.success(t.translations.LATTICE_ONTOLOGY_QUEUED_SUCCESS);
      setOntologyPollTrigger((n) => n + 1);
    } catch {
      toast.error(t.translations.LATTICE_ONTOLOGY_QUEUE_FAILED);
    } finally {
      setIsQueuingOntologyEmbeddings(false);
    }
  }, [
    organization?.organizationId,
    projectId,
    t.translations.LATTICE_ONTOLOGY_QUEUED_SUCCESS,
    t.translations.LATTICE_ONTOLOGY_QUEUE_FAILED,
    isEmbeddingModelUnavailable,
  ]);

  function storageKey(projId: number) {
    return `lattice_selected_extraction_${projId}`;
  }

  const recordEmbedPollRef = useRef<ReturnType<typeof setInterval> | null>(
    null,
  );
  // Which record a queue action was last fired for.
  const lastQueuedRecordIdRef = useRef<number | null>(null);

  useEffect(() => {
    if (!organization?.organizationId || !projectId || !recordId) return;
    if (recordClass?.name?.includes("Timeseries")) return;

    const POLL_INTERVAL_MS = 5000;
    // Allow retries because Insight's pipeline-status row may not exist yet the instant after queueing. 
    // Gated on lastQueuedRecordIdRef so navigating to a different record after queueing one doesn't inherit a stale retry count.
    const RETRY_MAX_ATTEMPTS = 3;
    let retryAttemptsRemaining =
      lastQueuedRecordIdRef.current === recordId ? RETRY_MAX_ATTEMPTS : 0;
    let cancelled = false;
    let isInitial = true;

    const checkLatticeReadiness = async () => {
      try {
        if (isInitial) setIsCheckingLatticeReadiness(true);

        setEndpointHealth({
          query: { ...EMPTY_HEALTH_STATE, isChecking: true },
          upload: { ...EMPTY_HEALTH_STATE, isChecking: true },
          embedding: { ...EMPTY_HEALTH_STATE, isChecking: true },
        });

        const [queryHealth, uploadHealth, embeddingHealth] =
          await Promise.allSettled([
            fetchInsightEndpointHealth({
              organizationId: organization.organizationId as number,
              projectId,
              modelConfigId: selectedInsightModels.queryModelConfigId,
              modelType: "llm",
            }),
            fetchInsightEndpointHealth({
              organizationId: organization.organizationId as number,
              projectId,
              modelConfigId: selectedInsightModels.uploadModelConfigId,
              modelType: "vlm",
            }),
            fetchInsightEndpointHealth({
              organizationId: organization.organizationId as number,
              projectId,
              modelConfigId: selectedInsightModels.embeddingModelConfigId,
              modelType: "embedding",
            }),
          ]);

        const queryUnavailable =
          queryHealth.status === "fulfilled"
            ? !queryHealth.value.reachable || !queryHealth.value.model_available
            : true;

        const uploadUnavailable =
          uploadHealth.status === "fulfilled"
            ? !uploadHealth.value.reachable || !uploadHealth.value.model_available
            : true;

        const embeddingUnavailable =
          embeddingHealth.status === "fulfilled"
            ? !embeddingHealth.value.reachable ||
            !embeddingHealth.value.model_available
            : true;

        if (cancelled) return;

        setHasCheckedInsightHealth(true);
        setEndpointHealth({
          query:
            queryHealth.status === "fulfilled"
              ? { isChecking: false, response: queryHealth.value, error: null }
              : {
                isChecking: false,
                response: null,
                error:
                  queryHealth.reason instanceof Error
                    ? queryHealth.reason.message
                    : "Query model health check failed",
              },
          upload:
            uploadHealth.status === "fulfilled"
              ? { isChecking: false, response: uploadHealth.value, error: null }
              : {
                isChecking: false,
                response: null,
                error:
                  uploadHealth.reason instanceof Error
                    ? uploadHealth.reason.message
                    : "Upload/OCR model health check failed",
              },
          embedding:
            embeddingHealth.status === "fulfilled"
              ? { isChecking: false, response: embeddingHealth.value, error: null }
              : {
                isChecking: false,
                response: null,
                error:
                  embeddingHealth.reason instanceof Error
                    ? embeddingHealth.reason.message
                    : "Embedding model health check failed",
              },
        });

        if (embeddingUnavailable) {
          setIsRecordInsightEmbedded(false);

          if (recordEmbedPollRef.current) {
            clearInterval(recordEmbedPollRef.current);
            recordEmbedPollRef.current = null;
          }

          return;
        }

        const status = await fetchInsightIngestionStatus({
          organizationId: organization.organizationId as number,
          projectId,
          fileId: recordId,
        });

        let pipelineKeepPolling = true;
        try {
          const pipelineStatus = await fetchInsightPipelineStatus({
            organizationId: organization.organizationId as number,
            projectId,
            fileId: recordId
          });
          retryAttemptsRemaining = 0; // row exists now; grace no longer applies
          const isTerminal =
            pipelineStatus.status === "completed" ||
            pipelineStatus.status === "failed" ||
            Boolean(pipelineStatus.error);
          pipelineKeepPolling = !isTerminal;
          setIsRecordInsightEmbedding(pipelineStatus.status === "in_progress");
        } catch (error) {
          // No pipeline-status row yet.
          console.log("No pipeline status exists for this record yet.")
          if (retryAttemptsRemaining > 0) {
            retryAttemptsRemaining -= 1;
          } else {
            pipelineKeepPolling = false;
          }
          setIsRecordInsightEmbedding(false);
        }

        if (cancelled) return;

        setHasCheckedInsightHealth(true);
        setIsRecordInsightEmbedded(status.indexed);

        if (status.indexed) {
          if (!isInitial) {
            toast.success(t.translations.EMBEDDED_SUCCESSFULLY)
          }

          if (recordEmbedPollRef.current) {
            clearInterval(recordEmbedPollRef.current);
            recordEmbedPollRef.current = null;
          }
          return;
        }

        if (!pipelineKeepPolling) {
          if (recordEmbedPollRef.current) {
            clearInterval(recordEmbedPollRef.current);
            recordEmbedPollRef.current = null;
          }
          return;
        }

        if (!recordEmbedPollRef.current) {
          recordEmbedPollRef.current = setInterval(() => {
            void checkLatticeReadiness();
          }, POLL_INTERVAL_MS);
        }
      } catch (error) {
        if (cancelled) return;

        setHasCheckedInsightHealth(true);
        setEndpointHealth({
          query: {
            isChecking: false,
            response: null,
            error: "Query model health check failed",
          },
          upload: {
            isChecking: false,
            response: null,
            error: "Upload/OCR model health check failed",
          },
          embedding: {
            isChecking: false,
            response: null,
            error: "Embedding model health check failed",
          },
        });
        setIsRecordInsightEmbedded(false);

        if (recordEmbedPollRef.current) {
          clearInterval(recordEmbedPollRef.current);
          recordEmbedPollRef.current = null;
        }

        console.error("Failed to check Insight status:", error);
      } finally {
        if (!cancelled && isInitial) {
          setIsCheckingLatticeReadiness(false);
          isInitial = false;
        }
      }
    };

    void checkLatticeReadiness();

    return () => {
      cancelled = true;
      if (recordEmbedPollRef.current) {
        clearInterval(recordEmbedPollRef.current);
        recordEmbedPollRef.current = null;
      }
    };
  }, [organization?.organizationId, projectId, recordId, selectedInsightModels.queryModelConfigId, selectedInsightModels.uploadModelConfigId, selectedInsightModels.embeddingModelConfigId, insightEmbedPollTrigger]);

  // One-off status fetch, plus a short bounded catch-up poll so a job that
  // was already queued/running elsewhere still has a chance to show live progress.
  useEffect(() => {
    if (!organization?.organizationId || !projectId) return;

    const CATCH_UP_POLL_INTERVAL_MS = 5000;
    const CATCH_UP_MAX_ATTEMPTS = 3;
    let cancelled = false;
    let attempts = 0;
    let timeoutId: ReturnType<typeof setTimeout> | null = null;

    const isEmbeddingComplete = (status: EmbeddingStatusResponseDTO) => {
      const classesDone =
        status.class_count === 0 ||
        status.embedded_class_count >= status.class_count;
      const relsDone =
        status.relationship_count === 0 ||
        status.embedded_relationship_count >= status.relationship_count;
      return classesDone && relsDone;
    };

    const poll = async () => {
      attempts += 1;
      try {
        setIsLoadingOntologyStatus(true);
        const status = await getEmbeddingStatus(
          organization.organizationId as number,
          projectId,
        );
        if (cancelled) return;
        setOntologyStatus(status);

        if (!isEmbeddingComplete(status) && attempts < CATCH_UP_MAX_ATTEMPTS) {
          timeoutId = setTimeout(poll, CATCH_UP_POLL_INTERVAL_MS);
        }
      } catch (error) {
        console.error("Failed to fetch ontology embedding status:", error);
      } finally {
        if (!cancelled) setIsLoadingOntologyStatus(false);
      }
    };

    void poll();

    return () => {
      cancelled = true;
      if (timeoutId) clearTimeout(timeoutId);
    };
  }, [organization?.organizationId, projectId]);

  // Polls only after the user actually started an embedding job this session.
  useEffect(() => {
    if (!organization?.organizationId || !projectId) return;
    if (ontologyPollTrigger === 0) return;

    const POLL_INTERVAL_MS = 5000;
    let cancelled = false;

    const isEmbeddingComplete = (status: EmbeddingStatusResponseDTO) => {
      const classesDone =
        status.class_count === 0 ||
        status.embedded_class_count >= status.class_count;
      const relsDone =
        status.relationship_count === 0 ||
        status.embedded_relationship_count >= status.relationship_count;
      return classesDone && relsDone;
    };

    const fetchStatus = async () => {
      try {
        setIsLoadingOntologyStatus(true);
        const status = await getEmbeddingStatus(
          organization.organizationId as number,
          projectId,
        );
        if (cancelled) return null;
        setOntologyStatus(status);
        return status;
      } catch (error) {
        console.error("Failed to fetch ontology embedding status:", error);
        return null;
      } finally {
        if (!cancelled) setIsLoadingOntologyStatus(false);
      }
    };

    ontologyPollRef.current = setInterval(async () => {
      const polled = await fetchStatus();
      if (polled && isEmbeddingComplete(polled) && ontologyPollRef.current) {
        clearInterval(ontologyPollRef.current);
        ontologyPollRef.current = null;
      }
    }, POLL_INTERVAL_MS);

    return () => {
      cancelled = true;
      if (ontologyPollRef.current) {
        clearInterval(ontologyPollRef.current);
        ontologyPollRef.current = null;
      }
    };
  }, [organization?.organizationId, projectId, ontologyPollTrigger]);

  // ============= RENDER HELPERS =============
  if (!hasLoaded || !organization) {
    return <RecordLoading />;
  }

  if (!record) {
    return <RecordLoading />;
  }

  const isInsightSupported = isInsightSupportedFileType(
    recordFileType,
    record?.uri,
    record?.name,
  );

  const hasLatticeRecordRequirements =
    isInsightSupported &&
    !!record.dataSourceId &&
    !!record.uri &&
    record.uri.trim().length > 0 &&
    record.uri.toLowerCase() !== "null";

  const ontologyReady =
    ontologyStatus !== null &&
    (ontologyStatus.class_count === 0 ||
      ontologyStatus.embedded_class_count >= ontologyStatus.class_count) &&
    (ontologyStatus.relationship_count === 0 ||
      ontologyStatus.embedded_relationship_count >=
      ontologyStatus.relationship_count);

  const canTriggerLatticeExtract =
    hasLatticeRecordRequirements &&
    isRecordInsightEmbedded &&
    (latticeMode === "discovery" || ontologyReady);

  const latticeSteps = [
    { text: t.translations.LATTICE_STEP_EMBED },
    {
      text: t.translations.LATTICE_STEP_ONTOLOGY,
      href: paths.dataSchema({ orgId: organizationId ?? "", projectId }),
    },
    { text: t.translations.LATTICE_STEP_MODE },
    { text: t.translations.LATTICE_STEP_TRIGGER },
    { text: t.translations.LATTICE_STEP_DECIDE },
  ];

  const tabs = [
    {
      label: t.translations.RECORD_INFORMATION,
      content: (
        <div className="flex flex-col xl:flex-row gap-6 mt-4">
          {/* Left Column - Properties */}
          <div className="w-full xl:w-1/2 space-y-4 pl-2">
            <PropertyTable
              title={t.translations.SYSTEM_PROPERTIES}
              rows={systemPropertiesRows}
              uri={record.uri ?? ""}
              recordName={record.name}
              projectId={projectId}
              recordId={recordId}
            />
            <PropertyTable
              title={t.translations.ADDITIONAL_PROPERTIES}
              rows={additionalPropertiesRows}
              onEditProperties={() => setIsPropertiesEditorOpen(true)}
            />
            {/* Delete a Record */}
            <ArchiveDelete
              actionType="archive"
              itemType="Record"
              itemName={record?.name || ""}
              onConfirm={async () => {
                if (organization && projectId && record) {
                  await archiveRecord(
                    organization.organizationId as number,
                    projectId as number,
                    recordId as number,
                    true,
                  );
                  window.location.href = paths.project({ orgId: organization.organizationId, projectId });
                }
              }}
            />
          </div>

          {/* Right Column - Tags & Relations */}
          <div className="w-full xl:w-1/2 space-y-4">
            {isInsightSupported && !isInsightHidden() ? (
              <RecordInsightChat
                organizationId={
                  organization?.organizationId
                    ? Number(organization.organizationId)
                    : undefined
                }
                projectId={projectId}
                recordId={record.id}
                recordName={record.name}
                recordUri={record.uri}
                onEmbeddingStatusChange={setIsRecordInsightEmbedded}
                isChatUnavailable={!hasCheckedInsightHealth || isChatUnavailable}
                isIngestionUnavailable={!hasCheckedInsightHealth || isIngestionUnavailable}
                selectedInsightModels={selectedInsightModels}
                onSelectedInsightModelsChange={setSelectedInsightModels}
                endpointHealth={endpointHealth}
              />
            ) : null}

            {/* Tags Card */}
            <RecordTagsPanel
              tags={tags}
              selectedTags={selectedTags}
              selectedIds={selectedIds}
              labels={labels}
              selectedLabels={selectedLabels}
              selectedLabelIds={selectedLabelIds}
              onSelectionChange={handleTagSelectionChange}
              onRemoveTag={handleRemoveTag}
              onLabelSelectionChange={handleLabelSelectionChange}
              onRemoveLabel={handleRemoveLabel}
              projectId={projectId}
              recordId={recordId}
              setTags={setTags}
              setSelectedTags={setSelectedTags}
              setSelectedIds={setSelectedIds}
              setLabels={setLabels}
              setSelectedLabels={setSelectedLabels}
              setSelectedLabelIds={setSelectedLabelIds}
              title={t.translations.TAGS}
            />

            {/* Related Records Card - Origins */}
            {isLoadingOrigins && originPage === 1 ? (
              <RelatedRecordsCardSkeleton rows={6} columns={3} />
            ) : (
              <RelatedRecordsCard
                title={`${t.translations.OUTGOING_}${record.name}${t.translations.OUTGOING_ARROW}`}
                columns={relatedRecordsColumns}
                rows={originRecords}
                onLoadMore={loadMoreOrigins}
                isLoading={isLoadingOrigins && originPage > 1}
                hasMore={hasMoreOrigins}
                onAddRelationship={() => openAddEdgeModal("outgoing")}
              />
            )}

            {/* Related Records Card - Destinations */}
            {isLoadingDestinations && destinationPage === 1 ? (
              <RelatedRecordsCardSkeleton rows={6} columns={3} />
            ) : (
              <div className="mt-4">
                <RelatedRecordsCard
                  title={`${t.translations.INCOMING_}${record.name}${t.translations.INCOMING_ARROW}`}
                  columns={relatedRecordsColumns}
                  rows={destinationRecords}
                  onLoadMore={loadMoreDestinations}
                  isLoading={isLoadingDestinations && destinationPage > 1}
                  hasMore={hasMoreDestinations}
                  onAddRelationship={() => openAddEdgeModal("incoming")}
                />
              </div>
            )}
          </div>
        </div>
      ),
    },
    {
      label: t.translations.GRAPH,
      content: <GraphClientPage projectId={projectId} recordId={recordId} />,
    },
    {
      label:
        (t.translations as Record<string, string>).PROVENANCE ||
        "Provenance",
      content: (
        <ProvenanceTab
          organizationId={organization.organizationId as number}
          projectId={projectId}
          recordId={recordId}
        />
      ),
    },
    {
      label: t.translations.RECORD_COLLECTIONS,
      content: (
        <RecordCollectionsTab
          organizationId={organization.organizationId as number}
          projectId={projectId}
          recordId={recordId}
        />
      ),
    },

    ...(recordClass?.name?.includes("Timeseries")
  ? [
      {
        label: t.translations.PLOT,
        content: (
          <PlotTab
            recordId={recordId}
            organizationId={organization.organizationId as number}
            projectId={projectId}
          />
        ),
      },
    ]
  : []),
    // conditionally include lattice tab
    ...(!isInsightHidden()
      ? [
        {
          label: t.translations.LATTICE_PAGE_TITLE,
          displayLabel: (
            <span className="inline-flex items-center gap-2">
              {t.translations.LATTICE_PAGE_TITLE}
              <BetaBadge size="xs" />
            </span>
          ),
          content: (
            <div className="mt-4 flex flex-col lg:flex-row gap-8 lg:gap-12 p-6">
              {/* Left: About Lattice */}
              <div className="lg:w-2/5 space-y-5">
                <div className="flex items-center gap-2">
                  <h2 className="text-lg font-semibold">
                    {t.translations.LATTICE_WIDGET_TITLE}
                  </h2>
                </div>
                <p className="text-sm text-base-content/60 leading-relaxed">
                  {t.translations.LATTICE_WIDGET_DESCRIPTION}
                </p>
                <div className="space-y-3">
                  <p className="text-xs font-semibold uppercase tracking-wide text-base-content/40">
                    {t.translations.LATTICE_HOW_IT_WORKS}
                  </p>
                  <ol className="space-y-3">
                    {latticeSteps.map((step, i) => (
                      <li
                        key={i}
                        className="flex gap-3 text-sm text-base-content/70"
                      >
                        <span className="size-5 rounded-full bg-base-300 flex items-center justify-center text-xs font-bold shrink-0 mt-0.5">
                          {i + 1}
                        </span>

                        {step.href ? (
                          <Link
                            href={step.href}
                            className="text-primary hover:underline"
                          >
                            {step.text}
                          </Link>
                        ) : (
                          step.text
                        )}
                      </li>
                    ))}
                  </ol>
                </div>
              </div>

              {/* Right: Controls */}
              <div className="flex-1 space-y-5">
                {!isInsightSupported ? (
                  <div className="alert alert-warning">
                    <SparklesIcon className="size-5 shrink-0" />
                    <span>
                      {t.translations.LATTICE_UNSUPPORTED_FILE_TOOLTIP}
                    </span>
                  </div>
                ) : (
                  <>
                    {!isRecordInsightEmbedded &&
                      isRecordInsightEmbedding && (
                        <div className="alert alert-warning">
                          <span className="flex-1 text-sm">
                            <span className="loading loading-spinner loading-sm" />
                            {t.translations.PROJECT_INSIGHT_STATUS_PROCESSING}
                          </span>
                        </div>
                      )}
                    {!isRecordInsightEmbedded &&
                      !isCheckingLatticeReadiness &&
                      !isRecordInsightEmbedding && (
                        <div className="alert alert-warning">
                          <span className="flex-1 text-sm">
                            {t.translations.LATTICE_NOT_EMBEDDED_WARNING}
                          </span>
                          <button
                            type="button"
                            className="btn btn-warning btn-sm shrink-0"
                            onClick={handleQueueInsightUpload}
                            disabled={isQueuingInsightUpload || isIngestionUnavailable}
                          >
                            {isQueuingInsightUpload ? (
                              <span className="loading loading-spinner loading-sm" />
                            ) : (
                              t.translations.LATTICE_QUEUE_FOR_EMBEDDING
                            )}
                          </button>
                        </div>
                      )}

                    {/* Ontology Embedding Status */}
                    <div className="space-y-2">
                      <div className="flex items-center justify-between">
                        <p className="text-sm font-medium">
                          {t.translations.LATTICE_ONTOLOGY_STATUS_TITLE}
                        </p>
                        {isLoadingOntologyStatus && !ontologyStatus && (
                          <span className="loading loading-spinner loading-xs text-base-content/40" />
                        )}
                      </div>
                      {ontologyStatus && (

                        <div className="rounded-lg border border-base-300/50 divide-y divide-base-300/50 text-sm">

                          {ontologyStatus.class_count === 0 &&
                            ontologyStatus.relationship_count === 0 ? (
                            <p className="px-4 py-3 text-base-content/50 text-xs">
                              {t.translations.LATTICE_ONTOLOGY_NO_SCHEMA}
                            </p>
                          ) : (
                            <>
                              <div className="flex items-center justify-between px-4 py-2">
                                <span className="text-base-content/70">
                                  {t.translations.LATTICE_ONTOLOGY_CLASSES}
                                </span>
                                <span
                                  className={
                                    ontologyStatus.embedded_class_count ===
                                      ontologyStatus.class_count
                                      ? "text-success font-medium"
                                      : "text-warning font-medium"
                                  }
                                >
                                  {ontologyStatus.embedded_class_count}{" "}
                                  {
                                    t.translations
                                      .LATTICE_ONTOLOGY_EMBEDDED_OF
                                  }{" "}
                                  {ontologyStatus.class_count}{" "}
                                  {
                                    t.translations
                                      .LATTICE_ONTOLOGY_EMBEDDED_LABEL
                                  }
                                </span>
                              </div>
                              <div className="flex items-center justify-between px-4 py-2">
                                <span className="text-base-content/70">
                                  {
                                    t.translations
                                      .LATTICE_ONTOLOGY_RELATIONSHIPS
                                  }
                                </span>
                                <span
                                  className={
                                    ontologyStatus.embedded_relationship_count ===
                                      ontologyStatus.relationship_count
                                      ? "text-success font-medium"
                                      : "text-warning font-medium"
                                  }
                                >
                                  {ontologyStatus.embedded_relationship_count}{" "}
                                  {
                                    t.translations
                                      .LATTICE_ONTOLOGY_EMBEDDED_OF
                                  }{" "}
                                  {ontologyStatus.relationship_count}{" "}
                                  {
                                    t.translations
                                      .LATTICE_ONTOLOGY_EMBEDDED_LABEL
                                  }
                                </span>
                              </div>
                            </>
                          )}
                        </div>
                      )}
                      {ontologyStatus &&
                        (ontologyStatus.class_count > 0 ||
                          ontologyStatus.relationship_count > 0) && (
                          <div className="flex items-start justify-between gap-3">
                            {!ontologyReady && (
                              <p className="text-xs text-base-content/50 leading-relaxed flex-1">
                                {t.translations.LATTICE_ONTOLOGY_NOT_READY}
                              </p>
                            )}
                            <button
                              type="button"
                              className="btn btn-outline btn-xs shrink-0 ml-auto"
                              onClick={handleQueueOntologyEmbeddings}
                              disabled={isQueuingOntologyEmbeddings || isEmbeddingModelUnavailable}
                            >
                              {isQueuingOntologyEmbeddings ? (
                                <span className="loading loading-spinner loading-xs" />
                              ) : (
                                t.translations
                                  .LATTICE_QUEUE_ONTOLOGY_EMBEDDINGS
                              )}
                            </button>
                          </div>
                        )}
                    </div>

                    <div className="space-y-2">
                      <p className="text-sm font-medium">
                        {t.translations.LATTICE_MODE_HEADER}
                      </p>
                      <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                        <button
                          type="button"
                          onClick={() => setLatticeMode("discovery")}
                          disabled={isTriggeringLatticeExtraction}
                          className={`rounded-xl border-2 p-4 text-left transition-colors ${latticeMode === "discovery"
                            ? "border-primary bg-primary/5"

                            : "border-base-300/50 hover:border-base-content/30"

                            }`}
                        >
                          <p className="font-semibold text-sm">
                            {t.translations.LATTICE_DISCOVERY}
                          </p>
                          <p className="mt-1 text-xs text-base-content/60 leading-relaxed">
                            {t.translations.LATTICE_DISCOVERY_TOOLTIP}
                          </p>
                        </button>
                        <button
                          type="button"
                          onClick={() => setLatticeMode("strict")}
                          disabled={isTriggeringLatticeExtraction}
                          className={`rounded-xl border-2 p-4 text-left transition-colors ${latticeMode === "strict"
                            ? "border-primary bg-primary/5"

                            : "border-base-300/50 hover:border-base-content/30"

                            }`}
                        >
                          <p className="font-semibold text-sm">
                            {t.translations.LATTICE_STRICT}
                          </p>
                          <p className="mt-1 text-xs text-base-content/60 leading-relaxed">
                            {t.translations.LATTICE_STRICT_TOOLTIP}
                          </p>
                        </button>
                      </div>
                    </div>

                    <div className="space-y-2">
                      <label className="flex items-center gap-2 text-sm font-medium cursor-pointer">
                        <input
                          type="checkbox"
                          className="checkbox checkbox-sm"
                          checked={isThresholdEnabled}
                          disabled={isTriggeringLatticeExtraction}
                          onChange={(e) => setIsThresholdEnabled(e.target.checked)}
                        />
                        {t.translations.LATTICE_CONFIDENCE_THRESHOLD_HEADER}
                      </label>
                      {isThresholdEnabled && (
                        <div className="pl-1">
                          <div className="flex items-center gap-3">
                            <input
                              type="range"
                              min={0}
                              max={100}
                              step={1}
                              value={confidenceThreshold}
                              disabled={isTriggeringLatticeExtraction}
                              onChange={(e) =>
                                setConfidenceThreshold(Number(e.target.value))
                              }
                              className="range range-sm flex-1"
                            />
                            <span className="text-sm font-medium w-12 text-right">
                              {confidenceThreshold}%
                            </span>
                          </div>
                          <p className="mt-1 text-xs text-base-content/60 leading-relaxed">
                            {t.translations.LATTICE_CONFIDENCE_THRESHOLD_TOOLTIP}
                          </p>
                        </div>
                      )}
                    </div>

                    <div className="flex flex-wrap items-center gap-3">
                      <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        onClick={onClickTriggerExtraction}
                        disabled={
                          isTriggeringLatticeExtraction ||
                          isCheckingLatticeReadiness ||
                          !canTriggerLatticeExtract
                        }
                      >
                        {isTriggeringLatticeExtraction ? (
                          <>
                            <span className="loading loading-spinner loading-sm" />{" "}
                            {t.translations.STARTING}…
                          </>
                        ) : isCheckingLatticeReadiness ? (
                          <>
                            <span className="loading loading-spinner loading-sm" />{" "}
                            {t.translations.CHECKING}…
                          </>
                        ) : (
                          <>
                            {t.translations.LATTICE_EXTRACT}{" "}
                            <ArrowTopRightOnSquareIcon className="size-4" />
                          </>
                        )}
                      </button>
                      <Link
                        href={paths.latticeDecisions({ orgId: organizationId ?? "", projectId })}
                        className="btn btn-ghost btn-sm"
                      >
                        {t.translations.LATTICE_VIEW_EXTRACTIONS}
                        <ArrowTopRightOnSquareIcon className="size-4" />
                      </Link>
                    </div>

                    {showConfirmDialog && (
                      <div
                        className="fixed inset-0 flex items-center justify-center bg-black bg-opacity-10 z-50"
                        style={{ backgroundColor: 'rgba(0, 0, 0, 0.4)' }}
                      >
                        <div className="bg-white rounded-lg p-6 max-w-md w-full shadow-lg">
                          <h3 className="text-lg font-semibold mb-4">
                            {t.translations.CONFIRM_EXTRACTION}
                          </h3>
                          <p className="mb-6">
                            {t.translations.CONFIRM_OVERWRITE_PREVIOUS_EXTRACTION}
                          </p>
                          <div className="flex justify-end gap-3">
                            <button
                              type="button"
                              className="btn btn-primary btn-sm"
                              onClick={async () => {
                                setShowConfirmDialog(false);
                                await handleTriggerLatticeExtraction();
                              }}
                            >
                              {t.translations.YES}
                            </button>
                            <button
                              type="button"
                              className="btn btn-ghost btn-sm"
                              onClick={() => setShowConfirmDialog(false)}
                            >
                              {t.translations.NO}
                            </button>

                          </div>
                        </div>
                      </div>
                    )}
                  </>
                )}
              </div>
            </div>
          ),
        },
      ]
      : []),
  ];

  // ============= MAIN RENDER =============
  return (
    <main className="min-h-screen bg-base-200/30">
      <section className="border-b border-base-300/50 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="flex flex-col gap-4 xl:flex-row xl:items-end xl:justify-between">
            <div className="min-w-0">
              <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                {t.translations.RECORD}
              </p>
              <div className="flex flex-wrap items-center gap-3">
                <h1 className="break-words text-2xl font-bold text-base-content sm:text-3xl">
                  {record.name}
                </h1>
                {isQueryModelUnavailable && (
                  <span className="badge badge-warning badge-sm">
                    LLM unavailable
                  </span>
                )}
                {isUploadModelUnavailable && (
                  <span className="badge badge-warning badge-sm">
                    VLM/OCR unavailable
                  </span>
                )}
                {isEmbeddingModelUnavailable && (
                  <span className="badge badge-warning badge-sm">
                    Embedding model unavailable
                  </span>
                )}
              </div>
              {record.classId ? (
                <div className="mt-3 flex flex-wrap items-center gap-2">
                  <span className="badge badge-primary h-auto min-h-6 whitespace-normal break-words px-3 py-1 text-center leading-tight">
                    {recordClass?.name ?? t.translations.NO_CLASS}
                  </span>
                  <button
                    onClick={() => setIsClassModalOpen(true)}
                    className="btn btn-ghost btn-xs btn-circle"
                    title={t.translations.EDIT_CLASS}
                  >
                    <PencilIcon className="size-4" />
                  </button>
                </div>
              ) : (
                <button
                  onClick={() => setIsClassModalOpen(true)}
                  className="btn btn-sm btn-outline mt-3"
                >
                  <PlusIcon className="w-4 h-4 mr-1" />
                  {t.translations.ADD_CLASS || "Add Class"}
                </button>
              )}
            </div>
          </div>
        </div>
      </section>

      <section className="mx-auto w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8">
        <Tabs
          tabs={tabs}
          className="mx-0"
          activeTab={tabs[activeTab].label}
          onTabChange={(label) =>
            setActiveTab(tabs.findIndex((tab) => tab.label === label))
          }
          rightAction={null}
        />
      </section>
      <ConfirmationModal
        isOpen={modal.isOpen}
        onClose={handleCloseModal}
        onConfirm={handleConfirmUnlink}
        tagName={modal.nameToRemove}
        recordName={modal.recordNameToRemove}
      />
      <AdditionalPropertiesEditor
        isOpen={isPropertiesEditorOpen}
        onClose={() => setIsPropertiesEditorOpen(false)}
        properties={
          record?.properties
            ? typeof record.properties === "string"
              ? JSON.parse(record.properties)
              : record.properties
            : {}
        }
        onSave={handleSaveProperties}
        isSaving={isSavingProperties}
      />
      <ClassSelectorModal
        isOpen={isClassModalOpen}
        onClose={() => setIsClassModalOpen(false)}
        currentClassId={record?.classId ?? null}
        onClassUpdate={handleClassUpdate}
        availableClasses={availableClasses}
        onCreateClass={handleCreateClass}
        isLoading={isLoadingClasses}
      />
      <AddEdgeModal
        isOpen={isAddEdgeModalOpen}
        onClose={() => setIsAddEdgeModalOpen(false)}
        currentRecord={{
          id: record.id,
          name: record.name,
          description: record.description,
          dataSourceName: record.dataSourceName,
        }}
        relationship={edgeRelationship}
        direction={edgeDirection}
        projectId={projectId}
        organizationId={organization?.organizationId as number}
        onSearchRecords={handleSearchRecords}
        onCreateRelationships={handleCreateRelationships}
      />
    </main>
  );
}