import type { GuestDecisionDto } from "../types";
import type { GuestMailAttempt } from "../types/invitations";

export const isInvitationDecision = (decision: GuestDecisionDto) => decision.action === "invited" || decision.toStatus === "invited" || decision.action.startsWith("invitation_send_");

export function invitationWorkflowDecisions(decisions: GuestDecisionDto[], attempt?: GuestMailAttempt): GuestDecisionDto[] {
  const ordered = [...decisions].sort((left, right) => Date.parse(left.createdAt) - Date.parse(right.createdAt) || left.id - right.id);
  let latest = ordered.filter(isInvitationDecision).slice(-1)[0];
  if (attempt && (!latest || Date.parse(attempt.startedAt) > Date.parse(latest.createdAt))) {
    latest = {
      id: -attempt.id,
      action: attempt.status === "accepted" ? "invited" : `invitation_send_${attempt.status}`,
      actorUserId: attempt.initiatedByUserId,
      actorName: attempt.initiatedByName?.trim() || [...ordered].reverse().find(decision => decision.actorUserId != null && decision.actorUserId === attempt.initiatedByUserId)?.actorName || "Сотрудник",
      createdAt: attempt.completedAt ?? attempt.startedAt,
    };
  }
  return [...ordered.filter(decision => !isInvitationDecision(decision)), ...(latest ? [latest] : [])]
    .sort((left, right) => Date.parse(left.createdAt) - Date.parse(right.createdAt) || left.id - right.id);
}
