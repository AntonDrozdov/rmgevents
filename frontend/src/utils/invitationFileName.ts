export function invitationFileName(eventName: string, guestName: string): string {
  const clean = (value: string, fallback: string) =>
    value.normalize("NFC").replace(/[^\p{L}\p{Nd}]+/gu, "_").replace(/^_+|_+$/g, "") || fallback;
  return `${clean(eventName, "Мероприятие")}_${clean(guestName, "Гость")}.pdf`;
}
