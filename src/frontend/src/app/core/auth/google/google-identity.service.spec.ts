import { TestBed } from '@angular/core/testing';

import { GoogleIdentityService, GoogleLoginCancelledError } from './google-identity.service';
import { GoogleCodeClientConfig } from './google-identity.types';

describe('GoogleIdentityService', () => {
  let config: GoogleCodeClientConfig | null;
  let requestCode: ReturnType<typeof vi.fn<() => void>>;
  let service: GoogleIdentityService;

  beforeEach(async () => {
    config = null;
    requestCode = vi.fn<() => void>();
    // The Google script is already "loaded": the service only calls initCodeClient.
    window.google = {
      accounts: {
        oauth2: {
          initCodeClient: (clientConfig: GoogleCodeClientConfig) => {
            config = clientConfig;
            return { requestCode };
          },
        },
      },
    };

    TestBed.configureTestingModule({});
    service = TestBed.inject(GoogleIdentityService);
    await service.prepare('client-id.apps.googleusercontent.com');
  });

  afterEach(() => {
    delete window.google;
  });

  it('devolve o código quando a pessoa escolhe a conta', async () => {
    const code = service.requestAuthorizationCode();
    config!.callback({ code: 'auth-code-1' });

    await expect(code).resolves.toBe('auth-code-1');
  });

  it('libera o botão de novo quando a pessoa fecha a janela do Google', async () => {
    const first = service.requestAuthorizationCode();
    config!.error_callback!({ type: 'popup_closed' });

    await expect(first).rejects.toBeInstanceOf(GoogleLoginCancelledError);

    // Before the fix the first request never settled and every later click was refused.
    const second = service.requestAuthorizationCode();
    expect(requestCode).toHaveBeenCalledTimes(2);
    config!.callback({ code: 'auth-code-2' });
    await expect(second).resolves.toBe('auth-code-2');
  });

  it('trata janela bloqueada como erro, não como desistência', async () => {
    const request = service.requestAuthorizationCode();
    config!.error_callback!({ type: 'popup_failed_to_open' });

    const error = await request.catch((reason: unknown) => reason);
    expect(error).toBeInstanceOf(Error);
    expect(error).not.toBeInstanceOf(GoogleLoginCancelledError);
  });
});
