"use client";

import ProjectDropdownSingleSelect from "@/features/projects/components/ProjectDropdownSingleSelect";
import AddProjectMember from "@/features/projects/components/ProjectSettingsTable/ProjectModals/ProjectMemberModal";
import ProjectSettingsMemberSkeleton from "@/shared/components/skeletons/ProjectSettingsMemberSkeleton";
import Tabs from "@/shared/components/Tabs";
import {
  ProjectMemberResponseDto,
  ProjectResponseDto,
  RoleResponseDto,
} from "@/shared/types/responseDTOs";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { paths } from "@/core/router/paths";
import { getProjectMembers } from "@/shared/api/projectsServices";
import { getAllRoles } from "@/shared/api/roleServices";
import { PlusIcon } from "@heroicons/react/24/outline";
import { useRouter, useSearchParams } from "next/navigation";
import React, { useCallback, useEffect, useState } from "react";
interface ProjectSettingsProps {
  projects: ProjectResponseDto[];
  initialProject: ProjectResponseDto | null;
}

export default function ProjectSettingsClient({
  projects,
  initialProject,
}: ProjectSettingsProps) {
  const { t } = useLanguage();
  const [addProjectMemberModal, setAddProjectMemberModal] = useState(false);
  const [activeTab, setActiveTab] = useState("Members");
  const router = useRouter();
  const searchParams = useSearchParams();
  const [project, setProject] = useState<ProjectResponseDto | null>(
    initialProject
  );
  const [selectedProjectId, setSelectedProjectId] = useState<string | null>(
    initialProject?.id.toString() || null
  );
  const [projectMembers, setProjectMembers] = useState<
    ProjectMemberResponseDto[]
  >([]);

  const [roles, setRoles] = useState<RoleResponseDto[]>([]);
  const [isMembersLoading, setIsMembersLoading] = useState(true);
  const { organization } = useOrganizationSession();

  useEffect(() => {
    if (!selectedProjectId) return;

    (async () => {
      try {
        const [{ items: rolesData }, users] = await Promise.all([
          getAllRoles(
            organization?.organizationId as number,
            Number(selectedProjectId)
          ),
          getProjectMembers(
            organization?.organizationId as number,
            Number(selectedProjectId)
          ),
        ]);
        setRoles(rolesData);
        setProjectMembers(users.items);
        setIsMembersLoading(false);
      } catch (err) {
        console.error(err);
      }
    })();
  }, [selectedProjectId, organization?.organizationId]);

  const refreshMembers = async () => {
    if (selectedProjectId) {
      const users = await getProjectMembers(
        organization?.organizationId as number,
        Number(selectedProjectId)
      );
      setProjectMembers(users.items);
    }
  };

  const memberConent = isMembersLoading ? (
    <ProjectSettingsMemberSkeleton />
  ) : (
    <div></div>
  );

  const tabData = [
    {
      label: "Members",
      content: memberConent,
    },
    {
      label: "Roles",
      content: <div></div>,
    }
  ];

  const handleTabChange = (label: string) => {
    setActiveTab(label);
  };

  const handleAddButtonClick = (event: React.MouseEvent<HTMLElement>) => {
    event.preventDefault();
    if (activeTab === "Roles") {
      if (!selectedProjectId) return;
      router.push(
        paths.newProjectRole({ orgId: organization?.organizationId ?? "", projectId: selectedProjectId })
      );
    } else if (activeTab === "Members") {
      setAddProjectMemberModal(true);
    }
  };

  const handleProjectChange = useCallback((newProjectId: string) => {
    setSelectedProjectId(newProjectId);
  }, []);

  // Effect to set the active tab from the query parameter
  useEffect(() => {
    const tab = searchParams.get("tab");
    if (tab) {
      setActiveTab(tab);
    }
  }, [searchParams]);

  return (
    <div>
      <div className="bg-base-200/40 px-3 sm:px-6 lg:px-12 p-6">
        <h1 className="text-xl sm:text-2xl font-bold text-base-content">
          {t.translations.PROJECT_SETTINGS}
        </h1>
        <div className="mt-2">
          <ProjectDropdownSingleSelect
            projects={projects}
            onSelectionChange={handleProjectChange}
            defaultSelectedId={
              selectedProjectId === undefined || selectedProjectId === null
                ? undefined
                : String(selectedProjectId)
            }
          />
        </div>
      </div>
      <div className="p-2 sm:p-3 flex flex-col sm:flex-row justify-between sm:items-center gap-3">
        <Tabs
          tabs={tabData}
          className="mx-1 sm:mx-3 flex-1"
          onTabChange={handleTabChange}
          activeTab={activeTab}
        />
        <button
          onClick={handleAddButtonClick}
          className="btn btn-secondary text-white self-start sm:self-auto"
        >
          <PlusIcon className="size-6" />
          {activeTab === "Members"
            ? t.translations.MEMBER
            : t.translations.ROLE}
        </button>
      </div>

      <AddProjectMember
        projectId={Number(selectedProjectId)}
        isOpen={addProjectMemberModal}
        onClose={() => setAddProjectMemberModal(false)}
        onMemberAdded={refreshMembers}
      />
    </div>
  );
}
