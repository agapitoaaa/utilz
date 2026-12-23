import page from "./index.html";

const HOUR = 3600;
const MARKET = "https://web.poecdn.com/api/currency-exchange/poe2/";
const NAMES = "https://repoe-fork.github.io/poe2/base_items.min.json";

// The browser parses these multi-megabyte files, so the Worker only streams them.
async function relay(url, ttl) {
  try {
    const upstream = await fetch(url, {
      headers: { "User-Agent": "poe2-purchase-calculator/1.0" },
      cf: { cacheEverything: true, cacheTtlByStatus: { "200-299": ttl, "300-599": 0 } },
    });
    if (!upstream.ok) throw new Error(`status ${upstream.status}`);
    const res = new Response(upstream.body, upstream);
    res.headers.delete("Set-Cookie");
    res.headers.set("Content-Type", "application/json");
    res.headers.set("Cache-Control", `public, max-age=${ttl}`);
    return res;
  } catch (err) {
    console.error(JSON.stringify({ message: "upstream failed", url, error: String(err) }));
    return Response.json({ error: "Price source unavailable" }, { status: 502, headers: { "Cache-Control": "no-store" } });
  }
}

export default {
  async fetch(request) {
    const { pathname } = new URL(request.url);
    if (request.method !== "GET" && request.method !== "HEAD") return new Response("Method not allowed", { status: 405 });
    if (pathname === "/") {
      return new Response(page, {
        headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-cache", "X-Robots-Tag": "noindex", "X-Content-Type-Options": "nosniff" },
      });
    }
    if (pathname === "/robots.txt") return new Response("User-agent: *\nAllow: /\n");
    if (pathname === "/data/names") return relay(NAMES, 24 * HOUR);

    const hour = Number(pathname.match(/^\/data\/market\/(\d{10})$/)?.[1]);
    if (hour) {
      const age = Date.now() / 1000 - hour;
      if (hour % HOUR || age < HOUR || age > 6 * HOUR) return new Response("Hour not available", { status: 400 });
      return relay(MARKET + hour, 300);
    }
    return new Response("Not found", { status: 404 });
  },
};
