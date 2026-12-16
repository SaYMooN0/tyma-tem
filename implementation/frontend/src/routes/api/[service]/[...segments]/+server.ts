import { maxAttachmentBytes } from "$lib/ts/backend/questions";
import { json } from "@sveltejs/kit";
import type { RequestHandler } from "./$types";

const services = new Set([
  "identity-service",
  "tests-creation",
  "tests-storage",
  "sessions",
  "test-taking",
  "monitoring",
  "grading",
  "results"
]);

const proxy: RequestHandler = async ({ params, url, request }) => {
  const segments = params.segments.split("/");
  if (
    !services.has(params.service) ||
    !segments.every((piece) => /^[a-z0-9-]+$/i.test(piece)) ||
    segments[0].toLowerCase() === "internal"
  ) {
    return json({ isOk: false, errKey: "RouteNotFound", message: "Маршрут не найден" }, { status: 404 });
  }

  const headers = new Headers();
  for (const name of ["authorization", "content-type", "accept", "idempotency-key", "last-event-id", "range"]) {
    const value = request.headers.get(name);
    if (value) headers.set(name, value);
  }

  const target = new URL(`http://${params.service}:8080/${segments.join("/")}`);
  target.search = url.search;
  try {
    const body = request.method === "GET" || request.method === "HEAD" ? undefined : await request.arrayBuffer();
    // The upstream may close an oversized upload before fetch receives its 413 response.
    if (
      request.method === "POST" &&
      params.service === "tests-creation" &&
      params.segments === "attachments" &&
      body &&
      body.byteLength > maxAttachmentBytes
    ) {
      return json(
        { isOk: false, errKey: "payload_too_large", message: "Размер файла ограничен 16 МиБ." },
        { status: 413 }
      );
    }
    const response = await fetch(target, {
      method: request.method,
      headers,
      body,
      redirect: "manual",
      signal: request.signal
    });
    const output = new Headers({ "cache-control": "no-store" });
    for (const name of ["content-disposition", "x-content-type-options", "content-range", "accept-ranges"]) {
      const value = response.headers.get(name);
      if (value) output.set(name, value);
    }
    const contentType = response.headers.get("content-type");
    if (contentType) output.set("content-type", contentType);
    if (contentType?.includes("text/event-stream")) output.set("x-accel-buffering", "no");
    return new Response(response.body, { status: response.status, headers: output });
  } catch {
    return json(
      { isOk: false, errKey: "Unavailable", message: "Сервис временно недоступен. Повторите запрос." },
      { status: 502 }
    );
  }
};

export { proxy as GET, proxy as POST, proxy as PUT, proxy as PATCH, proxy as DELETE };
