"use client";

import Link from "next/link";
import React, { useState, useEffect, useCallback } from "react";
import GenericTable from "@/shared/components/GenericTable";
import { Column } from "@/shared/types/types";
import GenericTableSkeleton from "@/shared/components/GenericTableSkeleton";
import {
  EventResponseDto,
  PaginatedEventsResponseDto,
} from "@/shared/types/responseDTOs";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import {
  EventFilterParams,
  queryAuthorizedEvents,
} from "@/shared/api/eventServices";
import ProjectDropdown from "@/shared/components/ProjectDropdown";
import { useLanguage } from "@/core/providers/Language";
import { paths } from "@/core/router/paths";

type Props = {
  initialProjects: { id: string; name: string }[];
  initialSelectedProjects: string[];
};

const EventsHistoryClient = ({ initialProjects, initialSelectedProjects }: Props) => {
  const [rowsPerPage, setRowsPerPage] = useState(25);
  const [projects] = useState(initialProjects);
  const [selectedProjects, setSelectedProjects] = useState<string[]>(
    initialSelectedProjects
  );

  const getThirtyDaysAgo = () => {
    const date = new Date();
    date.setDate(date.getDate() - 30);
    return date.toISOString().split("T")[0];
  };

  const [data, setData] = useState<EventResponseDto[]>([]);
  const [pagination, setPagination] = useState({
    pageNumber: 1,
    pageSize: rowsPerPage,
    totalCount: 0,
  });
  const [loading, setLoading] = useState(false);
  const [filters, setFilters] = useState<EventFilterParams>({
    startDate: getThirtyDaysAgo(),
  });
  const { organization, hasLoaded: orgLoaded } = useOrganizationSession();
  const { t } = useLanguage();

  type FilterConfig = {
    key: string;
    label: string;
    placeholder?: string;
    type?: "text" | "select" | "date" | "datetime-local";
    options?: { value: string; label: string }[];
  };

  const filterConfig: FilterConfig[] = [
    { key: "startDate", label: t.translations.START_DATE, type: "date" },
    { key: "endDate", label: t.translations.END_DATE, type: "date" },
    {
      key: "projectName",
      label: t.translations.PROJECT_NAME,
      placeholder: t.translations.FILTER_BY_PROJECT_NAME,
    },
    {
      key: "lastUpdatedBy",
      label: t.translations.LAST_UPDATED_BY,
      placeholder: t.translations.FILTER_BY_USER,
    },
    {
      key: "operation",
      label: t.translations.OPERATION,
      placeholder: t.translations.FILTER_BY_OPERATION,
    },
    {
      key: "entityType",
      label: t.translations.ENTITY_TYPE,
      placeholder: t.translations.FILTER_BY_ENTITY_TYPE,
    },
    {
      key: "entityName",
      label: t.translations.ENTITY_NAME,
      placeholder: t.translations.FILTER_BY_ENTITY_NAME,
    },
    {
      key: "dataSourceName",
      label: t.translations.DATA_SOURCE,
      placeholder: t.translations.FILTER_BY_DATA_SOURCE,
    },
  ];

  // Handler for when filters change
  const handleFilterChange = (newFilters: EventFilterParams) => {
    if (newFilters.startDate) {
      newFilters.startDate = `${newFilters.startDate}T00:00:00`;
    }
    if (newFilters.endDate) {
      newFilters.endDate = `${newFilters.endDate}T23:59:59`;
    }
    setFilters(newFilters);
  };

  const fetchEvents = useCallback(
    async (pageNumber: number, pageSize: number) => {

      if (!organization?.organizationId || selectedProjects.length === 0) {
        setData([]);
        setPagination({
          pageNumber: 1,
          pageSize: rowsPerPage,
          totalCount: 0,
        });
        return;
      }

      setLoading(true);
      try {
        const organizationId = Number(organization.organizationId);
        const isAllSelected = selectedProjects.length === initialProjects.length;

        const projectIds = isAllSelected
          ? []
          : selectedProjects.map(Number);

        const result: PaginatedEventsResponseDto = await queryAuthorizedEvents(
          organizationId,
          projectIds,
          {
            pageNumber,
            pageSize,
            ...filters,
          }
        );

        setData(result.items);
        setPagination({
          pageNumber: result.pageNumber,
          pageSize: result.pageSize,
          totalCount: result.totalCount,
        });
      } catch (error) {
        console.error("Failed to fetch events:", error);
        setData([]);
        setPagination({
          pageNumber: 1,
          pageSize: rowsPerPage,
          totalCount: 0,
        });
      } finally {
        setLoading(false);
      }
    },
    [
      filters,
      rowsPerPage,
      organization?.organizationId,
      selectedProjects,
      initialProjects.length,
    ]
  );

  const getCleanFilters = (filters: EventFilterParams): Record<string, string | number | number[] | undefined> => {
    const cleaned: Record<string, string | number | number[] | undefined> = {};
    Object.entries(filters).forEach(([key, value]) => {
      if (value !== null && value !== undefined) {
        cleaned[key] = value;
      }
    });
    return cleaned;
  };

  // Fetch when selectedProjects changes
  useEffect(() => {
    if (!orgLoaded) {
      return;
    }

    if (!organization?.organizationId) {
      return;
    }

    if (selectedProjects.length === 0) {
      setData([]);
      setPagination({
        pageNumber: 1,
        pageSize: rowsPerPage,
        totalCount: 0,
      });
      return;
    }

    fetchEvents(1, rowsPerPage);
  }, [
    fetchEvents,
    orgLoaded,
    organization?.organizationId,
    rowsPerPage,
    selectedProjects,
  ]);

  const handlePageChange = (pageNumber: number) => {
    fetchEvents(pageNumber, pagination.pageSize);
  };

  const handlePageSizeChange = (pageSize: number) => {
    setRowsPerPage(pageSize);
    fetchEvents(1, pageSize);
  };

  const operationMap: Record<string, string> = {
    create: "Crear",
    update: "Actualizar",
    delete: "Eliminar",
  };

  const entityTypeMap: Record<string, string> = {
    class: "Clase",
    project: "Proyecto",
    record: "Registro",
    relationship: "Relación",
    edge: "Arista",
    data_source: "Fuente de datos",
  };

  const columns: Column<EventResponseDto>[] = [
    {
      header: t.translations.TIME_STAMP,
      data: "lastUpdatedAt",
      sortable: false,
      cell: (row) => {
        const date = new Date(row.lastUpdatedAt ? row.lastUpdatedAt : "");
        return date.toLocaleString();
      },
    },
    {
      header: t.translations.USER,
      data: "lastUpdatedByUserName",
      sortable: false,
      cell: (row) => (
        <Link
          href="/member_management"
          className="text-base-content hover:underline"
        >
          {row.lastUpdatedByUserName}
        </Link>
      ),
    },
    {
      header: t.translations.PROJECT,
      data: "projectName",
      sortable: false,
      cell: (row) => (
        <Link
          href={paths.project({ orgId: organization?.organizationId ?? "", projectId: row.projectId })}
          className="text-base-content hover:underline"
        >
          {row.projectName}
        </Link>
      ),
    },
    {
      header: t.translations.OPERATION,
      data: "operation",
      sortable: false,
      cell: (row) => operationMap[row.operation] ?? row.operation,
    },
    {
      header: t.translations.ENTITY_TYPE,
      data: "entityType",
      sortable: false,
      cell: (row) =>
        entityTypeMap[row.entityType] ?? row.entityType,
    },
    {
      header: t.translations.ENTITY_NAME,
      data: "entityName",
      sortable: false,
      cell: (row) => {
        if (row.entityType === "record") {
          return (
            <Link
              href={paths.record({
                orgId: organization?.organizationId ?? "",
                projectId: row.projectId,
                recordId: row.entityId ?? "",
              })}
              className="text-base-content hover:underline"
            >
              {row.entityName}
            </Link>
          );
        }
        return <span>{row.entityName}</span>;
      },
    },
    {
      header: t.translations.DATA_SOURCE,
      data: "dataSourceName",
      sortable: false,
    },
  ];

  return (
    <main className="min-h-screen bg-base-200/30">
      <section className="border-b border-base-300 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div className="space-y-3">
            <div>
              <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                {t.translations.EVENTS}
              </p>
              <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
                {t.translations.EVENT_HISTORY}
              </h1>
            </div>
            <ProjectDropdown
              projects={projects}
              onSelectionChange={setSelectedProjects}
              defaultSelected={
                initialSelectedProjects.length
                  ? initialSelectedProjects
                  : undefined
              }
            />
          </div>
        </div>
      </section>

      {loading && (
        <section className="mx-auto w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8">
          <GenericTableSkeleton
            totalColumns={7}
            totalRows={rowsPerPage}
            title={true}
            searchBar={true}
            filters={true}
            pagination={true}
            bordered={true}
          />
        </section>
      )}
      <section className="bg-base-100/40 mx-auto flex w-full max-w-7xl px-3 py-5 sm:px-6 lg:px-8 min-h-screen">
        <div className="flex-1">
          <GenericTable
            columns={columns}
            gridView={true}
            data={data}
            enablePageLengthChange={true}
            enablePagination={true}
            backendPagination={true}
            paginationMetadata={pagination}
            onPageChange={handlePageChange}
            onPageSizeChange={handlePageSizeChange}
            bordered={false}
            searchBar={true}
            filterPlaceholder={t.translations.SEARCH_THIS_PAGE}
            rowsPerPage={rowsPerPage}
            setRowsPerPage={setRowsPerPage}
            filters={filterConfig}
            filterValues={getCleanFilters(filters)}
            onFilterChange={handleFilterChange}
          />
        </div>
      </section>
    </main>
  );
};

export default EventsHistoryClient;
