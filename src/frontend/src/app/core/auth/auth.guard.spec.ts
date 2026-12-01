import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import {
  ActivatedRouteSnapshot,
  convertToParamMap,
  provideRouter,
  Router,
  RouterStateSnapshot,
  UrlTree,
} from '@angular/router';
import { firstValueFrom, isObservable, Observable, of } from 'rxjs';

import { buildApiUrl } from '../api/api-url';
import { authGuard, guestGuard } from './auth.guard';

const ME_URL = buildApiUrl('/api/auth/me');
const USER = { id: 'user-1', email: 'pessoa@example.test', name: 'Pessoa' };

type GuardResult = boolean | UrlTree;

describe('authGuard', () => {
  let httpTesting: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    httpTesting = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => httpTesting.verify());

  function runAuthGuard(url: string): Promise<GuardResult> {
    const result = TestBed.runInInjectionContext(() =>
      authGuard({} as ActivatedRouteSnapshot, { url } as RouterStateSnapshot),
    );
    return toPromise(result as Observable<GuardResult>);
  }

  it('libera a área logada quando há sessão', async () => {
    const result = runAuthGuard('/app/suppliers');
    httpTesting.expectOne(ME_URL).flush(USER);

    expect(await result).toBe(true);
  });

  it('manda para o login com o endereço pedido em returnUrl quando a API responde 401', async () => {
    const result = runAuthGuard('/app/price-map/lista-1?aba=itens');
    httpTesting.expectOne(ME_URL).flush(null, { status: 401, statusText: 'Unauthorized' });

    const tree = await result;
    expect(tree).toBeInstanceOf(UrlTree);
    expect(router.serializeUrl(tree as UrlTree)).toBe(
      router.serializeUrl(
        router.createUrlTree(['/login'], {
          queryParams: { returnUrl: '/app/price-map/lista-1?aba=itens' },
        }),
      ),
    );
  });

  it.each([
    [0, 'Unknown Error'],
    [500, 'Internal Server Error'],
    [503, 'Service Unavailable'],
  ])('não desloga quando a falha é %s (rede ou servidor)', async (status, statusText) => {
    const result = runAuthGuard('/app');
    httpTesting.expectOne(ME_URL).flush(null, { status, statusText });

    expect(await result).toBe(true);
  });
});

describe('guestGuard', () => {
  let httpTesting: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    httpTesting = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => httpTesting.verify());

  function runGuestGuard(queryParams: Record<string, string> = {}): Promise<GuardResult> {
    const route = { queryParamMap: convertToParamMap(queryParams) } as ActivatedRouteSnapshot;
    const result = TestBed.runInInjectionContext(() =>
      guestGuard(route, { url: '/login' } as RouterStateSnapshot),
    );
    return toPromise(result as Observable<GuardResult>);
  }

  it('leva quem já está logado direto para o aplicativo', async () => {
    const result = runGuestGuard();
    httpTesting.expectOne(ME_URL).flush(USER);

    expect(router.serializeUrl((await result) as UrlTree)).toBe('/app');
  });

  it('respeita o returnUrl da área logada', async () => {
    const result = runGuestGuard({ returnUrl: '/app/suppliers' });
    httpTesting.expectOne(ME_URL).flush(USER);

    expect(router.serializeUrl((await result) as UrlTree)).toBe('/app/suppliers');
  });

  it('ignora returnUrl para fora da área logada', async () => {
    const result = runGuestGuard({ returnUrl: 'https://outro-site.example/roubo' });
    httpTesting.expectOne(ME_URL).flush(USER);

    expect(router.serializeUrl((await result) as UrlTree)).toBe('/app');
  });

  it('mostra a tela de login para quem não tem sessão', async () => {
    const result = runGuestGuard();
    httpTesting.expectOne(ME_URL).flush(null, { status: 401, statusText: 'Unauthorized' });

    expect(await result).toBe(true);
  });
});

function toPromise(result: Observable<GuardResult> | GuardResult): Promise<GuardResult> {
  return firstValueFrom(isObservable(result) ? result : of(result));
}
