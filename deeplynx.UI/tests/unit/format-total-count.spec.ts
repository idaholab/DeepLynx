import { expect, test } from "@playwright/test";
import { formatTotalCount } from "@/shared/utils/formatTotalCount";

test.describe("formatTotalCount", () => {
  test("formats an exact count without a suffix", () => {
    expect(formatTotalCount(42, false)).toBe("42");
    expect(formatTotalCount(9500, false)).toBe("9,500");
  });

  test("appends + when the count is a lower bound", () => {
    expect(formatTotalCount(10000, true)).toBe("10,000+");
  });
});
