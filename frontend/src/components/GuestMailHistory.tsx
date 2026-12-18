import { useEffect, useState } from "react";
import { apiClient } from "../services/apiClient";
import type { GuestMailAttempt } from "../types/invitations";

const durationText = (item: GuestMailAttempt) => {
  if (!item.completedAt) return item.status === "sending" ? "ещё не завершена" : "нет данных о завершении";
  const milliseconds = new Date(item.completedAt).getTime() - new Date(item.startedAt).getTime();
  if (!Number.isFinite(milliseconds) || milliseconds < 0) return "нет данных";
  const seconds = Math.round(milliseconds / 100) / 10;
  const formatSeconds = (value: number) => value.toLocaleString("ru-RU", { maximumFractionDigits: 1 });
  return seconds < 60 ? `${formatSeconds(seconds)} с` : `${Math.floor(seconds / 60)} мин ${formatSeconds(seconds % 60)} с`;
};

export function GuestMailHistory({ eventId, guestId }: { eventId: string; guestId: number }) {
  const [items, setItems] = useState<GuestMailAttempt[]>([]);
  const [error, setError] = useState("");
  useEffect(() => {
    let active = true;
    void apiClient.getGuestMailAttempts(eventId, guestId).then(data => { if (active) setItems(data); })
      .catch(() => { if (active) setError("Не удалось загрузить историю отправок."); });
    return () => { active = false; };
  }, [eventId, guestId]);
  const labels: Record<string, string> = { sending: "Отправляется", accepted: "Отправлено", error: "Ошибка отправки", unknown: "Результат неизвестен" };
  return <section>{error && <p role="alert">{error}</p>}
    {!error && items.length === 0 && <p>Записей об отправке писем для этого участия пока нет.</p>}
    {items.length > 0 && <div className="mail-history-table-wrap"><table className="mail-history-table" aria-label="История отправок писем">
      <thead><tr><th scope="col">Окончание отправки</th><th scope="col">Длительность</th><th scope="col">Что отправлено</th><th scope="col">Email получателя</th></tr></thead>
      <tbody>{items.map(item => <tr key={item.id}>
        <td>{item.completedAt ? <time dateTime={item.completedAt}>{new Date(item.completedAt).toLocaleString("ru-RU")}</time> : item.status === "sending" ? "Ещё не завершена" : "—"}</td>
        <td>{durationText(item)}</td>
        <td><span>{item.mailType === "tickets" ? "Письмо с приглашениями PDF" : "Письмо-приглашение"}</span><small className={item.status === "error" ? "error-text" : undefined}>{labels[item.status] || item.status}</small>{item.errorMessage && <small className="error-text">{item.errorMessage}</small>}{item.attachments.length > 0 && <small>PDF-вложений: {item.attachments.length}</small>}</td>
        <td>{item.recipientEmail}</td>
      </tr>)}</tbody>
    </table></div>}
  </section>;
}
