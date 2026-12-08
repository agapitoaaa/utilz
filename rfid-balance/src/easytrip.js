import { CookieJar, jarFetch } from "./cookies.js";
import { mask } from "./autosweep.js";

// MyEasytrip customer portal (ASP.NET MVC, form sign-in with an anti-forgery token).
const BASE = "https://myeasytripcams.easytrip.ph/CAMS/";
const DASHBOARD = "https://myeasytripcams.easytrip.ph/CAMS/Customer/Index";

export function extractToken(html) {
  const m = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/i)
    || html.match(/value="([^"]+)"[^>]*name="__RequestVerificationToken"/i);
  return m ? m[1] : null;
}

function decode(s) {
  return s.replace(/&nbsp;/g, " ").replace(/&amp;/g, "&").replace(/&#8369;|&#x20B1;/gi, "₱").replace(/<[^>]+>/g, " ").replace(/\s+/g, " ").trim();
}

// Pull "account number + balance" pairs out of the dashboard HTML.
// Heuristic: find 12-digit Easytrip account numbers and the nearest money amount after each.
export function parseEasytripDashboard(html) {
  const text = decode(html.replace(/<script[\s\S]*?<\/script>|<style[\s\S]*?<\/style>/gi, " "));
  const results = [];
  const acctRe = /\b(\d{12})\b/g;
  let m;
  const seen = new Set();
  while ((m = acctRe.exec(text))) {
    if (seen.has(m[1])) continue;
    seen.add(m[1]);
    const window = text.slice(m.index, m.index + 400);
    const plate = (window.match(/\b([A-Z]{2,3}\s?-?\d{3,4})\b/) || [])[1] || "";
    const bal = window.match(/balance[^0-9₱\-]{0,40}(?:₱|PHP|Php)?\s*(-?[\d,]+\.\d{2})/i)
      || window.match(/(?:₱|PHP|Php)\s*(-?[\d,]+\.\d{2})/);
    results.push({
      label: plate || "Easytrip",
      account: mask(m[1]),
      plate,
      balance: bal ? Number(bal[1].replace(/,/g, "")) : null,
      error: bal ? undefined : "Balance not found on page",
    });
  }
  if (results.length === 0) {
    const bal = text.match(/balance[^0-9₱\-]{0,40}(?:₱|PHP|Php)?\s*(-?[\d,]+\.\d{2})/i);
    if (bal) results.push({ label: "Easytrip", account: "", plate: "", balance: Number(bal[1].replace(/,/g, "")) });
  }
  return results;
}

export async function getEasytripBalances(env) {
  if (!env.EASYTRIP_USERNAME || !env.EASYTRIP_PASSWORD) {
    return { operator: "Easytrip", configured: false, accounts: [] };
  }
  const jar = new CookieJar();
  const { res: loginPage } = await jarFetch(jar, BASE);
  const token = extractToken(await loginPage.text());
  if (!token) throw new Error(`Easytrip: sign-in page changed (HTTP ${loginPage.status})`);

  const form = new URLSearchParams({
    __RequestVerificationToken: token,
    UserName: env.EASYTRIP_USERNAME,
    Password: env.EASYTRIP_PASSWORD,
  });
  const { res: after, url } = await jarFetch(jar, `${BASE}?ReturnUrl=%2FCAMS%2FCustomer%2FIndex`, {
    method: "POST",
    headers: { "Content-Type": "application/x-www-form-urlencoded", Origin: "https://myeasytripcams.easytrip.ph", Referer: BASE },
    body: form.toString(),
  });
  let html = await after.text();
  if (/name="Password"/i.test(html) && !/Customer/i.test(url)) {
    throw new Error("Easytrip sign-in failed. Check the username and password.");
  }
  if (!/Customer\/Index/i.test(url)) {
    const { res } = await jarFetch(jar, DASHBOARD);
    html = await res.text();
  }
  const accounts = parseEasytripDashboard(html);
  if (accounts.length === 0) throw new Error("Easytrip: signed in, but no balance found on the page");
  return { operator: "Easytrip", configured: true, accounts };
}
