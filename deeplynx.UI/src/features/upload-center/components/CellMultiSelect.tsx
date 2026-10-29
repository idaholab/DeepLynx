// src/features/upload-center/components/CellMultiSelect.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { XMarkIcon } from "@heroicons/react/24/outline";
import { useCallback, useMemo, useRef, useState } from "react";
import FloatingPanel from "./FloatingPanel";

interface CellMultiSelectProps {
  ariaLabel: string;
  options: string[];
  selected: string[];
  onChange: (next: string[]) => void;
  isLoading?: boolean;
  disabled?: boolean;
  emptyText: string;
}

/**
 * Compact variant of NameMultiSelect for table cells: chips in the cell, and the
 * searchable checkbox list opens in a floating panel so the table can scroll freely.
 */
export default function CellMultiSelect({
  ariaLabel,
  options,
  selected,
  onChange,
  isLoading = false,
  disabled = false,
  emptyText,
}: CellMultiSelectProps) {
  const { t } = useLanguage();
  const [isOpen, setIsOpen] = useState(false);
  const [search, setSearch] = useState("");
  const anchorRef = useRef<HTMLButtonElement>(null);
  const close = useCallback(() => setIsOpen(false), []);

  const filtered = useMemo(() => {
    const term = search.trim().toLowerCase();
    return term
      ? options.filter((name) => name.toLowerCase().includes(term))
      : options;
  }, [options, search]);

  const toggle = (name: string) =>
    onChange(
      selected.includes(name)
        ? selected.filter((n) => n !== name)
        : [...selected, name],
    );

  return (
    <>
      <button
        ref={anchorRef}
        type="button"
        aria-label={ariaLabel}
        aria-expanded={isOpen}
        className="select select-primary h-auto min-h-10 w-full min-w-44 flex-wrap items-center gap-1 whitespace-normal py-1 text-left"
        disabled={disabled}
        onClick={() => setIsOpen((open) => !open)}
      >
        {isLoading ? (
          <span className="text-base-content/60">{t.translations.LOADING}</span>
        ) : selected.length === 0 ? (
          <span className="text-base-content/60">
            {t.translations.NONE_SELECTED}
          </span>
        ) : (
          selected.map((name) => (
            <span
              key={name}
              className="badge gap-1 border-transparent bg-soft-badge text-soft-badge-content"
            >
              {name}
              <span
                role="button"
                tabIndex={0}
                aria-label={`${t.translations.REMOVE} ${name}`}
                className="cursor-pointer"
                onClick={(e) => {
                  e.stopPropagation();
                  toggle(name);
                }}
                onKeyDown={(e) => {
                  if (e.key === "Enter" || e.key === " ") {
                    e.preventDefault();
                    e.stopPropagation();
                    toggle(name);
                  }
                }}
              >
                <XMarkIcon className="size-3" />
              </span>
            </span>
          ))
        )}
      </button>

      <FloatingPanel
        anchorRef={anchorRef}
        isOpen={isOpen}
        onClose={close}
        width={288}
      >
        <input
          type="text"
          placeholder={t.translations.SEARCH}
          className="input input-bordered mb-3 w-full"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <div className="flex max-h-48 flex-col gap-2 overflow-y-auto">
          {filtered.length === 0 ? (
            <span className="text-sm text-base-content/60">{emptyText}</span>
          ) : (
            filtered.map((name) => (
              <label
                key={name}
                className="label cursor-pointer justify-start gap-2"
              >
                <input
                  type="checkbox"
                  className="checkbox checkbox-primary"
                  checked={selected.includes(name)}
                  onChange={() => toggle(name)}
                />
                <span className="label-text">{name}</span>
              </label>
            ))
          )}
        </div>
      </FloatingPanel>
    </>
  );
}
