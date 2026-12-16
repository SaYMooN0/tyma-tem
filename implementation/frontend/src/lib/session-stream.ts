export async function subscribe(
  sessionId: string,
  token: string,
  signal: AbortSignal,
  onState: (connection: "connected" | "reconnecting") => void,
  onUpdate: () => void
): Promise<void> {
  while (!signal.aborted) {
    try {
      const response = await fetch(`/api/test-taking/sessions/${sessionId}/events`, {
        headers: { authorization: `Bearer ${token}`, accept: "text/event-stream" },
        signal
      });
      if (!response.ok || !response.body) throw new Error("Поток недоступен");
      if (signal.aborted) return;
      onState("connected");
      onUpdate();
      const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
      let buffer = "";
      try {
        for (;;) {
          const chunk = await reader.read();
          if (chunk.done) break;
          buffer += chunk.value;
          const frames = buffer.split(/\r?\n\r?\n/);
          buffer = frames.pop() ?? "";
          if (frames.some((frame) => /(^|\n)data:/.test(frame))) onUpdate();
        }
      } finally {
        reader.releaseLock();
      }
    } catch {
      if (signal.aborted) return;
    }
    if (!signal.aborted) {
      onState("reconnecting");
      await new Promise((resolve) => setTimeout(resolve, 1250));
    }
  }
}
