import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';

import { buildApiUrl } from '../../../core/api/api-url';
import { QUOTATION_TOKEN_HEADER, SupplierPortalService } from './supplier-portal.service';

const TOKEN = 'tok_abcdefghijklmnopqrstuvwxyz0123456789ABCDE';

describe('SupplierPortalService', () => {
  let service: SupplierPortalService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(SupplierPortalService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('envia o token em cabeçalho, nunca no endereço, ao abrir a cotação', () => {
    service.get(TOKEN).subscribe();

    const request = http.expectOne(buildApiUrl('/api/public/quotation'));
    expect(request.request.method).toBe('GET');
    expect(request.request.urlWithParams).not.toContain(TOKEN);
    expect(request.request.headers.get(QUOTATION_TOKEN_HEADER)).toBe(TOKEN);
    request.flush({});
  });

  it('envia o token em cabeçalho, nunca no endereço, ao responder', () => {
    service
      .respond(TOKEN, {
        prices: [{ itemId: 'item-1', unitPrice: 10 }],
        deliveryDays: null,
        paymentTerms: null,
        freightCost: null,
        minimumOrderValue: null,
        proposalValidUntil: null,
        notes: null,
      })
      .subscribe();

    const request = http.expectOne(buildApiUrl('/api/public/quotation/response'));
    expect(request.request.method).toBe('POST');
    expect(request.request.urlWithParams).not.toContain(TOKEN);
    expect(request.request.headers.get(QUOTATION_TOKEN_HEADER)).toBe(TOKEN);
    request.flush({});
  });
});
