import { useEffect, useState } from "react";
import { apiClient } from "../services/apiClient";
import type { DirectoryGuest, GuestIdentity, GuestNameParts } from "../types";

export const emptyGuestIdentity: GuestIdentity = {
  surname: "", firstName: "", patronymic: "", email: "", phone: "",
};

export function guestNameParts({ surname, firstName, patronymic }: GuestNameParts): GuestNameParts {
  return { surname: surname.trim(), firstName: firstName.trim(), patronymic: patronymic.trim() };
}

export function guestFullName(parts: GuestNameParts) {
  return Object.values(guestNameParts(parts)).filter(Boolean).join(" ");
}

export function guestIdentity(person: { name: string; email?: string | null; phone?: string | null } & Partial<GuestNameParts>): GuestIdentity {
  const [surname = "", firstName = "", ...patronymic] = person.name.trim().split(/\s+/);
  return {
    surname: person.surname ?? surname,
    firstName: person.firstName ?? firstName,
    patronymic: person.patronymic ?? patronymic.join(" "),
    email: person.email ?? "",
    phone: person.phone ?? "",
  };
}

interface Props {
  eventId: string;
  value: GuestIdentity;
  onChange: (patch: Partial<GuestIdentity>) => void;
  onSelect?: (person: DirectoryGuest | null) => void;
  selected?: DirectoryGuest | null;
  disabled: boolean;
}

export function GuestIdentityFields({ eventId, value, onChange, onSelect, selected, disabled }: Props) {
  return <div className="guest-identity-fields">
    <div className="guest-identity-name">
      {selected && <div className="guest-identity-name-header">
        <strong title={selected.name}>{`Выбран: ${selected.name}`}</strong>
        {selected && onSelect && (
          <button type="button" className="guest-identity-cancel" disabled={disabled} onClick={() => onSelect(null)}>
            <span aria-hidden="true">×</span> Отменить выбор
          </button>
        )}
      </div>}
      <label className="field"><span>Фамилия</span><input autoComplete="family-name" maxLength={255} value={value.surname} disabled={disabled || !!selected} onChange={e => onChange({ surname: e.target.value })} /></label>
      <label className="field"><span>Имя</span><input autoComplete="given-name" maxLength={255} value={value.firstName} disabled={disabled || !!selected} onChange={e => onChange({ firstName: e.target.value })} /></label>
      <label className="field"><span>Отчество</span><input autoComplete="additional-name" maxLength={255} value={value.patronymic} disabled={disabled || !!selected} onChange={e => onChange({ patronymic: e.target.value })} /></label>
    </div>
    <label className="field"><span>Email</span><input type="email" maxLength={255} value={value.email} disabled={disabled} onChange={e => onChange({ email: e.target.value })} /></label>
    <label className="field"><span>Телефон</span><input type="tel" maxLength={20} value={value.phone} disabled={disabled} onChange={e => onChange({ phone: e.target.value })} /></label>
  </div>;
}

export function GuestSimilarGuests({ eventId, value, onSelect, selected, disabled }: Pick<Props, "eventId" | "value" | "onSelect" | "selected" | "disabled">) {
  const { surname, firstName, patronymic } = guestNameParts(value);
  const email = value.email.trim();
  const phone = value.phone.trim();
  const canSearch = Boolean(onSelect && !selected && [surname, firstName, patronymic, email, phone].some(term => term.length >= 2));
  const searchKey = JSON.stringify([eventId, surname, firstName, patronymic, email, phone]);
  const [result, setResult] = useState<{ key: string; items: DirectoryGuest[]; failed?: boolean }>();
  const currentResult = canSearch && result?.key === searchKey ? result : undefined;

  useEffect(() => {
    setResult(undefined);
    if (!canSearch) return;
    const controller = new AbortController();
    const timer = window.setTimeout(async () => {
      try {
        const items = await apiClient.searchGuestDirectory(eventId, { surname, firstName, patronymic, email, phone }, controller.signal);
        if (!controller.signal.aborted) setResult({ key: searchKey, items });
      } catch {
        if (!controller.signal.aborted) setResult({ key: searchKey, items: [], failed: true });
      }
    }, 300);
    return () => {
      window.clearTimeout(timer);
      controller.abort();
    };
  }, [canSearch, eventId, surname, firstName, patronymic, email, phone, searchKey]);

  if (!onSelect) return null;

  return <section className="guest-similar-section" aria-live="polite">
    <strong className="guest-similar-heading">Похожие гости</strong>
    <div className="guest-identity-matches guest-similar-guests">
      {canSearch && (!currentResult ? <small>Ищем…</small> : currentResult.failed ? <small role="alert">Не удалось найти похожих гостей.</small>
        : currentResult.items.length === 0 ? <small>Совпадений нет</small>
        : currentResult.items.map(person => <button key={person.id} type="button" className="secondary-button" disabled={disabled || person.alreadyAdded} onClick={() => onSelect?.(person)}>
          {[person.name, person.email, person.phone,
            person.deletedInCurrentEvent
              ? "удалён в этом мероприятии — восстановите его в списке гостей через фильтр удалённых"
              : person.alreadyAdded ? "уже в этом мероприятии" : "",
          ].filter(Boolean).join(" · ")}
        </button>))}
    </div>
  </section>;
}
