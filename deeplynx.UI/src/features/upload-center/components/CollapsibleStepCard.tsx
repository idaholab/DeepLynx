// src/features/upload-center/components/CollapsibleStepCard.tsx
"use client";

import { useLanguage } from "@/core/providers/Language";
import { ChevronDownIcon } from "@heroicons/react/24/outline";
import { useId, useState, type ReactNode } from "react";

interface CollapsibleStepCardProps {
  step: number;
  title: string;
  defaultOpen?: boolean;
  children: ReactNode;
}

/**
 * Step card whose header toggles the body. Built on state rather than the daisyUI
 * `collapse` class, which clips overflow and would cut off dropdown menus inside.
 */
export default function CollapsibleStepCard({
  step,
  title,
  defaultOpen = true,
  children,
}: CollapsibleStepCardProps) {
  const { t } = useLanguage();
  const [isOpen, setIsOpen] = useState(defaultOpen);
  const bodyId = useId();

  return (
    <div className="card border border-base-300/50 bg-card-surface shadow-sm">
      <div className="card-body space-y-3">
        <button
          type="button"
          className="flex w-full items-center justify-between gap-2 text-left"
          aria-expanded={isOpen}
          aria-controls={bodyId}
          onClick={() => setIsOpen((open) => !open)}
        >
          <span className="flex items-center gap-2">
            <span className="badge badge-sm border-transparent bg-soft-badge text-soft-badge-content uppercase">
              {t.translations.UPLOAD_CENTER_STEP.replace("{step}", String(step))}
            </span>
            <h2 className="text-lg font-semibold text-base-content">{title}</h2>
          </span>
          <ChevronDownIcon
            className={`size-5 shrink-0 text-base-content/70 transition-transform ${isOpen ? "rotate-180" : ""
              }`}
          />
        </button>

        <div id={bodyId} hidden={!isOpen}>
          {children}
        </div>
      </div>
    </div>
  );
}
