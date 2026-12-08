// Minimal cookie jar for server-side sessions (one jar per check, never stored).
export class CookieJar {
  constructor() {
    this.cookies = new Map();
  }

  store(response) {
    const list = typeof response.headers.getSetCookie === "function"
      ? response.headers.getSetCookie()
      : splitSetCookie(response.headers.get("set-cookie"));
    for (const line of list) {
      const [pair] = line.split(";");
      const eq = pair.indexOf("=");
      if (eq <= 0) continue;
      const name = pair.slice(0, eq).trim();
      const value = pair.slice(eq + 1).trim();
      if (value === "" || /expires=Thu, 01 Jan 1970/i.test(line)) this.cookies.delete(name);
      else this.cookies.set(name, value);
    }
  }

  header() {
    return [...this.cookies].map(([k, v]) => `${k}=${v}`).join("; ");
  }
}

function splitSetCookie(value) {
  if (!value) return [];
  // Split on commas that start a new cookie (not the comma inside an Expires date).
  return value.split(/,(?=\s*[^;=\s]+=)/);
}

// fetch that sends/stores cookies and follows redirects manually so every hop's cookies are kept.
export async function jarFetch(jar, url, init = {}, maxRedirects = 5) {
  let current = url;
  let options = { ...init };
  for (let i = 0; i <= maxRedirects; i++) {
    const headers = new Headers(options.headers || {});
    const cookie = jar.header();
    if (cookie) headers.set("Cookie", cookie);
    if (!headers.has("User-Agent")) {
      headers.set("User-Agent", "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Mobile Safari/537.36");
    }
    const res = await fetch(current, { ...options, headers, redirect: "manual" });
    jar.store(res);
    const location = res.headers.get("location");
    if (res.status >= 300 && res.status < 400 && location) {
      current = new URL(location, current).toString();
      // After a POST redirect, browsers switch to GET without a body.
      options = { method: "GET" };
      continue;
    }
    return { res, url: current };
  }
  throw new Error("Too many redirects");
}
