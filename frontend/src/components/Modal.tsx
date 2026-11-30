import React, { useEffect, useId, useRef } from "react";

const modalStack: string[] = [];

interface ModalProps {
  title: string;
  description?: string;
  headerActions?: React.ReactNode;
  children: React.ReactNode;
  onClose: () => void;
  className?: string;
}

export const Modal: React.FC<ModalProps> = ({ title, description, headerActions, children, onClose, className = "" }) => {
  const titleId = useId();
  const closeRef = useRef(onClose);
  closeRef.current = onClose;
  useEffect(() => {
    modalStack.push(titleId);
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === "Escape" && modalStack[modalStack.length - 1] === titleId) {
        closeRef.current();
      }
    };

    document.body.classList.add("modal-open");
    document.addEventListener("keydown", handleKeyDown);

    return () => {
      const index = modalStack.indexOf(titleId);
      if (index >= 0) modalStack.splice(index, 1);
      if (modalStack.length === 0) document.body.classList.remove("modal-open");
      document.removeEventListener("keydown", handleKeyDown);
    };
  }, [titleId]);

  return (
    <div className="modal-backdrop" role="presentation" onMouseDown={onClose}>
      <section
        className={["modal-card", className].filter(Boolean).join(" ")}
        role="dialog"
        aria-modal="true"
        aria-labelledby={titleId}
        onMouseDown={(event) => event.stopPropagation()}
      >
        <header className="modal-header">
          <div>
            <h2 id={titleId}>{title}</h2>
            {description && <p className="muted">{description}</p>}
          </div>
          <div className="modal-header-actions">
            {headerActions}
            <button className="modal-close-button" type="button" onClick={onClose} aria-label="Закрыть">
              ×
            </button>
          </div>
        </header>

        {children}
      </section>
    </div>
  );
};
