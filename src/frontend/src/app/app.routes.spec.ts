import { Route } from '@angular/router';

import { routes } from './app.routes';

describe('rotas', () => {
  it('a página pública do fornecedor não exige login nem fica dentro da área logada', () => {
    const route = routes.find((candidate) => candidate.path === 'cotacao/:token') as Route;

    expect(route).toBeDefined();
    expect(route.canActivate ?? []).toHaveLength(0);
    expect(route.canMatch ?? []).toHaveLength(0);
    expect(route.canActivateChild ?? []).toHaveLength(0);
  });
});
