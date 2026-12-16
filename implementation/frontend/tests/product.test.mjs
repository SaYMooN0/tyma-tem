import assert from "node:assert/strict";
import { test } from "node:test";
import { confirmed, counters, eventInput } from "../src/lib/monitoring/events.ts";
import { blockTypes, hasContent, newBlock } from "../src/lib/components/content/types.ts";
import { ApiBackendService } from "../src/lib/ts/backend-service.ts";
import { defaultContent } from "../src/lib/ts/backend/questions.ts";
import { sameAnswer } from "../src/lib/answers.ts";
import { canOpen, home, nextPath } from "../src/lib/ts/account.ts";

test("matching and classification survive reordered JSON keys but detect changed pairs", () => {
  assert.ok(sameAnswer({ second: "b", first: "a" }, { first: "a", second: "b" }));
  assert.ok(sameAnswer({ second: "a", first: "a" }, { first: "a", second: "a" }));
  assert.ok(!sameAnswer({ second: "b", first: "a" }, { first: "b", second: "a" }));
  assert.ok(!sameAnswer({ first: "a" }, { first: "a", second: "b" }));
  assert.ok(!sameAnswer({ first: "a" }, { second: "a" }));
});

test("array answers preserve order, length and type, text is compared exactly", () => {
  assert.ok(sameAnswer(["a", "b"], ["a", "b"]));
  assert.ok(!sameAnswer(["b", "a"], ["a", "b"]));
  assert.ok(!sameAnswer(["a"], ["a", "b"]));
  assert.ok(!sameAnswer(["a"], { 0: "a" }));
  assert.ok(!sameAnswer({}, []));
  assert.ok(sameAnswer("a", "a"));
  assert.ok(!sameAnswer("a", "A"));
  assert.ok(!sameAnswer("", null));
  assert.ok(!sameAnswer([], undefined));
});

test("home follows the role and preserves session invitations", () => {
  const user = { userId: "1", lastName: "Смирнов", firstName: "Иван", middleName: "" };
  /** @type {import("../src/lib/ts/backend/identity").Identity} */
  const teacher = { token: "test", user: { ...user, role: "Teacher" } };
  /** @type {import("../src/lib/ts/backend/identity").Identity} */
  const student = { token: "test", user: { ...user, role: "Student" } };
  assert.equal(home(teacher), "/sessions");
  assert.equal(home(student), "/assignments");
  assert.equal(nextPath(new URL("https://example.test/?code=1234"), student), "/assignments?code=1234");
  for (const path of ["/tests", "/drafts", "/catalog", "/archive", "/drafts/new"]) {
    assert.ok(canOpen("Teacher", path));
    assert.ok(!canOpen("Student", path));
  }
});

test("students can open a session but only teachers can manage it", () => {
  const session = "/sessions/c0d29e28-4c7f-4baa-8108-f86b329013c6";
  for (const path of [session, "/assignments", "/history"]) assert.ok(canOpen("Student", path));
  for (const path of ["/sessions", "/sessions/new", session + "/edit", session + "/results", session + "/journal"]) {
    assert.ok(!canOpen("Student", path));
    assert.ok(canOpen("Teacher", path));
  }
  assert.ok(!canOpen("Student", "/sessions/bad-id"));
  assert.ok(canOpen("Teacher", session));
  assert.ok(!canOpen("Teacher", "/assignments"));
  assert.ok(!canOpen("Teacher", "/history"));
});

test("the seven new blocks start empty, each insertion has a new stable ID", () => {
  const blocks = blockTypes.flatMap((type) => [newBlock(type), newBlock(type)]);
  assert.equal(new Set(blocks.map((block) => block.id)).size, 14);
  assert.ok(blocks.every((block) => !hasContent(block)));
  assert.ok(hasContent({ id: "id", type: "formula", data: { latex: "a^2" } }));
});

test("old plain text and saved visibility settings survive draft hydration", () => {
  /** @type {import("../src/lib/ts/backend/questions.ts").TestContent} */
  const legacy = {
    ...defaultContent({}),
    questions: [{ questionId: "one", kind: "FreeInput", maxPoints: 1, content: "x < y" }]
  };
  legacy.settings.resultVisibility.mode = "Hidden";
  const draft = defaultContent(legacy);
  assert.equal(draft.questions[0].content, "x < y");
  assert.equal(draft.settings.resultVisibility.mode, "Hidden");
  assert.equal(draft.settings.correctAnswersVisibility.mode, "Never");
  assert.deepEqual(draft.structure, []);
});

test("journal counts ten actions and retains the two return events in the timeline", () => {
  /** @type {import("../src/lib/monitoring/events.ts").EventData[]} */
  const events = [
    { type: "page_hidden", payload: { visibilityState: "hidden" } },
    { type: "page_visible", payload: { visibilityState: "visible", durationMs: 500 } },
    { type: "window_blurred", payload: { focused: false } },
    { type: "window_focused", payload: { focused: true, durationMs: 500 } },
    { type: "text_selected", payload: { region: "test", characterCount: 3 } },
    { type: "text_copied", payload: { region: "test", characterCount: 3 } },
    { type: "text_cut", payload: { region: "test", characterCount: 3 } },
    { type: "text_pasted", payload: { region: "test", characterCount: 5, text: "Ответ" } },
    { type: "context_menu_opened", payload: { region: "other" } },
    { type: "page_reloaded", payload: { navigationType: "reload" } },
    { type: "screenshot_suspected", payload: { method: "shortcut", shortcut: "PrintScreen" } },
    { type: "devtools_suspected", payload: { method: "shortcut", reason: "F12" } }
  ];
  const rows = events.map((event, i) => ({
    ...eventInput(event, "question", "page", i + 1),
    studentId: "student",
    attemptId: "attempt",
    receivedAt: new Date().toISOString()
  }));
  assert.equal(new Set(rows.map((row) => row.eventId)).size, 12);
  const counts = counters([...rows, rows[7]]);
  assert.equal(Object.keys(counts).length, 10);
  assert.equal(counts.text_pasted, 2);
  assert.equal(counts.page_visible, undefined);
  assert.equal(counts.window_focused, undefined);
  const paste = confirmed(rows[7]);
  assert.ok(paste.type === "text_pasted");
  assert.equal(paste.payload.text, "Ответ");
  assert.equal(confirmed(rows[7]).sequence, 8);
});

class Contract extends ApiBackendService {
  constructor() {
    super("test");
  }
  /** @param {typeof fetch} request */
  submit(request) {
    return this.POST(request, "/submit", undefined);
  }
  /** @param {typeof fetch} request */
  read(request) {
    return this.GET(request, "/read", { token: "fixture" });
  }
}

test("HTTP client handles typed failures and a status contradicting isOk", async () => {
  const api = new Contract();
  const failure = { isOk: false, errKey: "InvalidRequest", fields: { name: ["Заполните поле"] } };
  assert.deepEqual(
    await api.read(async (url, options) => {
      assert.equal(url, "/api/test/read");
      assert.equal(new Headers(options?.headers).get("authorization"), "Bearer fixture");
      return Response.json(failure, { status: 422 });
    }),
    failure
  );
  assert.deepEqual(await api.read(async () => Response.json(failure)), {
    isOk: false,
    errKey: "FetchErr",
    fetchErrCase: "InvalidResponse"
  });
  assert.deepEqual(await api.read(async () => new Response("offline", { status: 502 })), {
    isOk: false,
    errKey: "FetchErr",
    fetchErrCase: "Unavailable"
  });
  assert.deepEqual(await api.read(async () => Promise.reject(new TypeError("offline"))), {
    isOk: false,
    errKey: "FetchErr",
    fetchErrCase: "CannotConnect"
  });
});

test("empty commands still declare the JSON transport", async () => {
  const api = new Contract();
  const result = await api.submit(async (_url, options) => {
    assert.equal(new Headers(options?.headers).get("Content-Type"), "application/json");
    return Response.json({ isOk: true });
  });
  assert.equal(result.isOk, true);
});

test("event time follows the attempt clock even when the device is ahead", () => {
  const serverTime = Date.parse("2026-12-10T18:00:01.001Z");
  const event = eventInput({ type: "page_hidden", payload: { visibilityState: "hidden" } }, "q", "page", 1, serverTime);
  assert.equal(Date.parse(event.occurredAt), serverTime);
});

test("the first monitoring signal keeps the server's submillisecond attempt boundary", () => {
  const startedAt = "2026-12-14T22:03:56.3628809+00:00";
  const firstMs = Date.parse(startedAt);
  /** @param {number} now */
  const event = (now) =>
    eventInput({ type: "page_reloaded", payload: { navigationType: "reload" } }, "q", "page", 1, now, startedAt);
  assert.equal(event(firstMs).occurredAt, startedAt);
  assert.equal(event(firstMs + 1).occurredAt, "2026-12-14T22:03:56.363Z");
  assert.equal(event(firstMs - 1).occurredAt, "2026-12-14T22:03:56.361Z");
});
