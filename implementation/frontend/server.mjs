import { createServer } from "node:http";
import { handler } from "./build/handler.js";
import { fastRoute, relay } from "./hot-proxy.mjs";

// Avoid the extra Web Streams, Request and Response conversions for SSE and frequent small writes.
const revision = process.env.TTHACK_REVISION;
const version = JSON.stringify({ commit: /^[a-f0-9]{40}$/.test(revision) ? revision : null });
const server = createServer((req, res) => {
  if ((req.method === "GET" || req.method === "HEAD") && req.url.split("?", 1)[0] === "/version.json") {
    res.writeHead(200, { "Content-Type": "application/json; charset=utf-8", "Cache-Control": "no-store" });
    return res.end(version);
  }
  const target = fastRoute(req.method, req.url, req.headers);
  if (target) return relay(req, res, target);
  return handler(req, res, () => {
    res.writeHead(404);
    res.end();
  });
});
server.listen(Number(process.env.PORT ?? 3000), process.env.HOST ?? "0.0.0.0");
for (const signal of ["SIGINT", "SIGTERM"]) {
  process.once(signal, () => {
    server.close(() => process.exit(0));
    setTimeout(() => server.closeAllConnections(), 8000).unref();
  });
}
