import assert from "node:assert/strict";
import { test } from "node:test";
import { credentialErrors, formatGroup } from "../src/lib/ts/auth.ts";
import { nextPath } from "../src/lib/ts/account.ts";

test("legacy role selection stays on the login page while the invitation follows the user", () => {
  const url = new URL("https://example.test/login?sessionId=123&code=123456&register=teacher");
  const user = { userId: "1", firstName: "Анна", lastName: "Орлова", middleName: "Ивановна" };
  assert.equal(
    nextPath(url, { user: { ...user, role: "Teacher" }, token: "test" }),
    "/sessions?sessionId=123&code=123456"
  );
});

test("group mask formats incremental input and pasted group codes", () => {
  let group = "";
  for (const char of "абвг0126") group = formatGroup(group + char);
  assert.equal(group, "АБВГ-01-26");
  assert.equal(formatGroup(" эфбо-01-24 "), "ЭФБО-01-24");
  assert.equal(formatGroup("АБВГ-0"), "АБВГ-0");
  assert.equal(formatGroup("АБВГ-01-"), "АБВГ-01");
  assert.equal(formatGroup(""), "");
});

test("registration validates password length before checking availability", () => {
  for (const password of ["", "        ", "1234567", "x".repeat(257)])
    assert.ok(credentialErrors("user", password, true).password);
  for (const size of [8, 256]) assert.deepEqual(credentialErrors("user", "x".repeat(size), true), {});
  assert.deepEqual(credentialErrors("user", "short", false), {});
  assert.deepEqual(Object.keys(credentialErrors("  ", "", false)), ["login", "password"]);
});
