import React, { useEffect, useState } from "react";
import axios from "axios";
import { useParams } from "react-router-dom";
import { apiClient } from "../services/apiClient";
import { useAuth } from "../contexts/AuthContext";
import { Modal } from "../components/Modal";
import { TemplateSelectionConfirmation } from "../components/TemplateSelectionConfirmation";
import { TicketTemplatesPage } from "./TicketTemplatesPage";
import type { InvitationTemplate, InvitationTemplateInput } from "../types/invitations";

const errorText = (error: unknown) => axios.isAxiosError(error) ? error.response?.data?.message || (typeof error.response?.data === "string" ? error.response.data : "Не удалось сохранить шаблон.") : "Не удалось сохранить шаблон.";
const labels = { email: "Письмо-приглашение", page: "Страница-приглашение", ticket: "Приглашение" };
const initial = (kind: "email" | "page"): InvitationTemplateInput => ({ kind, name: "", backgroundImageId: null, text: "RMG приглашает Вас на мероприятие «{eventName}»", textColor: "#000000", fontSize: 20 });

const InvitationTemplatesPanel: React.FC<{ kind: "email" | "page" }> = ({ kind }) => {
  const { eventId = "" } = useParams();
  const { currentEvent } = useAuth();
  const [items, setItems] = useState<InvitationTemplate[]>([]);
  const [pendingTemplate, setPendingTemplate] = useState<InvitationTemplate | null>(null);
  const [form, setForm] = useState(initial(kind));
  const [editing, setEditing] = useState<number | undefined>();
  const [open, setOpen] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const load = async () => setItems((await apiClient.getInvitationTemplates(eventId)).filter((item) => item.kind === kind));
  useEffect(() => { let active = true; setItems([]); void apiClient.getInvitationTemplates(eventId).then((values) => { if (active) setItems(values.filter((item) => item.kind === kind)); }).catch((err) => { if (active) setError(errorText(err)); }); return () => { active = false; }; }, [eventId, kind]);
  useEffect(() => { if (!file) { setPreviewUrl(null); return; } const url = URL.createObjectURL(file); setPreviewUrl(url); return () => URL.revokeObjectURL(url); }, [file]);
  const action = async (run: () => Promise<unknown>) => { setBusy(true); setError(""); try { await run(); await load(); } catch (err) { setError(errorText(err)); } finally { setBusy(false); } };
  const edit = (item?: InvitationTemplate) => { setForm(item ? { kind: item.kind, name: item.name, backgroundImageId: item.backgroundImageId, text: item.text, textColor: item.textColor, fontSize: item.fontSize } : initial(kind)); setEditing(item?.id); setFile(null); setError(""); setOpen(true); };
  const save = async (event: React.FormEvent) => {
    event.preventDefault(); if (busy) return;
    if (file && (!/^image\/(png|jpeg)$/.test(file.type) || file.size > 3 * 1024 * 1024)) { setError("Подложка должна быть PNG/JPEG до 3 МБ."); return; }
    setBusy(true); setError("");
    try { const backgroundImageId = file ? await apiClient.uploadTicketBackground(eventId, file) : form.backgroundImageId; await apiClient.saveInvitationTemplate(eventId, { ...form, name: form.name.trim(), backgroundImageId }, editing); await load(); setOpen(false); }
    catch (err) { setError(errorText(err)); } finally { setBusy(false); }
  };
  const preview = (item: InvitationTemplateInput, url?: string | null) => <div className="invitation-template-preview" style={{ backgroundImage: url || item.backgroundImageId ? `url(${url || apiClient.getImageUrl(item.backgroundImageId!)})` : undefined }}>
    <div className="invitation-template-preview-content"><div className="invitation-template-text" style={{ color: item.textColor, fontSize: item.fontSize }}>{item.text.split("{eventName}").join(currentEvent?.name || "Название мероприятия")}</div>
      {kind === "email" ? <div className="invitation-preview-buttons"><span>Принять</span><span>Отклонить</span></div> : <div className="invitation-preview-form"><span>ФИО гостя</span><small>□ Согласен на обработку персональных данных</small><span>Подтвердить участие</span></div>}
    </div></div>;
  return <section><div className="section-heading"><h2>{labels[kind]}</h2><button type="button" className="primary-button" disabled={busy || currentEvent?.isArchived} onClick={() => edit()}>Создать шаблон</button></div>
    {error && !open && <div className="alert alert-error">{error}</div>}
    <div className="ticket-template-grid">{items.map((item) => <article
      className={`ticket-template-card${item.isDefault ? " active" : ""}`}
      key={item.id}
      onClick={() => {
        if (!busy && !currentEvent?.isArchived && !item.isDefault)
          setPendingTemplate(item);
      }}
    >
      <button type="button" className="template-card-select" aria-pressed={item.isDefault}
        aria-label={`Выбрать шаблон «${item.name}»`} disabled={busy || currentEvent?.isArchived}>
        {preview(item)}
        <strong>{item.name}{item.isDefault && <span className="template-selected-check" aria-hidden="true">✓</span>}</strong>
      </button>
      <div className="invitation-template-actions" onClick={event => event.stopPropagation()}>
        <button className="secondary-button" disabled={busy || currentEvent?.isArchived} onClick={() => edit(item)}>Изменить</button>
        <button className="danger-button" disabled={busy || currentEvent?.isArchived} onClick={() => void action(() => apiClient.deleteInvitationTemplate(eventId, item.id))}>Удалить</button>
      </div>
    </article>)}</div>
    {!items.length && <p className="empty-state">Создайте первый шаблон.</p>}
    {pendingTemplate && <TemplateSelectionConfirmation name={pendingTemplate.name}
      onClose={() => setPendingTemplate(null)}
      onConfirm={async () => {
        await apiClient.setInvitationTemplateDefault(eventId, pendingTemplate.id);
        await load();
      }} />}
    {open && <Modal className="template-editor-modal" title={`${editing ? "Редактирование шаблона" : "Добавление шаблона"} — ${labels[kind]}`} onClose={() => { if (!busy) setOpen(false); }}>{error && <div className="alert alert-error">{error}</div>}<form className="form template-editor-form" onSubmit={save}><div className="template-editor-settings">
      <label className="field"><span>Название *</span><input required maxLength={120} value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
      <label className="field"><span>Подложка PNG/JPEG, до 3 МБ</span><input type="file" accept="image/png,image/jpeg" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
      {(file || form.backgroundImageId) && <button type="button" className="secondary-button" onClick={() => { setFile(null); setForm({ ...form, backgroundImageId: null }); }}>Убрать подложку</button>}
      <label className="field"><span>Текст *</span><textarea required maxLength={4000} rows={4} value={form.text} onChange={(e) => setForm({ ...form, text: e.target.value })} /><small>{"{eventName}"} заменяется названием мероприятия.</small></label>
      <div className="template-text-settings">
        <div className="field category-color-field">
          <label htmlFor="template-text-color">Цвет текста</label>
          <div className="category-color-picker-row">
            <input id="template-text-color" className="category-color-input" type="color" value={form.textColor}
              onChange={event => setForm({ ...form, textColor: event.target.value })} />
            <span className="category-color-value">{form.textColor.toUpperCase()}</span>
          </div>
        </div>
        <label className="field">
          <span>Размер, px</span>
          <input type="number" required min={12} max={72} value={form.fontSize}
            onChange={event => setForm({ ...form, fontSize: Number(event.target.value) })} />
        </label>
      </div>
      </div><div className="template-editor-preview">{preview(form, previewUrl)}</div><div className="modal-actions"><button type="button" className="secondary-button" disabled={busy} onClick={() => setOpen(false)}>Отмена</button><button className="primary-button" disabled={busy}>{busy ? "Сохраняем…" : "Сохранить"}</button></div>
    </form></Modal>}
  </section>;
};

export const TemplatesPage: React.FC = () => {
  const [tab, setTab] = useState<"email" | "page" | "ticket">("email");
  return <div className="tab-content"><h2>Шаблоны</h2><div className="group-edit-tabs" role="tablist" aria-label="Тип шаблона">{(["email", "page", "ticket"] as const).map((key) => <button key={key} type="button" role="tab" aria-selected={tab === key} className={`group-edit-tab${tab === key ? " active" : ""}`} onClick={() => setTab(key)}>{labels[key]}</button>)}</div>{tab === "ticket" ? <TicketTemplatesPage /> : <InvitationTemplatesPanel key={tab} kind={tab} />}</div>;
};
