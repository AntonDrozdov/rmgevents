import { useEffect, useState } from "react";
import { apiClient } from "../services/apiClient";

export interface DirectoryGuest { id: number; name: string; email: string | null; phone: string | null; alreadyAdded: boolean; }
export function GuestDirectoryPicker({ eventId, selected, onSelect, disabled }: { eventId: string; selected: DirectoryGuest | null; onSelect: (guest: DirectoryGuest | null) => void; disabled: boolean }) {
  const [query, setQuery] = useState("");
  const [items, setItems] = useState<DirectoryGuest[]>([]);
  const [error, setError] = useState("");
  const [loading, setLoading] = useState(false);
  useEffect(() => {
    let active = true;
    setItems([]); setError(""); setLoading(false);
    if (query.trim().length < 2 || selected) return;
    const timer = setTimeout(() => {
      setLoading(true);
      void apiClient.searchGuestDirectory(eventId, query.trim()).then(data => { if (active) setItems(data); })
        .catch(() => { if (active) setError("Не удалось загрузить справочник."); }).finally(() => { if (active) setLoading(false); });
    }, 300);
    return () => { active = false; clearTimeout(timer); };
  }, [eventId, query, selected]);
  return <section className="guest-directory-picker">
    <strong>Существующий человек или новая карточка</strong>
    {selected ? <p>Выбран: {selected.name}. Будет создано новое участие с независимыми статусом и QR. <button type="button" className="secondary-button" disabled={disabled} onClick={() => { onSelect(null); setQuery(""); }}>Отменить выбор</button></p> : <>
      <label className="field"><span>Найти в доступном справочнике по ФИО, email или телефону</span><input maxLength={100} value={query} disabled={disabled} onChange={e => setQuery(e.target.value)} placeholder="Не менее двух символов" /></label>
      {loading && <small>Ищем…</small>}{error && <p role="alert">{error}</p>}
      {items.map(item => <button key={item.id} type="button" className="secondary-button" disabled={disabled || item.alreadyAdded} onClick={() => onSelect(item)}>{item.name}{item.email ? ` · ${item.email}` : ""}{item.alreadyAdded ? " — уже в мероприятии" : " — выбрать"}</button>)}
      <small>Для нового человека заполните поля ниже. Совпадения автоматически не объединяются.</small>
    </>}
  </section>;
}
