import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

/** A `GET /api/v1/system/version` válasza (Program.cs, `RequireAuthenticated`) — MÁR
 * LÉTEZIK a backendben (lásd `SystemVersionTests`), ez a kártya (M8.3) csak fogyasztja. */
export interface SystemVersionDto {
  version: string | null;
  commit: string | null;
}

@Injectable({ providedIn: 'root' })
export class SystemVersionApiService {
  private readonly http = inject(HttpClient);

  getVersion(): Observable<SystemVersionDto> {
    return this.http.get<SystemVersionDto>('/api/v1/system/version');
  }
}
