import { getAutosweepBalances } from "./autosweep.js";
import { getEasytripBalances } from "./easytrip.js";
import { PAGE } from "./page.js";

const CACHE_SECONDS = 300; // avoid signing in to the operators on every refresh

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);

    if (url.pathname === "/" && request.method === "GET") {
      return new Response(PAGE, {
        headers: {
          "Content-Type": "text/html; charset=utf-8",
          "Content-Security-Policy": "default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'",
          "X-Robots-Tag": "noindex",
          "Cache-Control": "no-store",
        },
      });
    }

    if (url.pathname === "/api/balances" && request.method === "POST") {
      if (!env.APP_PIN) return json({ error: "APP_PIN secret is not set" }, 500);
      const pin = request.headers.get("X-Pin") || "";
      if (!(await safeEqual(pin, env.APP_PIN))) {
        await new Promise((r) => setTimeout(r, 1000)); // slow down guessing
        return json({ error: "Wrong PIN" }, 401);
      }

      const force = url.searchParams.get("refresh") === "1";
      const cacheKey = new Request(`https://cache.internal/balances/${await hash(env.APP_PIN)}`);
      const cache = caches.default;
      if (!force) {
        const hit = await cache.match(cacheKey);
        if (hit) return new Response(hit.body, { headers: { "Content-Type": "application/json", "Cache-Control": "no-store" } });
      }

      const results = await Promise.all([
        run("Easytrip", () => getEasytripBalances(env)),
        run("Autosweep", () => getAutosweepBalances(env)),
      ]);
      const body = JSON.stringify({ checkedAt: new Date().toISOString(), operators: results });
      if (results.every((r) => !r.error)) {
        ctx.waitUntil(cache.put(cacheKey, new Response(body, { headers: { "Cache-Control": `max-age=${CACHE_SECONDS}` } })));
      }
      return new Response(body, { headers: { "Content-Type": "application/json", "Cache-Control": "no-store" } });
    }

    return new Response("Not found", { status: 404 });
  },
};

async function run(operator, fn) {
  try {
    return await fn();
  } catch (e) {
    return { operator, configured: true, accounts: [], error: String(e?.message || e) };
  }
}

function json(obj, status = 200) {
  return new Response(JSON.stringify(obj), { status, headers: { "Content-Type": "application/json", "Cache-Control": "no-store" } });
}

async function hash(s) {
  const buf = await crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  return [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, "0")).join("");
}

async function safeEqual(a, b) {
  const [x, y] = await Promise.all([hash(a), hash(b)]);
  let diff = 0;
  for (let i = 0; i < x.length; i++) diff |= x.charCodeAt(i) ^ y.charCodeAt(i);
  return diff === 0;
}
