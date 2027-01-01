export interface AppError {
  code: string;
  message: string;
  traceId: string;
  fieldErrors: Record<string, string[]> | null;
  /** A HTTP-válasz státusza (`HttpErrorResponse.status`). `0`, ha a hiba transport-
   * szintű (nincs kapcsolat a szerverhez) — lásd `isNetworkError()` a `network-error.util`-ban. */
  status: number;
}
