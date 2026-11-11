"use client";

import React from "react";
import { ExclamationTriangleIcon } from "@heroicons/react/24/outline";
import { useLanguage } from "@/core/providers/Language";

type Props = {
  isOpen: boolean;
  onClose: () => void;
  onConfirm: () => void;
  loading?: boolean;
};

const ConfirmArchiveRelationshipModal: React.FC<Props> = ({
  isOpen,
  onClose,
  onConfirm,
  loading = false,
}) => {
  const { t } = useLanguage();

  return (
    <dialog className={`modal ${isOpen ? "modal-open" : ""}`}>
      <div className="modal-box max-w-sm">
        <div className="flex items-start gap-3">
          <ExclamationTriangleIcon className="w-8 h-8 text-warning" />
          <div>
            <h3 className="font-bold text-lg">{t.translations.ARCHIVE_RELATIONSHIP}</h3>
            <p className="text-sm text-base-content/70 mt-1">
              {t.translations.ARCHIVE_RELATIONSHIP_WARNING}
            </p>
          </div>
        </div>

        <div className="modal-action mt-6">
          <button className="btn btn-ghost" disabled={loading} onClick={onClose}>
            {t.translations.CANCEL}
          </button>

          <button className="btn btn-warning" disabled={loading} onClick={onConfirm}>
            {loading ? (
              <span className="loading loading-spinner loading-sm"></span>
            ) : (
              t.translations.ARCHIVE
            )}
          </button>
        </div>
      </div>

      <div className="modal-backdrop" onClick={onClose} />
    </dialog>
  );
};

export default ConfirmArchiveRelationshipModal;
