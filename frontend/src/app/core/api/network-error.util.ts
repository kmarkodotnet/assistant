import type { AppError } from './app-error.model';

/**
 * Code review 2027-01-01, BLOKKOLÓ #2 javítása.
 *
 * Igaz, ha a hiba TRANSPORT-szintű (nincs kapcsolat a szerverhez: nincs hálózat,
 * DNS/TLS-hiba, megszakadt kapcsolat) — ekkor a `HttpErrorResponse.status` mindig
 * `0`, és a `err.error` egy `ProgressEvent` (`.type === 'error'`), NEM egy
 * `ProblemDetails`. A `http-error.interceptor.ts` ezt a `AppError.status` mezőbe
 * teszi át; korábban a hívók a képzett `code`-ot ("http_0") nézték, de a kód a
 * `ProgressEvent.type`-ból ("error") származik, nem "0"-ból, ezért az a
 * összehasonlítás sosem illeszkedett.
 *
 * Ezt a helpert használja a `DocumentsFacade` (feltöltési sorba állítás) ÉS az
 * `UploadQueueService` (retry-backoff: egy nem-hálózati, nem-újrapróbálható 4xx
 * ne próbálkozzon örökre) — egyetlen hely dönti el, mi számít hálózati hibának.
 */
export function isNetworkError(err: unknown): boolean {
  return (err as Partial<AppError> | undefined)?.status === 0;
}
