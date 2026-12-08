# RFID balance checker (Easytrip + Autosweep)

A small Cloudflare Worker that shows your Easytrip and Autosweep RFID balances on one phone-friendly page, behind a PIN.

Neither operator has a public API, so the Worker signs in to each operator's own customer portal with your account and reads the balance:

| Operator | Portal | What you need |
|---|---|---|
| Autosweep (SLEX, Skyway, TPLEX, STAR, NAIAX) | https://autosweeprfidapps.com/customerportal/ | Portal email + password. All accounts enrolled in the portal are listed. |
| Easytrip (NLEX, SCTEX, CAVITEX) | https://myeasytripcams.easytrip.ph/CAMS/ | MyEasytrip username + password. |

Register on each portal first if you haven't.

## Caveats
- This reads the operators' websites, which can change without notice and break the app. It's meant for personal use.
- Autosweep locks an account after 5 failed sign-ins. The Worker never retries a failed sign-in, but fix a wrong password quickly.
- Results are cached for 5 minutes. "Refresh now" bypasses the cache.
- The operators might block traffic from cloud servers. Smart placement is on to run close to the portals.

## Setup
```sh
cd rfid-balance
npm install
npx wrangler login
npx wrangler secret put APP_PIN
npx wrangler secret put AUTOSWEEP_EMAIL
npx wrangler secret put AUTOSWEEP_PASSWORD
npx wrangler secret put EASYTRIP_USERNAME
npx wrangler secret put EASYTRIP_PASSWORD
npx wrangler deploy
```
Open the `*.workers.dev` URL it prints, enter your PIN, and add it to your home screen.

Secrets live only in Cloudflare. Never put them in this repo. For local testing, copy `.dev.vars.example` to `.dev.vars` (git-ignored) and run `npm run dev`.

## Tests
`npm test` runs the parser and sign-in flow tests with mocked responses.
