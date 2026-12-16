import assert from "node:assert/strict";
import { test } from "node:test";

import { coverFileError, defaultContent, maxAttachmentBytes, presets } from "../src/lib/ts/backend/questions.ts";
import { changedFields, fromContent, mainPayload } from "../src/lib/components/draft/main-form.ts";

test("the seven cover presets round-trip through the editor, with hills as the default", () => {
  const initial = fromContent(defaultContent({ name: "Тест" }));
  assert.deepEqual(initial.cover, { preset: "hills" });
  assert.deepEqual(presets, ["hills", "orbit", "waves", "steps", "arches", "prism", "diamonds"]);
  for (const preset of presets) {
    const form = { ...initial, cover: { preset } };
    assert.deepEqual(changedFields(initial, form), preset === "hills" ? [] : ["cover"]);
    const stored = mainPayload(form, form.cover);
    assert.deepEqual(stored.cover, { preset });
    const reopened = fromContent(
      defaultContent({ ...stored, settings: { ...stored.settings, questionOrder: "Preserve" } })
    );
    assert.deepEqual(changedFields(reopened, form), []);
  }
});

test("cover validation accepts all five image types up to 16 MiB and rejects invalid replacements", () => {
  const file = { type: "image/png", size: 16 * 1024 * 1024, name: "Обложка.png" };
  assert.equal(file.size, maxAttachmentBytes);
  for (const type of ["image/png", "image/jpeg", "image/webp", "image/gif", "image/avif"]) {
    assert.equal(coverFileError({ ...file, type }), "");
  }
  for (const invalid of [
    { type: "image/svg+xml" },
    { type: "" },
    { size: 0 },
    { size: file.size + 1 },
    { name: " " },
    { name: "a".repeat(256) },
    { name: "foo/bar.png" },
    { name: "foo\\bar.png" },
    { name: "foo\nbar.png" }
  ])
    assert.ok(coverFileError({ ...file, ...invalid }));
  assert.equal(coverFileError({ ...file, name: "a".repeat(255) }), "");
});
