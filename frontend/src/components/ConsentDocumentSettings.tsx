import React, { useEffect, useState } from "react";
import axios from "axios";
import { apiClient } from "../services/apiClient";
import type { ConsentDocument } from "../types/invitations";
import { downloadBlob } from "../utils/downloadBlob";

export const ConsentDocumentSettings: React.FC<{ disabled: boolean }> = ({ disabled }) => {
  const [doc, setDoc] = useState<ConsentDocument | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [downloading, setDownloading] = useState(false);
  const download = async () => {
    if (!doc || downloading) return;
    setDownloading(true);
    setError("");
    try { downloadBlob(await apiClient.downloadConsentDocument(doc.id), doc.fileName); }
    catch { setError("Не удалось скачать документ."); }
    finally { setDownloading(false); }
  };
  useEffect(() => { let active = true; void apiClient.getConsentDocument().then((value) => { if (active) setDoc(value); }).catch(() => { if (active) setError("Не удалось загрузить сведения о документе."); }); return () => { active = false; }; }, []);
  const upload = async (file?: File) => {
    if (!file || disabled || busy) return;
    if (file.size > 10 * 1024 * 1024 || !file.name.toLowerCase().endsWith(".pdf")) { setError("Выберите PDF-документ до 10 МБ."); return; }
    setBusy(true); setError("");
    try { setDoc(await apiClient.uploadConsentDocument(file)); }
    catch (err) { setError(axios.isAxiosError(err) ? err.response?.data?.message || "Не удалось загрузить документ." : "Не удалось загрузить документ."); }
    finally { setBusy(false); }
  };
  return <section className="consent-document-settings"><h3>Согласие на обработку персональных данных</h3><p>Общий документ для всех мероприятий. Согласие хранится в карточке человека. Новая версия потребует повторного согласия при следующей регистрации.</p>{doc && <p>Текущий документ — <a href={`/api/settings/consent-document/${doc.id}/download`} download={doc.fileName} aria-disabled={downloading} onClick={event => { event.preventDefault(); void download(); }}>{doc.fileName}</a></p>}{error && <div className="alert alert-error">{error}</div>}<label className="field"><span>{busy ? "Загружаем…" : "Загрузить PDF до 10 МБ"}</span><input type="file" accept="application/pdf,.pdf" disabled={disabled || busy} onChange={(event) => { void upload(event.target.files?.[0]); event.currentTarget.value = ""; }} /></label><small>Ранее полученные согласия сохраняют ссылку на принятую версию документа.</small></section>;
};
