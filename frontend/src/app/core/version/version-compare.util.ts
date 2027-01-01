/**
 * Android-port M8.3 (08-android-port-terv-full.md) — az app-oldali verzió-banner
 * összevetési logikája.
 *
 * Review (2027-01-01, 2. kör, N1): a korábbi puszta string-egyenlőtlenség PERMANENS
 * bannert adott volna, amint az app és a szerver verziója bármiben eltér (pl. a backend
 * assembly-verziója 1.0.0, az app 0.1.0). Ezért: ha mindkét oldal szemver-szerűen
 * értelmezhető (major.minor.patch, opcionális vezető "v", opcionális -előkiadás/+build
 * utótag, amit levágunk), akkor CSAK akkor van banner, ha a szerver verziója ÚJABB.
 * Ha bármelyik nem értelmezhető, visszaesünk a normalizált egyenlőtlenségre (a
 * nyilvánvaló eltérés jelzése), mert a "melyik az újabb" ilyenkor nem dönthető el.
 *
 * `null`/üres szerver-verzió esetén NINCS banner — egy ismeretlen szerver-állapot nem
 * jelent "van újabb verzió" üzenetet.
 */
export function isUpdateAvailable(appVersion: string, serverVersion: string | null | undefined): boolean {
  if (!serverVersion || !serverVersion.trim()) {
    return false;
  }
  const server = parseSemver(serverVersion);
  const app = parseSemver(appVersion);
  if (server && app) {
    return compare(server, app) > 0;
  }
  return normalize(serverVersion) !== normalize(appVersion);
}

function normalize(value: string): string {
  return value.trim().replace(/^v/i, '');
}

function parseSemver(value: string): [number, number, number] | null {
  const m = /^(\d+)\.(\d+)(?:\.(\d+))?(?:[-+].*)?$/.exec(normalize(value));
  if (!m) {
    return null;
  }
  return [Number(m[1]), Number(m[2]), Number(m[3] ?? '0')];
}

function compare(a: [number, number, number], b: [number, number, number]): number {
  for (let i = 0; i < 3; i++) {
    if (a[i] !== b[i]) {
      return a[i] - b[i];
    }
  }
  return 0;
}
