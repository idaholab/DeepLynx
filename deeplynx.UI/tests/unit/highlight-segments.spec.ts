import { expect, test } from "@playwright/test";
import {
  HIGHLIGHT_END,
  HIGHLIGHT_START,
  splitHighlightSegments,
} from "@/features/data-catalog/all-records/components/highlightSegments";

const mark = (text: string) => `${HIGHLIGHT_START}${text}${HIGHLIGHT_END}`;

test.describe("splitHighlightSegments", () => {
  test("returns a single plain segment when there are no markers", () => {
    expect(splitHighlightSegments("Centrifugal Pump")).toEqual([
      { text: "Centrifugal Pump", matched: false },
    ]);
  });

  test("returns no segments for an empty string", () => {
    expect(splitHighlightSegments("")).toEqual([]);
  });

  test("splits a match in the middle", () => {
    expect(splitHighlightSegments(`Luke ${mark("Skywalker")} Jr`)).toEqual([
      { text: "Luke ", matched: false },
      { text: "Skywalker", matched: true },
      { text: " Jr", matched: false },
    ]);
  });

  test("handles a match at the start and at the end", () => {
    expect(splitHighlightSegments(`${mark("Pump")} and ${mark("Seal")}`)).toEqual([
      { text: "Pump", matched: true },
      { text: " and ", matched: false },
      { text: "Seal", matched: true },
    ]);
  });

  test("handles adjacent matches", () => {
    expect(splitHighlightSegments(`${mark("a")}${mark("b")}`)).toEqual([
      { text: "a", matched: true },
      { text: "b", matched: true },
    ]);
  });

  test("tolerates unbalanced markers and leaves markup as plain text", () => {
    expect(splitHighlightSegments(`x${HIGHLIGHT_END}<b>y</b>${HIGHLIGHT_START}z`)).toEqual([
      { text: "x", matched: false },
      { text: "<b>y</b>", matched: false },
      { text: "z", matched: true },
    ]);
  });
});
