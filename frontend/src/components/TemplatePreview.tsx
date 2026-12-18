import React, { useEffect, useMemo, useRef, useState } from "react";
import QRCode from "qrcode";
import { InvitationPage } from "../pages/InvitationPage";
import { InvitationHeading } from "./InvitationHeading";
import { apiClient } from "../services/apiClient";
import type { InvitationTemplateInput } from "../types/invitations";
import type { TicketTemplateInput } from "../types";

export const PreviewScale: React.FC<{ children: React.ReactNode; width?: number; height?: number; thumbnail?: boolean }> = ({ children, width = 900, height = 760, thumbnail = false }) => {
  const host = useRef<HTMLDivElement>(null);
  const content = useRef<HTMLDivElement>(null);
  const [size, setSize] = useState({ scale: 1, height, left: 0, top: 0 });
  useEffect(() => {
    const observer = new ResizeObserver(() => {
      if (!host.current || !content.current) return;
      const contentHeight = Math.max(height, content.current.scrollHeight);
      const scale = Math.min(1, host.current.clientWidth / width, thumbnail ? 1 : host.current.clientHeight / contentHeight);
      setSize({ scale, height: contentHeight, left: (host.current.clientWidth - width * scale) / 2, top: thumbnail ? 0 : (host.current.clientHeight - contentHeight * scale) / 2 });
    });
    if (host.current) observer.observe(host.current);
    if (content.current) observer.observe(content.current);
    return () => observer.disconnect();
  }, [width, height, thumbnail]);
  return <div ref={host} className={`template-preview-scale${thumbnail ? " is-thumbnail" : ""}`} style={thumbnail ? { height: size.height * size.scale } : undefined} aria-hidden={thumbnail || undefined} inert={thumbnail || undefined}>
    <div ref={content} className="template-preview-canvas" style={{ width, minHeight: height, left: size.left, top: size.top, transform: `scale(${size.scale})` }}>{children}</div>
  </div>;
};

export const InvitationTemplatePreview: React.FC<{ template: InvitationTemplateInput; eventName: string; background?: string | null; thumbnail?: boolean; registrationTemplate?: InvitationTemplateInput }> = ({ template, eventName, background, thumbnail, registrationTemplate }) => {
  const image = background || (template.backgroundImageId ? apiClient.getImageUrl(template.backgroundImageId) : undefined);
  const activeTemplate = template.kind === "email" && registrationTemplate ? registrationTemplate : template;
  const page = useMemo(() => ({ eventName, name: "", email: "guest@example.com", phone: "+7 900 123-45-67", status: "invited", template: { ...activeTemplate, id: 0, eventId: 0, isDefault: false }, consentDocumentId: 0, ticketSent: false, tickets: [] }), [activeTemplate, eventName]);
  return <PreviewScale thumbnail={thumbnail}>{template.kind === "page" ? <InvitationPage previewData={page} previewBackground={image} /> : <div className="template-email-preview">
    <div className="template-email-background" style={{ backgroundImage: image ? `url(${image})` : undefined }}>
      <div className="invitation-public-card template-email-content" style={{ color: template.textColor, fontSize: template.fontSize }}>
        <InvitationHeading {...template} eventName={eventName} />
        <p className="template-email-actions"><button type="button" className="email-accept" disabled>Принять</button> <button type="button" className="email-decline" disabled>Отклонить</button></p>
      </div>
    </div>
  </div>}</PreviewScale>;
};

export const TicketTemplatePreview: React.FC<{ template: TicketTemplateInput; background?: string; thumbnail?: boolean }> = ({ template, background, thumbnail }) => {
  const [qr, setQr] = useState("");
  useEffect(() => {
    let active = true;
    void QRCode.toDataURL(`${window.location.origin}/guest/preview`, { margin: 0, errorCorrectionLevel: "M", width: 800 }).then(value => { if (active) setQr(value); });
    return () => { active = false; };
  }, []);
  const padding = Math.max(12, Math.round(template.qrSize * .06));
  return <PreviewScale width={794} height={1123.142} thumbnail={thumbnail}><svg viewBox="0 0 2480 3508" width="794" height="1123.142" className="template-ticket-sheet" aria-label="Приглашение A4">
    {(background || template.backgroundImageId) ? <image href={background || apiClient.getImageUrl(template.backgroundImageId)} width="2480" height="3508" preserveAspectRatio="none" /> : null}
    <rect x={template.qrX} y={template.qrY} width={template.qrSize} height={template.qrSize} rx={template.qrRadius} fill="white" />
    {qr && <image href={qr} x={template.qrX + padding} y={template.qrY + padding} width={template.qrSize - padding * 2} height={template.qrSize - padding * 2} />}
  </svg></PreviewScale>;
};
