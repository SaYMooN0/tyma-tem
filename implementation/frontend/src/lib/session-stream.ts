import type { QuestionUnlock, Runtime } from "./ts/backend/test-taking";

export type SessionUpdate = {
  stateVersion: number;
  presence: boolean;
  run?: Runtime["run"];
  serverTime?: string;
  unlock?: QuestionUnlock;
};

export async function subscribe(
  sessionId: string,
  token: string,
  signal: AbortSignal,
  onState: (connection: "connected" | "reconnecting") => void,
  onUpdate: (event: SessionUpdate, reconnected: boolean) => void | Promise<void>
): Promise<void> {
  let reconnected = false;
  while (!signal.aborted) {
    try {
      const response = await fetch(`/api/test-taking/sessions/${sessionId}/events?preload=true`, {
        headers: { authorization: `Bearer ${token}`, accept: "text/event-stream" },
        signal
      });
      if (!response.ok || !response.body) throw new Error("Поток недоступен");
      if (signal.aborted) return;
      onState("connected");
      const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
      let buffer = "";
      try {
        for (;;) {
          const chunk = await reader.read();
          if (chunk.done) break;
          buffer += chunk.value;
          const frames = buffer.split(/\r?\n\r?\n/);
          buffer = frames.pop() ?? "";
          for (const frame of frames) {
            if (signal.aborted) return;
            const data = /^data:\s*(.+)$/m.exec(frame)?.[1];
            if (!data) continue;
            await onUpdate(JSON.parse(data), reconnected);
            reconnected = false;
          }
        }
      } finally {
        reader.releaseLock();
      }
    } catch {
      if (signal.aborted) return;
    }
    if (!signal.aborted) {
      reconnected = true;
      onState("reconnecting");
      await new Promise((resolve) => setTimeout(resolve, 1250));
    }
  }
}
