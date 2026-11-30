"use client";
import { useLanguage } from "@/core/providers/Language";
import { useOrganizationSession } from "@/core/providers/OrganizationSessionProvider";
import { paths } from "@/core/router/paths";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { CreateProjectRequestDto } from "@/shared/types/requestDTOs";
import { createProject } from "@/shared/api/projectsServices";

interface CreateProjectsModalProps {
  isOpen: boolean; // Indicates whether the modal is open
  onClose: () => void; // Function to call when closing the modal
  onProjectCreated: () => void;
}

// Main CreateProject component
const CreateProject = ({
  isOpen,
  onClose,
  onProjectCreated,
}: CreateProjectsModalProps) => {
  const { t } = useLanguage();
  const [name, setName] = useState("");
  const [abbreviation, setAbbreviation] = useState("");
  const [description, setDescription] = useState("");
  const [isLoading, setIsLoading] = useState(false);
  // TODO: Use the react hot toast ... it uses a lot less code
  const [toastMessage, setToastMessage] = useState("");
  const [toastType, setToastType] = useState<
    "success" | "error" | "info" | null
  >(null);
  const router = useRouter();
  const { organization } = useOrganizationSession();

  const handleSubmit = async () => {
    let data;
    if (isLoading) return;
    setIsLoading(true);
    const dto: CreateProjectRequestDto = {
      name: name,
      abbreviation: abbreviation,
      description: description,
    };
    try {
      data = await createProject(organization?.organizationId as number, dto);

      setToastType("success");
      setToastMessage("Project Created Successfully");

      setName("");
      setAbbreviation("");
      setDescription("");

      setTimeout(() => {
        onProjectCreated();
        setToastMessage("");
        setToastType(null);
        onClose();
      }, 1000);

      router.push(paths.project({ orgId: organization?.organizationId ?? "", projectId: data?.id ?? "" }));
    } catch (error) {
      console.error("Failed to create project", error);
      setToastType("error");
      setToastMessage("Failed to create Project");

      setTimeout(() => {
        setToastMessage("");
        setToastType(null);
      }, 2000);
    } finally {
      setIsLoading(false);
    }
  };

  return (
    <>
      {/* Toast Message */}
      {toastMessage && toastType && (
        <div className="toast toast-top toast-end z-50">
          <div className={`alert alert-${toastType}`}>
            <span>{toastMessage}</span>
          </div>
        </div>
      )}
      {/* Render the modal dialog if isOpen is true */}
      {isOpen && (
        <dialog className="modal modal-open">
          <div className="modal-box max-w-lg">
            <h3 className="font-bold text-lg mb-4 text-base-content">
              {t.translations.CREATE_PROJECT}
            </h3>
            <form
              method="dialog"
              className="flex flex-col gap-4"
              onSubmit={(e) => {
                e.preventDefault();
                handleSubmit();
              }}
            >
              <div>
                <input
                  type="text"
                  placeholder={t.translations.NAME}
                  className="input input-bordered input-primary bg-base-100 text-base-content placeholder:text-base-content/40 w-full"
                  maxLength={50}
                  value={name}
                  onChange={(e) => setName(e.target.value)}
                  required
                />
                <span className={`text-xs float-right mt-1 ${name.length >= 50 ? "text-error" :
                  name.length >= 40 ? "text-warning" :
                    "text-base-content"
                  }`}>
                  {name.length}/50
                </span>
              </div>

              <div>
                <textarea
                  placeholder={t.translations.DESCRIPTION} // Placeholder for project description
                  className="textarea textarea-bordered textarea-primary bg-base-100 text-base-content placeholder:text-base-content/40 min-h-[100px] w-full"
                  maxLength={2000}
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                />
                <span className={`text-xs float-right mt-1 ${description.length >= 2000 ? "text-error" :
                  description.length >= 1900 ? "text-warning" :
                    "text-base-content"
                }`}>
                  {description.length}/2000
                </span>
              </div>

              {/* Modal Actions */}
              <div className="modal-action mt-6">
                <button
                  type="button"
                  className="btn btn-ghost"
                  onClick={onClose}
                >
                  {t.translations.CANCEL}
                </button>
                <button
                  type="submit"
                  disabled={isLoading}
                  aria-busy={isLoading}
                  className="btn btn-primary"
                >
                  {isLoading ? (
                    <>
                      <span className="spinner" aria-hidden="true" />
                    </>
                  ) : (
                    t.translations.CREATE
                  )}
                </button>
              </div>
            </form>
          </div>
        </dialog>
      )}
    </>
  );
};

export default CreateProject;
