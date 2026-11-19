// src/features/upload-center/components/KeyValueEditor.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { PlusIcon, TrashIcon } from "@heroicons/react/24/outline";

export type KeyValuePair = { key: string; value: string };

export const EMPTY_KEY_VALUE_PAIR: KeyValuePair = { key: "", value: "" };

interface KeyValueEditorProps {
  pairs: KeyValuePair[];
  onChange: (next: KeyValuePair[]) => void;
  disabled?: boolean;
}

/**
 * Converts the editor rows to a properties object. Rows without a key are
 * skipped; if a key repeats, the last row wins.
 */
export function keyValuePairsToProperties(
  pairs: KeyValuePair[],
): Record<string, string> {
  const properties: Record<string, string> = {};
  for (const { key, value } of pairs) {
    const trimmedKey = key.trim();
    if (trimmedKey) properties[trimmedKey] = value;
  }
  return properties;
}

export type KeyValueJsonResult =
  | { ok: true; pairs: KeyValuePair[] }
  | { ok: false; reason: "invalidJson" | "notObject" }
  | { ok: false; reason: "nestedValue"; key: string };

/**
 * Parses the text of a flat JSON object into editor rows. Strings, numbers and
 * booleans become string values; nested objects/arrays are rejected so a value is
 * never silently turned into text.
 */
export function parseKeyValueJson(text: string): KeyValueJsonResult {
  let parsed: unknown;
  try {
    parsed = JSON.parse(text);
  } catch {
    return { ok: false, reason: "invalidJson" };
  }
  if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
    return { ok: false, reason: "notObject" };
  }

  const pairs: KeyValuePair[] = [];
  for (const [key, value] of Object.entries(parsed)) {
    if (value !== null && typeof value === "object") {
      return { ok: false, reason: "nestedValue", key };
    }
    pairs.push({ key, value: value === null ? "" : String(value) });
  }
  return { ok: true, pairs };
}

/**
 * Merges imported pairs into the current rows: a key that already exists takes the
 * imported value, new keys are appended, and untouched empty rows are dropped.
 */
export function mergeKeyValuePairs(
  current: KeyValuePair[],
  imported: KeyValuePair[],
): KeyValuePair[] {
  const result = current.filter((row) => row.key.trim() || row.value.trim());
  for (const { key, value } of imported) {
    const trimmedKey = key.trim();
    const existing = result.findIndex((row) => row.key.trim() === trimmedKey);
    if (existing === -1) result.push({ key: trimmedKey, value });
    else result[existing] = { key: result[existing].key, value };
  }
  return result.length > 0 ? result : [{ ...EMPTY_KEY_VALUE_PAIR }];
}

/**
 * Inline editor for simple string key/value metadata. Always shows at least
 * one row; "Add property" appends another empty row.
 */
export default function KeyValueEditor({
  pairs,
  onChange,
  disabled = false,
}: KeyValueEditorProps) {
  const { t } = useLanguage();
  const rows = pairs.length > 0 ? pairs : [EMPTY_KEY_VALUE_PAIR];
  const withIndex = (template: string, index: number) =>
    template.replace("{index}", String(index + 1));

  const keyCounts = new Map<string, number>();
  rows.forEach(({ key }) => {
    const trimmed = key.trim();
    if (trimmed) keyCounts.set(trimmed, (keyCounts.get(trimmed) ?? 0) + 1);
  });

  const updateRow = (index: number, patch: Partial<KeyValuePair>) =>
    onChange(rows.map((row, i) => (i === index ? { ...row, ...patch } : row)));

  const removeRow = (index: number) => {
    const next = rows.filter((_, i) => i !== index);
    onChange(next.length > 0 ? next : [EMPTY_KEY_VALUE_PAIR]);
  };

  return (
    <div className="space-y-3">
      {rows.map((row, index) => {
        const isDuplicate = (keyCounts.get(row.key.trim()) ?? 0) > 1;
        return (
          <div key={index} className="flex items-start gap-2">
            <div className="flex-1">
              <input
                type="text"
                className={`input input-primary w-full ${isDuplicate ? "input-error" : ""}`}
                placeholder={t.translations.KEY}
                aria-label={withIndex(t.translations.UPLOAD_CENTER_PROPERTY_KEY_ARIA, index)}
                disabled={disabled}
                value={row.key}
                onChange={(e) => updateRow(index, { key: e.target.value })}
              />
              {isDuplicate && (
                <span className="text-xs text-error">
                  {t.translations.UPLOAD_CENTER_DUPLICATE_KEY}
                </span>
              )}
            </div>
            <input
              type="text"
              className="input input-primary flex-1"
              placeholder={t.translations.VALUE}
              aria-label={withIndex(t.translations.UPLOAD_CENTER_PROPERTY_VALUE_ARIA, index)}
              disabled={disabled}
              value={row.value}
              onChange={(e) => updateRow(index, { value: e.target.value })}
            />
            <button
              type="button"
              className="btn btn-ghost btn-square text-error hover:bg-error/10"
              aria-label={withIndex(t.translations.UPLOAD_CENTER_REMOVE_PROPERTY_ARIA, index)}
              disabled={disabled}
              onClick={() => removeRow(index)}
            >
              <TrashIcon className="size-5" />
            </button>
          </div>
        );
      })}

      <button
        type="button"
        className="btn btn-ghost btn-sm px-0 text-soft-badge-content hover:bg-transparent hover:underline"
        disabled={disabled}
        onClick={() => onChange([...rows, { ...EMPTY_KEY_VALUE_PAIR }])}
      >
        <PlusIcon className="size-5" />
        {t.translations.ADD_PROPERTY}
      </button>
    </div>
  );
}
