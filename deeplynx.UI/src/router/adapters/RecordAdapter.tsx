// page.tsx today reads recordId/projectId from searchParams (no cookies, no
// server fetch — getRecordServer is imported but unused) and either renders
// an inline error div or <RecordViewClient projectId recordId />.
import { useSearchParams } from "react-router-dom";
import RecordViewClient from "@/app/(home)/record/RecordViewClient";

export default function RecordAdapter() {
  const [searchParams] = useSearchParams();
  const recordId = searchParams.get("recordId") ?? "";
  const projectId = searchParams.get("projectId") ?? "";

  if (!recordId || !projectId) {
    return <div className="p-4">Missing recordId or projectId</div>;
  }

  return <RecordViewClient projectId={Number(projectId)} recordId={Number(recordId)} />;
}
