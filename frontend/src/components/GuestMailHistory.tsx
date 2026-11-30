import { useEffect, useState } from "react";
import { apiClient } from "../services/apiClient";
import type { GuestMailAttempt } from "../types/invitations";

export function GuestMailHistory({ eventId, guestId }: { eventId: string; guestId: number }) {
  const [items, setItems] = useState<GuestMailAttempt[]>([]);
  const [error, setError] = useState("");
  useEffect(() => {
    let active = true;
    void apiClient.getGuestMailAttempts(eventId, guestId).then(data => { if (active) setItems(data); })
      .catch(() => { if (active) setError("Не удалось загрузить историю отправок."); });
    return () => { active = false; };
  }, [eventId, guestId]);
  const labels: Record<string, string> = { sending: "Отправляется", accepted: "Принято SMTP-сервером", error: "Ошибка", unknown: "Результат неизвестен" };
  return <section><h3>История отправок писем</h3><p>Принятие SMTP-сервером не подтверждает доставку во входящие.</p>{error && <p role="alert">{error}</p>}
    {!error && items.length === 0 && <p>Записей об отправке писем для этого участия пока нет.</p>}
    {items.map(item => <article key={item.id}><strong>{item.mailType === "tickets" ? "Письмо с приглашениями PDF" : "Письмо-приглашение"}</strong><p>{new Date(item.startedAt).toLocaleString("ru-RU")} · {item.recipientEmail} · {labels[item.status] || item.status}</p>{item.retryOfId && <small>Повтор попытки №{item.retryOfId}</small>}{item.errorMessage && <p>{item.errorMessage}</p>}{item.attachments.length > 0 && <p>PDF-вложений: {item.attachments.length}</p>}</article>)}
  </section>;
}
