// src/features/data-catalog/all-records/searchViewState.ts
//
// Per-history-entry snapshot of the Search (all records) page, so the browser
// Back/Forward buttons return to the page exactly as the user left it: project
// scope, search terms, facet filters, page and scroll position.
//
// Snapshots are keyed by react-router's `location.key`, which is unique per
// history entry and survives a reload (it lives in history.state). A fresh
// visit — sidebar link, dashboard card, typed URL — is a new entry with no
// snapshot, so it still starts from the URL (?fromProject=, ?search=).
//
// Storage is sessionStorage (per tab, gone when the tab closes). Every access
// is guarded: in a private window or with storage blocked the page simply
// behaves as it did before this existed.

export interface SearchViewState {
  orgId: string;
  /**
   * True when the scope was "all projects". Stored as a flag, not the id list,
   * so projects created or shared since are included on restore (and so the
   * snapshot stays small in orgs with many projects).
   */
  allProjects: boolean;
  /** Explicitly selected project ids; empty when allProjects is true. */
  selectedProjects: string[];
  activeFilters: Array<{ id: number; term: string }>;
  nextFilterId: number;
  currentPage: number;
  pageSize: number;
  /** Last known page count, so the page clamp doesn't reset currentPage before the refetch. */
  totalPages: number;
  selectedClassFilters: string[];
  selectedTagFilters: string[];
  selectedUpdatedByFilters: string[];
  statusFilter: string;
  classFacetQuery: string;
  tagFacetQuery: string;
  scrollY: number;
}

const STORAGE_KEY = "nexus.searchViewState";
/** History entries remembered per tab; the oldest are dropped first. */
export const MAX_ENTRIES = 25;

type StoredEntries = Array<[string, SearchViewState]>;

function defaultStorage(): Storage | null {
  try {
    return typeof window === "undefined" ? null : window.sessionStorage;
  } catch {
    return null;
  }
}

function readEntries(storage: Storage | null): StoredEntries {
  if (!storage) return [];
  try {
    const raw = storage.getItem(STORAGE_KEY);
    const parsed: unknown = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed) ? (parsed as StoredEntries) : [];
  } catch {
    return [];
  }
}

/**
 * True for keys that identify a real history entry. React Router uses
 * "default" for an entry it didn't create (first load with no history.state),
 * which every such load shares, so it must never be used as a snapshot key.
 */
export function isUsableHistoryKey(key: string | null | undefined): key is string {
  return !!key && key !== "default";
}

/** Minimal slice of window.history, injectable for tests. */
export interface HistoryLike {
  readonly state: unknown;
  replaceState(data: unknown, unused: string): void;
}

const HISTORY_STATE_FIELD = "searchViewKey";

function defaultHistory(): HistoryLike | null {
  try {
    return typeof window === "undefined" ? null : window.history;
  } catch {
    return null;
  }
}

/**
 * The key to file this history entry's snapshot under. Normally that's
 * react-router's `location.key`. The first entry of a tab (a new tab, a
 * bookmark, a full-page redirect) has the shared key "default", so for that
 * entry an id is written into its own history.state and reused from there:
 * it survives Back/Forward and reload, and is unique to that entry.
 * React Router keeps the extra field: it only rewrites this entry's state on
 * a REPLACE, which gives the entry a real key anyway.
 */
export function resolveHistoryKey(
  locationKey: string | null | undefined,
  history: HistoryLike | null = defaultHistory(),
): string | null {
  if (isUsableHistoryKey(locationKey)) return locationKey;
  if (!history) return null;
  try {
    const state = (history.state ?? {}) as Record<string, unknown>;
    const existing = state[HISTORY_STATE_FIELD];
    if (typeof existing === "string" && existing) return existing;
    const created = `sv-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
    history.replaceState({ ...state, [HISTORY_STATE_FIELD]: created }, "");
    return created;
  } catch {
    return null;
  }
}

export function loadSearchViewState(
  historyKey: string | null | undefined,
  orgId: string,
  storage: Storage | null = defaultStorage(),
): SearchViewState | null {
  if (!isUsableHistoryKey(historyKey)) return null;
  const match = readEntries(storage).find(([key]) => key === historyKey)?.[1];
  if (!match || String(match.orgId) !== String(orgId)) return null;
  return match;
}

export function saveSearchViewState(
  historyKey: string | null | undefined,
  state: SearchViewState,
  storage: Storage | null = defaultStorage(),
): void {
  if (!storage || !isUsableHistoryKey(historyKey)) return;
  // Most recent last, so trimming from the front drops the oldest entries.
  const entries = readEntries(storage).filter(([key]) => key !== historyKey);
  entries.push([historyKey, state]);
  try {
    storage.setItem(STORAGE_KEY, JSON.stringify(entries.slice(-MAX_ENTRIES)));
  } catch {
    // Quota or blocked storage: losing the snapshot only loses Back restoration.
  }
}

/** Keeps only selected project ids that still exist (a project may have been archived). */
export function restorableProjectSelection(saved: string[], projects: { id: string }[]): string[] {
  const known = new Set(projects.map((p) => String(p.id)));
  return saved.map(String).filter((id) => known.has(id));
}
