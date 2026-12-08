export const PAGE = `<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="robots" content="noindex">
<title>RFID balances</title>
<style>
  :root { color-scheme: light dark; --bg:#f6f7f9; --card:#fff; --text:#16181d; --muted:#6b7280; --line:#e5e7eb; --accent:#0f766e; --warn:#b45309; --bad:#b91c1c; }
  @media (prefers-color-scheme: dark) { :root { --bg:#0f1115; --card:#181b21; --text:#eef0f3; --muted:#9aa1ad; --line:#2a2e36; --accent:#2dd4bf; --warn:#f59e0b; --bad:#f87171; } }
  * { box-sizing: border-box; }
  body { margin:0; font:16px/1.4 system-ui, -apple-system, Segoe UI, Roboto, sans-serif; background:var(--bg); color:var(--text); }
  main { max-width:520px; margin:0 auto; padding:24px 16px 48px; }
  h1 { font-size:20px; margin:0 0 4px; }
  .sub { color:var(--muted); font-size:14px; margin-bottom:20px; }
  .card { background:var(--card); border:1px solid var(--line); border-radius:14px; padding:16px; margin-bottom:14px; }
  .op { display:flex; justify-content:space-between; align-items:baseline; margin-bottom:8px; }
  .op h2 { font-size:16px; margin:0; }
  .row { display:flex; justify-content:space-between; align-items:center; padding:10px 0; border-top:1px solid var(--line); }
  .row:first-of-type { border-top:0; }
  .label { font-weight:600; }
  .meta { color:var(--muted); font-size:13px; }
  .amt { font-size:22px; font-weight:700; font-variant-numeric:tabular-nums; }
  .low { color:var(--warn); }
  .err { color:var(--bad); font-size:14px; }
  .muted { color:var(--muted); font-size:14px; }
  button, input { font:inherit; border-radius:10px; }
  input { width:100%; padding:12px; border:1px solid var(--line); background:var(--card); color:var(--text); margin-bottom:10px; }
  button { padding:12px 16px; border:0; background:var(--accent); color:#fff; font-weight:600; width:100%; cursor:pointer; }
  button[disabled] { opacity:.6; }
  .link { background:none; color:var(--muted); width:auto; padding:8px 0; font-weight:400; text-decoration:underline; }
</style>
</head>
<body>
<main>
  <h1>RFID balances</h1>
  <div class="sub" id="status">Easytrip and Autosweep</div>
  <form id="pinForm" class="card" hidden>
    <label for="pin" class="meta">PIN</label>
    <input id="pin" type="password" inputmode="numeric" autocomplete="current-password" required>
    <button type="submit">Show balances</button>
  </form>
  <div id="results"></div>
  <div id="actions" hidden>
    <button id="refresh">Refresh now</button>
    <button id="forget" class="link">Forget PIN on this device</button>
  </div>
</main>
<script>
const LOW = 200;
const $ = (id) => document.getElementById(id);
const peso = (n) => "₱" + Number(n).toLocaleString("en-PH", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const esc = (s) => String(s ?? "").replace(/[&<>"']/g, (c) => ({ "&":"&amp;","<":"&lt;",">":"&gt;","\\"":"&quot;","'":"&#39;" }[c]));

async function load(force) {
  const pin = localStorage.getItem("rfidPin");
  if (!pin) { $("pinForm").hidden = false; $("actions").hidden = true; return; }
  $("pinForm").hidden = true;
  $("status").textContent = "Checking balances…";
  $("refresh").disabled = true;
  try {
    const r = await fetch("/api/balances" + (force ? "?refresh=1" : ""), { method: "POST", headers: { "X-Pin": pin } });
    if (r.status === 401) { localStorage.removeItem("rfidPin"); $("status").textContent = "Wrong PIN."; $("pinForm").hidden = false; return; }
    const data = await r.json();
    if (!r.ok) throw new Error(data.error || "HTTP " + r.status);
    render(data);
    $("actions").hidden = false;
  } catch (e) {
    $("status").textContent = "Could not check balances: " + e.message;
    $("actions").hidden = false;
  } finally {
    $("refresh").disabled = false;
  }
}

function render(data) {
  $("status").textContent = "Checked " + new Date(data.checkedAt).toLocaleString("en-PH", { dateStyle: "medium", timeStyle: "short" });
  $("results").innerHTML = data.operators.map((op) => {
    let body;
    if (!op.configured) body = '<div class="muted">Not set up yet. Add the sign-in secrets to the Worker.</div>';
    else if (op.error) body = '<div class="err">' + esc(op.error) + '</div>';
    else body = op.accounts.map((a) =>
      '<div class="row"><div><div class="label">' + esc(a.label) + '</div><div class="meta">' + esc([a.plate, a.account].filter(Boolean).join(" · ")) + '</div></div>' +
      (a.balance == null ? '<div class="err">' + esc(a.error || "No balance") + '</div>'
        : '<div class="amt' + (a.balance < LOW ? ' low' : '') + '">' + peso(a.balance) + '</div>') + '</div>').join("");
    return '<section class="card"><div class="op"><h2>' + esc(op.operator) + '</h2></div>' + body + '</section>';
  }).join("");
}

$("pinForm").addEventListener("submit", (e) => { e.preventDefault(); localStorage.setItem("rfidPin", $("pin").value); $("pin").value = ""; load(false); });
$("refresh").addEventListener("click", () => load(true));
$("forget").addEventListener("click", () => { localStorage.removeItem("rfidPin"); $("results").innerHTML = ""; $("status").textContent = "PIN forgotten."; load(false); });
load(false);
</script>
</body>
</html>`;
