import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "vite";
import { chromium } from "playwright-core";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const chrome = [process.env.CHROME_PATH, "C:/Program Files/Google/Chrome/Application/chrome.exe", "/usr/bin/google-chrome", "/usr/bin/chromium"].find((value) => value && fs.existsSync(value));
if (!chrome) throw new Error("Set CHROME_PATH to an installed Chrome or Chromium executable.");
const server = await createServer({ root, server: { host: "127.0.0.1", port: 6174, strictPort: true } });
await server.listen();
const origin = "http://127.0.0.1:6174";
const browser = await chromium.launch({ executablePath: chrome, headless: true });
const context = await browser.newContext({ viewport: { width: 1366, height: 1000 }, acceptDownloads: true });
const event = { id: 1, name: "Встреча RMG", roleName: "Administrator", eventDate: "2026-12-15", createdAt: "2026-11-29T12:00:00Z", isArchived: false, description: "", ownerId: 1, createdByName: "Test" };
const profile = { userId: 1, login: "test", name: "Test", surname: "User", groupId: 2, roleName: "Administrator", permissions: ["create_event", "create_guest", "approve_guest", "create_group", "create_user"] };
const template = { id: 1, eventId: 1, name: "Шаблон", kind: "page", backgroundImageId: null, text: "RMG приглашает Вас на мероприятие «{eventName}»", textColor: "#000000", fontSize: 20, isDefault: true };
const guest = (id, name, email, parentGuestId = null) => ({ id, eventId: 1, groupId: 2, groupName: "Группа", name, email, parentGuestId, parentGuestStatus: parentGuestId ? "approved" : null, publicId: "00000000-0000-0000-0000-000000000001", companionCount: parentGuestId ? 0 : 2, status: "approved", managerApproved: true, tags: [], decisions: [], categoryId: 1, categoryName: "Гость", categoryColor: "#292962", createdByUserId: 1, createdByName: "Test User", createdAt: "2026-11-29T12:00:00Z", isDeleted: false });
const guests = [guest(1, "Основной гость", "main@example.test"), guest(2, "Сопровождающий с email", "child@example.test", 1), guest(3, "Сопровождающий без email", null, 1)];
guests[0].tags = Array.from({ length: 4 }, (_, index) => ({ id: index + 1, name: "Длинная метка гостя " + (index + 1) }));
const templates = [];
const requests = [];
const publicCodes = new Map();
const code = "A".repeat(64); const declineCode = "B".repeat(64);
let document = null;
let acceptCount = 0; let declineCount = 0; let sends = 0; let directoryCreates = 0;
const pageErrors = [];
await context.addInitScript(({ event }) => { localStorage.setItem("sid", "isolated-ui-test"); localStorage.setItem("login", "test"); localStorage.setItem("events", JSON.stringify([event])); localStorage.setItem("currentEvent", JSON.stringify(event)); }, { event });
await context.route("**/api/**", async (route) => {
  const request = route.request(); const url = new URL(request.url()); const endpoint = url.pathname.slice(4); const method = request.method();
  requests.push({ endpoint, method });
  const json = (body, status = 200) => route.fulfill({ status, contentType: "application/json", body: JSON.stringify(body) });
  if (endpoint === "/events") return json([event]);
  if (endpoint === "/events/1/me") return json(profile);
  if (endpoint === "/events/1") return json(event);
  if (endpoint === "/events/1/groups") return json([{ id: 2, name: "Группа", quota: 100, usedQuota: 3, availableQuota: 97, children: [] }]);
  if (endpoint === "/events/1/categories") return json([{ id: 1, name: "Гость", color: "#292962" }]);
  if (["/events/1/tags", "/events/1/placements", "/events/1/users"].includes(endpoint)) return json([]);
  if (endpoint === "/events/1/guests") {
    if (method === "POST") {
      const body = request.postDataJSON(); assert.equal(body.guestId, 42); assert.equal(body.name, "Existing directory person");
      directoryCreates++; return json({ ...guest(4, body.name, body.email), guestId: 42 }, 201);
    }
    assert.equal(url.searchParams.get("includeCompanions"), "true");
    return json({ items: guests, totalCount: 3, page: 1, pageSize: 20, companions: [] });
  }
  if (endpoint === "/events/1/organization-structure/tree") return json({ departments: [], departmentsCount: 0, employeesCount: 0 });
  if (endpoint === "/events/1/guest-directory") {
    const params = url.searchParams;
    if (params.get("email") === "org") return json([]);
    if (params.get("phone") === "+7") return json([]);
    assert.equal(params.get("surname"), "Ex");
    assert.equal(params.get("firstName"), "d");
    assert(!params.has("query"));
    return json([
      { id: 42, name: "Existing directory person", surname: "Existing", firstName: "directory", patronymic: "person", email: "directory@example.test", phone: "+70000000001", alreadyAdded: false },
      { id: 43, name: "Existing deleted person", surname: "Existing", firstName: "deleted", patronymic: "person", email: null, phone: null, alreadyAdded: true, deletedInCurrentEvent: true },
    ]);
  }
  if (endpoint === "/events/1/guests/search") return json([]);
  if (endpoint === "/events/1/guests/1/mail-attempts") return json([{ id: 1, mailType: "tickets", recipientEmail: "main@example.test", startedAt: "2026-11-29T12:00:00Z", status: "error", errorMessage: "Ошибка SMTP", attachments: [{ ticketId: 1, eventGuestId: 1 }, { ticketId: 2, eventGuestId: 3 }] }]);
  if (endpoint === "/events/1/guests/bulk/summary") return json({ selectedCount: 3, actions: [{ action: "invite", label: "Пригласить", eligibleCount: 3 }] });
  if (endpoint === "/events/1/guests/invitations/preview") {
    const selection = request.postDataJSON();
    const recipients = selection.includeCompanions ? guests : guests.filter(guest => selection.guestIds.includes(guest.id));
    return json({ emailCount: recipients.filter(guest => guest.email).length, companionCount: recipients.filter(guest => !guest.email).length,
      guests: recipients.map(value => ({ ...value, delivery: value.email ? "email" : "main_guest", error: null })) });
  }
  if (endpoint === "/events/1/guests/invitations/send") {
    const selection = request.postDataJSON(); assert(selection.guestIds.includes(1)); assert.equal(selection.includeCompanions, sends === 0);
    sends++; guests.forEach((value) => { value.status = "invited"; }); return json({ sentCount: 2, companionCount: 1, errors: [] });
  }
  if (endpoint === "/events/1/invitation-templates") {
    if (method === "POST") { const value = { ...request.postDataJSON(), id: templates.length + 1, eventId: 1, isDefault: true }; templates.push(value); return json(value); }
    return json(templates);
  }
  if (endpoint === "/events/1/ticket-templates") return json([{ id: 1, name: "Приглашение A4", backgroundImageId: 1, qrX: 1600, qrY: 2400, qrSize: 400, qrRadius: 24, isDefault: true }]);
  if (endpoint === "/settings/consent-document/1/download") return route.fulfill({
    contentType: "application/pdf", body: Buffer.from("%PDF-1.4\n%%EOF"),
  });
  if (endpoint === "/settings/consent-document") {
    if (method === "POST") {
      assert.match(request.headers()["content-type"], /^multipart\/form-data; boundary=/);
      const body = request.postDataBuffer().toString();
      assert(body.includes('name="file"; filename="consent.pdf"'));
      assert(body.includes("%PDF-1.4"));
      document = { id: 1, fileName: "consent.pdf", createdAt: "2026-11-29T12:00:00Z" };
    }
    return json(document);
  }
  const match = endpoint.match(/^\/public\/invitations\/([ABC]{64})(.*)$/);
  if (match) {
    const [, personalCode, action] = match; const status = publicCodes.get(personalCode) || "invited";
    const tickets = [{ guestId: 1, name: "Новое ФИО" }, { guestId: 3, name: "Сопровождающий без email" }];
    if (action === "") return json({ eventName: event.name, name: "Старое ФИО", status, template, consentDocumentId: 1, consentRequired: !personalCode.startsWith("C"), ticketSent: true, tickets: status === "invitation_accepted" ? tickets : [] });
    if (action === "/accept") { const body = request.postDataJSON(); assert.equal(body.name, "Новое ФИО"); assert.equal(body.consent, !personalCode.startsWith("C")); assert.equal(body.consentDocumentId, 1); acceptCount++; publicCodes.set(personalCode, "invitation_accepted"); return json({ registered: true, ticketSent: true, deliveryError: null, tickets }); }
    if (action === "/decline") { declineCount++; publicCodes.set(personalCode, "invitation_declined"); return route.fulfill({ status: 204 }); }
    if (action.startsWith("/tickets/") || action === "/consent") return route.fulfill({ contentType: "application/pdf", body: Buffer.from("%PDF-1.4\n%%EOF") });
  }
  if (endpoint.startsWith("/images/")) return route.fulfill({ contentType: "image/png", body: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/l9sAAAAASUVORK5CYII=", "base64") });
  if (endpoint.endsWith("/ticket")) return route.fulfill({ contentType: "application/pdf", body: Buffer.from("%PDF-1.4\n%%EOF") });
  throw new Error(`Unmocked request ${method} ${endpoint}`);
});
const page = await context.newPage(); page.on("pageerror", (error) => pageErrors.push(error.message));
const artifacts = path.join(root, ".ui-artifacts"); fs.mkdirSync(artifacts, { recursive: true });
try {
  await page.goto(`${origin}/events/1/guests`);
  await page.getByRole("checkbox", { name: "Выбрать гостя Основной гость", exact: true }).check();
  const row = page.getByRole("row").filter({ hasText: "Основной гость" }); await row.hover();
  const tagCell = row.locator(".guest-tags-cell");
  assert(await tagCell.evaluate(element => element.scrollWidth > element.clientWidth));
  await tagCell.hover();
  const tagTooltip = page.getByRole("tooltip");
  await tagTooltip.waitFor();
  assert.equal(await tagTooltip.locator(".tag-badge").count(), 4);
  await row.locator("td").first().hover();
  await tagTooltip.waitFor({ state: "hidden" });
  await row.locator('button[title="Пригласить"]').click();
  const sendDialog = page.getByRole("dialog", { name: "Отправить письма-приглашения" }); await sendDialog.waitFor();
  const tablePanelTop = await page.locator(".guests-table-panel").evaluate(element => element.getBoundingClientRect().top);
  assert((await sendDialog.innerText()).includes("после того, как он подтвердит участие"));
  assert.equal(await sendDialog.locator("li").count(), 3);
  await page.screenshot({ path: path.join(artifacts, "send-dialog.png"), fullPage: true });
  await sendDialog.getByRole("button", { name: "Отправить", exact: true }).click();
  await sendDialog.waitFor({ state: "hidden" }); assert.equal(sends, 1);
  await page.locator(".guest-heading-notices").getByText(/Изменено:/).waitFor();
  assert.equal(await page.locator(".guests-table-panel").evaluate(element => element.getBoundingClientRect().top), tablePanelTop);
  assert(!requests.some((request) => /\/guests\/\d+\/companions$/.test(request.endpoint)));
  console.log("PASS guest family selection, invitation explanation and a single send request");
  await row.getByRole("button", { name: "Отправить приглашение повторно", exact: true }).click();
  await sendDialog.waitFor();
  assert.equal(sends, 1);
  assert.equal(await sendDialog.locator("li").count(), 1);
  await sendDialog.getByRole("button", { name: "Отправить", exact: true }).click();
  await sendDialog.waitFor({ state: "hidden" });
  assert.equal(sends, 2);
  await page.getByRole("button", { name: "Добавить гостя", exact: true }).click();
  const createDialog = page.getByRole("dialog", { name: "Добавление гостя", exact: true });
  const headingStyle = await createDialog.locator(".modal-header h2").evaluate(element => {
    const style = getComputedStyle(element);
    return { fontSize: style.fontSize, fontWeight: style.fontWeight };
  });
  assert.deepEqual(headingStyle, { fontSize: "18px", fontWeight: "900" });
  const similarGuests = createDialog.locator(".guest-identity-matches");
  assert.equal(await similarGuests.innerText(), "Похожие гости");
  assert(await similarGuests.isVisible());
  const similarLayout = await similarGuests.evaluate(element => {
    const form = element.closest("form");
    const panel = form.querySelector(".guest-tags-side-panel").getBoundingClientRect();
    const block = element.getBoundingClientRect();
    const fields = form.querySelector(".guest-form-main").getBoundingClientRect();
    return block.top >= panel.bottom && Math.abs(block.left - fields.left) < 2 && Math.abs(block.right - panel.right) < 2;
  });
  assert(similarLayout, "Similar guests spans both form panels below the settings");
  await page.screenshot({ path: path.join(artifacts, "guest-create-empty.png"), fullPage: true });
  await createDialog.getByLabel("Имя", { exact: true }).fill("d");
  await createDialog.getByLabel("Фамилия", { exact: true }).fill("Ex");
  const deletedMatch = createDialog.getByRole("button", { name: /Existing deleted person/ });
  await deletedMatch.waitFor();
  assert(await deletedMatch.isDisabled());
  assert((await deletedMatch.innerText()).includes("удалён в этом мероприятии"));
  assert((await deletedMatch.innerText()).includes("через фильтр удалённых"));
  await createDialog.getByRole("button", { name: /Existing directory person/ }).click();
  assert.equal(await createDialog.getByLabel("Имя", { exact: true }).inputValue(), "directory");
  assert(await createDialog.getByLabel("Имя", { exact: true }).isDisabled());
  await page.screenshot({ path: path.join(artifacts, "directory-selection.png"), fullPage: true });
  await createDialog.locator("select.guest-category-select").selectOption("1");
  await createDialog.getByRole("button", { name: "Сохранить", exact: true }).click(); await createDialog.waitFor({ state: "hidden" }); assert.equal(directoryCreates, 1);
  console.log("PASS choosing an existing person creates an independent participation with the shared identity ID");
  await page.getByRole("button", { name: "Добавить гостя", exact: true }).click();
  await createDialog.getByRole("tab", { name: "Из оргструктуры" }).click();
  await createDialog.getByLabel("Email", { exact: true }).fill("org");
  await createDialog.getByText("Совпадений нет", { exact: true }).waitFor();
  await createDialog.getByRole("tab", { name: "Сопровождающие" }).click();
  await createDialog.getByRole("button", { name: "Добавить", exact: true }).click();
  await page.getByRole("dialog", { name: "Добавить сопровождающих" }).getByRole("button", { name: "Добавить", exact: true }).click();
  await createDialog.getByLabel("Телефон", { exact: true }).fill("+7");
  await createDialog.getByText("Совпадений нет", { exact: true }).waitFor();
  await createDialog.getByRole("button", { name: "Закрыть", exact: true }).last().click();
  console.log("PASS directory lookup also runs from the organization and companion tabs");
  const editRow = page.getByRole("row").filter({ hasText: "Основной гость" });
  await editRow.getByRole("button", { name: "Редактировать", exact: true }).click();
  const editDialog = page.getByRole("dialog", { name: "Редактирование гостя", exact: true }); await editDialog.waitFor();
  assert(await editDialog.locator(".guest-similar-guests").isVisible());
  const editSpacing = await editDialog.locator(".guest-form-main").evaluate(element => ({
    rowGap: getComputedStyle(element).rowGap,
    inputPadding: getComputedStyle(element.querySelector("input")).padding,
  }));
  assert.deepEqual(editSpacing, { rowGap: "7px", inputPadding: "6px 9px" });
  await page.screenshot({ path: path.join(artifacts, "guest-edit-layout.png"), fullPage: true });
  assert(!requests.some(item => item.endpoint.endsWith("/mail-attempts")));
  await editDialog.getByRole("button", { name: "История отправок", exact: true }).click();
  const historyDialog = page.getByRole("dialog", { name: "История отправок: Основной гость", exact: true });
  await historyDialog.getByText("Ошибка SMTP", { exact: true }).waitFor();
  assert((await historyDialog.innerText()).includes("PDF-вложений: 2"));
  assert.equal(requests.filter(item => item.endpoint.endsWith("/mail-attempts")).length, 1);
  await page.keyboard.press("Escape"); await historyDialog.waitFor({ state: "hidden" });
  assert(await editDialog.isVisible()); assert(await page.evaluate(() => document.body.classList.contains("modal-open")));
  await editDialog.getByRole("button", { name: "Закрыть", exact: true }).last().click();
  console.log("PASS opening a guest keeps reusing cached data and mail history is requested only on explicit demand");
  await page.goto(`${origin}/events/1/ticket-templates`);
  await page.getByRole("button", { name: "Создать шаблон", exact: true }).click();
  let editor = page.getByRole("dialog");
  assert.equal(await editor.locator('input[type="color"]').inputValue(), "#000000");
  assert.equal(await editor.getByLabel("Размер, px").inputValue(), "20");
  await editor.getByLabel("Название *", { exact: true }).fill("Письмо для гостей");
  await editor.getByRole("button", { name: "Сохранить", exact: true }).click(); await editor.waitFor({ state: "hidden" });
  assert.equal(templates[0].kind, "email");
  await page.getByRole("tab", { name: "Страница-приглашение", exact: true }).click();
  await page.getByRole("button", { name: "Создать шаблон", exact: true }).click(); editor = page.getByRole("dialog");
  await editor.getByLabel("Название *", { exact: true }).fill("Страница регистрации");
  await editor.getByRole("button", { name: "Сохранить", exact: true }).click(); await editor.waitFor({ state: "hidden" });
  assert.equal(templates[1].kind, "page");
  await page.getByRole("tab", { name: "Приглашение", exact: true }).click();
  await page.getByText("Приглашение A4", { exact: true }).waitFor();
  console.log("PASS three template sections and creating email/page templates with default text settings");
  await page.goto(`${origin}/dashboard`);
  await page.getByRole("button", { name: "Общие настройки", exact: true }).click();
  await page.getByText("Согласие на обработку персональных данных", { exact: true }).waitFor();
  await page.getByLabel("Загрузить PDF до 10 МБ", { exact: true }).setInputFiles({ name: "consent.pdf", mimeType: "application/pdf", buffer: Buffer.from("%PDF-1.4\n%%EOF") });
  await page.getByText("consent.pdf", { exact: true }).waitFor();
  const consentDownload = page.waitForEvent("download");
  await page.getByRole("link", { name: "consent.pdf", exact: true }).click();
  assert.equal((await consentDownload).suggestedFilename(), "consent.pdf");
  console.log("PASS global consent document upload in application settings");
  await page.goto(`${origin}/approve/${code}`);
  await page.getByLabel("Фамилия *", { exact: true }).fill("  Новое  ");
  await page.getByLabel("Имя *", { exact: true }).fill("  ФИО  ");
  assert.equal(await page.getByRole("button", { name: "Подтвердить участие" }).isEnabled(), false);
  assert((await page.getByRole("link", { name: "обработку персональных данных" }).getAttribute("href")).endsWith("/consent"));
  await page.getByRole("checkbox").check();
  await page.setViewportSize({ width: 390, height: 844 });
  assert(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
  await page.screenshot({ path: path.join(artifacts, "registration-mobile.png"), fullPage: true });
  await page.getByRole("button", { name: "Подтвердить участие" }).click();
  const success = page.getByRole("dialog", { name: "Вы успешно зарегистрированы" }); await success.waitFor();
  assert.equal(acceptCount, 1); assert.equal(await success.getByRole("button", { name: /^Скачать приглашение/ }).count(), 2);
  assert((await success.innerText()).includes("высланы вам на почту"));
  const invitationDownload = page.waitForEvent("download");
  await success.getByRole("button", { name: "Скачать приглашение — Новое ФИО", exact: true }).click();
  assert.equal((await invitationDownload).suggestedFilename(), "Встреча_RMG_Новое_ФИО.pdf");
  await success.getByRole("button", { name: "ОК", exact: true }).click();
  await page.reload(); await page.getByRole("heading", { name: "Вы успешно зарегистрированы", exact: true }).waitFor(); assert.equal(acceptCount, 1);
  console.log("PASS mobile registration, mandatory consent, normalized name, success dialog, family downloads and safe reload");
  await page.goto(`${origin}/approve/${code}?action=decline`);
  await page.getByRole("heading", { name: "Вы отказались от участия в мероприятии" }).waitFor(); assert.equal(declineCount, 1);
  console.log("PASS a registered guest can subsequently decline through the email link");
  await page.goto(`${origin}/approve/${declineCode}?action=decline`);
  await page.getByRole("heading", { name: "Вы отказались от участия в мероприятии" }).waitFor(); assert.equal(declineCount, 2);
  await page.getByRole("button", { name: "ОК", exact: true }).click(); await page.getByText("Ответ сохранён. Вы можете закрыть эту страницу.").waitFor();
  console.log("PASS decline link, persisted refusal message and OK acknowledgement");
  await page.goto(`${origin}/approve/${"C".repeat(64)}`);
  await page.getByText("Ваше согласие на обработку персональных данных уже сохранено.", { exact: false }).waitFor();
  assert.equal(await page.getByRole("checkbox").count(), 0);
  await page.getByLabel("Фамилия *", { exact: true }).fill("Новое");
  await page.getByLabel("Имя *", { exact: true }).fill("ФИО");
  await page.getByRole("button", { name: "Подтвердить участие", exact: true }).click();
  await page.getByRole("dialog", { name: "Вы успешно зарегистрированы", exact: true }).waitFor(); assert.equal(acceptCount, 2);
  console.log("PASS current shared consent is reused without asking for another checkbox");
  await page.goto(`${origin}/approve/not-valid`); await page.getByRole("heading", { name: "Ссылка приглашения недействительна." }).waitFor();
  assert.deepEqual(pageErrors, []);
  console.log("PASS invalid link handling and no uncaught browser errors");
} finally { await context.close(); await browser.close(); await server.close(); }
