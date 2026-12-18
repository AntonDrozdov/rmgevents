import test from "node:test";
import assert from "node:assert/strict";
import { invitationWorkflowDecisions, isInvitationDecision } from "../src/utils/invitationWorkflow.ts";

const decision = (id, action, createdAt) => ({ id, action, createdAt, actorName: `Сотрудник ${id}` });
const history = [decision(1, "admin_approved", "2026-12-01T10:00:00Z"), decision(2, "invited", "2026-12-01T11:00:00Z"), decision(3, "invited", "2026-12-01T12:00:00Z")];
const attempt = { id: 8, mailType: "invitation", status: "error", initiatedByName: "Последний сотрудник", startedAt: "2026-12-01T13:00:00Z", completedAt: "2026-12-01T13:00:02Z" };

test("repeated successful invitations become one latest stage without dropping approvals", () => {
  assert.deepEqual(invitationWorkflowDecisions(history).map(item => item.id), [1, 3]);
  assert.equal(history.length, 3);
});

test("a later failed send replaces prior successful invitations", () => {
  const result = invitationWorkflowDecisions(history, attempt);
  assert.equal(result.filter(isInvitationDecision).length, 1);
  assert.equal(result[1].action, "invitation_send_error");
  assert.equal(result[1].actorName, "Последний сотрудник");
  assert.equal(result[1].createdAt, attempt.completedAt);
});

test("an older failure cannot replace a later successful invitation", () => {
  assert.deepEqual(invitationWorkflowDecisions([...history, decision(4, "invited", "2026-12-01T14:00:00Z")], attempt).map(item => item.id), [1, 4]);
});

test("pending and unknown sends remain distinct from success and failure", () => {
  for (const status of ["sending", "unknown", "accepted"]) {
    const result = invitationWorkflowDecisions(history, { ...attempt, status, completedAt: null });
    assert.equal(result.filter(isInvitationDecision).length, 1);
    assert.equal(result[1].action, status === "accepted" ? "invited" : `invitation_send_${status}`);
  }
});
