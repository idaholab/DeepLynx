"use client";

import { useCallback, useEffect, useState } from "react";

const MAX_RECENT_SEARCHES = 10;
const storageKey = (orgId: string | number) => `recentSearches:${orgId}`;

function read(orgId: string | number): string[] {
  if (typeof window === "undefined") return [];
  try {
    const raw = localStorage.getItem(storageKey(orgId));
    const parsed = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed)
      ? parsed.filter((s) => typeof s === "string")
      : [];
  } catch {
    return [];
  }
}

function write(orgId: string | number, terms: string[]) {
  try {
    localStorage.setItem(storageKey(orgId), JSON.stringify(terms));
  } catch {
    /* storage full or unavailable — ignore */
  }
}

export function useRecentSearches(orgId?: string | number) {
  const [recentSearches, setRecentSearches] = useState<string[]>([]);

  // Load when the org becomes known or changes.
  useEffect(() => {
    if (orgId === undefined || orgId === null || orgId === "") {
      setRecentSearches([]);
      return;
    }
    setRecentSearches(read(orgId));
  }, [orgId]);

  const addRecentSearch = useCallback(
    (term: string) => {
      const trimmed = term.trim();
      if (
        !trimmed ||
        orgId === undefined ||
        orgId === null ||
        orgId === ""
      ) {
        return;
      }
      setRecentSearches((prev) => {
        const next = [
          trimmed,
          ...prev.filter((s) => s.toLowerCase() !== trimmed.toLowerCase()),
        ].slice(0, MAX_RECENT_SEARCHES);
        write(orgId, next);
        return next;
      });
    },
    [orgId],
  );

  const removeRecentSearch = useCallback(
    (term: string) => {
      if (orgId === undefined || orgId === null || orgId === "") return;
      setRecentSearches((prev) => {
        const next = prev.filter((s) => s !== term);
        write(orgId, next);
        return next;
      });
    },
    [orgId],
  );

  const clearRecentSearches = useCallback(() => {
    if (orgId === undefined || orgId === null || orgId === "") return;
    write(orgId, []);
    setRecentSearches([]);
  }, [orgId]);

  return {
    recentSearches,
    addRecentSearch,
    removeRecentSearch,
    clearRecentSearches,
  };
}
