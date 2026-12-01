import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';

import { buildApiUrl } from '../../../../core/api/api-url';
import { LoginPageComponent } from './login-page.component';

const LOGIN_URL = buildApiUrl('/api/auth/login');
const REGISTER_URL = buildApiUrl('/api/auth/register');
const RESEND_URL = buildApiUrl('/api/auth/resend-confirmation');
const EMAIL = 'pessoa@example.test';

describe('LoginPageComponent: reenvio da confirmação de e-mail', () => {
  let fixture: ComponentFixture<LoginPageComponent>;
  let httpTesting: HttpTestingController;

  async function render(authMode: 'login' | 'register'): Promise<void> {
    TestBed.configureTestingModule({
      imports: [LoginPageComponent],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { data: { authMode }, queryParamMap: convertToParamMap({}) } },
        },
      ],
    });

    fixture = TestBed.createComponent(LoginPageComponent);
    httpTesting = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    await fixture.whenStable();
  }

  afterEach(() => httpTesting.verify());

  function element(): HTMLElement {
    return fixture.nativeElement as HTMLElement;
  }

  function fill(name: string, value: string): void {
    const input = element().querySelector<HTMLInputElement>(`[formControlName="${name}"]`)!;
    input.value = value;
    input.dispatchEvent(new Event('input'));
  }

  async function submit(): Promise<void> {
    element().querySelector<HTMLButtonElement>('button[type="submit"]')!.click();
    fixture.detectChanges();
    await fixture.whenStable();
  }

  async function refresh(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
  }

  it('oferece o reenvio quando o login responde que o e-mail não foi confirmado', async () => {
    await render('login');
    expect(element().querySelector('[data-testid="resend-confirmation"]')).toBeNull();

    fill('email', EMAIL);
    fill('password', 'senha-de-teste-123');
    await submit();
    httpTesting.expectOne(LOGIN_URL).flush(
      { title: 'Confirme seu e-mail antes de entrar.', errorCode: 'email_not_confirmed' },
      { status: 403, statusText: 'Forbidden' },
    );
    await refresh();

    const resend = element().querySelector<HTMLElement>('[data-testid="resend-confirmation"] button');
    expect(resend).not.toBeNull();

    resend!.click();
    const request = httpTesting.expectOne(RESEND_URL);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ email: EMAIL });
    request.flush({ message: 'Se houver uma conta com este e-mail aguardando confirmação, enviaremos um novo link em instantes.' });
    await refresh();

    expect(element().textContent).toContain('enviaremos um novo link');
  });

  it('não oferece o reenvio quando o login falha por senha errada', async () => {
    await render('login');

    fill('email', EMAIL);
    fill('password', 'senha-errada-123');
    await submit();
    httpTesting.expectOne(LOGIN_URL).flush(
      { title: 'E-mail ou senha inválidos.', errorCode: 'invalid_credentials' },
      { status: 401, statusText: 'Unauthorized' },
    );
    await refresh();

    expect(element().querySelector('[data-testid="resend-confirmation"]')).toBeNull();
  });

  it('oferece o reenvio logo depois do cadastro', async () => {
    await render('register');

    fill('email', EMAIL);
    fill('password', 'senha-de-teste-123');
    fill('passwordConfirmation', 'senha-de-teste-123');
    await submit();
    httpTesting.expectOne(REGISTER_URL).flush({
      message: 'Se o e-mail puder ser cadastrado, você receberá uma mensagem para confirmar a conta.',
    });
    await refresh();

    expect(element().querySelector('[data-testid="resend-confirmation"] button')).not.toBeNull();
  });
});
