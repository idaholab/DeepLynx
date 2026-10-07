import { useLanguage } from "@/core/providers/Language";
import { OauthApplicationResponseDto, PaginatedResponse } from "@/shared/types/responseDTOs";
import { useEffect, useState } from "react";
import { Column } from "@/shared/types/types";
import { PencilIcon, PlusIcon, TrashIcon } from "@heroicons/react/24/outline";
import GenericTable from "@/shared/components/GenericTable";
import CreateOAuthModal from "./CreateOauthModal";
import EditOAuthApplication from "./EditOAuthApplicationModal";
import {
  getAllOauthApplications,
  archiveOauthApplication,
} from "@/shared/api/oauthServices";
import { SiteManagementTable } from "./SiteManagementTable";

interface Props {
  initialApplications: PaginatedResponse<OauthApplicationResponseDto>;
  onApplicationsChange?: () => Promise<void>; // Add this prop
}

const OAuthManagement = ({ initialApplications, onApplicationsChange }: Props) => {
  const { t } = useLanguage();
  const [data, setData] = useState<OauthApplicationResponseDto[]>(initialApplications.items);
  const [isOAuthApplicationModalOpen, setIsOAuthApplicationModalOpen] =
    useState(false);
  const [editOAuthApplicationModal, setEditOAuthApplicationModal] =
    useState(false);
  const [selectedOAuthApplicationId, setSelectedOAuthApplicationId] = useState<
    number | null
  >(null);
  const [selectedOAuthApplicationName, setSelectedOAuthApplicationName] =
    useState<string>("");
  const [
    selectedOAuthApplicationDescription,
    setSelectedOAuthApplicationDescription,
  ] = useState<string>("");
  const [
    selectedOAuthApplicationCallBackURL,
    setSelectedOAuthApplicationCallBackURL,
  ] = useState<string>("");
  const [selectedOAuthApplicationBaseURL, setSelectedOAuthApplicationBaseURL] =
    useState<string>("");
  const [
    selectedOAuthApplicationAppOwnerEmail,
    setSelectedOAuthApplicationAppOwnerEmail,
  ] = useState<string>("");
  const [selectedIds, setSelectedIds] = useState<Set<number>>(new Set());
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    // Drop any selected ids that no longer exist in data 
    setSelectedIds((prev) => {
      const validIds = new Set(data.map((d) => d.id as number));
      const next = new Set<number>();
      prev.forEach((id) => {
        if (validIds.has(id)) next.add(id);
      });
      return next;
    });
  }, [data]);

  const selectAll = data.length > 0 && data.every((d) => selectedIds.has(d.id as number));

  const refreshOAuthApplications = async () => {
    try {
      const { items } = await getAllOauthApplications();
      setData(items);
      // Notify parent component to update its state too
      if (onApplicationsChange) {
        await onApplicationsChange();
      }
    } catch (err) {
      console.error("Failed to refresh organizations:", err);
      setError("Failed to refresh organizations.");
    }
  };

  const handleSelectAll = () => {
    if (selectAll) {
      setSelectedIds(new Set());
    } else {
      setSelectedIds(new Set(data.map((d) => d.id as number)));
    }
  };

  const handleCheckboxChange = (id: number) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  };

  const handleDelete = async (id: number) => {
    try {
      await archiveOauthApplication(id);
      setData((prev) => prev.filter((app) => app.id !== id));
    } catch (err) {
      console.error("Failed to delete organization:", err);
      setError("Failed to delete organization.");
    }
  };

  const handleDeleteSelected = async () => {
    const idsToDelete = Array.from(selectedIds);
    try {
      await Promise.all(
        idsToDelete.map((appId) => archiveOauthApplication(appId))
      );
      setData((prev) => prev.filter((app) => !selectedIds.has(app.id as number)));
      setSelectedIds(new Set());
    } catch (err) {
      console.error("Failed to delete selected organizations:", err);
      setError("Failed to delete selected organizations.");
    }
  };

  const multipleSelected = () => selectedIds.size > 1;

  const openEditModal = (
    id: number,
    name: string,
    description: string,
    callbackUrl: string,
    baseUrl: string,
    appOwnerEmail: string
  ) => {
    setSelectedOAuthApplicationId(id);
    setSelectedOAuthApplicationName(name);
    setSelectedOAuthApplicationDescription(description);
    setSelectedOAuthApplicationCallBackURL(callbackUrl);
    setSelectedOAuthApplicationBaseURL(baseUrl);
    setSelectedOAuthApplicationAppOwnerEmail(appOwnerEmail);
    setEditOAuthApplicationModal(true);
  };

  const columns: Column<OauthApplicationResponseDto>[] = [
    {
      header: (
        <input
          type="checkbox"
          className="checkbox"
          checked={selectAll}
          onChange={handleSelectAll}
        />
      ),
      cell: (row) => {
        const id = (row as OauthApplicationResponseDto).id as number;
        return (
          <input
            type="checkbox"
            className="checkbox"
            checked={selectedIds.has(id)}
            onChange={() => handleCheckboxChange(id)}
          />
        );
      },
      sortable: false,
    },
    {
      header: t.translations.NAME,
      cell: (row) => {
        const name = (row as OauthApplicationResponseDto).name;
        return (
          <span title={name}>
            {name.length > 20 ? name.slice(0, 20) + "..." : name}
          </span>
        );
      },
    },
    {
      header: t.translations.DESCRIPTION,
      data: "description" as keyof OauthApplicationResponseDto,
    },
    {
      header: t.translations.CALLBACK_URL,
      data: "callbackUrl" as keyof OauthApplicationResponseDto,
    },
    {
      header: t.translations.BASE_URL,
      data: "baseUrl" as keyof OauthApplicationResponseDto,
    },
    {
      header: t.translations.APP_OWNER_EMAIL,
      data: "appOwnerEmail" as keyof OauthApplicationResponseDto,
    },
    {
      header: "",
      cell: (row) => (
        <div className="flex">
          <button
            onClick={() =>
              openEditModal(
                row.id as number,
                row.name,
                row.description as string,
                row.callbackUrl,
                row.baseUrl as string,
                row.appOwnerEmail as string
              )
            }
          >
            <PencilIcon className="size-6 text-secondary" />
          </button>
        </div>
      ),
      sortable: false,
    },
    {
      header: (
        <div className="flex">
          {multipleSelected() && (
            <button onClick={handleDeleteSelected}>
              <TrashIcon className="size-6 text-red-500" />
            </button>
          )}
        </div>
      ),
      cell: (row) => (
        <div className="flex">
          <button onClick={() => handleDelete(row.id as number)}>
            <TrashIcon className="size-6 text-red-500" />
          </button>
        </div>
      ),
      sortable: false,
    },
  ];

  return (
    <div className="p-6">
      {/* Header */}
      <div className="mb-6">
        <div className="flex items-center justify-between mb-2">
          <h1 className="text-2xl font-bold">{t.translations.OAUTH_APPLICATION}</h1>
        </div>
        <p className="text-base-content/70">
          {t.translations.OAUTH_APPLICATION_DESCRIPTION}
        </p>
      </div>
      <div className="flex justify-end p-4 mr-4">
        <button
          className="btn btn-secondary btn-sm flex-1 sm:flex-initial"
          data-tour="create-project"
          onClick={() => setIsOAuthApplicationModalOpen(true)}
        >
          <PlusIcon className="size-5" />
          <span>{t.translations.OAUTH_APPLICATION}</span>
        </button>
      </div>
      {error && <div className="p-4 text-red-500">{error}</div>}

      <SiteManagementTable columns={columns} data={data} expandableKey="description" rowKey="id" border />

      <CreateOAuthModal
        isOpen={isOAuthApplicationModalOpen}
        onClose={() => setIsOAuthApplicationModalOpen(false)}
        onOAuthApplicationCreated={refreshOAuthApplications}
      />
      {selectedOAuthApplicationId !== null && (
        <EditOAuthApplication
          isOpen={editOAuthApplicationModal}
          onClose={() => setEditOAuthApplicationModal(false)}
          oAuthApplicationId={selectedOAuthApplicationId}
          oAuthApplicationName={selectedOAuthApplicationName}
          oAuthApplicationCallbackURL={selectedOAuthApplicationCallBackURL}
          oAuthApplicationDescription={selectedOAuthApplicationDescription}
          oAuthApplicationBaseURL={selectedOAuthApplicationBaseURL}
          oAuthApplicationAppOwnerEmail={selectedOAuthApplicationAppOwnerEmail}
          onOAuthApplicationUpdated={refreshOAuthApplications}
        />
      )}
    </div>
  );
};

export default OAuthManagement;
