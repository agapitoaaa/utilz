# PoE2 purchase calculator

Tells you whether an item is cheaper to buy with chaos or divine orbs. It runs as a Cloudflare Worker.

- `src/worker.js` serves the page and relays two public files: the official hourly [Currency Exchange feed](https://www.pathofexile.com/developer/docs/reference) and item names from RePoE.
- `src/index.html` does the parsing and the math in the browser. A price is the hour's traded volume of one currency divided by the other.

Deploy with `npx wrangler deploy`.
