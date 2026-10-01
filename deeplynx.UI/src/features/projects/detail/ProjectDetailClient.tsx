// src/features/projects/detail/ProjectDetailClient.tsx
"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState, useCallback } from "react";
import { format } from "date-fns";
import { QuestionMarkCircleIcon } from "@heroicons/react/24/outline";

import SearchBar from "@/shared/components/SearchBar";
import WidgetCard from "@/features/projects/components/Widgets";
import { WidgetType } from "@/shared/types/types";
import RecentRecordsCard from "@/features/projects/components/RecentRecordsCard";
import { ProjectResponseDto } from "@/shared/types/responseDTOs";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { useProjectSession } from "@/core/providers/ProjectSessionProvider";
import { paths } from "@/core/router/paths";
import { useProjectTour } from "@/shared/tours/useProjectTour";

type Props = {
  initialProject: ProjectResponseDto | null;
  projectId: string;
};

const PROJECT_WIDGETS: WidgetType[] = [
  "ProjectOverview",
  "TeamMembers",
  "SavedSearches",
];

export default function ProjectDetailClient({
  initialProject,
  projectId,
}: Props) {
  const { t } = useLanguage();
  const router = useRouter();
  const { organization } = useOrganizationSession();
  const { setProject: setProjectSession, hasLoaded } = useProjectSession();

  const { startTour } = useProjectTour();

  // State
  const [project, setProject] = useState<ProjectResponseDto | null>(
    initialProject,
  );

  // Memoize the sync function to prevent it from changing on every render
  const syncProjectSession = useCallback(() => {
    if (initialProject) {
      setProject(initialProject);
      setProjectSession({
        projectId: initialProject.id.toString(),
        projectName: initialProject.name,
      });
    }
  }, [initialProject, setProjectSession]);

  // Sync project session with initial project on mount
  useEffect(() => {
    syncProjectSession();
  }, [syncProjectSession]);

  // Navigate to data catalog with search term
  const handleSearchEnter = (searchTerm: string) => {
    const query = new URLSearchParams({
      fromProject: projectId,
      search: searchTerm,
    }).toString();

    router.push(`${paths.allRecords({ orgId: organization?.organizationId ?? "" })}?${query}`);
  };

  // Loading states
  if (!hasLoaded) return <p className="p-4">{t.translations.LOADING}</p>;
  if (!project) return <p className="p-4">{t.translations.NO_PROJECT_FOUND}</p>;

  return (
    <main className="min-h-screen bg-base-200/30">
      {/* Project Header */}
      <section className="border-b border-base-300/50 bg-base-100">
        <div
          className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8"
          data-tour="project-header"
        >
          <div className="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div className="space-y-3">
              <div>
                <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
                  {t.translations.PROJECT}
                </p>
                <div className="flex flex-wrap items-center gap-3">
                  <h1 className="min-w-0 break-words text-2xl font-bold text-base-content sm:text-3xl">
                    {project.name}
                  </h1>
                  <button
                    onClick={startTour}
                    className="btn btn-ghost btn-sm btn-circle"
                    title="Start Tour"
                  >
                    <QuestionMarkCircleIcon className="h-5 w-5" />
                  </button>
                </div>
              </div>
              {project.description && (
                <p className="max-w-3xl text-base-content/70">
                  {project.description}
                </p>
              )}
              {project.lastUpdatedAt && (
                <p className="text-sm text-base-content/60">
                  <span className="font-semibold">
                    {t.translations.CREATED}:{" "}
                  </span>
                  {format(new Date(project.lastUpdatedAt), "MM/dd/yyyy")}
                </p>
              )}
            </div>

            <div className="w-full lg:max-w-xl" data-tour="project-search">
              <SearchBar
                className="w-full"
                placeholder={t.translations.SEARCH}
                onEnter={handleSearchEnter}
              />
            </div>
          </div>
        </div>
      </section>

      {/* Main Content */}
      <section className="mx-auto flex w-full max-w-7xl flex-col gap-6 px-3 py-5 sm:px-6 lg:flex-row lg:px-8">
        {/* Left Column */}
        <div className="flex-1 lg:w-3/5 transition-opacity duration-300">
          {/* Data Catalog Card */}
          <div
            className="card bg-base-100 border border-base-300/50 shadow-sm mb-6"
            data-tour="data-catalog-card"
          >
            <div className="card-body">
              <div className="flex justify-between items-center mb-4">
                <h2 className="text-xl font-semibold text-base-content">
                  {t.translations.DATA_CATALOG_OVERVIEW}
                </h2>
                <Link
                  className="btn btn-secondary btn-sm"
                  href={{
                    pathname: paths.allRecords({ orgId: organization?.organizationId ?? "" }),
                    query: {
                      fromProject: projectId,
                    },
                  }}
                >
                  {t.translations.VISIT}
                </Link>
              </div>

              <RecentRecordsCard
                selectedProjects={[projectId]}
                border={false}
              />
            </div>
          </div>
        </div>

        {/* Right Column - Widgets */}
        <aside className="lg:w-2/5" data-tour="project-widgets">
          <div className="sticky top-6">
            <WidgetCard widgets={PROJECT_WIDGETS} />
          </div>
        </aside>
      </section>
    </main>
  );
}
