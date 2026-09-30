"use client";

import RecordProvenanceTimeline from "./RecordProvenanceTimeline";

interface Props {
  organizationId: number;
  projectId: number;
  recordId: number;
}

export default function RecordHistoryTab({
  organizationId,
  projectId,
  recordId,
}: Props) {
  return (
    <RecordProvenanceTimeline
      organizationId={organizationId}
      projectId={projectId}
      recordId={recordId}
    />
  );
}