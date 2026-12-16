export type Invitation = { sessionId: string; code: string };
export const validCode = (value: string) => /^\d{6}$/.test(value);
export function admissionRequest(input: string, invitation?: Invitation) {
  const code = input.replace(/\s/g, "");
  if (!validCode(code)) return;
  return invitation?.code === code ? invitation : { code, sessionId: undefined };
}

export function parseInvitation(url: URL): Invitation | undefined {
  const sessionId = url.searchParams.get("sessionId"),
    code = url.searchParams.get("code");
  if (sessionId && code && /^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$/i.test(sessionId) && validCode(code))
    return { sessionId, code };
}

export function secondsUntil(deadline: string | null | undefined, now: number): number | undefined {
  if (deadline == null) return undefined;
  return Math.max(0, Math.ceil((Date.parse(deadline) - now) / 1000));
}

export function questionTimeLeft(
  run: {
    paused: boolean;
    questionDeadline?: string | null;
    questionRemainingSeconds?: number | null;
  },
  now: number
): number | undefined {
  return run.paused ? (run.questionRemainingSeconds ?? undefined) : secondsUntil(run.questionDeadline, now);
}
