// Deploy separately. The game receives only the public /v1/reports address.
const limit = 64 * 1024;
const reply = status => new Response(null, { status, headers: { "Cache-Control": "no-store" } });

function configured(env) {
    const hook = env.DISCORD_WEBHOOK_URL;
    return typeof hook === "string" &&
        /^https:\/\/discord\.com\/api\/webhooks\/\d+\/(?!\.{1,2}$)[A-Za-z0-9._-]+$/.test(hook) &&
        typeof env.REPORT_LIMIT?.limit === "function" && typeof env.CHANNEL_LIMIT?.limit === "function";
}

async function readReport(request) {
    if (!request.body) return null;
    const reader = request.body.getReader();
    const decoder = new TextDecoder("utf-8", { fatal: true });
    let bytes = 0, text = "";
    try {
        while (true) {
            const { value, done } = await reader.read();
            if (done) break;
            bytes += value.byteLength;
            if (bytes > limit) {
                await reader.cancel();
                return null;
            }
            text += decoder.decode(value, { stream: true });
        }
        text += decoder.decode();
    } catch {
        return null;
    }
    if (!/^OVERWATCH bug report\nMod \d+\.\d+\.\d+ \| Nuclear Option [^\n]{1,100}\n\nPlayer report\n\S/.test(text) ||
        /[\x00-\x09\x0b-\x1f\x7f]/.test(text)) return null;
    return text;
}

export default {
    async fetch(request, env) {
        const url = new URL(request.url);
        if (url.protocol !== "https:" || url.pathname !== "/v1/reports" || url.search) return reply(404);
        // Configuration check only. Never contact Discord or consume a submission for HEAD.
        if (request.method === "HEAD") {
            if (!configured(env)) return reply(503);
            return new Response(null, { status: 204, headers: {
                "X-Overwatch-Relay": "configured", "Cache-Control": "no-store"
            } });
        }
        if (request.method !== "POST") return reply(405);
        if (request.headers.has("Origin") || !/^text\/plain(;\s*charset=utf-8)?$/i.test(request.headers.get("content-type") || ""))
            return reply(415);
        if (Number(request.headers.get("Content-Length")) > limit) return reply(413);
        if (!configured(env)) return reply(503);
        try {
            const ip = request.headers.get("CF-Connecting-IP");
            if (!ip) return reply(503);
            if (!(await env.REPORT_LIMIT.limit({ key: ip })).success) return reply(429);
            const report = await readReport(request);
            if (!report) return reply(400);
            if (!(await env.CHANNEL_LIMIT.limit({ key: "reports" })).success) return reply(429);
            // No player-controlled names, Discord markup, embeds, filenames or URLs.
            const form = new FormData();
            form.append("payload_json", JSON.stringify({
                content: "New OVERWATCH bug report attached. Treat the attachment as player-supplied text.",
                allowed_mentions: { parse: [] }
            }));
            form.append("files[0]", new Blob([report], { type: "text/plain;charset=utf-8" }), "OVERWATCH-report.txt");
            // Workers supports manual mode on our compatibility date. Reject every 3xx below.
            const response = await fetch(env.DISCORD_WEBHOOK_URL + "?wait=true", {
                method: "POST", body: form, redirect: "manual", signal: AbortSignal.timeout(7500)
            });
            if (response.status === 429) return reply(429);
            if (response.status !== 200) return reply(502);
            const message = await response.json();
            if (!message.id || !message.attachments?.some(a => a.filename === "OVERWATCH-report.txt")) return reply(502);
            return new Response(null, { status: 204, headers: {
                "X-Overwatch-Report": "delivered", "Cache-Control": "no-store"
            } });
        } catch {
            // Never return or log Discord responses, the webhook, IPs, or report bodies.
            return reply(502);
        }
    }
};
