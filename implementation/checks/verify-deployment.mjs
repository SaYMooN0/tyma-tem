import assert from "node:assert/strict";

const [expected, site = "https://tthack.gray-advantage.ru"] = process.argv.slice(2);
assert.match(expected ?? "", /^[0-9a-f]{40}$/, "Provide the full 40-character commit SHA");
const url = new URL("/version.json", site);
const response = await fetch(url, { cache: "no-store", redirect: "error", signal: AbortSignal.timeout(10000) });
assert.equal(response.status, 200);
assert.match(response.headers.get("cache-control") ?? "", /no-store/);
const { commit } = await response.json();
assert.equal(commit, expected, "The running site does not match the submitted commit");
console.log(JSON.stringify({ url: url.href, commit, checkedAt: new Date().toISOString() }));
