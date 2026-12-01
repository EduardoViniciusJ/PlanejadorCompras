import { safeReturnUrl } from './return-url';

describe('safeReturnUrl', () => {
  it.each(['/app', '/app/suppliers', '/app/price-map/lista-1?aba=itens', '/app?x=1'])(
    'aceita o endereço interno %s',
    (value) => {
      expect(safeReturnUrl(value)).toBe(value);
    },
  );

  it.each([
    null,
    undefined,
    '',
    '/login',
    '/application',
    '/app.evil.example',
    'https://evil.example/app',
    '//evil.example/app',
    '/app\\..\\login',
  ])('troca %s por /app', (value) => {
    expect(safeReturnUrl(value)).toBe('/app');
  });
});
