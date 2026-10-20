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
