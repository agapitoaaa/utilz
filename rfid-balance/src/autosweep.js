import { CookieJar, jarFetch } from "./cookies.js";

// Autosweep customer portal (https://autosweeprfidapps.com/customerportal/).
// The portal is a single-page app that talks to one JSON endpoint, picking the
// action with a "tag" form field: init_guest -> login -> getsubaccounts/checkbalance.
const API = "https://autosweeprfidapps.com/customerportal/api";

async function call(jar, tag, fields = {}) {
  const body = new FormData();
  body.append("tag", tag);
  for (const [k, v] of Object.entries(fields)) if (v != null) body.append(k, String(v));
  const { res } = await jarFetch(jar, API, {
    method: "POST",
    headers: {
      "X-Requested-With": "XMLHttpRequest",
      Origin: "https://autosweeprfidapps.com",
      Referer: "https://autosweeprfidapps.com/customerportal/",
    },
    body,
  });
  const text = await res.text();
  try {
    return JSON.parse(text);
  } catch {
    throw new Error(`Autosweep returned HTTP ${res.status} (not JSON)`);
  }
}

export function extractSubAccounts(resp) {
  const d = resp?.data;
  const list = Array.isArray(d) ? d
    : Array.isArray(d?.data) ? d.data
    : Array.isArray(d?.accounts) ? d.accounts
    : Array.isArray(d?.sub_accounts) ? d.sub_accounts
    : Array.isArray(d?.list) ? d.list
    : [];
  return list
    .filter((a) => a && a.account_number)
    .map((a) => ({ account_number: String(a.account_number), plate_number: a.plate_number || "", alias: a.alias || "" }));
}

export async function getAutosweepBalances(env) {
  if (!env.AUTOSWEEP_EMAIL || !env.AUTOSWEEP_PASSWORD) {
    return { operator: "Autosweep", configured: false, accounts: [] };
  }
  const jar = new CookieJar();
  const guest = await call(jar, "init_guest");
  if (guest?.success !== 1) throw new Error("Autosweep: could not start a session");

  const login = await call(jar, "login", { email: env.AUTOSWEEP_EMAIL, password: env.AUTOSWEEP_PASSWORD, remember_me: "false" });
  if (login?.success !== 1) {
    // Do not retry: 5 failed sign-ins lock the Autosweep account.
    throw new Error(`Autosweep sign-in failed${login?.msg ? `: ${login.msg}` : ""}. Not retrying, to avoid locking the account.`);
  }

  try {
    const main = login.data || {};
    const accounts = [];
    if (main.account_number) {
      accounts.push({ account_number: String(main.account_number), plate_number: main.plate_number || "", alias: main.alias || "Main" });
    }
    for (let page = 1; page <= 5; page++) {
      const subs = extractSubAccounts(await call(jar, "getsubaccounts", { page, limit: 10 }));
      for (const s of subs) if (!accounts.some((a) => a.account_number === s.account_number)) accounts.push(s);
      if (subs.length < 10) break;
    }

    const results = [];
    for (const acct of accounts) {
      const r = await call(jar, "checkbalance", { account_number: acct.account_number });
      const raw = r?.data?.available_balance;
      results.push({
        label: acct.alias || acct.plate_number || "Autosweep",
        account: mask(acct.account_number),
        plate: acct.plate_number,
        balance: raw == null || raw === "" ? null : Number(raw),
        error: r?.success === 0 ? r?.msg || "Balance not available" : undefined,
      });
    }
    return { operator: "Autosweep", configured: true, accounts: results };
  } finally {
    await call(jar, "logout").catch(() => {});
  }
}

export function mask(acct) {
  const s = String(acct || "");
  return s.length <= 4 ? s : `•••${s.slice(-4)}`;
}
