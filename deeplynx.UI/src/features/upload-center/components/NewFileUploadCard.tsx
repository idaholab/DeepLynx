// src/features/upload-center/components/NewFileUploadCard.tsx

"use client";
import { FileMetadata } from "@/shared/types/types";
import { useLanguage } from "@/core/providers/Language";
import { TrashIcon } from "@heroicons/react/24/outline";
import {
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type ChangeEvent,
} from "react";
import type { ClassResponseDto } from "@/shared/types/responseDTOs";
import SearchBar from "@/shared/components/SearchBar";
import PaginationControls from "@/shared/components/PaginationControls";
import { formatLocalDateTime } from "@/shared/lib/dateTime";
import { createMetadataUploadSchema } from "./metadataUploadSchema";
import { getClass } from "@/shared/api/classServices";
import { useRecordPicker } from "../hooks/useRecordPicker";
import { formatBytes } from "../lib/uploadToastManager";

const interpolate = (
  template: string,
  values: Record<string, string | number>,
) =>
  Object.entries(values).reduce(
    (result, [key, value]) => result.replace(`{${key}}`, String(value)),
    template,
  );

const getFileExtension = (fileName: string) => {
  const dot = fileName.lastIndexOf(".");
  return dot > 0 && dot < fileName.length - 1
    ? fileName.slice(dot + 1).toUpperCase()
    : "";
};

interface NewFileUploadCardProps {
  defaultName?: string;
  /** Used to show the file's extension and size next to its name. */
  file?: File;
  fileIndex: number;
  disableMetadataFile?: boolean;
  onMetadataChange: (fileIndex: number, metadata: FileMetadata) => void;
  onRemove?: () => void;
  availableClasses: ClassResponseDto[];
  isLoadingClasses: boolean;
  organizationId: number;
  projectId: number;
  uploadError?: string;
  /** Whether this file is the one Steps 2 and 3 are currently editing. */
  isActive?: boolean;
  onSelect?: () => void;
}

export default function NewFileUploadCard({
  defaultName = "",
  file,
  fileIndex,
  disableMetadataFile = false,
  onMetadataChange,
  onRemove,
  availableClasses,
  isLoadingClasses,
  organizationId,
  projectId,
  uploadError,
  isActive = false,
  onSelect,
}: NewFileUploadCardProps) {
  const { t } = useLanguage();
  const metadataUploadSchema = useMemo(
    () =>
      createMetadataUploadSchema({
        NAME_REQUIRED: t.translations.NAME_REQUIRED,
        DESCRIPTION_REQUIRED: t.translations.DESCRIPTION_REQUIRED,
        ORIGINAL_ID_REQUIRED: t.translations.ORIGINAL_ID_REQUIRED,
        CLASS_ID_MUST_BE_NUMBER_NOT_STRING:
          t.translations.CLASS_ID_MUST_BE_NUMBER_NOT_STRING,
        CLASS_ID_MUST_BE_INTEGER: t.translations.CLASS_ID_MUST_BE_INTEGER,
        CLASS_ID_MUST_BE_GREATER_THAN_ZERO:
          t.translations.CLASS_ID_MUST_BE_GREATER_THAN_ZERO,
      }),
    [t],
  );
  const [recordMode, setRecordMode] = useState<"new" | "update">("new");
  const [targetRecordId, setTargetRecordId] = useState("");
  const [selectedRecordLabel, setSelectedRecordLabel] = useState("");
  const [recordSearchInput, setRecordSearchInput] = useState("");
  const [metadataFile, setMetadataFile] = useState<File | undefined>(undefined);
  const [metadataPreview, setMetadataPreview] = useState<
    Record<string, unknown> | undefined
  >(undefined);
  const [metadataPreviewError, setMetadataPreviewError] = useState("");
  const [showClassIdHelp, setShowClassIdHelp] = useState(false);
  const metadataFileInputRef = useRef<HTMLInputElement | null>(null);
  const picker = useRecordPicker(
    organizationId,
    projectId,
    recordMode === "update",
  );
  const metadataInputId = `metadata-file-${fileIndex}`;
  const metadataHelpId = `metadata-file-help-${fileIndex}`;

  const clearMetadataFile = () => {
    setMetadataFile(undefined);
    setMetadataPreview(undefined);
    setMetadataPreviewError("");
    setShowClassIdHelp(false);
    if (metadataFileInputRef.current) {
      metadataFileInputRef.current.value = "";
    }
  };

  const getPreviewString = (
    source: Record<string, unknown> | undefined,
    pascalKey: string,
    camelKey: string,
  ): string | undefined => {
    if (!source) return undefined;
    const value = source[pascalKey] ?? source[camelKey];
    if (value === undefined || value === null) return undefined;
    if (typeof value === "string") return value.trim() || undefined;
    if (typeof value === "number") return String(value);
    if (Array.isArray(value)) {
      const joined = value
        .filter((item): item is string => typeof item === "string")
        .join(", ");
      return joined || undefined;
    }
    return undefined;
  };

  const handleMetadataFileChange = async (e: ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) {
      clearMetadataFile();
      return;
    }

    if (!file.name.toLowerCase().endsWith(".json")) {
      clearMetadataFile();
      setMetadataPreviewError(t.translations.METADATA_FILE_JSON_ONLY);
      return;
    }

    try {
      const content = await file.text();
      const parsedJson: unknown = JSON.parse(content);

      const result = metadataUploadSchema.safeParse(parsedJson);

      if (!result.success) {
        const message = result.error.issues
          .map((issue) => {
            const path = issue.path.join(".") || "metadata";
            return `${path}: ${issue.message}`;
          })
          .join("\n");

        clearMetadataFile();
        setMetadataPreviewError(message);
        return;
      }

      const metadata = result.data;

      if (metadata.ClassId != null) {
        try {
          await getClass(Number(projectId), metadata.ClassId, true);
        } catch (error) {
          clearMetadataFile();
          setMetadataPreviewError(
            interpolate(t.translations.CLASS_ID_DOES_NOT_EXIST_IN_PROJECT, {
              id: metadata.ClassId,
            }),
          );
          setShowClassIdHelp(true);
          return;
        }
      }

      setMetadataFile(file);
      setMetadataPreview(metadata as Record<string, unknown>);
      setMetadataPreviewError("");
      setShowClassIdHelp(false);
    } catch {
      clearMetadataFile();
      setMetadataPreviewError(t.translations.METADATA_FILE_INVALID_JSON_OBJECT);
    }
  };

  const handleSelectRecord = useCallback((id: string, name: string) => {
    setTargetRecordId(id);
    setSelectedRecordLabel(name);
  }, []);

  const handleSearchSubmit = useCallback(
    ({ query }: { query: string; option?: string }) => {
      picker.setSearchQuery(query.trim());
    },
    [picker.setSearchQuery],
  );

  const handleClearSearch = useCallback(() => {
    setRecordSearchInput("");
    picker.setSearchQuery("");
  }, [picker.setSearchQuery]);

  useEffect(() => {
    if (recordMode !== "update") {
      setRecordSearchInput("");
      picker.setSearchQuery("");
    }
  }, [recordMode, picker.setSearchQuery]);

  useEffect(() => {
    setTargetRecordId("");
    setSelectedRecordLabel("");
  }, [projectId]);

  useEffect(() => {
    if (disableMetadataFile && metadataFile) {
      clearMetadataFile();
    }
  }, [disableMetadataFile, metadataFile]);

  useEffect(() => {
    const metadata: FileMetadata = {
      name: defaultName,
      description: "",
      recordMode,
      ...(recordMode === "update" && targetRecordId ? { targetRecordId } : {}),
      ...(metadataFile && { metadataFile }),
    };
    onMetadataChange(fileIndex, metadata);
  }, [
    defaultName,
    recordMode,
    targetRecordId,
    metadataFile,
    fileIndex,
    onMetadataChange,
  ]);

  return (
    <div className="relative my-2">
      <button
        type="button"
        aria-pressed={isActive}
        title={defaultName}
        onClick={onSelect}
        className={`flex w-full min-w-0 items-center justify-between gap-4 rounded-lg border px-3 py-2 text-left text-md transition ${isActive
          ? "border-primary bg-base-100 font-medium text-base-content ring-1 ring-primary"
          : "border-base-300/50 bg-base-100 text-base-content/70 hover:bg-base-200 hover:text-base-content"
          }`}
      >
        <span className="truncate">{defaultName}</span>
        {file && (
          <span className="shrink-0 text-sm text-base-content/60">
            {[getFileExtension(file.name), formatBytes(file.size)]
              .filter(Boolean)
              .join(" · ")}
          </span>
        )}
      </button>
      {onRemove && (
        <button
          type="button"
          className="btn btn-ghost btn-sm btn-square absolute left-full top-1/2 ml-0 -translate-y-1/2 text-error hover:bg-error/10"
          aria-label={`${t.translations.REMOVE} ${defaultName}`}
          title={t.translations.REMOVE}
          onClick={onRemove}
        >
          <TrashIcon className="size-5" />
        </button>
      )}
    </div>
  );
}
