import assert from "node:assert/strict";
import { test } from "node:test";
import { admissionRequest, parseInvitation, questionTimeLeft } from "../src/lib/managed.ts";

const sessionId = "c0d29e28-4c7f-4baa-8108-f86b329013c6";

test("QR invitation preserves a six-digit code with leading zeroes", () => {
  const url = new URL(`https://test.example/?sessionId=${sessionId}&code=012345`);
  assert.deepEqual(parseInvitation(url), { sessionId, code: "012345" });
  url.searchParams.set("sessionId", "invalid");
  assert.equal(parseInvitation(url), undefined);
  url.searchParams.set("sessionId", sessionId);
  url.searchParams.set("code", "12345");
  assert.equal(parseInvitation(url), undefined);
});

test("admission keeps zeroes and accepts spaces without truncating extra characters", () => {
  assert.deepEqual(admissionRequest(" 001 234\n"), { code: "001234", sessionId: undefined });
  for (const input of ["", "12345", "1234567", "12345a", "123456!", "12-3456"]) {
    assert.equal(admissionRequest(input), undefined);
  }
});

test("replacing an invitation code removes the old session constraint", () => {
  const invitation = { sessionId, code: "012345" };
  assert.deepEqual(admissionRequest("012 345", invitation), invitation);
  assert.deepEqual(admissionRequest("000111", invitation), { code: "000111", sessionId: undefined });
});

test("question countdown stops while paused and starts from the server deadline after resume", () => {
  const deadline = "2026-12-11T21:00:10.000Z";
  const now = Date.parse("2026-12-11T21:00:07.250Z");
  assert.equal(questionTimeLeft({ paused: false, questionDeadline: deadline }, now), 3);
  assert.equal(
    questionTimeLeft({ paused: true, questionDeadline: deadline, questionRemainingSeconds: 4 }, now + 9000),
    4
  );
  assert.equal(questionTimeLeft({ paused: false, questionDeadline: deadline }, now + 9000), 0);
  assert.equal(questionTimeLeft({ paused: false, questionDeadline: null }, now), undefined);
});
