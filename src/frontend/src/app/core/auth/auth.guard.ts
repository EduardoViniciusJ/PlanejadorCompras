import { HttpErrorResponse } from '@angular/common/http';
import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, map, of } from 'rxjs';

import { AuthService } from './auth.service';
import { safeReturnUrl } from './return-url';

/**
 * Área logada. Só um 401 (sem sessão, mesmo depois da renovação automática) manda para o login,
 * levando o endereço pedido em `returnUrl`. Falha de rede ou erro do servidor não desloga
 * ninguém: a navegação segue e a própria tela mostra o erro com a opção de tentar de novo. A API
 * continua exigindo a sessão em cada chamada, então isso não libera nenhum dado.
 */
export const authGuard: CanActivateFn = (_route, state) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  return authService.ensureCurrentUser().pipe(
    map(() => true),
    catchError((error: unknown) => {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        return of(
          router.createUrlTree(['/login'], {
            queryParams: { returnUrl: safeReturnUrl(state.url) },
          }),
        );
      }

      return of(true);
    }),
  );
};

/**
 * Telas de entrar e de criar conta. Quem já tem sessão vai direto para o aplicativo (ou para o
 * `returnUrl` pedido). Qualquer erro, inclusive 401, mostra a tela normalmente.
 */
export const guestGuard: CanActivateFn = (route) => {
  const authService = inject(AuthService);
  const router = inject(Router);

  return authService.ensureCurrentUser().pipe(
    map(() => router.parseUrl(safeReturnUrl(route.queryParamMap.get('returnUrl')))),
    catchError(() => of(true)),
  );
};
