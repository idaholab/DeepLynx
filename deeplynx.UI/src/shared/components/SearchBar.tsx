// src/shared/components/SearchBar.tsx
"use client";

import {
  ClockIcon,
  MagnifyingGlassIcon,
  XMarkIcon,
} from "@heroicons/react/24/outline";
import React, { useRef, useState } from "react";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { paths } from "@/core/router/paths";

interface Filter {
  id: number;
  term: string;
}

interface SearchBarProps {
  placeholder?: string;
  className?: string;
  onChange?: (e: React.ChangeEvent<HTMLInputElement>) => void;
  onEnter?: (value: string) => void;
  onSubmit?: (payload: { query: string; option?: string }) => void;
  value?: string;
  options?: { name: string; value: string }[];
  selectedOption?: string;
  onOptionChange?: (option: string) => void;
  activeFilters?: Filter[];
  onRemoveFilter?: (id: number) => void;
  onClearAll?: () => void;
  resultCount?: number;
  showResultsMessage?: boolean;
  aditionalFilters?: boolean;
  /** Autocomplete suggestions to show under the input. */
  suggestions?: string[];
  /** Called when the user clicks a suggestion. */
  onSuggestionSelect?: (suggestion: string) => void;
  /** Whether autocomplete suggestions are currently loading. */
  isLoadingSuggestions?: boolean;
  /** Recent search terms to show when the input is focused and empty. */
  recentSearches?: string[];
  onRecentSearchSelect?: (term: string) => void;
  onRecentSearchRemove?: (term: string) => void;
  onRecentSearchesClear?: () => void;
}

const SearchBar: React.FC<SearchBarProps> = ({
  placeholder,
  className = "",
  onChange,
  onEnter,
  onSubmit,
  value,
  options = [
    { name: "Anywhere", value: "Anywhere" },
    { name: "Time Range", value: "Time Range" },
    { name: "Class", value: "ClassName" },
    { name: "Tag", value: "Tags" },
    { name: "Original Data ID", value: "OriginalId" },
    { name: "Data Source", value: "DataSourceName" },
    { name: "Properties", value: "Properties" },
  ],
  selectedOption,
  onOptionChange,
  activeFilters = [],
  onRemoveFilter,
  onClearAll,
  resultCount,
  showResultsMessage,
  aditionalFilters = true,
  suggestions = [],
  onSuggestionSelect,
  isLoadingSuggestions = false,
  recentSearches = [],
  onRecentSearchSelect,
  onRecentSearchRemove,
  onRecentSearchesClear,
}) => {
  const { t } = useLanguage();
  const { organization } = useOrganizationSession();
  const inputRef = useRef<HTMLInputElement>(null);

  // Handle controlled/uncontrolled input
  const [internalValue, setInternalValue] = useState<string>("");
  const [isFocused, setIsFocused] = useState(false);
  const isControlled = value !== undefined && onChange !== undefined;
  const currentValue = isControlled ? value : internalValue;

  // Handle controlled/uncontrolled dropdown
  const [internalOption, setInternalOption] = useState<string | undefined>(
    options[0].value,
  );
  const optionControlled =
    selectedOption !== undefined && onOptionChange !== undefined;
  const currentOption = optionControlled ? selectedOption : internalOption;

  const handleSubmit = () => {
    const trimmedValue = currentValue.trim();
    if (onSubmit) {
      onSubmit({ query: trimmedValue, option: currentOption });
    } else if (onEnter) {
      onEnter(trimmedValue);
    }
  };

  const handleClearInput = () => {
    if (isControlled && onChange) {
      onChange({
        target: { value: "" },
      } as React.ChangeEvent<HTMLInputElement>);
    } else {
      setInternalValue("");
    }
    onClearAll?.();
  };

  const showSuggestions =
    isFocused &&
    suggestions.length > 0 &&
    (currentValue ?? "").trim().length > 0;
  const showSuggestionPanel =
    isFocused &&
    (currentValue ?? "").trim().length >= 2 &&
    !isLoadingSuggestions;
  const showRecentSearches =
    isFocused &&
    (currentValue ?? "").trim().length === 0 &&
    recentSearches.length > 0 &&
    !!onRecentSearchSelect;

  return (
    <div className={className}>
      <div className="flex gap-2 w-full">
        {/* Search Input */}
        <div className="relative flex-1 min-w-0">
          <MagnifyingGlassIcon className="absolute left-4 top-5 transform -translate-y-1/2 w-5 h-5 text-base-content" />

          <input
            ref={inputRef}
            type="text"
            placeholder={placeholder}
            className="w-full pl-12 pr-4 py-2 rounded-full border border-base-content/25 bg-base-100 shadow-sm shadow-base-content/10 focus:outline-none focus:ring-2 focus:ring-primary text-info-content"
            onChange={
              isControlled ? onChange : (e) => setInternalValue(e.target.value)
            }
            onKeyDown={(e) => {
              if (e.key === "Enter") {
                handleSubmit();
                setIsFocused(false);
              } else if (e.key === "Escape") {
                setIsFocused(false);
              }
            }}
            onFocus={() => setIsFocused(true)}
            onBlur={() => setIsFocused(false)}
            value={currentValue}
          />

          {isLoadingSuggestions && (
            <span
              className={`loading loading-spinner loading-sm absolute top-1/2 -translate-y-1/2 text-primary ${currentValue ? "right-12" : "right-4"}`}
              role="status"
              aria-label="Loading suggestions"
            />
          )}

          {currentValue && (
            <button
              type="button"
              onClick={handleClearInput}
              className="absolute right-4 top-5 transform -translate-y-1/2 text-base-content opacity-70 hover:opacity-100"
              aria-label={t.translations?.CLEAR_SEARCH ?? "Clear search"}
            >
              <XMarkIcon className="size-6" />
            </button>
          )}

          {showSuggestionPanel && (
            <div
              className={`${
                showSuggestions ? "aura text-primary" : ""
              } absolute left-0 right-0 top-full z-20 mt-1 block`}
            >
              {showSuggestions ? (
                <ul className="relative max-h-72 overflow-y-auto rounded-box border border-base-content/25 bg-base-100 shadow-lg">
                  {suggestions.map((suggestion) => (
                    <li key={suggestion}>
                      <button
                        type="button"
                        className="w-full px-4 py-2 text-left text-sm text-base-content hover:bg-base-200"
                        onMouseDown={(e) => e.preventDefault()}
                        onClick={() => {
                          onSuggestionSelect?.(suggestion);
                          setIsFocused(false);
                        }}
                      >
                        {suggestion}
                      </button>
                    </li>
                  ))}
                </ul>
              ) : (
                <div className="relative rounded-box border border-base-content/25 bg-base-100 p-4 text-center shadow-lg">
                  <p className="mt-1 text-xs text-base-content/60">
                    {t.translations.NO_RECORDS}
                  </p>
                </div>
              )}
            </div>
          )}

          {showRecentSearches && (
            <div className="absolute left-0 right-0 top-full z-20 mt-1 block">
              <div className="relative rounded-box border border-base-content/25 bg-base-100 shadow-lg">
                <div className="flex items-center justify-between px-4 pt-2 pb-1">
                  <span className="text-xs font-medium text-base-content/60">
                    {t.translations.RECENT_SEARCHES}
                  </span>
                  {onRecentSearchesClear && (
                    <button
                      type="button"
                      className="text-xs text-primary hover:underline"
                      onMouseDown={(e) => e.preventDefault()}
                      onClick={onRecentSearchesClear}
                    >
                      {t.translations.CLEAR}
                    </button>
                  )}
                </div>
                <ul className="max-h-72 overflow-y-auto">
                  {recentSearches.map((term) => (
                    <li
                      key={term}
                      className="flex items-center hover:bg-base-200"
                    >
                      <button
                        type="button"
                        className="flex min-w-0 flex-1 items-center gap-3 px-4 py-2 text-left text-sm text-base-content"
                        onMouseDown={(e) => e.preventDefault()}
                        onClick={() => {
                          onRecentSearchSelect(term);
                          setIsFocused(false);
                        }}
                      >
                        <ClockIcon className="h-4 w-4 shrink-0 opacity-60" />
                        <span className="truncate">{term}</span>
                      </button>
                      {onRecentSearchRemove && (
                        <button
                          type="button"
                          className="px-3 py-2 text-base-content opacity-50 hover:opacity-100"
                          aria-label={t.translations.REMOVE ?? "Remove"}
                          onMouseDown={(e) => e.preventDefault()}
                          onClick={() => onRecentSearchRemove(term)}
                        >
                          <XMarkIcon className="h-4 w-4" />
                        </button>
                      )}
                    </li>
                  ))}
                </ul>
              </div>
            </div>
          )}

          <div className="text-right mt-1">
            <a
              href={paths.queryBuilder({
                orgId: organization?.organizationId ?? "",
              })}
              className="text-sm underline text-primary hover:underline"
            >
              {aditionalFilters && t.translations.ADDITIONAL_FILTERS}
            </a>
          </div>
        </div>
      </div>
    </div>
  );
};

export default SearchBar;
