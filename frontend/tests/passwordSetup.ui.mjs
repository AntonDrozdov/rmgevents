import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createServer } from "vite";
import { chromium } from "playwright-core";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const chrome = [process.env.CHROME_PATH, "C:/Program Files/Google/Chrome/Application/chrome.exe", "/usr/bin/google-chrome", "/usr/bin/chromium"].find(value => value && fs.existsSync(value));
assert(chrome, "Set CHROME_PATH to an installed Chrome or Chromium executable.");
const server = await createServer({ root, server: { host: "127.0.0.1", port: 6175, strictPort: true } });
await server.listen();
const browser = await chromium.launch({ executablePath: chrome, headless: true });
const page = await browser.newPage();
let failValidation = true;
let failSubmission = true;
let submissions = 0;
const token = "A".repeat(64);
await page.route("**/api/auth/password-setup/validate", route => {
  assert.equal(route.request().postDataJSON().token, token);
  return route.fulfill({ status: failValidation ? 500 : 200, contentType: "application/json", body: failValidation ? "{}" : JSON.stringify({ valid: true, login: "new-employee" }) });
});
await page.route("**/api/auth/set-password", route => {
  const body = route.request().postDataJSON();
  assert.equal(body.token, token);
  assert.equal(body.newPassword, "FirstPassword123");
  submissions++;
  return route.fulfill({ status: failSubmission ? 500 : 204, body: failSubmission ? "Server failure" : "" });
});
try
{
  await page.goto(`http://127.0.0.1:6175/set-password?token=${token}`);
  await page.getByText("Не удалось проверить ссылку. Попробуйте ещё раз.", { exact: true }).waitFor();
  assert.equal(await page.getByText("Ссылка недействительна, истекла или уже использована.", { exact: true }).count(), 0);
  failValidation = false;
  await page.getByRole("button", { name: "Повторить проверку", exact: true }).click();
  await page.getByLabel("Новый пароль", { exact: true }).fill("FirstPassword123");
  await page.getByLabel("Повторите пароль", { exact: true }).fill("FirstPassword123");
  for (const label of ["Новый пароль", "Повторите пароль"]) {
    const input = page.getByLabel(label, { exact: true });
    assert.equal(await input.getAttribute("type"), "password");
    await page.getByRole("button", { name: `Показать пароль — ${label}` }).click();
    assert.equal(await input.getAttribute("type"), "text");
    assert.equal(await page.locator('input[type="password"]').count(), 1);
    await page.getByRole("button", { name: `Скрыть пароль — ${label}` }).click();
    assert.equal(await input.getAttribute("type"), "password");
    assert.equal(await input.inputValue(), "FirstPassword123");
  }
  assert.equal(submissions, 0);
  await page.getByRole("button", { name: "Установить пароль", exact: true }).click();
  await page.getByText("Не удалось установить пароль. Попробуйте ещё раз.", { exact: true }).waitFor();
  assert.equal(await page.getByLabel("Новый пароль", { exact: true }).inputValue(), "FirstPassword123");
  failSubmission = false;
  await page.getByRole("button", { name: "Установить пароль", exact: true }).click();
  await page.waitForURL("**/login");
  assert.equal(submissions, 2);
  console.log("PASS validation and submission failures allow retry with the same token and do not claim the link is invalid");
}
finally { await browser.close(); await server.close(); }
