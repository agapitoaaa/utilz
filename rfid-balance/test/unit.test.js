import { test } from "node:test";
import assert from "node:assert/strict";
import { extractToken, parseEasytripDashboard } from "../src/easytrip.js";
import { extractSubAccounts, getAutosweepBalances } from "../src/autosweep.js";
import { PAGE } from "../src/page.js";

test("easytrip token", () => {
  assert.equal(extractToken('<input name="__RequestVerificationToken" type="hidden" value="abc123" />'), "abc123");
});

test("easytrip dashboard parse", () => {
  const html = `<table><tr><td>123456789012</td><td>ABC 1234</td><td>Balance</td><td>&#8369; 1,234.50</td></tr></table>`;
  const r = parseEasytripDashboard(html);
  assert.equal(r.length, 1);
  assert.equal(r[0].balance, 1234.5);
  assert.equal(r[0].account, "•••9012");
});

test("autosweep subaccounts shapes", () => {
  assert.equal(extractSubAccounts({ data: [{ account_number: 1 }] }).length, 1);
  assert.equal(extractSubAccounts({ data: { data: [{ account_number: 2 }] } }).length, 1);
  assert.equal(extractSubAccounts({}).length, 0);
});

test("autosweep flow with mocked API", async () => {
  const calls = [];
  globalThis.fetch = async (url, init) => {
    const tag = init.body.get("tag");
    calls.push(tag);
    const body = {
      init_guest: { success: 1 },
      login: { success: 1, data: { account_number: "500000001111", plate_number: "NAB1234", alias: "Car" } },
      getsubaccounts: { success: 1, data: [{ account_number: "500000002222", plate_number: "XYZ987" }] },
      checkbalance: { success: 1, data: { available_balance: String(init.body.get("account_number")).endsWith("1111") ? "450.00" : "80" } },
      logout: { success: 1 },
    }[tag];
    return new Response(JSON.stringify(body), { headers: { "set-cookie": "PHPSESSID=x; path=/" } });
  };
  const r = await getAutosweepBalances({ AUTOSWEEP_EMAIL: "a@b.c", AUTOSWEEP_PASSWORD: "p" });
  assert.deepEqual(r.accounts.map((a) => a.balance), [450, 80]);
  assert.deepEqual(calls, ["init_guest", "login", "getsubaccounts", "checkbalance", "checkbalance", "logout"]);
});

test("autosweep does not retry failed login", async () => {
  let logins = 0;
  globalThis.fetch = async (url, init) => {
    const tag = init.body.get("tag");
    if (tag === "login") logins++;
    return new Response(JSON.stringify(tag === "login" ? { success: 0, msg: "Invalid" } : { success: 1 }));
  };
  await assert.rejects(getAutosweepBalances({ AUTOSWEEP_EMAIL: "a", AUTOSWEEP_PASSWORD: "b" }), /Not retrying/);
  assert.equal(logins, 1);
});

test("page script parses", () => {
  const js = PAGE.match(/<script>([\s\S]*)<\/script>/)[1];
  new Function(js);
});
