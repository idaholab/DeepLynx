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

// Placeholder content - replace with real instructions (or pass `steps` from the caller).
// A function rather than a constant so sections can link into project pages.
function buildDefaultSteps(
  schemaPath: string | null,
  decisionsPath: string | null,
  onNavigate: () => void,
): GuideStep[] {
  // Falls back to plain text when the org/project IDs aren't available
  const guideLink = (to: string | null, label: string) =>
    to ? (
      <Link to={to} onClick={onNavigate} className="link link-primary">
        {label}
      </Link>
    ) : (
      label
    );

  return [
    {
      title: "Relationships",
      sections: [
        {
          heading: "What is a relationship?",
          text: (
            <>
              A relationship describes how two classes can be connected. When it is used to connect
              two specific records, the result is called an edge, and the relationship name is the
              edge&apos;s label.
              <br />
              <br />
              For example, take a class called <strong>Cat</strong> and a class called{" "}
              <strong>Animal</strong>. A relationship named <strong>&ldquo;is a&rdquo;</strong>{" "}
              lets them be linked like this: <strong>Cat → is a → Animal</strong>.
            </>
          ),
        },
        {
          heading: "Defining a relationship does not create an edge",
          text: "Defining a relationship only makes it available to use. No edge exists until the relationship is attached to two records. The next step explains how.",
        },
        {
          heading: "Naming a relationship",
          text: (
            <>
              A relationship connects two classes, so it needs an origin class and a destination
              class. Its name describes how they are related. Common examples are{" "}
              <strong>&ldquo;is a&rdquo;</strong>, <strong>&ldquo;has a&rdquo;</strong>,{" "}
              <strong>&ldquo;installed on&rdquo;</strong> and <strong>&ldquo;contains&rdquo;</strong>.
            </>
          ),
        },
        {
          heading: "Relationships suggested by Lattice",
          text: (
            <>
              Lattice can analyze a record, along with its classes and relationships, and either
              suggest new relationships or apply ones that already exist in your project. To learn
              how to approve or reject these suggestions, see the About section on the{" "}
              {guideLink(decisionsPath, "knowledge graph page")}.
            </>
          ),
        },
        {
          heading: "Defining a relationship yourself",
          text: (
            <>
              Go to the{" "}
              {guideLink(schemaPath && `${schemaPath}?tab=relationships`, "relationships page")}{" "}
              and choose the <strong>origin class</strong> and the <strong>destination class</strong>.
              Then enter a <strong>relationship name</strong>. This name is used as the label on any
              edge that uses this relationship.
            </>
          ),
          image: { src: "/assets/guideImages/relationshipEx.png", alt: "Relationship creation page" },
        },
      ],
    },
    {
      title: "Edges",
      sections: [
        {
          heading: "What is an edge?",
          text: (
            <>
              An edge is a connection between two records (also called nodes) in the knowledge
              graph. Each edge uses a relationship as its label.
              <br />
              <br />
              For example, the record <strong>charles-the-cat</strong> (a Cat) connects to the record{" "}
              <strong>Animal</strong> (an Animal) through an <strong>&ldquo;is a&rdquo;</strong>{" "}
              edge.
            </>
          ),
          image: { src: "/assets/guideImages/edgeEx.png", alt: "Example graph showing two records joined by an edge" },
        },
        {
          heading: "Edges suggested by Lattice",
          text: "Lattice reads the content of your extracted record, along with your classes and relationships, and suggests likely connections to other records.",
        },
        {
          heading: "Attaching edges with Lattice",
          text: (
            <>
              Click <strong>Approve</strong> on a suggested edge to attach it. For details, see the
              Additional Info section on the{" "}
              {guideLink(decisionsPath, "knowledge graph page")}.
            </>
          ),
          image: { src: "/assets/guideImages/latticeEdgeEx.png", alt: "A Lattice-suggested edge with the Approve button" },
        },
        {
          heading: "Attaching edges manually",
          text: (
            <>
              Open a record and go to its <strong>Edges</strong> section. Choose the direction
              (incoming or outgoing), the relationship name, and the record to connect to.
            </>
          ),
          image: { src: "/assets/guideImages/attatchEdgeEx.jpg", alt: "The Edges section of a record, used to attach an edge manually" },
        },
      ],
    },
    {
      title: "Records and nodes",
      sections: [
        {
          heading: "What is a record?",
          text: "A record is a file or object that has been uploaded or created in your project.",
        },
        {
          heading: "What is a node?",
          text: "A node is how a record appears on the knowledge graph. Nodes are joined to each other by edges.",
          image: {src: "/assets/guideImages/nodeEx.png", alt: ""}
        },
        {
          heading: "Viewing a record's knowledge graph",
          text: (
            <>
              Open the record and click <strong>Graph</strong>.
            </>
          ),
        },
        {
          heading: "Filling out the graph",
          text: "A node only connects to other nodes through edges. To build out the graph, add more records, classes and relationships, then attach edges between records. The other steps in this guide cover each of these.",
        },
        {
          heading: "Creating a record with Lattice",
          text: (
            <>
              After an extraction runs, Lattice can suggest records to create. To approve or reject
              them, see the About section on the{" "}
              {guideLink(decisionsPath, "knowledge graph page")}.
            </>
          ),
          image: {src: "/assets/guideImages/latticeClassEx.png", alt: ""}
        },
        {
          heading: "Creating a record by upload",
          text: "Go to the upload page and upload your file. Once the upload finishes, the record appears in the project dashboard.",
        },
      ],
    },
    {
      title: "Classes",
      sections: [
        {
          heading: "What is a class?",
          text: (
            <>
              A class describes what kind of thing a record is. For example, a record for{" "}
              <strong>Denny&apos;s</strong> would be assigned the class <strong>Restaurant</strong>.
            </>
          ),
        },
        {
          heading: "Classes and relationships",
          text: (
            <>
              When you define a relationship, its classes set where the relationship starts and
              where it ends.
              <br />
              <br />
              For example, with the classes <strong>Car</strong>, <strong>Vehicle</strong> and{" "}
              <strong>Wheel</strong>, you could define:
              <br />
              <strong>Car → is a → Vehicle</strong>
              <br />
              <strong>Car → has a → Wheel</strong>
            </>
          ),
        },
        {
          heading: "Creating a class with Lattice",
          text: (
            <>
              After an extraction runs, Lattice can suggest classes to create. To approve or reject
              them, see the About section on the{" "}
              {guideLink(decisionsPath, "knowledge graph page")}.
            </>
          ),
        },
        {
          heading: "Creating a class yourself",
          text: (
            <>
              Open the{" "}
              {guideLink(schemaPath, "Classes and Relationships page")}, switch to the{" "}
              <strong>Classes</strong> tab, and click <strong>New</strong>.
            </>
          ),
        },
      ],
    }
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
  const decisionsPath = hasIds ? paths.latticeDecisions({ orgId, projectId }) : null;
  const steps = stepsProp ?? buildDefaultSteps(schemaPath, decisionsPath, onClose);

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
    <div className="modal modal-open text-black">
      <div className="modal-box flex max-h-[85vh] min-h-100 max-w-2xl flex-col">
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
