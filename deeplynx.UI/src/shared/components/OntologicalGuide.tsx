"use client";

import React, { useEffect, useState } from "react";
import { ChevronLeftIcon, ChevronRightIcon, XMarkIcon } from "@heroicons/react/24/outline";
import { createPortal } from "react-dom";
import { Link } from "react-router-dom";
import { useLanguage } from "@/core/providers/Language";
import { paths } from "@/core/router/paths";

export interface GuideSection {
  /** Optional short heading shown above this section's text */
  heading?: string;
  text: React.ReactNode;
  /** Optional screenshot/illustration shown under this section's text. `src` can be a /public path (e.g. "/images/step1.png", served from deeplynx.UI/public/images) or an imported asset URL. */
  image?: {
    src: string;
    alt: string;
  };
}

export interface GuideStep {
  title: string;
  sections: GuideSection[];
}

interface Props {
  isOpen: boolean;
  onClose: () => void;
  /** Needed to build links into project pages (e.g. the data schema page) */
  orgId?: number | string;
  projectId?: number | string;
  steps?: GuideStep[];
}

type Translations = ReturnType<typeof useLanguage>["t"]["translations"];

// Pages the guide text can link to via {{page:label}}
type GuidePage = "decisions" | "relationships" | "schema";
type GuideLinks = Record<GuidePage, string | null>;

// Matches **bold** and {{page:label}} markers inside a translation string
const RICH_TOKEN = /(\*\*[^*]+\*\*|\{\{[a-z]+:[^}]+\}\})/g;

/**
 * Renders a translation string with light markup: "\n" becomes a line break,
 * **text** becomes bold, and {{page:label}} becomes a link (plain text when the
 * org/project IDs aren't available).
 */
function renderRich(text: string, links: GuideLinks, onNavigate: () => void): React.ReactNode {
  return text.split("\n").map((line, lineIndex) => (
    <React.Fragment key={lineIndex}>
      {lineIndex > 0 && <br />}
      {line.split(RICH_TOKEN).map((part, i) => {
        if (part.startsWith("**") && part.endsWith("**")) {
          return <strong key={i}>{part.slice(2, -2)}</strong>;
        }
        const link = part.match(/^\{\{([a-z]+):([^}]+)\}\}$/);
        if (link) {
          const to = links[link[1] as GuidePage];
          return to ? (
            <Link key={i} to={to} onClick={onNavigate} className="link link-primary">
              {link[2]}
            </Link>
          ) : (
            link[2]
          );
        }
        return part;
      })}
    </React.Fragment>
  ));
}

// All copy lives in translations.ts (ONTOLOGICAL_GUIDE_* keys). A function rather than a
// constant so the text can pick up the active language and link into project pages.
function buildDefaultSteps(
  tr: Translations,
  links: GuideLinks,
  onNavigate: () => void,
): GuideStep[] {
  const rich = (text: string) => renderRich(text, links, onNavigate);

  return [
    {
      title: tr.ONTOLOGICAL_GUIDE_RELATIONSHIPS_TITLE,
      sections: [
        {
          heading: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_WHAT_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_WHAT_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_NO_EDGE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_NO_EDGE_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_NAMING_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_NAMING_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_LATTICE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_LATTICE_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_DEFINE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_DEFINE_TEXT),
          image: {
            src: "/assets/guideImages/relationshipEx.png",
            alt: tr.ONTOLOGICAL_GUIDE_RELATIONSHIP_DEFINE_IMAGE_ALT,
          },
        },
      ],
    },
    {
      title: tr.ONTOLOGICAL_GUIDE_EDGES_TITLE,
      sections: [
        {
          heading: tr.ONTOLOGICAL_GUIDE_EDGE_WHAT_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_EDGE_WHAT_TEXT),
          image: {
            src: "/assets/guideImages/edgeEx.png",
            alt: tr.ONTOLOGICAL_GUIDE_EDGE_WHAT_IMAGE_ALT,
          },
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_EDGE_LATTICE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_EDGE_LATTICE_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_LATTICE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_LATTICE_TEXT),
          image: {
            src: "/assets/guideImages/latticeEdgeEx.png",
            alt: tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_LATTICE_IMAGE_ALT,
          },
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_MANUAL_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_MANUAL_TEXT),
          image: {
            src: "/assets/guideImages/attatchEdgeEx.jpg",
            alt: tr.ONTOLOGICAL_GUIDE_EDGE_ATTACH_MANUAL_IMAGE_ALT,
          },
        },
      ],
    },
    {
      title: tr.ONTOLOGICAL_GUIDE_RECORDS_TITLE,
      sections: [
        {
          heading: tr.ONTOLOGICAL_GUIDE_RECORD_WHAT_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RECORD_WHAT_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_NODE_WHAT_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_NODE_WHAT_TEXT),
          image: {
            src: "/assets/guideImages/nodeEx.png",
            alt: tr.ONTOLOGICAL_GUIDE_NODE_WHAT_IMAGE_ALT,
          },
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RECORD_GRAPH_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RECORD_GRAPH_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RECORD_FILL_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RECORD_FILL_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RECORD_LATTICE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RECORD_LATTICE_TEXT),
          image: {
            src: "/assets/guideImages/latticeClassEx.png",
            alt: tr.ONTOLOGICAL_GUIDE_RECORD_LATTICE_IMAGE_ALT,
          },
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_RECORD_UPLOAD_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_RECORD_UPLOAD_TEXT),
        },
      ],
    },
    {
      title: tr.ONTOLOGICAL_GUIDE_CLASSES_TITLE,
      sections: [
        {
          heading: tr.ONTOLOGICAL_GUIDE_CLASS_WHAT_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_CLASS_WHAT_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_CLASS_RELATIONSHIPS_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_CLASS_RELATIONSHIPS_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_CLASS_LATTICE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_CLASS_LATTICE_TEXT),
        },
        {
          heading: tr.ONTOLOGICAL_GUIDE_CLASS_CREATE_HEADING,
          text: rich(tr.ONTOLOGICAL_GUIDE_CLASS_CREATE_TEXT),
        },
      ],
    },
  ];
}

const OntologicalGuide: React.FC<Props> = ({
  isOpen,
  onClose,
  orgId,
  projectId,
  steps: stepsProp,
}) => {
  const { t } = useLanguage();
  const [stepIndex, setStepIndex] = useState(0);

  const hasIds = orgId !== undefined && projectId !== undefined;
  const schemaPath = hasIds ? paths.dataSchema({ orgId, projectId }) : null;
  const links: GuideLinks = {
    schema: schemaPath,
    relationships: schemaPath && `${schemaPath}?tab=relationships`,
    decisions: hasIds ? paths.latticeDecisions({ orgId, projectId }) : null,
  };
  const steps = stepsProp ?? buildDefaultSteps(t.translations, links, onClose);

  // Always start from the first step when the modal is reopened
  useEffect(() => {
    if (isOpen) setStepIndex(0);
  }, [isOpen]);

  if (!isOpen || steps.length === 0) return null;

  const isFirst = stepIndex === 0;
  const isLast = stepIndex === steps.length - 1;
  const step = steps[stepIndex];

  // Portaled to <body> so the modal escapes the page layout's stacking context and
  // renders above the fixed app header instead of underneath it
  return createPortal(
    <div className="modal modal-open">
      <div className="modal-box flex max-h-[85vh] min-h-100 max-w-2xl flex-col text-base-content">
        {/* Header */}
        <div className="flex items-start justify-between mb-4">
          <h3 className="font-bold text-lg">{step.title}</h3>
          <button
            type="button"
            className="btn btn-sm btn-circle btn-ghost"
            onClick={onClose}
            aria-label={t.translations.CLOSE}
          >
            <XMarkIcon className="w-4 h-4" />
          </button>
        </div>

        {/* Jump straight to any step */}
        <div role="tablist" className="tabs tabs-box mb-4 shrink-0">
          {steps.map((s, i) => (
            <button
              key={s.title}
              type="button"
              role="tab"
              aria-selected={i === stepIndex}
              className={`tab ${i === stepIndex ? "tab-active" : ""}`}
              onClick={() => setStepIndex(i)}
            >
              {s.title}
            </button>
          ))}
        </div>

        {/* Body */}
        <div className="min-h-24 flex-1 space-y-6 overflow-y-auto pr-1 text-sm leading-relaxed text-base-content/90">
          {step.sections.map((section, i) => (
            <div key={i} className="space-y-2">
              {section.heading && (
                <h4 className="text-base font-semibold text-base-content">{section.heading}</h4>
              )}
              <div>{section.text}</div>
              {section.image && (
                <img
                  src={section.image.src}
                  alt={section.image.alt}
                  className="w-full rounded-lg border border-base-300 object-contain bg-base-200"
                />
              )}
            </div>
          ))}
        </div>

        {/* Navigation */}
        <div className="modal-action justify-between">
          <button
            type="button"
            className="btn btn-ghost btn-sm gap-1"
            onClick={() => setStepIndex((i) => i - 1)}
            disabled={isFirst}
          >
            <ChevronLeftIcon className="w-4 h-4" />
            {t.translations.BACK}
          </button>

          {isLast ? (
            <button
              type="button"
              className="btn btn-primary btn-sm"
              onClick={onClose}
            >
              {t.translations.FINISH}
            </button>
          ) : (
            <button
              type="button"
              className="btn btn-primary btn-sm gap-1"
              onClick={() => setStepIndex((i) => i + 1)}
            >
              {t.translations.NEXT}
              <ChevronRightIcon className="w-4 h-4" />
            </button>
          )}
        </div>
      </div>
      <div className="modal-backdrop" onClick={onClose} />
    </div>,
    document.body,
  );
};

export default OntologicalGuide;
