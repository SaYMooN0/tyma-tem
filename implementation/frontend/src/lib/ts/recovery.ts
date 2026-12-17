// The identity itself and tokens never enter a backup. Local edits survive a closed tab,
// while the server remains the only source of confirmed data.
const prefix = "tthack.unsent.v1.";
const lifetime = 24 * 60 * 60 * 1000;

export function clearExpiredEdits() {
  try {
    for (let i = localStorage.length - 1; i >= 0; i--) {
      const key = localStorage.key(i);
      if (!key?.startsWith(prefix)) continue;
      const raw = localStorage.getItem(key);
      if (!raw) continue;
      const expires = Number(raw.slice(0, raw.indexOf(":")));
      if (!Number.isFinite(expires) || expires <= Date.now()) localStorage.removeItem(key);
    }
  } catch {
    // When storage is disabled, individual editors show a warning on the first edit.
  }
}

export function recovery<T>(userId: string | undefined, scope: string) {
  const key = prefix + userId + "." + scope;
  let previous: string | null = null;
  return {
    read(): T | undefined {
      if (!userId) return;
      try {
        previous = localStorage.getItem(key);
        if (!previous) return;
        const split = previous.indexOf(":");
        if (split <= 0 || !(Number(previous.slice(0, split)) > Date.now())) return;
        return JSON.parse(previous.slice(split + 1));
      } catch {
        return;
      }
    },
    write(value: T | undefined): boolean {
      if (!userId) return false;
      try {
        if (value === undefined) {
          // A successful save or rollback in one tab must not discard newer edits from another.
          if (previous && localStorage.getItem(key) === previous) localStorage.removeItem(key);
          previous = null;
        } else {
          const raw = String(Date.now() + lifetime) + ":" + JSON.stringify(value);
          localStorage.setItem(key, raw);
          previous = raw;
        }
        return true;
      } catch {
        return false;
      }
    }
  };
}
