const APP_HOME = '/app';

/**
 * Destino depois do login. Só aceita endereços internos da área logada (`/app` e o que vem
 * abaixo dele); qualquer outra coisa, inclusive endereço de outro site, vira `/app`.
 */
export function safeReturnUrl(value: string | null | undefined): string {
  if (!value) {
    return APP_HOME;
  }

  const isAppPath = value === APP_HOME || value.startsWith(`${APP_HOME}/`) || value.startsWith(`${APP_HOME}?`);

  return isAppPath && !value.startsWith('//') && !value.includes('\\') ? value : APP_HOME;
}
