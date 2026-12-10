/**
 * Origin validation, safe URL navigation, and URL-fragment secret handling helpers.
 */

export function isSafeHttpUrl(rawUrl: string | null | undefined, baseHref?: string): boolean {
  if (!rawUrl || typeof rawUrl !== 'string') return false;
  try {
    const resolved = new URL(rawUrl.trim(), baseHref ?? (typeof window !== 'undefined' ? window.location.origin : 'https://localhost'));
    return resolved.protocol === 'https:' || resolved.protocol === 'http:';
  } catch {
    return false;
  }
}

export function isTrustedSameOrigin(candidateUrl: string | null | undefined, expectedOrigin?: string): boolean {
  if (!candidateUrl || typeof candidateUrl !== 'string') return false;
  const trimmed = candidateUrl.trim();
  if (!trimmed || trimmed.toLowerCase() === 'null') return false;
  try {
    const reference = expectedOrigin ?? (typeof window !== 'undefined' ? window.location.origin : '');
    if (!reference) return false;

    const OriginCtor = (globalThis as unknown as { Origin?: { from: (v: unknown) => { isSameOrigin: (o: unknown) => boolean; opaque: boolean } } }).Origin;
    if (OriginCtor && typeof OriginCtor.from === 'function') {
      const candidateOrigin = OriginCtor.from(new URL(trimmed, reference).href);
      const trustedOrigin = OriginCtor.from(reference);
      return !candidateOrigin.opaque && candidateOrigin.isSameOrigin(trustedOrigin);
    }

    const parsedCandidate = new URL(trimmed, reference);
    const parsedTrusted = new URL(reference);
    return (
      parsedCandidate.origin !== 'null' &&
      parsedTrusted.origin !== 'null' &&
      parsedCandidate.origin === parsedTrusted.origin
    );
  } catch {
    return false;
  }
}

const SECRET_PARAM_KEYS = new Set(['accesskey', 'otp']);

/**
 * Moves sensitive credentials (accessKey, otp) out of query parameters and into the
 * URL hash fragment so they are never sent in HTTP requests, proxies, or Referer headers.
 */
export function moveSecretParamsToFragment(rawUrl: string, baseOrigin?: string): string {
  try {
    const origin = baseOrigin ?? (typeof window !== 'undefined' ? window.location.origin : 'https://localhost');
    const url = new URL(rawUrl, origin);
    const hashParams = new URLSearchParams(url.hash.replace(/^#/, ''));
    const toDelete: string[] = [];

    url.searchParams.forEach((value, key) => {
      if (SECRET_PARAM_KEYS.has(key.toLowerCase())) {
        hashParams.set(key, value);
        toDelete.push(key);
      }
    });

    for (const key of toDelete) {
      url.searchParams.delete(key);
    }

    const nextHash = hashParams.toString();
    url.hash = nextHash ? `#${nextHash}` : '';

    // Return relative URL when input was relative to same origin
    if (!/^[a-zA-Z][a-zA-Z0-9+.-]*:/.test(rawUrl)) {
      return `${url.pathname}${url.search}${url.hash}`;
    }
    return url.toString();
  } catch {
    return rawUrl;
  }
}

export function parseViewerParams(search: string, hash: string): Record<string, string> {
  const result: Record<string, string> = {};
  const searchParams = new URLSearchParams(search.startsWith('?') ? search.slice(1) : search);
  searchParams.forEach((value, key) => {
    result[key] = value;
  });

  const cleanHash = hash.startsWith('#') ? hash.slice(1) : hash;
  const hashQuery = cleanHash.includes('?') ? cleanHash.slice(cleanHash.indexOf('?') + 1) : cleanHash;
  if (hashQuery && hashQuery.includes('=')) {
    const hashParams = new URLSearchParams(hashQuery);
    hashParams.forEach((value, key) => {
      result[key] = value;
    });
  }
  return result;
}

export function scrubSensitiveUrlParams(secretKeys: string[] = ['accessKey', 'otp']): void {
  if (typeof window === 'undefined' || !window.history?.replaceState) return;
  try {
    const url = new URL(window.location.href);
    const lowerSecrets = new Set(secretKeys.map(k => k.toLowerCase()));
    let changed = false;

    const searchKeysToDelete: string[] = [];
    url.searchParams.forEach((_, key) => {
      if (lowerSecrets.has(key.toLowerCase())) {
        searchKeysToDelete.push(key);
      }
    });
    for (const key of searchKeysToDelete) {
      url.searchParams.delete(key);
      changed = true;
    }

    if (url.hash) {
      const hashParams = new URLSearchParams(url.hash.slice(1));
      const hashKeysToDelete: string[] = [];
      hashParams.forEach((_, key) => {
        if (lowerSecrets.has(key.toLowerCase())) {
          hashKeysToDelete.push(key);
        }
      });
      for (const key of hashKeysToDelete) {
        hashParams.delete(key);
      }
      if (hashKeysToDelete.length > 0) {
        const nextHash = hashParams.toString();
        url.hash = nextHash ? `#${nextHash}` : '';
        changed = true;
      }
    }

    if (changed) {
      window.history.replaceState(null, '', `${url.pathname}${url.search}${url.hash}`);
    }
  } catch {
    // Ignore history API errors in restricted frames
  }
}
