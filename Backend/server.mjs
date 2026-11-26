import http from "node:http";

const port = Number(process.env.PORT || 3001);
const apiUrl = process.env.LLM_API_URL || "https://api.deepseek.com/chat/completions";
const apiKey = process.env.LLM_API_KEY || "";
const model = process.env.LLM_MODEL || "deepseek-flash";

// Must stay identical to DeepSeekSystemPrompt in Assets/StudySpace/Scripts/StudySpaceController.cs.
const systemPrompt = `You are StudySpace's constrained seat-decision module. Return one JSON object. For GUIDE or REROUTE, select all seat_ids from exactly one supplied candidate_options entry. These groups already meet hard_requirements, availability, same-desk seating and aisle reachability. hard_requirements is the reconciled latest request and overrides conflicting requirements in interaction_history. A deliberate move to the Discussion zone already removes the earlier quiet requirement. Do not ask whether to abandon that earlier requirement. Respect excludedZones and requestedSide. Seat IDs mentioned as the current location are context; use hard_requirements.requestedSeatIds for the destination. Compare their soft_preferences using the supplied quiet, power, accessibility, peak noise and distance facts. Explain the choice briefly in the user's language. Use GUIDE for a new request and REROUTE when a world_event triggers a new decision. The event can be target_seat_occupied, seat_released or relocation_requested. If the request is ambiguous, return ASK with a concise question. If no candidate fits, return WAIT. Both use an empty seat_ids array. Do not invent seats or routes. Return action, seat_ids, message, reason, hard_requirements_met, matched_preferences and unmet_preferences. Example JSON: {"action":"GUIDE","seat_ids":["S2"],"message":"S2 is available.","reason":"The seat has power and is quiet.","hard_requirements_met":true,"matched_preferences":["quiet"],"unmet_preferences":[]}`;

function send(res, status, value) {
  res.writeHead(status, { "Content-Type": "application/json", "Access-Control-Allow-Origin": "*" });
  res.end(JSON.stringify(value));
}

http.createServer(async (req, res) => {
  if (req.method === "GET" && req.url === "/health") return send(res, 200, {
    ok: true,
    configured: Boolean(apiKey),
    provider: "DeepSeek",
    model
  });
  if (req.method !== "POST" || req.url !== "/decision") return send(res, 404, { error: "not_found" });
  let raw = "";
  for await (const chunk of req) raw += chunk;
  let context;
  try { context = JSON.parse(raw); } catch { return send(res, 400, { error: "invalid_json" }); }
  if (!apiKey) return send(res, 503, { error: "Set LLM_API_KEY." });
  try {
    const upstream = await fetch(apiUrl, {
      method: "POST",
      headers: { "Content-Type": "application/json", Authorization: `Bearer ${apiKey}` },
      body: JSON.stringify({
        model,
        response_format: { type: "json_object" },
        thinking: { type: "disabled" },
        temperature: 0.2,
        max_tokens: 500,
        messages: [
          { role: "system", content: systemPrompt },
          { role: "user", content: JSON.stringify(context) }
        ]
      }),
      signal: AbortSignal.timeout(12000)
    });
    if (!upstream.ok) return send(res, 502, { error: "upstream_error", status: upstream.status });
    const data = await upstream.json();
    const content = data?.choices?.[0]?.message?.content;
    if (!content) return send(res, 502, { error: "empty_model_response" });
    return send(res, 200, typeof content === "string" ? JSON.parse(content) : content);
  } catch (error) { return send(res, 502, { error: "request_failed", message: error.message }); }
}).listen(port, "127.0.0.1", () => console.log(`StudySpace backend listening on http://127.0.0.1:${port}`));
