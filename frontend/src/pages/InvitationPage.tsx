import React, { useEffect, useState } from "react";
import axios from "axios";
import { useParams, useSearchParams } from "react-router-dom";
import { apiClient } from "../services/apiClient";
import { Modal } from "../components/Modal";
import { downloadBlob } from "../utils/downloadBlob";
import { invitationFileName } from "../utils/invitationFileName";
import { guestFullName, guestIdentity, guestNameParts } from "../components/GuestIdentityFields";
import type { GuestNameParts } from "../types";
import type { InvitationPageData, InvitationResponse, InvitationTicket } from "../types/invitations";

const errorText = (error: unknown) => axios.isAxiosError(error) && typeof error.response?.data?.message === "string"
  ? error.response.data.message : "Не удалось выполнить действие. Попробуйте ещё раз.";

export const InvitationPage: React.FC = () => {
  const { personalCode = "" } = useParams();
  const [query] = useSearchParams();
  const decline = query.get("action") === "decline";
  const [page, setPage] = useState<InvitationPageData | null>(null);
  const [nameParts, setNameParts] = useState<GuestNameParts>({ surname: "", firstName: "", patronymic: "" });
  const [consent, setConsent] = useState(false);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<InvitationResponse | null>(null);
  const [showSuccess, setShowSuccess] = useState(false);
  const [acknowledged, setAcknowledged] = useState(false);
  useEffect(() => {
    document.body.classList.add("public-invitation-body");
    return () => document.body.classList.remove("public-invitation-body");
  }, []);
  useEffect(() => {
    let active = true;
    setPage(null); setError(""); setResult(null); setConsent(false);
    if (!/^[a-fA-F0-9]{64}$/.test(personalCode)) { setError("Ссылка приглашения недействительна."); return; }
    void (async () => {
      try {
        const loaded = await apiClient.getInvitationPage(personalCode);
        if (!active) return;
        if (decline && ["invited", "invitation_accepted"].includes(loaded.status)) {
          await apiClient.declineInvitation(personalCode);
          loaded.status = "invitation_declined";
        }
        if (active) {
          setPage(loaded);
          setNameParts(guestNameParts(guestIdentity({
            name: loaded.name, surname: loaded.surname ?? undefined,
            firstName: loaded.firstName ?? undefined, patronymic: loaded.patronymic ?? undefined,
          })));
        }
      } catch (err) { if (active) setError(errorText(err)); }
    })();
    return () => { active = false; };
  }, [personalCode, decline]);
  const download = async (ticket: InvitationTicket) => {
    setBusy(true); setError("");
    try { downloadBlob(await apiClient.downloadPublicInvitation(personalCode, ticket.guestId), invitationFileName(page!.eventName, ticket.name)); }
    catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const accept = async (event: React.FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const parts = guestNameParts(nameParts);
    if (!parts.surname || !parts.firstName) { setError("Укажите фамилию и имя."); return; }
    const normalized = guestFullName(parts);
    if (normalized.length < 2 || normalized.length > 255 || /[\u0000-\u001f\u007f-\u009f]/u.test(normalized)) { setError("Укажите ФИО длиной от 2 до 255 символов без управляющих символов."); return; }
    if (page?.consentRequired !== false && !consent) { setError("Необходимо согласие на обработку персональных данных."); return; }
    setBusy(true); setError("");
    try {
      const registered = await apiClient.acceptInvitation(personalCode, normalized, consent, page!.consentDocumentId, parts);
      setResult(registered); setPage((current) => current ? { ...current, status: "invitation_accepted", name: normalized } : null); setShowSuccess(true);
    } catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const retry = async () => {
    if (busy) return;
    setBusy(true); setError("");
    try { setResult(await apiClient.retryInvitationTickets(personalCode)); }
    catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const sent = result?.ticketSent ?? page?.ticketSent ?? false;
  const tickets = result?.tickets ?? page?.tickets ?? [];
  const downloadButtons = () => <div className="invitation-downloads">{tickets.map((ticket) => <button type="button" className="primary-button" key={ticket.guestId} disabled={busy} onClick={() => void download(ticket)}>Скачать приглашение — {ticket.name}</button>)}{!sent && <button type="button" className="secondary-button" disabled={busy} onClick={() => void retry()}>{busy ? "Отправляем…" : "Повторить отправку на почту"}</button>}</div>;
  const background = page?.template.backgroundImageId ? `url(${apiClient.getImageUrl(page.template.backgroundImageId)})` : undefined;
  return <main className="invitation-public-page" style={{ backgroundImage: background }}><section className="invitation-public-card">
    {!page ? <><h1>{error || "Загружаем приглашение…"}</h1></> : <>
      <p className="public-guest-kicker">{page.eventName}</p>
      {error && <div className="alert alert-error" role="alert">{error}</div>}
      {page.status === "invitation_declined" ? <><h1>Вы отказались от участия в мероприятии</h1>{acknowledged ? <p>Ответ сохранён. Вы можете закрыть эту страницу.</p> : <button type="button" className="primary-button" onClick={() => setAcknowledged(true)}>ОК</button>}</> : page.status === "invitation_accepted" ? <>
        <h1>Вы успешно зарегистрированы</h1><p>{sent ? "Приглашения высланы вам на почту. Вы также можете скачать их здесь." : result?.deliveryError || "Приглашения доступны для скачивания. Отправку на почту можно повторить."}</p>{downloadButtons()}
      </> : <>
        <div className="invitation-template-text" style={{ color: page.template.textColor, fontSize: page.template.fontSize }}>{page.template.text.split("{eventName}").join(page.eventName)}</div>
        <form className="form" onSubmit={accept}>
          <div className="guest-identity-name">
            <label className="field"><span>Фамилия *</span><input value={nameParts.surname} autoComplete="family-name" required maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, surname: event.target.value })} /></label>
            <label className="field"><span>Имя *</span><input value={nameParts.firstName} autoComplete="given-name" required maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, firstName: event.target.value })} /></label>
            <label className="field"><span>Отчество</span><input value={nameParts.patronymic} autoComplete="additional-name" maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, patronymic: event.target.value })} /></label>
          </div>
          {page.consentRequired !== false ? <label className="invitation-consent"><input type="checkbox" checked={consent} required disabled={busy} onChange={(event) => setConsent(event.target.checked)} /><span>Согласен на <a href={`/api/public/invitations/${personalCode}/consent`} target="_blank" rel="noreferrer">обработку персональных данных</a></span></label> : <p>Ваше согласие на обработку персональных данных уже сохранено. <a href={`/api/public/invitations/${personalCode}/consent`} target="_blank" rel="noreferrer">Документ</a></p>}
          <button className="primary-button" disabled={busy || (page.consentRequired !== false && !consent) || !nameParts.surname.trim() || !nameParts.firstName.trim()}>{busy ? "Регистрируем…" : "Подтвердить участие"}</button>
        </form>
      </>}
    </>}
  </section>{showSuccess && <Modal title="Вы успешно зарегистрированы" onClose={() => setShowSuccess(false)}><p>{sent ? "Приглашения высланы вам на почту." : result?.deliveryError}</p>{downloadButtons()}<button type="button" className="secondary-button" onClick={() => setShowSuccess(false)}>ОК</button></Modal>}</main>;
};
