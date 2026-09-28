// Shown in place of the previous page while navigating to Project Settings
// (/project_management/:id) — its loader makes several sequential API calls,
// so without this the prior route's content would otherwise sit on screen
// unchanged for that whole window, reading like a stalled/failed navigation.
import Skeleton from "react-loading-skeleton";
import { useLanguage } from "@/core/providers/Language";
import ProjectSettingsMemberSkeleton from "./ProjectSettingsMemberSkeleton";

function ProjectManagementLoadingSkeleton() {
  const { t } = useLanguage();

  return (
    <main className="flex min-h-[calc(100vh-6.5rem)] flex-col bg-base-200/30">
      <section className="border-b border-base-300/50 bg-base-100">
        <div className="mx-auto flex w-full max-w-7xl flex-col gap-5 px-3 py-5 sm:px-6 lg:px-8">
          <div>
            <p className="text-xs font-semibold uppercase tracking-wide text-base-content/60">
              {t.translations.PROJECT}
            </p>
            <h1 className="text-2xl font-bold text-base-content sm:text-3xl">
              {t.translations.PROJECT_MANAGEMENT}
            </h1>
            <p className="mt-3 max-w-3xl text-base-content/70">
              <Skeleton
                width={180}
                baseColor="var(--color-base-200)"
                highlightColor="var(--color-base-100)"
              />
            </p>
          </div>
        </div>
      </section>

      <section className="mx-auto w-full max-w-7xl flex-1 px-3 py-5 sm:px-6 lg:px-8">
        <div className="flex gap-4 border-b border-base-300/50 pb-2">
          {[t.translations.USERS, t.translations.ROLES_AND_PERMISSIONS, t.translations.SETTINGS].map(
            (label) => (
              <span key={label} className="px-2 py-1 text-sm font-medium text-base-content/40">
                {label}
              </span>
            ),
          )}
        </div>
        <div className="mt-4">
          <ProjectSettingsMemberSkeleton />
        </div>
      </section>
    </main>
  );
}

export default ProjectManagementLoadingSkeleton;
