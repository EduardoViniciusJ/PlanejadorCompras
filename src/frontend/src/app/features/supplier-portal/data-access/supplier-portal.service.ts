import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

import { buildApiUrl } from '../../../core/api/api-url';
import {
  PublicSupplierQuotationDto,
  SubmitSupplierQuotationDto,
} from '../dtos/supplier-portal.dto';

/** Cabeçalho que leva o token. Fora do endereço, ele não aparece em logs de servidor nem de proxy. */
export const QUOTATION_TOKEN_HEADER = 'X-Quotation-Token';

/** Acesso do fornecedor à própria cotação. O token do link é a única credencial. */
@Injectable({ providedIn: 'root' })
export class SupplierPortalService {
  private readonly http = inject(HttpClient);

  /** Abrir a cotação também registra que o fornecedor a viu. */
  get(token: string): Observable<PublicSupplierQuotationDto> {
    return this.http.get<PublicSupplierQuotationDto>(buildApiUrl('/api/public/quotation'), {
      headers: tokenHeaders(token),
    });
  }

  respond(
    token: string,
    response: SubmitSupplierQuotationDto,
  ): Observable<PublicSupplierQuotationDto> {
    return this.http.post<PublicSupplierQuotationDto>(
      buildApiUrl('/api/public/quotation/response'),
      response,
      { headers: tokenHeaders(token) },
    );
  }
}

function tokenHeaders(token: string): HttpHeaders {
  return new HttpHeaders({ [QUOTATION_TOKEN_HEADER]: token });
}
