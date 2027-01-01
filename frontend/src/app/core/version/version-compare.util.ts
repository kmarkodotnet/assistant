/**
 * Android-port M8.3 (08-android-port-terv-full.md) — az app-oldali verzió-banner
 * összevetési logikája.
 *
 * Szándékosan NEM egy teljes szemver-rendezés: a backend `GET /api/v1/system/version`
 * válasza az assembly informational version-jéből jön (lásd `SystemVersionApiService`),
 * a natív app verziója pedig a `frontend/package.json` `version` mezője — a kettő
 * formátuma/pontossága a gyakorlatban eltérhet (pl. build-metaadat, rc-jelölés a
 * backend oldalon). A cél csak a NYILVÁNVALÓ eltérés jelzése egy nem-blokkoló
 * banerrel, nem egy "melyik az újabb" döntés — ezért egyszerű string-egyenlőség
 * (normalizálva: levágott whitespace, opcionális vezető "v" eltávolítva).
 *
 * `null`/üres szerver-verzió esetén NINCS banner — egy ismeretlen szerver-állapot nem
 * jelent "van újabb verzió" üzenetet (pl. a `/system/version` átmeneti hibája esetén a
 * hívó `VersionCheckService` már korábban elnyelte a hibát, ide sosem jut el `null`-nál
 * kevesebb infó).
 */
export function isUpdateAvailable(appVersion: string, serverVersion: string | null | undefined): boolean {
  if (!serverVersion || !serverVersion.trim()) {
    return false;
  }
  return normalize(serverVersion) !== normalize(appVersion);
}

function normalize(value: string): string {
  return value.trim().replace(/^v/i, '');
}
