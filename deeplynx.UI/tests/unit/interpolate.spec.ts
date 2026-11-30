import { expect, test } from "@playwright/test";
import { interpolate } from "@/shared/utils/interpolate";

test.describe("interpolate", () => {
  test("replaces tokens", () => {
    expect(interpolate("Add {name} to favorites", { name: "MCRE" })).toBe("Add MCRE to favorites");
  });

  test("stringifies numbers", () => {
    expect(interpolate("Showing {start}-{end} of {total}", { start: 1, end: 10, total: 78 })).toBe(
      "Showing 1-10 of 78",
    );
  });

  test("leaves unknown tokens intact", () => {
    expect(interpolate("{a} and {b}", { a: "x" })).toBe("x and {b}");
  });

  test("replaces repeated tokens", () => {
    expect(interpolate("{n}/{n}", { n: 3 })).toBe("3/3");
  });

  test("does not treat inherited object keys as variables", () => {
    expect(interpolate("{toString}", {})).toBe("{toString}");
  });
});
