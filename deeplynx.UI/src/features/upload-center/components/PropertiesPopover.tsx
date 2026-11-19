// src/features/upload-center/components/PropertiesPopover.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { useCallback, useRef, useState } from "react";
import FloatingPanel from "./FloatingPanel";
import KeyValueEditor, {
  keyValuePairsToProperties,
  type KeyValuePair,
} from "./KeyValueEditor";

interface PropertiesPopoverProps {
  pairs: KeyValuePair[];
  onChange: (next: KeyValuePair[]) => void;
}

/**
 * Table-cell wrapper around the Step 4 key/value editor. The cell shows a short
 * summary; clicking it opens the full editor in a floating panel so the row stays compact.
 */
export default function PropertiesPopover({
  pairs,
  onChange,
}: PropertiesPopoverProps) {
  const { t } = useLanguage();
  const [isOpen, setIsOpen] = useState(false);
  const anchorRef = useRef<HTMLButtonElement>(null);
  const close = useCallback(() => setIsOpen(false), []);
  const count = Object.keys(keyValuePairsToProperties(pairs)).length;

  return (
    <>
      <button
        ref={anchorRef}
        type="button"
        className="btn btn-ghost btn-sm px-2 text-soft-badge-content"
        aria-expanded={isOpen}
        onClick={() => setIsOpen((open) => !open)}
      >
        {count > 0
          ? t.translations.UPLOAD_CENTER_PROPERTIES_COUNT.replace(
              "{count}",
              String(count),
            )
          : t.translations.UPLOAD_CENTER_NO_PROPERTIES}
      </button>

      <FloatingPanel
        anchorRef={anchorRef}
        isOpen={isOpen}
        onClose={close}
        width={448}
        align="right"
      >
        <KeyValueEditor pairs={pairs} onChange={onChange} />
      </FloatingPanel>
    </>
  );
}
