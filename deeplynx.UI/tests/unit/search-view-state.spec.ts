// tests/unit/search-view-state.spec.ts
//
// Back/Forward restoration for the Search page: snapshots are filed per
// history entry, scoped to the org, capped in number, and never break the page
// when storage is missing or full.
import { expect, test } from "@playwright/test";
import {
  MAX_ENTRIES,
  isUsableHistoryKey,
  loadSearchViewState,
  resolveHistoryKey,
  restorableProjectSelection,
  type HistoryLike,
  saveSearchViewState,
  type SearchViewState,
} from "@/features/data-catalog/all-records/searchViewState";

class MemoryStorage implements Storage {
  private data = new Map<string, string>();
  failWrites = false;
  get length() {
    return this.data.size;
  }
  clear() {
    this.data.clear();
  }
  getItem(key: string) {
    return this.data.get(key) ?? null;
  }
  key(index: number) {
    return [...this.data.keys()][index] ?? null;
  }
  removeItem(key: string) {
    this.data.delete(key);
  }
  setItem(key: string, value: string) {
    if (this.failWrites) throw new Error("QuotaExceededError");
    this.data.set(key, value);
  }
}

function state(overrides: Partial<SearchViewState> = {}): SearchViewState {
  return {
    orgId: "1",
    allProjects: false,
    selectedProjects: ["7", "9"],
    activeFilters: [{ id: 1, term: "pump" }],
    nextFilterId: 2,
    currentPage: 3,
    pageSize: 25,
    totalPages: 8,
    selectedClassFilters: ["Valve"],
    selectedTagFilters: [],
    selectedUpdatedByFilters: [],
    statusFilter: "active",
    classFacetQuery: "va",
    tagFacetQuery: "",
    scrollY: 640,
    ...overrides,
  };
}

test("a saved snapshot comes back for the same history entry and org", () => {
  const storage = new MemoryStorage();
  saveSearchViewState("abc", state(), storage);
  expect(loadSearchViewState("abc", "1", storage)).toEqual(state());
});

test("other history entries, other orgs and the shared 'default' key get nothing", () => {
  const storage = new MemoryStorage();
  saveSearchViewState("abc", state(), storage);
  saveSearchViewState("default", state(), storage);
  expect(loadSearchViewState("xyz", "1", storage)).toBeNull();
  expect(loadSearchViewState("abc", "2", storage)).toBeNull();
  expect(loadSearchViewState("default", "1", storage)).toBeNull();
  expect(loadSearchViewState(undefined, "1", storage)).toBeNull();
  expect(isUsableHistoryKey("default")).toBe(false);
  expect(isUsableHistoryKey("k1")).toBe(true);
});

test("re-saving an entry replaces it, and only the newest entries are kept", () => {
  const storage = new MemoryStorage();
  saveSearchViewState("k0", state({ currentPage: 1 }), storage);
  saveSearchViewState("k0", state({ currentPage: 5 }), storage);
  expect(loadSearchViewState("k0", "1", storage)?.currentPage).toBe(5);

  for (let i = 1; i <= MAX_ENTRIES; i++) saveSearchViewState(`k${i}`, state(), storage);
  expect(loadSearchViewState("k0", "1", storage)).toBeNull();
  expect(loadSearchViewState("k1", "1", storage)).not.toBeNull();
  expect(loadSearchViewState(`k${MAX_ENTRIES}`, "1", storage)).not.toBeNull();
});

test("missing, corrupt or full storage never throws", () => {
  expect(loadSearchViewState("abc", "1", null)).toBeNull();
  expect(() => saveSearchViewState("abc", state(), null)).not.toThrow();

  const storage = new MemoryStorage();
  storage.setItem("nexus.searchViewState", "{not json");
  expect(loadSearchViewState("abc", "1", storage)).toBeNull();

  storage.failWrites = true;
  expect(() => saveSearchViewState("abc", state(), storage)).not.toThrow();
});

test("restored project selection drops projects that no longer exist", () => {
  const projects = [{ id: "7" }, { id: "8" }];
  expect(restorableProjectSelection(["7", "9"], projects)).toEqual(["7"]);
  expect(restorableProjectSelection(["9"], projects)).toEqual([]);
});

class MemoryHistory implements HistoryLike {
  state: unknown;
  writes = 0;
  constructor(state: unknown = null) {
    this.state = state;
  }
  replaceState(data: unknown) {
    this.writes++;
    this.state = data;
  }
}

test("a real react-router key is used as is, without touching history", () => {
  const history = new MemoryHistory({ idx: 3, key: "abc" });
  expect(resolveHistoryKey("abc", history)).toBe("abc");
  expect(history.writes).toBe(0);
});

test("the shared 'default' entry gets its own id, kept in its history state", () => {
  const history = new MemoryHistory({ idx: 0, usr: null });
  const first = resolveHistoryKey("default", history);
  expect(first).toMatch(/^sv-/);
  // React Router's own fields survive.
  expect(history.state).toMatchObject({ idx: 0, usr: null, searchViewKey: first });
  // Back/Forward or reload onto the same entry finds the same id.
  expect(resolveHistoryKey("default", history)).toBe(first);
  expect(history.writes).toBe(1);
  // A different first-entry (another tab) gets a different id.
  expect(resolveHistoryKey("default", new MemoryHistory(null))).not.toBe(first);
});

test("no history, or a history that throws, yields no key", () => {
  expect(resolveHistoryKey("default", null)).toBeNull();
  const broken: HistoryLike = {
    state: null,
    replaceState() {
      throw new Error("SecurityError");
    },
  };
  expect(resolveHistoryKey(undefined, broken)).toBeNull();
});

test("an 'all projects' scope is stored as a flag, not an id list", () => {
  const storage = new MemoryStorage();
  saveSearchViewState("k", state({ allProjects: true, selectedProjects: [] }), storage);
  const loaded = loadSearchViewState("k", "1", storage);
  expect(loaded?.allProjects).toBe(true);
  expect(loaded?.selectedProjects).toEqual([]);
});
