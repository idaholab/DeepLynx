// src/app/(home)/project_management/[id]/settings/components/DeleteStorageModal.tsx
"use client";

import { useEffect, useState } from "react";
import { useLanguage } from "@/core/providers/Language";

interface DeleteStorageModalProps {
  isOpen: boolean;
  onToggle: (value: boolean) => void;
  onDelete: () => void;
  hasAssociatedRecords: boolean;
}

const DeleteStorageModal = ({
  isOpen,
  onToggle,
  onDelete,
  hasAssociatedRecords,
}: DeleteStorageModalProps) => {
  const { t } = useLanguage();
  const [acknowledged, setAcknowledged] = useState(false);

  // Reset acknowledgement whenever the modal is closed or points at a different storage.
  useEffect(() => {
    if (!isOpen) setAcknowledged(false);
  }, [isOpen]);

  const canDelete = !hasAssociatedRecords || acknowledged;

  return (
    <>
      <input
        type="checkbox"
        id="delete_storage_modal"
        className="modal-toggle"
        checked={isOpen}
        onChange={() => onToggle(!isOpen)}
      />
      <div className="modal" role="dialog">
        <div className="modal-box">
          <h3 className="text-lg font-bold text-error">
            {t.translations.DEFAULT_STORAGE}
          </h3>
          <p className="py-4">
            {t.translations.ARE_YOU_SURE_YOU_WANT_TO_DELETE_THIS_STORAGE}
          </p>
          {hasAssociatedRecords && (
            <>
              <p className="py-2 text-warning font-semibold">
                {t.translations.STORAGE_HAS_ASSOCIATED_RECORDS_WARNING}
              </p>
              <label className="flex items-center gap-2 cursor-pointer py-2">
                <input
                  type="checkbox"
                  className="checkbox checkbox-error"
                  checked={acknowledged}
                  onChange={(e) => setAcknowledged(e.target.checked)}
                />
                <span className="text-sm">
                  {t.translations.ACKNOWLEDGE_RECORD_DELETION_CHECKBOX}
                </span>
              </label>
            </>
          )}
          <div className="modal-action">
            <button className="btn" onClick={() => onToggle(false)}>
              {t.translations.CANCEL}
            </button>
            <button
              className="btn btn-error"
              disabled={!canDelete}
              onClick={onDelete}
            >
              {t.translations.DELETE}
            </button>
          </div>
        </div>
        <label className="modal-backdrop" onClick={() => onToggle(false)}>
          {t.translations.CLOSE}
        </label>
      </div>
    </>
  );
};

export default DeleteStorageModal;