"use client";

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
  if (!confirmModal.isOpen) return null;

  return (
    <dialog className="modal modal-open">
      <div className="modal-box">
        <h3 className="font-bold text-lg">Delete Service Account?</h3>
        <p className="py-4">
          Are you sure you want to permanently delete{" "}
          <span className="font-semibold">{confirmModal.accountName}</span>?
          This will revoke all of its API keys. This action cannot be undone.
        </p>
        <div className="modal-action">
          <button className="btn btn-ghost" onClick={onCancel} disabled={loading}>
            Cancel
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