import { request } from "node:http";

// Limit the streaming fast path to these public authenticated routes. All other
// requests, including uploads and unknown paths, go through SvelteKit as usual.
/** @type {Record<string, RegExp>} */
const routes = {
  GET: /^\/api\/(test-taking)\/sessions\/[0-9a-f-]{36}\/events(?:\?|$)/i,
  PUT: /^\/api\/(test-taking)\/attempts\/[0-9a-f-]{36}\/answers\/[0-9a-f-]{36}(?:\?|$)/i,
  POST: /^\/api\/(monitoring)\/attempts\/[0-9a-f-]{36}\/(?:presence|monitoring-events)(?:\?|$)/i
};

/**
 * @param {string} method
 * @param {string} path
 * @param {import("node:http").IncomingHttpHeaders} headers
 */
export function fastRoute(method, path, headers) {
  if (!Object.hasOwn(routes, method) || !headers.authorization || headers["transfer-encoding"]) return;
  const length = Number(headers["content-length"] ?? 0);
  if (!Number.isSafeInteger(length) || length < 0 || length > 524288 || (method === "GET" && length)) return;
  const match = routes[method].exec(path);
  if (!match) return;
  const hostname = match[1].toLowerCase();
  /** @type {import("node:http").OutgoingHttpHeaders} */
  const allowed = { authorization: headers.authorization };
  for (const key of ["accept", "content-type", "content-length", "last-event-id"]) {
    if (headers[key]) allowed[key] = headers[key];
  }
  return { hostname, port: 8080, path: path.slice(5 + hostname.length), method, headers: allowed };
}

/**
 * @param {import("node:http").IncomingMessage} req
 * @param {import("node:http").ServerResponse} res
 * @param {import("node:http").RequestOptions} target
 */
export function relay(req, res, target) {
  const upstream = request(target, (response) => {
    res.writeHead(response.statusCode ?? 502, {
      "cache-control": "no-store",
      "content-type": response.headers["content-type"] ?? "application/json",
      "x-accel-buffering": "no"
    });
    response.on("error", () => res.destroy());
    response.pipe(res);
  });
  // Long-lived SSE sockets must not occupy the free pool after the client disconnects.
  res.on("close", () => {
    if (!res.writableFinished) upstream.destroy();
  });
  req.on("error", () => upstream.destroy());
  upstream.on("error", () => {
    if (res.headersSent || res.destroyed) return res.destroy();
    res.writeHead(502, { "content-type": "application/json", "cache-control": "no-store" });
    res.end(
      JSON.stringify({ isOk: false, errKey: "Unavailable", message: "Сервис временно недоступен. Повторите запрос." })
    );
  });
  req.pipe(upstream);
}
