"use client";

import { useLanguage } from "@/core/providers/Language";
import React from "react";

interface DeleteServiceAccountModalState {
  isOpen: boolean;
  accountName: string;
}

interface DeleteServiceAccountModalProps {
  confirmModal: DeleteServiceAccountModalState;
  loading: boolean;
  onCancel: () => void;
  onConfirm: () => void;
}

const DeleteServiceAccountModal: React.FC<DeleteServiceAccountModalProps> = ({
  confirmModal,
  loading,
  onCancel,
  onConfirm,
}) => {
  const { t } = useLanguage();

  if (!confirmModal.isOpen) return null;

  return (
    <dialog className="modal modal-open">
      <div className="modal-box">
        <h3 className="font-bold text-lg">{t.translations.DELETE_SERVICE_ACCOUNT}?</h3>
        <p className="py-4">
          {t.translations.DELETE_SERVICE_ACCOUNT_CONFIRM}
        </p>
        <div className="modal-action">
          <button className="btn btn-ghost" onClick={onCancel} disabled={loading}>
            {t.translations.CANCEL}
          </button>
          <button
            className="btn btn-error"
            disabled={loading}
            onClick={onConfirm}
          >
            {loading ? "Deleting..." : "Delete"}
          </button>
        </div>
      </div>
    </dialog>
  );
};

export default DeleteServiceAccountModal;