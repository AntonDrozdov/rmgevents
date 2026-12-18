import React, { useEffect, useState } from "react";
import axios from "axios";
import { useParams, useSearchParams } from "react-router-dom";
import { apiClient } from "../services/apiClient";
import { InvitationHeading } from "../components/InvitationHeading";
import { downloadBlob } from "../utils/downloadBlob";
import { invitationFileName } from "../utils/invitationFileName";
import { guestFullName, guestIdentity, guestNameParts } from "../components/GuestIdentityFields";
import type { GuestNameParts } from "../types";
import type { InvitationPageData, InvitationResponse, InvitationTicket } from "../types/invitations";

const errorText = (error: unknown) => axios.isAxiosError(error) && typeof error.response?.data?.message === "string"
  ? error.response.data.message : "Не удалось выполнить действие. Попробуйте ещё раз.";

export const InvitationPage: React.FC<{ previewData?: InvitationPageData; previewBackground?: string }> = ({ previewData, previewBackground }) => {
  const { personalCode = "" } = useParams();
  const [query] = useSearchParams();
  const decline = query.get("action") === "decline";
  const [page, setPage] = useState<InvitationPageData | null>(previewData ?? null);
  const [nameParts, setNameParts] = useState<GuestNameParts>({ surname: "", firstName: "", patronymic: "" });
  const [consent, setConsent] = useState(false);
  const [email, setEmail] = useState(previewData?.email ?? "");
  const [phone, setPhone] = useState(previewData?.phone ?? "");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<InvitationResponse | null>(null);
  const [checked, setChecked] = useState(false);
  const [acknowledged, setAcknowledged] = useState(false);
  useEffect(() => {
    if (previewData) return;
    document.body.classList.add("public-invitation-body");
    return () => document.body.classList.remove("public-invitation-body");
  }, [previewData]);
  useEffect(() => {
    if (previewData) { setPage(previewData); setEmail(previewData.email ?? ""); setPhone(previewData.phone ?? ""); return; }
    let active = true;
    setPage(null); setChecked(false); setError(""); setResult(null); setConsent(false);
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
          setEmail(loaded.email ?? ""); setPhone(loaded.phone ?? "");
          setNameParts(guestNameParts(guestIdentity({
            name: loaded.name, surname: loaded.surname ?? undefined,
            firstName: loaded.firstName ?? undefined, patronymic: loaded.patronymic ?? undefined,
          })));
        }
      } catch (err) { if (active) setError(errorText(err)); }
    })();
    return () => { active = false; };
  }, [personalCode, decline, previewData]);
  const download = async (ticket: InvitationTicket) => {
    if (previewData) return;
    setBusy(true); setError("");
    try { downloadBlob(await apiClient.downloadPublicInvitation(personalCode, ticket.guestId), invitationFileName(page!.eventName, ticket.name)); }
    catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const showDelivery = async (response: InvitationResponse) => {
    setResult(response);
    if (!response.jobId) return;
    const delivery = await apiClient.waitForMail(response.jobId, personalCode);
    setResult({ ...response, ticketSent: delivery.status === "sent", deliveryError: delivery.message });
  };
  const accept = async (event: React.FormEvent) => {
    event.preventDefault();
    if (busy) return;
    const parts = guestNameParts(nameParts);
    if (!parts.surname || !parts.firstName) { setError("Укажите фамилию и имя."); return; }
    const normalized = guestFullName(parts);
    if (normalized.length < 2 || normalized.length > 255 || /[\u0000-\u001f\u007f-\u009f]/u.test(normalized)) { setError("Укажите ФИО длиной от 2 до 255 символов без управляющих символов."); return; }
    if (page?.consentRequired !== false && !consent) { setError("Необходимо согласие на обработку персональных данных."); return; }
    if (previewData) {
      setPage({ ...previewData, status: "invitation_accepted", name: normalized, ticketSent: true, tickets: [{ guestId: 0, name: normalized }] });
      return;
    }
    setBusy(true); setError("");
    try {
      const registered = await apiClient.acceptInvitation(personalCode, normalized, consent, page!.consentDocumentId, parts, email.trim(), phone.trim());
      setPage((current) => current ? { ...current, status: "invitation_accepted", name: normalized } : null);
      await showDelivery(registered);
    } catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const retry = async () => {
    if (busy) return;
    setBusy(true); setError("");
    try { await showDelivery(await apiClient.retryInvitationTickets(personalCode)); setChecked(true); }
    catch (err) { setError(errorText(err)); }
    finally { setBusy(false); }
  };
  const sent = result?.ticketSent ?? page?.ticketSent ?? false;
  const tickets = result?.tickets ?? page?.tickets ?? [];
  const downloadButtons = () => <div className="invitation-downloads">{tickets.map((ticket) => <button type="button" className="primary-button" key={ticket.guestId} onClick={() => void download(ticket)}>Скачать приглашение — {ticket.name}</button>)}{!previewData && <button type="button" className="secondary-button" disabled={busy} onClick={() => void retry()}>{busy ? "Проверяем…" : sent ? "Проверить и отправить обновлённые билеты" : "Повторить отправку на почту"}</button>}</div>;
  const background = previewBackground ? `url(${previewBackground})` : page?.template.backgroundImageId ? `url(${apiClient.getImageUrl(page.template.backgroundImageId)})` : undefined;
  return <main className="invitation-public-page" style={{ backgroundImage: background }}><section className="invitation-public-card">
    {!page ? <><h1>{error || "Загружаем приглашение…"}</h1></> : <>
      {page.status === "invitation_declined" && <p className="public-guest-kicker">{page.eventName}</p>}
      {error && <div className="alert alert-error" role="alert">{error}</div>}
      {page.status === "invitation_declined" ? <><h1>Вы отказались от участия в мероприятии</h1>{acknowledged ? <p>Ответ сохранён. Вы можете закрыть эту страницу.</p> : <button type="button" className="primary-button" onClick={() => setAcknowledged(true)}>ОК</button>}</> : page.status === "invitation_accepted" ? <>
        <InvitationHeading {...page.template} text="Вы успешно зарегистрированы" eventName={page.eventName} asHeading /><p style={{ textAlign: "center" }}>{sent && checked ? "Актуальные билеты уже отправлены. Повторно одинаковые файлы не отправляем." : sent ? "Приглашения высланы вам на почту. Вы также можете скачать их здесь." : busy ? "Отправляем приглашения на почту…" : result?.deliveryError || "Приглашения доступны для скачивания. Отправку на почту можно повторить."}</p>{downloadButtons()}
      </> : <>
        <InvitationHeading {...page.template} eventName={page.eventName} />
        <form className="form" onSubmit={accept}>
          <div className="guest-identity-name">
            <label className="field"><span>Фамилия *</span><input value={nameParts.surname} autoComplete="family-name" required maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, surname: event.target.value })} /></label>
            <label className="field"><span>Имя *</span><input value={nameParts.firstName} autoComplete="given-name" required maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, firstName: event.target.value })} /></label>
            <label className="field"><span>Отчество</span><input value={nameParts.patronymic} autoComplete="additional-name" maxLength={255} disabled={busy} onChange={event => setNameParts({ ...nameParts, patronymic: event.target.value })} /></label>
          </div>
          <label className="field"><span>Телефон</span><input type="tel" autoComplete="tel" maxLength={20} value={phone} disabled={busy} onChange={event => setPhone(event.target.value)} /></label>
          <label className="field"><span>Email *</span><input type="email" autoComplete="email" required maxLength={255} value={email} disabled={busy} onChange={event => setEmail(event.target.value)} /></label>
          {page.consentRequired !== false ? <label className="invitation-consent"><input type="checkbox" checked={consent} required disabled={busy} onChange={(event) => setConsent(event.target.checked)} /><span>Согласен на <a href={previewData ? undefined : `/api/public/invitations/${personalCode}/consent`} target="_blank" rel="noreferrer">обработку персональных данных</a></span></label> : <p>Ваше согласие на обработку персональных данных уже сохранено. <a href={`/api/public/invitations/${personalCode}/consent`} target="_blank" rel="noreferrer">Документ</a></p>}
          <button className="primary-button" disabled={busy || (page.consentRequired !== false && !consent) || !nameParts.surname.trim() || !nameParts.firstName.trim()}>{busy ? "Регистрируем…" : "Подтвердить участие"}</button>
        </form>
      </>}
    </>}
  </section></main>;
};
