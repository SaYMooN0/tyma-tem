import { createServer } from "node:http";
import { handler } from "./build/handler.js";
import { fastRoute, relay } from "./hot-proxy.mjs";

// Avoid the extra Web Streams, Request and Response conversions for SSE and frequent small writes.
const server = createServer((req, res) => {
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
