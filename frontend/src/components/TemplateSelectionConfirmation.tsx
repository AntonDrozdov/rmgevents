import { useState } from "react";
import { Modal } from "./Modal";

interface Props {
  name: string;
  onConfirm: () => Promise<unknown>;
  onClose: () => void;
}

export function TemplateSelectionConfirmation({ name, onConfirm, onClose }: Props) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  const confirm = async () => {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      await onConfirm();
      onClose();
    } catch {
      setError("Не удалось сменить шаблон. Попробуйте ещё раз.");
    } finally {
      setBusy(false);
    }
  };

  return <Modal className="entity-form-modal" title="Смена шаблона" onClose={() => { if (!busy) onClose(); }}>
    <p>Использовать шаблон «{name}» для мероприятия?</p>
    {error && <div className="alert alert-error" role="alert">{error}</div>}
    <div className="modal-actions">
      <button type="button" className="secondary-button" disabled={busy} onClick={onClose}>Отмена</button>
      <button type="button" className="primary-button" disabled={busy} onClick={() => void confirm()}>
        {busy ? "Применяем…" : "Подтвердить"}
      </button>
    </div>
  </Modal>;
}
