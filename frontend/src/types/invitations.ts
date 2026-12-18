export interface InvitationTemplate {
  id: number; eventId: number; kind: "email" | "page"; name: string;
  backgroundImageId: number | null; text: string; textColor: string; fontSize: number; isDefault: boolean;
}
export type InvitationTemplateInput = Pick<InvitationTemplate, "kind" | "name" | "backgroundImageId" | "text" | "textColor" | "fontSize">;
export interface InvitationPreview {
  guests: Array<{ id: number; name: string; email: string | null; parentGuestId: number | null; delivery: "email" | "main_guest"; error: string | null }>;
  emailCount: number; companionCount: number;
}
export interface InvitationSendResult { total: number; queued: number; companionCount: number; jobIds?: number[]; skipped: { guestId: number; name: string; reason: string; message: string }[]; }
export interface InvitationTicket { guestId: number; name: string; }
export interface InvitationPageData {
  email?: string | null; phone?: string | null;
  surname?: string | null; firstName?: string | null; patronymic?: string | null;
  eventName: string; name: string; status: string; template: InvitationTemplate;
  consentDocumentId: number; ticketSent: boolean; tickets: InvitationTicket[];
  consentRequired?: boolean;
}
export interface InvitationResponse { jobId?: number; registered: boolean; ticketSent: boolean; deliveryError: string | null; tickets: InvitationTicket[]; }
export interface ConsentDocument { id: number; fileName: string; createdAt: string; }
export interface GuestMailAttempt {
  initiatedByUserId?: number | null; initiatedByName?: string | null;
  id: number; mailType: string; recipientEmail: string; startedAt: string; completedAt: string | null;
  status: string; errorCode: string | null; errorMessage: string | null; retryOfId: number | null;
  attachments: Array<{ ticketId: number; eventGuestId: number }>;
}
