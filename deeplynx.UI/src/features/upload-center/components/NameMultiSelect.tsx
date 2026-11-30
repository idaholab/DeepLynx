// src/features/upload-center/components/NameMultiSelect.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { PlusIcon, XMarkIcon } from "@heroicons/react/24/outline";
import { useEffect, useMemo, useRef, useState } from "react";

interface NameMultiSelectProps {
  label: string;
  /** Names of every option the user can pick. */
  options: string[];
  /** Currently selected names. */
  selected: string[];
  onChange: (next: string[]) => void;
  isLoading?: boolean;
  disabled?: boolean;
  emptyText: string;
  /** When provided, a button is shown in the dropdown footer to create a new option. */
  onAddNew?: () => void;
  addNewLabel?: string;
}

/**
 * Searchable checkbox dropdown that shows the selection as removable chips.
 * Works on names (not ids) because the record create payload takes
 * tags / sensitivity_labels as string[].
 */
export default function NameMultiSelect({
  label,
  options,
  selected,
  onChange,
  isLoading = false,
  disabled = false,
  emptyText,
  onAddNew,
  addNewLabel,
}: NameMultiSelectProps) {
  const { t } = useLanguage();
  const [isOpen, setIsOpen] = useState(false);
  const [search, setSearch] = useState("");
  const containerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const handleClickOutside = (e: MouseEvent) => {
      if (
        containerRef.current &&
        !containerRef.current.contains(e.target as Node)
      ) {
        setIsOpen(false);
      }
    };
    document.addEventListener("mousedown", handleClickOutside);
    return () => document.removeEventListener("mousedown", handleClickOutside);
  }, []);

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
    <div className="space-y-2" ref={containerRef}>
      <span className="text-sm font-semibold uppercase text-base-content">
        {label}
      </span>

      <div className="relative">
        <button
          type="button"
          className="select select-primary h-auto min-h-10 w-full flex-wrap items-center gap-1 whitespace-normal py-1 text-left"
          disabled={disabled}
          onClick={() => setIsOpen((open) => !open)}
        >
          {isLoading ? (
            <span className="text-base-content/60">
              {t.translations.LOADING}
            </span>
          ) : selected.length === 0 ? (
            <span className="text-base-content/60">
              {t.translations.NONE_SELECTED}
            </span>
          ) : (
            selected.map((name) => (
              <span key={name} className="badge gap-1 border-transparent bg-soft-badge text-soft-badge-content">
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

        {isOpen && (
          <div className="absolute z-50 mt-2 w-full rounded-box bg-base-100 p-4 shadow-lg">
            <input
              type="text"
              placeholder={t.translations.SEARCH}
              className="input input-bordered mb-3 w-full"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
            <div className="flex max-h-48 flex-col gap-2 overflow-y-auto">
              {filtered.length === 0 ? (
                <span className="text-sm text-base-content/60">
                  {emptyText}
                </span>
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
            {onAddNew && (
              <div className="mt-3">
                <button
                  type="button"
                  className="btn btn-primary btn-sm"
                  onClick={() => {
                    setIsOpen(false);
                    onAddNew();
                  }}
                >
                  <PlusIcon className="size-5" />
                  <span>{addNewLabel}</span>
                </button>
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  );
}
