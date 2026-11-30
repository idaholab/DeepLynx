"use client";

import { useLanguage } from "@/core/providers/Language";
import { CHUNK_THRESHOLD } from "@/features/upload-center/api/fileUploadServices";
import { useEffect, useRef, useState } from "react";
import toast from "react-hot-toast";
import { ExistingFile, FileMetadata } from "@/shared/types/types";
import type { ClassResponseDto } from "@/shared/types/responseDTOs";
import DropUpload from "./DropUpload";
import NewFileUploadCard from "./NewFileUploadCard";

interface FileUploadSectionProps {
  selectedFiles: File[];
  setSelectedFiles: (files: File[]) => void;
  dropKey: number;
  handleMetadataChange: (fileIndex: number, metadata: FileMetadata) => void;
  uploadErrorByFileIndex: Record<number, string>;
  targetFileId: string;
  setTargetFileId: (id: string) => void;
  availableFiles: ExistingFile[];
  availableClasses: ClassResponseDto[];
  isLoadingClasses: boolean;
  needsTarget: boolean;
  isUploading: boolean;
  canUpload: boolean;
  onUpload: () => Promise<void>;
  /** Called when Upload is clicked while required fields are missing. */
  onFocusMissingField: () => void;
  onRemoveAt: (idx: number) => void;
  projectId: number;
  organizationId: number;
  /** Index of the file Steps 2 and 3 are editing; clicking a file card selects it. */
  activeFileIndex: number;
  onSelectFile: (index: number) => void;
}

export default function FileUploadSection({
  selectedFiles,
  setSelectedFiles,
  dropKey,
  handleMetadataChange,
  uploadErrorByFileIndex,
  targetFileId,
  setTargetFileId,
  availableFiles,
  availableClasses,
  isLoadingClasses,
  needsTarget,
  isUploading,
  canUpload,
  onUpload,
  onFocusMissingField,
  onRemoveAt,
  projectId,
  organizationId,
  activeFileIndex,
  onSelectFile,
}: FileUploadSectionProps) {
  const { t } = useLanguage();
  const isLargeFile = (file: File) => file.size >= CHUNK_THRESHOLD;
  // "Next" walks through the files; on the last one the same button uploads.
  const isLastFile = activeFileIndex >= selectedFiles.length - 1;

  // Show a floating copy of the Next/Upload button once the inline button row has
  // scrolled up out of view (i.e. the user is further down the page).
  const actionRowRef = useRef<HTMLDivElement>(null);
  const [isActionRowScrolledPast, setIsActionRowScrolledPast] = useState(false);
  const hasFiles = selectedFiles.length > 0;

  useEffect(() => {
    const row = actionRowRef.current;
    if (!row) {
      setIsActionRowScrolledPast(false);
      return;
    }
    const observer = new IntersectionObserver(([entry]) => {
      setIsActionRowScrolledPast(
        !entry.isIntersecting && entry.boundingClientRect.top < 0,
      );
    });
    observer.observe(row);
    return () => observer.disconnect();
  }, [hasFiles]);

  const renderPrimaryButton = (extraClassName = "") => (
    <button
      type="button"
      className={`btn btn-sm ${canUpload ? "btn-secondary" : "btn-outline"} ${extraClassName}`}
      onClick={() => {
        if (isLastFile) {
          // Not ready yet: take the user to the first missing field instead.
          if (canUpload) void onUpload();
          else onFocusMissingField();
          return;
        }
        onSelectFile(activeFileIndex + 1);
        // From further down the page, bring the user back up to the next file's details.
        if (isActionRowScrolledPast) {
          window.scrollTo({ top: 0, behavior: "smooth" });
        }
      }}
      disabled={isUploading}
    >
      {isUploading ? (
        <>
          <span className="loading loading-spinner loading-xs"></span>
          {t.translations.UPLOADING}
        </>
      ) : isLastFile ? (
        selectedFiles.length > 1
          ? t.translations.UPLOAD_CENTER_UPLOAD_FILES
          : t.translations.UPLOAD_CENTER_UPLOAD_FILE
      ) : (
        t.translations.UPLOAD_CENTER_NEXT_FILE
      )}
    </button>
  );
  const cardKeys = (() => {
    const occurrences = new Map<string, number>();
    return selectedFiles.map((file) => {
      const baseKey = `${file.name}-${file.size}-${file.lastModified}`;
      const count = (occurrences.get(baseKey) ?? 0) + 1;
      occurrences.set(baseKey, count);
      return `${baseKey}-${count}`;
    });
  })();

  const handleFilesChange = (files: File[]) => {
    const largeCount = files.filter(isLargeFile).length;
    if (largeCount <= 1) {
      setSelectedFiles(files);
      return;
    }

    let hasKeptLarge = false;
    const filtered = files.filter((file) => {
      if (!isLargeFile(file)) return true;
      if (hasKeptLarge) return false;
      hasKeptLarge = true;
      return true;
    });

    setSelectedFiles(filtered);
    toast.error(t.translations.ONLY_ONE_LARGE_FILE_ALLOWED);
  };

  return (
    <>
      {needsTarget && (
        <fieldset>
          <label className="label text-base-content font-bold">
            {t.translations.SELECT_EXISTING_FILE}
            <select
              value={targetFileId}
              onChange={(e) => setTargetFileId(e.target.value)}
              className="select select-info select-sm mt-2"
              required
            >
              <option value="" disabled>
                {t.translations.SELECT_EXISTING_FILE}
              </option>
              {availableFiles.map((f) => (
                <option key={f.id} value={f.id}>
                  {f.name}
                </option>
              ))}
            </select>
          </label>
        </fieldset>
      )}

      {/* Drop Upload */}
      <DropUpload
        key={dropKey}
        multiple={true}
        files={selectedFiles}
        onFilesChange={handleFilesChange}
        disabled={(needsTarget && !targetFileId) || isUploading}
      />

      {/* File Cards */}
      {selectedFiles.length > 0 &&
        selectedFiles.map((file, index) => (
          <NewFileUploadCard
            key={cardKeys[index]}
            defaultName={file.name}
            file={file}
            fileIndex={index}
            disableMetadataFile={false}
            onMetadataChange={handleMetadataChange}
            onRemove={() => onRemoveAt(index)}
            availableClasses={availableClasses}
            isLoadingClasses={isLoadingClasses}
            organizationId={organizationId}
            projectId={projectId}
            uploadError={uploadErrorByFileIndex[index]}
            isActive={index === activeFileIndex}
            onSelect={() => onSelectFile(index)}
          />
        ))}

      {selectedFiles.length > 0 && (
        <div ref={actionRowRef} className="mt-4 flex justify-end gap-2">
          <button
            type="button"
            className="btn btn-ghost btn-sm"
            onClick={() => onSelectFile(activeFileIndex - 1)}
            disabled={isUploading || activeFileIndex <= 0}
          >
            {t.translations.PREVIOUS}
          </button>
          {/* Stays colorless until every file is ready; then it takes the action color. */}
          {renderPrimaryButton()}
        </div>
      )}

      {hasFiles && isActionRowScrolledPast && (
        <div className="fixed bottom-6 right-6 z-50">
          {renderPrimaryButton("shadow-lg")}
        </div>
      )}
    </>
  );
}
