import test from "node:test";
import assert from "node:assert/strict";
import { readdirSync, readFileSync } from "node:fs";
import { mergeScores, scoreEdits } from "../src/lib/components/grading/score-edits.ts";
import { recovery, clearExpiredEdits } from "../src/lib/ts/recovery.ts";

const original = [
  { questionId: "a", score: null },
  { questionId: "b", score: 1 },
  { questionId: "c", score: 2 },
  { questionId: "auto", score: 1, scoreSource: "Automatic" }
];

test("Повтор открытия сохраняет нули, дроби и очищенные поля, пропуская автоматические баллы", () => {
  const values = { a: 0, b: 0.5, c: undefined, auto: 1 };
  const edits = scoreEdits(original, values, []);
  assert.equal(edits.length, 3);
  const local = JSON.parse(JSON.stringify(edits));
  local.push({ id: "auto", before: 1, value: 0 }, { id: "unknown", value: 5 });
  const restored = mergeScores(original, local);
  assert.deepEqual(restored, { scores: values, conflicts: [] });
});

test("Повтор после сбоя отличает принятую запись от конфликта и изменений других вопросов", () => {
  const edits = scoreEdits(original, { a: 0, b: 0.5, c: 2, auto: 1 }, []);
  const latest = [
    { questionId: "a", score: 0 },
    { questionId: "b", score: 0.75 },
    { questionId: "c", score: 1 }
  ];
  const merged = mergeScores(latest, edits);
  assert.deepEqual(merged, { scores: { a: 0, b: 0.5, c: 1 }, conflicts: ["b"] });
  const remaining = scoreEdits(latest, merged.scores, merged.conflicts);
  assert.equal(remaining.length, 1);
  assert.deepEqual(mergeScores(latest, remaining), merged);
  assert.deepEqual(mergeScores([{ questionId: "b", score: 0.5 }], remaining).conflicts, []);
});

/** @param {import("node:test").TestContext} t */
function mockStorage(t) {
  const values = new Map();
  const prior = Object.getOwnPropertyDescriptor(globalThis, "localStorage");
  Object.defineProperty(globalThis, "localStorage", {
    configurable: true,
    value: /** @type {Storage} */ ({
      clear: () => values.clear(),
      get length() {
        return values.size;
      },
      key: (i) => Array.from(values.keys())[i],
      setItem: (k, v) => values.set(k, v),
      getItem: (k) => values.get(k) ?? null,
      removeItem: (k) => values.delete(k)
    })
  });
  t.after(() => {
    if (prior) Object.defineProperty(globalThis, "localStorage", prior);
    else Reflect.deleteProperty(globalThis, "localStorage");
  });
  return values;
}

test("Черновики разделены по пользователю и объекту. Старая вкладка не удаляет более свежие правки", (t) => {
  const storage = mockStorage(t);
  const a = recovery("user", "first");
  const b = recovery("user", "first");
  assert.ok(a.write({ score: 0 }));
  assert.deepEqual(b.read(), { score: 0 });
  assert.equal(recovery("other", "first").read(), undefined);
  assert.equal(recovery("user", "second").read(), undefined);
  assert.equal(recovery(undefined, "first").write("blocked"), false);
  assert.ok(b.write({ score: 1 }));
  assert.ok(a.write(undefined));
  assert.deepEqual(recovery("user", "first").read(), { score: 1 });
  assert.ok(b.write(undefined));
  assert.equal(storage.size, 0);
});

test("Просроченная, повреждённая или недоступная копия не мешает загрузке", (t) => {
  const storage = mockStorage(t);
  const copy = recovery("u", "grades");
  copy.write({ a: 1 });
  const [key] = storage.keys();
  storage.set(key, '1:{"a":2}');
  assert.equal(copy.read(), undefined);
  storage.set("other-app", "ok");
  clearExpiredEdits();
  assert.equal(storage.size, 1);
  storage.set(key, Date.now() + 60000 + ":not-json");
  assert.equal(copy.read(), undefined);
  localStorage.setItem = () => {
    throw new Error("quota");
  };
  assert.equal(copy.write({ a: 2 }), false);
});

test("Страницы не вызывают системные диалоги и не отменяют выгрузку вкладки", () => {
  const src = new URL("../src/", import.meta.url);
  for (const path of readdirSync(src, { recursive: true, encoding: "utf8" })) {
    if (!/\.(svelte|ts|js|html)$/.test(path)) continue;
    const source = readFileSync(new URL(path, src), "utf8");
    assert.doesNotMatch(source, /\b(?:on)?beforeunload\b|\b(?:alert|prompt|confirm)\s*\(/i, path);
    for (const block of source.split("beforeNavigate(").slice(1)) {
      const cancel = block.indexOf("nav.cancel()");
      if (cancel !== -1) assert.match(block.slice(0, cancel), /if\s*\([^;]*nav\.willUnload[^;]*\)\s*return;/, path);
    }
  }
});
