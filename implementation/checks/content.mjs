import assert from "node:assert/strict";
import { randomUUID } from "node:crypto";
import { api, origin } from "./platform-api.mjs";

const download = Buffer.from("Данные для решения задачи\n1,2,3\n");
const pixel = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=", "base64");
// PCM mono, 8 kHz, 8-bit.
const silence = Buffer.concat([Buffer.from("524946462401000057415645666d74201000000001000100401f0000401f0000010008006461746100010000", "hex"), Buffer.alloc(256, 128)]);
export function upload(token, kind, fileName, mime, body, statuses) {
  return api("tests-creation/attachments?kind=" + kind + "&fileName=" + encodeURIComponent(fileName),
    { method: "POST", token, mime, body, statuses });
}
export async function blocks(token) {
  const block = (type, data) => ({ id: randomUUID(), type, data });
  const image = await upload(token, "image", "pixel.png", "image/png", pixel);
  const audio = await upload(token, "audio", "тишина.wav", "audio/wav", silence);
  const file = await upload(token, "file", "условие.txt", "application/octet-stream", download);
  return [
    block("text", { html: "<h2>Проверка</h2><p>Выберите <strong>верный</strong> ответ.</p>" }),
    block("formula", { latex: "a^2 + b^2 = c^2" }),
    block("image", { file: image }),
    block("code", { language: "python", code: "print(2 + 2)" }),
    block("mermaid", { source: "graph LR;A-->B" }),
    block("audio", { file: audio }),
    block("file", { file })
  ];
}
export async function verifyDownload(path, token) {
  const result = await fetch(origin + "/api/" + path, { headers: { authorization: "Bearer " + token } });
  assert.equal(result.status, 200);
  assert.match(result.headers.get("content-disposition"), /attachment/i);
  assert.deepEqual(Buffer.from(await result.arrayBuffer()), download);
}
