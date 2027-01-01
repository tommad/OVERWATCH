# Connect OVERWATCH bug reports to Discord

The webhook URL is a password for posting to the channel. Keep it in a server-side secret. Never paste it into the mod, a public issue, a config file, a screenshot or a chat.

The included Cloudflare Worker is a small public receiving service. The mod sends it the report the player reviewed. The service forwards that text as an attachment and confirms delivery only after Discord acknowledges the attachment. Player PCs never receive the webhook URL.

## One-time maintainer setup

1. Use a dedicated Discord support channel visible only to the people who should read reports. Use a webhook for that channel. Keep a copy of its URL private.
2. Have Node.js 22.19 or newer and a Cloudflare account available. Check your Cloudflare plan and usage limits before deploying. Only the maintainer needs these.
3. Open a terminal in the extracted folder containing `worker.mjs` and `wrangler.jsonc`. In the source repository it is `tools/discord-reports`. Use a new Worker name and unused rate limit namespace IDs in `wrangler.jsonc` if those values are already in use. Run these commands individually. Wrangler will ask you to sign in through a browser.

   ```sh
   npx wrangler@4.177.0 login --scopes account:read user:read workers_scripts:write
   npx wrangler@4.177.0 deploy --strict
   npx wrangler@4.177.0 secret put DISCORD_WEBHOOK_URL
   ```

4. Paste the webhook URL **only at Wrangler's secret prompt**. Use the regular Discord webhook URL, without query parameters. The service accepts the format `https://discord.com/api/webhooks/<id>/<token>`. Do not add the URL to the command line.
5. Copy the **public Worker address** from the deploy output. Add `/v1/reports` at the end. Create a plain text file named `report-endpoint.txt` next to `Overwatch.dll` in the test distribution. Put only the public address on one line. Replace YOUR-SUBDOMAIN with the real subdomain from the deployment.

   ```text
   https://overwatch-reports.YOUR-SUBDOMAIN.workers.dev/v1/reports
   ```

6. To check configuration without sending a report, run `curl -I` followed by the public address including `/v1/reports`. On Windows use `curl.exe -I`. Expect HTTP 204 with `X-Overwatch-Relay: configured`. HTTP 503 indicates a missing or malformed setting. This check does not contact Discord or validate channel permissions.
7. Start the updated mod and open **Settings → OVERWATCH → Support**. Check the displayed hostname. Review a harmless test report before sending it to your test channel. Verify that Discord receives a single `OVERWATCH-report.txt` attachment and the game confirms delivery. Ship the public text file with the build after that check.

If the endpoint file is missing or invalid, the Support page still prepares a report for copying. Keep the private webhook and all deployment files out of the game package.

## Operating notes

- This is a public submission route. Anyone who knows its address can attempt to submit a report. Treat all report text as untrusted. The Worker forwards only a bounded UTF-8 attachment with a fixed filename, suppresses mentions and uses fixed Discord message text.
- The included rate limits are three submissions per IP and 30 per channel per minute per Cloudflare location. They are abuse controls, not global quotas. Choose unused namespace IDs if your account already uses those in the configuration.
- The Worker keeps no report database and does not log report bodies. Cloudflare handles the connection, and Discord stores the resulting message and attachment. Apply your channel's access and retention rules. Do not share reports publicly without review.
- If the webhook leaks, replace it in Discord and repeat the secret command. To stop accepting submissions, disable the Worker or revoke the webhook. Never ask players to install a secret.
- The repository's offline relay tests use a simulated Discord response. Run `node tests/Test-DiscordRelay.mjs` from the source root. No channel is contacted by those tests.
