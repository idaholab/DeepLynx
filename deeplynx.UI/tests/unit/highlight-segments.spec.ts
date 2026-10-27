import { expect, test } from "@playwright/test";
import {
  HIGHLIGHT_END,
  HIGHLIGHT_START,
  getSnippetCuts,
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

test.describe("getSnippetCuts", () => {
  const full = "Start of text. The zirconium gasket was replaced. End of text.";

  test("reports no cuts when the snippet is the whole text", () => {
    expect(getSnippetCuts(splitHighlightSegments(full), full)).toEqual({
      leading: false,
      trailing: false,
    });
  });

  test("reports both cuts for a snippet from the middle", () => {
    const snippet = `The ${mark("zirconium")} ${mark("gasket")} was replaced.`;
    expect(getSnippetCuts(splitHighlightSegments(snippet), full)).toEqual({
      leading: true,
      trailing: true,
    });
  });

  test("reports only a trailing cut for a snippet from the start", () => {
    const snippet = `Start of text. The ${mark("zirconium")}`;
    expect(getSnippetCuts(splitHighlightSegments(snippet), full)).toEqual({
      leading: false,
      trailing: true,
    });
  });

  test("reports no cuts when the full text is missing or the snippet is not found in it", () => {
    expect(getSnippetCuts(splitHighlightSegments("abc"), null)).toEqual({
      leading: false,
      trailing: false,
    });
    expect(getSnippetCuts(splitHighlightSegments("not in text"), full)).toEqual({
      leading: false,
      trailing: false,
    });
  });
});
