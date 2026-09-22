// page.tsx today: redirect /select-org if org cookie missing/unparseable;
// reads projectId from the project cookie; queries for records where
// class_name = "Timeseries" via the query builder; renders
// <TimeseriesViewerClient timeseriesFiles organizationId projectId />.
import { redirect, useLoaderData, type LoaderFunction } from "react-router-dom";
import TimeseriesViewerClient from "@/app/(home)/timeseries_viewer/TimeseriesViewerClient";
import { HistoricalRecordResponseDto } from "@/app/(home)/types/responseDTOs";
import { CustomQueryRequestDto } from "@/app/(home)/types/requestDTOs";
import { queryBuilder } from "@/app/lib/client_service/query_services.client";
import { readOrganizationId, readProjectId } from "@/router/session";

type LoaderData = {
  timeseriesFiles: HistoricalRecordResponseDto[];
  organizationId: number;
  projectId: number;
};

export const timeseriesViewerLoader: LoaderFunction = async () => {
  const organizationId = readOrganizationId();
  if (organizationId == null) {
    throw redirect("/select-org");
  }
  const projectId = readProjectId();

  const dto: CustomQueryRequestDto = {
    filter: "class_name",
    operator: "=",
    value: "Timeseries",
  };

  let timeseriesFiles: HistoricalRecordResponseDto[] = [];
  try {
    const result = await queryBuilder(organizationId, [dto], [Number(projectId)], null, undefined, -1);
    // query_services.client.ts types this as QueryRecordViewResponseDto[] (id: number | null);
    // query_services.server.ts's now-superseded queryBuilderServer used an equally unchecked
    // `asJson<PaginatedResponse<HistoricalRecordResponseDto>>` cast against the same endpoint.
    timeseriesFiles = result.items as unknown as HistoricalRecordResponseDto[];
  } catch (err) {
    console.error("Failed to grab timeseries files:", err);
  }

  return { timeseriesFiles, organizationId, projectId: Number(projectId) } satisfies LoaderData;
};

export default function TimeseriesViewerAdapter() {
  const data = useLoaderData() as LoaderData;
  return (
    <TimeseriesViewerClient
      timeseriesFiles={data.timeseriesFiles}
      organizationId={data.organizationId}
      projectId={data.projectId}
    />
  );
}
