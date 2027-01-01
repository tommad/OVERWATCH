import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import worker from "../tools/discord-reports/worker.mjs";
const config = JSON.parse(readFileSync(new URL("../tools/discord-reports/wrangler.jsonc", import.meta.url)));
const ok = { limit: async () => ({ success: true }) };
const deny = { limit: async () => ({ success: false }) };
const env = { DISCORD_WEBHOOK_URL: "https://discord.com/api/webhooks/123/fixture-only" };
for (const binding of config.ratelimits) env[binding.name] = ok;
const report = "OVERWATCH bug report\nMod 1.12.1 | Nuclear Option 0.35\n\nPlayer report\n@everyone ✈ No reply\n\nDiscord username (provided by player)\nrescue.1_2\n\nNo readable OVERWATCH log entries. Description only.";
function send(body = report, override = {}, headers = {}, path = "/v1/reports") {
    const request = new Request("https://relay.example" + path, { method: "POST", body,
        headers: { "Content-Type": "text/plain; charset=utf-8", "CF-Connecting-IP": "192.0.2.1", ...headers } });
    return worker.fetch(request, { ...env, ...override });
}
let count = 0, mode = 200;
globalThis.fetch = async (destination, options) => {
    count++;
    assert.equal(destination, env.DISCORD_WEBHOOK_URL + "?wait=true");
    assert.equal(options.redirect, "manual");
    const payload = JSON.parse(options.body.get("payload_json"));
    assert.deepEqual(payload.allowed_mentions, { parse: [] });
    assert(!payload.content.includes("@everyone"));
    assert(!payload.content.includes("rescue.1_2"));
    assert.equal(await options.body.get("files[0]").text(), report);
    assert.equal(options.body.get("files[0]").name, "OVERWATCH-report.txt");
    if (mode === "timeout") throw new Error("fixture timeout");
    return Response.json(mode === "absent" ? {} : { id: "1", attachments: [{ filename: "OVERWATCH-report.txt" }] },
        { status: typeof mode === "number" ? mode : 200 });
};
assert.equal(config.preview_urls, false);
assert.equal(config.observability.enabled, false);
const probe = (overrides = {}, path = "/v1/reports") => worker.fetch(
    new Request("https://relay.example" + path, { method: "HEAD" }), { ...env, ...overrides });
const ready = await probe({ REPORT_LIMIT: deny, CHANNEL_LIMIT: deny });
assert.equal(ready.status, 204);
assert.equal(ready.headers.get("X-Overwatch-Relay"), "configured");
assert.equal(ready.headers.get("Cache-Control"), "no-store");
assert.equal(ready.headers.has("X-Overwatch-Report"), false);
assert.equal(await ready.text(), "");
assert.equal((await probe({}, "/v1/reports?q=1")).status, 404);
for (const change of [{ DISCORD_WEBHOOK_URL: undefined }, { DISCORD_WEBHOOK_URL: env.DISCORD_WEBHOOK_URL + "?other" },
    { DISCORD_WEBHOOK_URL: env.DISCORD_WEBHOOK_URL.replace("fixture-only", "..") },
    { CHANNEL_LIMIT: undefined }, { REPORT_LIMIT: {} }]) {
    const unavailable = await probe(change);
    assert.equal(unavailable.status, 503);
    assert.equal(unavailable.headers.has("X-Overwatch-Relay"), false);
    assert.equal((await send(report, change)).status, 503);
}
assert.equal((await send("foreign content")).status, 400);
assert.equal((await send(report + "x".repeat(65537))).status, 400);
assert.equal((await send(report, {}, { "Content-Length": "70000" })).status, 413);
assert.equal((await send(report, {}, { Origin: "https://example.org" })).status, 415);
assert.equal((await send(report, {}, {}, "/other")).status, 404);
assert.equal((await send(report, { DISCORD_WEBHOOK_URL: "https://example.org" })).status, 503);
assert.equal((await send(report, { REPORT_LIMIT: deny })).status, 429);
assert.equal((await send(report, { CHANNEL_LIMIT: deny })).status, 429);
assert.equal(count, 0);
const success = await send();
assert.equal(success.status, 204);
assert.equal(success.headers.get("X-Overwatch-Report"), "delivered");
for (mode of [429, 403, 307, "timeout", "absent"]) {
    const failure = await send();
    assert.equal(failure.status, mode === 429 ? 429 : 502);
    assert.equal(await failure.text(), "");
}
assert.equal(count, 6);
console.log("PASS offline relay checks for size, routing, limits, mention blocking, exact attachment, Discord confirmation and failures");
