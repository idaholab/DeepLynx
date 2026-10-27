export const HIGHLIGHT_START = "";
export const HIGHLIGHT_END = "";

export type HighlightSegment = { text: string; matched: boolean };

/**
 * Splits a server-highlighted string into plain and matched segments. The server wraps
 * matches in private-use sentinels (never HTML). Unbalanced or nested markers are tolerated:
 * a stray end marker is dropped and an unterminated match runs to the end of the string.
 */
export function splitHighlightSegments(value: string): HighlightSegment[] {
  const segments: HighlightSegment[] = [];
  let buffer = "";
  let matched = false;

  const flush = () => {
    if (buffer) segments.push({ text: buffer, matched });
    buffer = "";
  };

  for (const char of value) {
    if (char === HIGHLIGHT_START) {
      flush();
      matched = true;
    } else if (char === HIGHLIGHT_END) {
      flush();
      matched = false;
    } else {
      buffer += char;
    }
  }
  flush();

  return segments;
}

/**
 * Works out whether a snippet was cut from the start and/or end of the full text, so the UI
 * can add ellipses. Compares the snippet's plain text (markers removed) with the full value.
 */
export function getSnippetCuts(
  segments: HighlightSegment[],
  fullText: string | null | undefined,
): { leading: boolean; trailing: boolean } {
  if (!fullText) return { leading: false, trailing: false };

  const plain = segments.map((segment) => segment.text).join("");
  if (!plain || plain === fullText) return { leading: false, trailing: false };

  const start = fullText.indexOf(plain);
  if (start === -1) return { leading: false, trailing: false };

  return { leading: start > 0, trailing: start + plain.length < fullText.length };
}
