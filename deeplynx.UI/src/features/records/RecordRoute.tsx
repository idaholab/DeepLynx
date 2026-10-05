import { redirect, useParams, type LoaderFunction } from "react-router-dom";
import RecordViewClient from "@/features/records/RecordViewClient";
import { paths } from "@/core/router/paths";

export const recordLoader: LoaderFunction = ({ params }) => {
  const recordId = Number(params.recordId);
  if (!Number.isFinite(recordId)) {
    throw redirect(paths.project({ orgId: params.orgId ?? "", projectId: params.projectId ?? "" }));
  }
  return null;
};

export default function RecordRoute() {
  const { projectId, recordId } = useParams<{ projectId: string; recordId: string }>();

  return <RecordViewClient projectId={Number(projectId)} recordId={Number(recordId)} />;
}
