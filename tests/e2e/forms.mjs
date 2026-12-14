// Usage: node forms.mjs  (the TestSite must run on http://localhost:5180)
import { chromium } from "playwright";
import { writeFileSync, rmSync } from "node:fs";
import { startStub, received } from "./verify-stub.mjs";

const SITE = "http://localhost:5180/";
const LOCAL = new URL("../TestSite/appsettings.Local.json", import.meta.url);
const ERROR = "Your message couldn't be sent. Please try again.";
let failures = 0;
const results = [];

function settings(shield) {
  // SCRIPT_URL tests a local build of the widget (e.g. http://localhost:3000/api/shield-widget).
  if (process.env.SCRIPT_URL) shield = { ScriptUrl: process.env.SCRIPT_URL, ...shield };
  writeFileSync(LOCAL, JSON.stringify({ IntaShield: shield }, null, 2));
  return new Promise((r) => setTimeout(r, 1500)); // config reload
}
function check(name, ok, detail = "") {
  results.push(`${ok ? "PASS" : "FAIL"}  ${name}${detail ? "  — " + detail : ""}`);
  if (!ok) failures++;
}

// Click submit and wait until a new page has loaded (the widget solves first, then re-submits).
async function submitAndWait(page, selector) {
  await page.evaluate(() => (window.__before = true));
  await page.click(selector);
  await page.waitForFunction(() => !window.__before && document.readyState === "complete", null, { timeout: 30000 });
}

async function typeHuman(page, selector, text) {
  await page.click(selector);
  await page.keyboard.type(text, { delay: 60 });
}

async function sendContact(page, message = "Hello, I'd like to know your opening hours on Saturday.") {
  await page.goto(SITE);
  await page.mouse.move(100, 100); await page.mouse.move(300, 250, { steps: 12 });
  await typeHuman(page, "#contact-form [name=Name]", "Ada Lovelace");
  await typeHuman(page, "#contact-form [name=Email]", "ada@example.com");
  await typeHuman(page, "#contact-form [name=Message]", message);
  await page.waitForTimeout(2500);
  await submitAndWait(page, "#contact-form button");
  return {
    ok: await page.locator("#contact-ok").textContent().catch(() => null),
    error: (await page.locator("#contact-errors li").first().textContent().catch(() => null))?.trim(),
  };
}

async function sendUmbracoForm(page) {
  await page.goto(SITE);
  const form = page.locator("#forms form");
  await page.mouse.move(120, 600, { steps: 10 });
  const inputs = form.locator("input[type=text], input:not([type]), textarea");
  await inputs.nth(0).click(); await page.keyboard.type("Grace Hopper", { delay: 50 });
  await inputs.nth(1).click(); await page.keyboard.type("grace@example.com", { delay: 50 });
  await inputs.nth(2).click(); await page.keyboard.type("Could you send me a quote for 20 chairs?", { delay: 40 });
  await page.waitForTimeout(2500);
  await submitAndWait(page, "#forms form [type=submit] >> nth=-1");
  return (await page.locator("#forms").textContent()).replace(/\s+/g, " ").trim();
}

// POST the form as a bot would: all hidden fields (ufprt, anti-forgery) but no Shield token.
async function postWithoutToken(page, formSelector) {
  await page.goto(SITE);
  return page.evaluate(async (sel) => {
    const form = document.querySelector(sel);
    const data = new FormData(form);
    data.delete("inta-shield-response");
    // Fill the visible fields like a bot would; hidden fields stay as rendered.
    for (const el of form.querySelectorAll("input:not([type=hidden]), textarea")) {
      // Skip Shield's honeypot, and Umbraco Forms' own (named after the form id): that one would
      // stop the post before Shield is asked, and we want to see Shield reject it.
      if (!el.name || el.name.startsWith("inta") || /^[0-9a-f]{32}$/.test(el.name)) continue;
      data.set(el.name, el.type === "email" || /mail/i.test(el.name) ? "bot@example.com" : el.type === "password" ? "BotPassword1234!" : "bot text");
    }
    const res = await fetch(form.action, { method: "POST", body: data });
    return { status: res.status, html: await res.text() };
  }, formSelector);
}

const stub = await startStub();
// CHROME=/path/to/chrome reuses a browser that is already installed.
const browser = await chromium.launch(process.env.CHROME ? { executablePath: process.env.CHROME } : {});
try {
  // 1. Public test keys (real Intastellar service): a real visitor passes everywhere.
  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_test_always_pass", ProtectMemberLogin: true, ProtectMemberRegistration: true });
  let page = await browser.newPage();
  let r = await sendContact(page);
  check("custom form: real browser passes", r.ok?.includes("verdict pass") && !r.ok.includes("[Unsure]"), r.ok ?? r.error);
  let text = await sendUmbracoForm(page);
  check("Umbraco Forms: real browser passes", text.includes("Thanks, sent."), text.slice(0, 120));

  const email = `member${Date.now()}@example.com`;
  await page.goto(SITE);
  await typeHuman(page, '#register-form [name="registerModel.Name"]', "Test Member");
  await typeHuman(page, '#register-form [name="registerModel.Email"]', email);
  await typeHuman(page, '#register-form [name="registerModel.Password"]', "TestPassword1234!");
  await typeHuman(page, '#register-form [name="registerModel.ConfirmPassword"]', "TestPassword1234!");
  await page.waitForTimeout(2500);
  await submitAndWait(page, "#register-form button");
  text = await page.textContent("body");
  check("member registration: real browser registers", text.includes(`Member: ${email}`), `${page.url()} ${text.replace(/\s+/g, " ").slice(0, 300)}`);

  const ctx2 = await browser.newContext();
  const page2 = await ctx2.newPage();
  await page2.goto(SITE);
  await typeHuman(page2, '#login-form [name="loginModel.Username"]', email);
  await typeHuman(page2, '#login-form [name="loginModel.Password"]', "TestPassword1234!");
  await page2.waitForTimeout(2500);
  await submitAndWait(page2, "#login-form button");
  check("member login: real browser logs in", (await page2.textContent("body")).includes(`Member: ${email}`), `${page2.url()} ${(await page2.textContent("body")).replace(/\s+/g, " ").slice(0, 300)}`);
  await ctx2.close();

  // 2. Bots posting without a token are stopped, with the friendly message.
  for (const [name, sel] of [["custom form", "#contact-form"], ["member login", "#login-form"], ["member registration", "#register-form"], ["Umbraco Forms", "#forms form"]]) {
    const res = await postWithoutToken(page, sel);
    check(`${name}: POST without token rejected`, res.html.includes(ERROR.replace("'", "&#x27;")) || res.html.includes(ERROR), `HTTP ${res.status}`);
  }
  const api = await page.evaluate(async () => {
    const res = await fetch("/api/contact", { method: "POST", body: new URLSearchParams({ Name: "x", Message: "y" }) });
    return { status: res.status, body: await res.text() };
  });
  check("[ApiController]: POST without token → 400", api.status === 400 && api.body.includes("missing-input-response"), `${api.status} ${api.body.slice(0, 100)}`);

  // 3. A secret that fails every check: real browser is blocked too.
  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_test_always_fail" });
  r = await sendContact(page);
  check("custom form: failing secret blocks", r.error === ERROR, r.error ?? r.ok);

  // 4. Unsure (stub answers verdict review): delivered marked, or blocked.
  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_stub", VerifyUrl: "http://localhost:5181/review" });
  received.length = 0;
  r = await sendContact(page, "We make a travel catalogue and want to add your business for free. No commission. Reply yes.");
  check("unsure: custom form delivered with [Unsure]", r.ok?.includes("[Unsure]"), r.ok ?? r.error);
  const sent = received.at(-1);
  check("siteverify gets Bearer secret, token and form fields", sent?.auth === "Bearer shs_stub" && sent.body.response?.length > 10 && sent.body.fields?.Message?.includes("travel catalogue"), JSON.stringify(sent?.body.fields));
  check("no anti-forgery token / ufprt / shield fields sent", sent && !Object.keys(sent.body.fields).some((k) => /token|ufprt|inta/i.test(k)), Object.keys(sent?.body.fields ?? {}).join(","));
  text = await sendUmbracoForm(page);
  check("unsure: Umbraco Forms delivered", text.includes("Thanks, sent."), text.slice(0, 80));
  const formsFields = received.at(-1)?.body.fields ?? {};
  check("Umbraco Forms sends fields by alias", formsFields.message?.includes("20 chairs") && formsFields.email === "grace@example.com", JSON.stringify(formsFields));

  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_stub", VerifyUrl: "http://localhost:5181/review", UnsureHandling: "Block" });
  r = await sendContact(page);
  check("unsure + UnsureHandling=Block: rejected", r.error === ERROR, r.error ?? r.ok);

  // 5. Content check off: no fields sent.
  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_stub", VerifyUrl: "http://localhost:5181/pass", CheckContent: false });
  r = await sendContact(page);
  check("CheckContent=false: empty fields", r.ok && Object.keys(received.at(-1).body.fields).length === 0, JSON.stringify(received.at(-1)?.body.fields));

  // 6. Intastellar unreachable / broken: fail-open, and fail-closed when turned off.
  for (const url of ["http://localhost:5199/none", "http://localhost:5181/500", "http://localhost:5181/html"]) {
    await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_stub", VerifyUrl: url });
    r = await sendContact(page);
    check(`fail-open (${url.split("/").pop()}): passes`, !!r.ok, r.ok ?? r.error);
  }
  await settings({ SiteKey: "shk_test_always_pass", SecretKey: "shs_stub", VerifyUrl: "http://localhost:5199/none", FailOpen: false });
  r = await sendContact(page);
  check("FailOpen=false + unreachable: rejected", r.error === ERROR, r.error ?? r.ok);

  // 7. No keys: nothing checked, nothing blocked.
  await settings({ SiteKey: "", SecretKey: "" });
  await page.goto(SITE);
  check("no keys: widget not rendered", !(await page.locator(".inta-shield").count()));
  const noKeys = await postWithoutToken(page, "#contact-form");
  check("no keys: submissions pass", noKeys.html.includes("verdict pass"), `HTTP ${noKeys.status}`);
} finally {
  await browser.close();
  stub.close();
  rmSync(LOCAL, { force: true });
}
console.log(results.join("\n"));
console.log(failures ? `\n${failures} failed` : "\nAll passed");
process.exit(failures ? 1 : 0);
