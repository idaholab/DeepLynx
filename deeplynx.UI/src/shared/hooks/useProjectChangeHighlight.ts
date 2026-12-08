// src/shared/hooks/useProjectChangeHighlight.ts
//
// Tells the header when the selected project changes, so it can call attention
// to the project switcher. The project can change without the user touching
// the switcher, e.g. opening a record from another project on the Search page,
// so the switch has to be announced where the project is shown.
import { useEffect, useRef, useState } from "react";

type ProjectId = string | number | null | undefined;

const normalize = (id: ProjectId): string | null =>
  id === null || id === undefined || id === "" ? null : String(id);

/**
 * True when going from `previous` to `next` is a change worth announcing: a
 * different, non-empty project. Clearing the project (leaving for the org
 * dashboard) is not announced; the switcher then reads "Select Project".
 */
export function isAnnouncedProjectChange(previous: ProjectId, next: ProjectId): boolean {
  const nextId = normalize(next);
  return nextId !== null && nextId !== normalize(previous);
}

/**
 * Returns a counter that increments on every announced project change (use it
 * as a React `key` to restart the highlight animation; 0 means none yet).
 * Nothing fires until the session has loaded, so restoring the stored project
 * on page load is not treated as a switch.
 */
export function useProjectChangeHighlight(projectId: ProjectId, hasLoaded: boolean): number {
  const [changeCount, setChangeCount] = useState(0);
  const baselineRef = useRef<string | null>(null);
  const readyRef = useRef(false);

  useEffect(() => {
    if (!hasLoaded) return;
    const current = normalize(projectId);
    if (!readyRef.current) {
      readyRef.current = true;
      baselineRef.current = current;
      return;
    }
    if (isAnnouncedProjectChange(baselineRef.current, current)) {
      setChangeCount((n) => n + 1);
    }
    baselineRef.current = current;
  }, [projectId, hasLoaded]);

  return changeCount;
}
