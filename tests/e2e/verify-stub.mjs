// Stand-in for siteverify: the path picks the answer. /review, /block, /pass, /500, /html.
import http from "node:http";
const answers = {
  "/pass": { success: true, verdict: "pass", score: 0.95, reasons: [], "error-codes": [] },
  "/review": { success: false, verdict: "review", score: 0.45, reasons: ["sales-pitch"], "error-codes": [] },
  "/block": { success: false, verdict: "block", score: 0.1, reasons: ["honeypot"], "error-codes": ["low-score"] },
};
export const received = [];
export function startStub(port = 5181) {
  const server = http.createServer((req, res) => {
    let body = "";
    req.on("data", (c) => (body += c));
    req.on("end", () => {
      received.push({ path: req.url, auth: req.headers.authorization, body: JSON.parse(body || "{}") });
      if (req.url === "/500") { res.writeHead(500); return res.end("oops"); }
      if (req.url === "/html") { res.writeHead(200, { "content-type": "text/html" }); return res.end("<h1>hi</h1>"); }
      res.writeHead(200, { "content-type": "application/json" });
      res.end(JSON.stringify(answers[req.url] ?? answers["/pass"]));
    });
  });
  return new Promise((r) => server.listen(port, () => r(server)));
}
