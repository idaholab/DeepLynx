"use client";

import { useLanguage } from "@/core/providers/Language";
import {
  ProjectResponseDto,
  DataSourceResponseDto,
  ObjectStorageResponseDto,
} from "@/shared/types/responseDTOs";
import { useEffect } from "react";

interface ProjectResourceSelectorsProps {
  // Projects
  projects: ProjectResponseDto[];
  projectId: string;
  setProjectId: (id: string) => void;
  isLoadingProjects: boolean;

  // Data Sources
  dataSources: DataSourceResponseDto[];
  dataSourceId: string;
  setDataSourceId: (id: string) => void;
  isLoadingDataSources: boolean;

  // Object Storage
  objectStorage: ObjectStorageResponseDto[];
  objectStorageId: string;
  setObjectstorageId: (id: string) => void;
  isLoadingObjectStorage: boolean;

  // Context
  hasOrganization: boolean;
  uploadMode: "file" | "bulk";
}

export default function ProjectResourceSelectors({
  projects,
  projectId,
  setProjectId,
  isLoadingProjects,
  dataSources,
  dataSourceId,
  setDataSourceId,
  isLoadingDataSources,
  objectStorage,
  objectStorageId,
  setObjectstorageId,
  isLoadingObjectStorage,
  hasOrganization,
  uploadMode,
}: ProjectResourceSelectorsProps) {
  const { t } = useLanguage();
  const selectClassName = "select select-primary w-full";
  const labelClassName = "label-text font-semibold uppercase";
  // Bulk records carry their own object storage id, so there is nothing to pick here.
  const isBulk = uploadMode === "bulk";

  const projectPlaceholder = !hasOrganization
    ? t.translations.SELECT_AN_ORGANIZATION_FIRST
    : isLoadingProjects
      ? t.translations.LOADING_PROJECTS
      : t.translations.PROJECT;

  const dataSourcePlaceholder = !projectId
    ? t.translations.SELECT_A_PROJECT_FIRST
    : isLoadingDataSources
      ? t.translations.LOADING_DATA_SOURCES
      : t.translations.DATA_SOURCES;

  const objectStoragePlaceholder = !projectId
    ? t.translations.SELECT_A_PROJECT_FIRST
    : isLoadingObjectStorage
      ? t.translations.LOADING_OBJECT_STORAGES
      : t.translations.OBJECT_STORAGES;

  useEffect(() => {
    if (!dataSourceId && dataSources.length > 0) {
      const defaultSource = dataSources.find((d) => d.default === true);
      if (defaultSource) {
        setDataSourceId(String(defaultSource.id));
      }
    }
  }, [dataSources, dataSourceId, setDataSourceId]);

  return (
    <fieldset
      className={`grid gap-4 ${isBulk ? "md:grid-cols-2" : "md:grid-cols-3"}`}
    >
      {/* Project Selector */}
      <div className="min-w-0">
        <label className="label">
          <span className={labelClassName}>
            {t.translations.PROJECT} *
          </span>
        </label>
        <select
          data-upload-field="project"
          value={projectId}
          onChange={(e) => setProjectId(e.target.value)}
          className={selectClassName}
          required
          disabled={!hasOrganization || isLoadingProjects}
        >
          <option value="" disabled>
            {projectPlaceholder}
          </option>
          {projects.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name}
            </option>
          ))}
        </select>
      </div>

      {/* Data Source Selector */}
      <div className="min-w-0">
        <label className="label">
          <span className={labelClassName}>
            {t.translations.UPLOAD_CENTER_DATA_SOURCE} *
          </span>
        </label>
        <select
          data-upload-field="dataSource"
          value={dataSourceId}
          onChange={(e) => setDataSourceId(e.target.value)}
          className={selectClassName}
          required
          disabled={!projectId || isLoadingDataSources}
        >
          <option value="" disabled>
            {dataSourcePlaceholder}
          </option>
          {dataSources.map((d) => (
            <option key={d.id} value={String(d.id)}>
              {d.name === "Default Data Source"
                ? t.translations.DEFAULT_DATA_SOURCE
                : d.name}
            </option>
          ))}
        </select>
      </div>

      {/* Object Storage Selector (files only) */}
      {!isBulk && (
      <div className="min-w-0">
        <label className="label">
          <span className={labelClassName}>
            {t.translations.STORAGE_DESTINATION} *
          </span>
        </label>
        <select
          data-upload-field="storage"
          value={objectStorageId}
          onChange={(e) => setObjectstorageId(e.target.value)}
          className={selectClassName}
          required
          disabled={!projectId || isLoadingObjectStorage}
        >
          <option value="" disabled>
            {objectStoragePlaceholder}
          </option>
          {objectStorage.map((object) => (
            <option key={object.id} value={String(object.id)}>
              {object.name === "Instance Default"
                ? t.translations.INSTANCE_DEFAULT
                : object.name}
            </option>
          ))}
        </select>
      </div>
      )}
    </fieldset>
  );
}
