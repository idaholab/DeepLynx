// tests/unit/project-change-highlight.spec.ts
//
// Which project-session transitions highlight the header's project switcher.
import { expect, test } from "@playwright/test";
import { isAnnouncedProjectChange } from "@/shared/hooks/useProjectChangeHighlight";

test("switching to a different project is announced", () => {
  expect(isAnnouncedProjectChange("7", "9")).toBe(true);
  expect(isAnnouncedProjectChange(7, "9")).toBe(true);
  expect(isAnnouncedProjectChange(null, "9")).toBe(true);
});

test("the same project, in any id type, is not announced", () => {
  expect(isAnnouncedProjectChange("7", "7")).toBe(false);
  expect(isAnnouncedProjectChange(7, "7")).toBe(false);
});

test("clearing the project is not announced", () => {
  expect(isAnnouncedProjectChange("7", null)).toBe(false);
  expect(isAnnouncedProjectChange("7", undefined)).toBe(false);
  expect(isAnnouncedProjectChange("7", "")).toBe(false);
  expect(isAnnouncedProjectChange(null, null)).toBe(false);
});
