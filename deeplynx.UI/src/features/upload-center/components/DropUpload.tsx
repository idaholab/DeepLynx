"use client";
import { useLanguage } from "@/core/providers/Language";
import React, { useCallback, useRef, useState } from "react";
import { CloudArrowUpIcon } from "@heroicons/react/20/solid";

type Props = {
  multiple: boolean;
  disabled?: boolean;
  files: File[];
  onFilesChange: (files: File[]) => void;
  accept?: string; // optional, e.g. ".csv,.json"
};

export default function DropUpload({
  multiple,
  disabled,
  files,
  onFilesChange,
  accept,
}: Props) {
  const { t } = useLanguage();
  const inputRef = useRef<HTMLInputElement>(null);
  const [isDragging, setIsDragging] = useState(false);

  const triggerPicker = () => {
    if (!disabled) inputRef.current?.click();
  };

  const mergeFiles = useCallback(
    (incoming: File[]) => {
      if (!multiple) {
        onFilesChange(incoming.slice(0, 1));
        return;
      }
      // merge + de‑dupe by name/size/lastModified
      const key = (f: File) => `${f.name}-${f.size}-${f.lastModified}`;
      const map = new Map<string, File>();
      [...files, ...incoming].forEach((f) => map.set(key(f), f));
      onFilesChange([...map.values()]);
    },
    [files, multiple, onFilesChange],
  );

  const handleInput = (e: React.ChangeEvent<HTMLInputElement>) => {
    const list = Array.from(e.target.files || []);
    mergeFiles(list);
    // reset input so selecting the same file again fires change
    e.currentTarget.value = "";
  };

  const handleDrop = (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    setIsDragging(false);
    if (disabled) return;

    const dropped = Array.from(e.dataTransfer.files || []);
    if (dropped.length === 0) return;
    mergeFiles(dropped);
  };

  const handleDragOver = (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    if (!disabled) setIsDragging(true);
  };

  const handleDragLeave = (e: React.DragEvent<HTMLDivElement>) => {
    e.preventDefault();
    e.stopPropagation();
    setIsDragging(false);
  };

  const handleKey = (e: React.KeyboardEvent<HTMLDivElement>) => {
    if (disabled) return;
    if (e.key === "Enter" || e.key === " ") {
      e.preventDefault();
      triggerPicker();
    }
  };

  return (
    <div
      role='button'
      aria-label={t.translations.UPLOAD_CENTER_DROP_AREA_ARIA}
      tabIndex={disabled ? -1 : 0}
      aria-disabled={disabled}
      onClick={triggerPicker}
      onKeyDown={handleKey}
      onDrop={handleDrop}
      onDragOver={handleDragOver}
      onDragEnter={handleDragOver}
      onDragLeave={handleDragLeave}
      className={[
        "btn rounded-xl border-2 border-dashed rounded-xl p-10 transition",
        "flex flex-col items-center justify-center bg-base-100 text-center gap-2",
        disabled
          ? "opacity-30 pointer-events-none"
          : isDragging
            ? "border-soft-badge-content bg-soft-badge"
            : "border-soft-badge-content hover:bg-base-200",
      ].join(" ")}
    >
      {/* Hidden input that the container triggers */}
      <input
        ref={inputRef}
        type="file"
        multiple={multiple}
        accept={accept}
        className="hidden"
        onChange={handleInput}
        disabled={disabled}
      />

      <div className="flex flex-col items-center gap-2 text-lg font-medium">
        <CloudArrowUpIcon className="size-6 text-black" />
        {t.translations.UPLOAD_CENTER_DROP_FILES_HERE}
      </div>
      {accept && (
        <div className="text-xs opacity-60">
          {t.translations.ACCEPTED} {accept}
        </div>
      )}
    </div>
  );
}
