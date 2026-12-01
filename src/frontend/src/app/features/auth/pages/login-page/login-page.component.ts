import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, inject, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { finalize } from 'rxjs';

import { environment } from '../../../../../environments/environment';
import { AuthService } from '../../../../core/auth/auth.service';
import {
  GoogleIdentityService,
  GoogleLoginCancelledError,
} from '../../../../core/auth/google/google-identity.service';
import { safeReturnUrl } from '../../../../core/auth/return-url';
import { AppIconComponent } from '../../../../shared/ui/app-icon/app-icon.component';
import { BrandMarkComponent } from '../../../../shared/ui/brand-mark/brand-mark.component';

type AuthPageMode = 'confirm-email' | 'forgot-password' | 'login' | 'register' | 'reset-password';

interface ApiProblemDetails {
  readonly detail?: string;
  readonly errorCode?: string;
  readonly errors?: Readonly<Record<string, readonly string[]>>;
  readonly title?: string;
}

const GOOGLE_LOGIN_ERROR_MESSAGE = 'Não foi possível iniciar o login com Google. Tente novamente.';
const DEFAULT_ERROR_MESSAGE = 'Não foi possível concluir a solicitação. Tente novamente.';

@Component({
  selector: 'app-login-page',
  imports: [
    ReactiveFormsModule,
    RouterLink,
    AppIconComponent,
    BrandMarkComponent,
  ],
  templateUrl: './login-page.component.html',
  styleUrls: ['./login-page.component.scss'],
})
export class LoginPageComponent implements OnInit {
  private readonly authService = inject(AuthService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly formBuilder = inject(NonNullableFormBuilder);
  private readonly googleIdentityService = inject(GoogleIdentityService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  protected readonly mode = signal<AuthPageMode>('login');
  protected readonly isLoading = signal(false);
  protected readonly isPreparingGoogleLogin = signal(false);
  /** Sem client ID configurado, o botão do Google nem aparece. */
  protected readonly isGoogleAvailable = signal(environment.googleClientId.trim().length > 0);
  protected readonly isPasswordVisible = signal(false);
  protected readonly errorMessage = signal<string | null>(null);
  protected readonly successMessage = signal<string | null>(null);
  /** E-mail de uma conta que ainda precisa ser confirmada: mostra a opção de reenviar o link. */
  protected readonly pendingConfirmationEmail = signal<string | null>(null);
  protected readonly isResendingConfirmation = signal(false);

  protected readonly credentialsForm = this.formBuilder.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
    passwordConfirmation: [''],
  });

  protected readonly emailForm = this.formBuilder.group({
    email: ['', [Validators.required, Validators.email]],
  });

  protected readonly resetPasswordForm = this.formBuilder.group({
    password: ['', [Validators.required, Validators.minLength(8), Validators.maxLength(128)]],
    passwordConfirmation: ['', Validators.required],
  });

  ngOnInit(): void {
    const routeMode = this.route.snapshot.data['authMode'];
    this.mode.set(this.isAuthPageMode(routeMode) ? routeMode : 'login');

    if (this.mode() === 'login' || this.mode() === 'register') {
      if (
        this.mode() === 'login' &&
        this.route.snapshot.queryParamMap.get('reason') === 'session-expired'
      ) {
        this.errorMessage.set('Sua sessão expirou. Entre novamente para continuar.');
      }
      if (this.isGoogleAvailable()) {
        void this.prepareGoogleLogin();
      }
    } else if (this.mode() === 'confirm-email') {
      this.confirmEmail();
    }
  }

  /** Erro de campo só aparece depois que a pessoa passou por ele. */
  protected showError(control: AbstractControl): boolean {
    return control.invalid && (control.touched || control.dirty);
  }

  protected credentialsMismatch(): boolean {
    const { password, passwordConfirmation } = this.credentialsForm.controls;
    return passwordConfirmation.dirty && password.value !== passwordConfirmation.value;
  }

  protected resetMismatch(): boolean {
    const { password, passwordConfirmation } = this.resetPasswordForm.controls;
    return passwordConfirmation.dirty && password.value !== passwordConfirmation.value;
  }

  protected togglePasswordVisibility(): void {
    this.isPasswordVisible.update((isVisible) => !isVisible);
  }

  protected submitCredentials(): void {
    if (this.credentialsForm.invalid || this.isLoading()) {
      this.credentialsForm.markAllAsTouched();
      return;
    }

    const { email, password, passwordConfirmation } = this.credentialsForm.getRawValue();
    if (this.mode() === 'register' && password !== passwordConfirmation) {
      this.errorMessage.set('As senhas informadas não coincidem.');
      return;
    }

    this.beginRequest();
    const request = { email: email.trim(), password };
    if (this.mode() === 'register') {
      this.authService
        .register(request)
        .pipe(
          finalize(() => this.isLoading.set(false)),
          takeUntilDestroyed(this.destroyRef),
        )
        .subscribe({
          next: ({ message }) => {
            this.successMessage.set(message);
            this.pendingConfirmationEmail.set(request.email);
            this.credentialsForm.reset();
          },
          error: (error: HttpErrorResponse) => this.handleError(error),
        });
      return;
    }

    this.authService
      .loginWithEmail(request)
      .pipe(
        finalize(() => this.isLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => void this.router.navigateByUrl(this.safeReturnUrl()),
        error: (error: HttpErrorResponse) => {
          this.handleError(error);
          if ((error.error as ApiProblemDetails | null)?.errorCode === 'email_not_confirmed') {
            this.pendingConfirmationEmail.set(request.email);
          }
        },
      });
  }

  /** A resposta da API é sempre a mesma, exista ou não a conta: só repassa a mensagem. */
  protected resendConfirmation(email: string): void {
    if (this.isResendingConfirmation()) return;

    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.isResendingConfirmation.set(true);
    this.authService
      .resendConfirmation(email)
      .pipe(
        finalize(() => this.isResendingConfirmation.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ message }) => this.successMessage.set(message),
        error: (error: HttpErrorResponse) => this.handleError(error),
      });
  }

  protected requestPasswordReset(): void {
    if (this.emailForm.invalid || this.isLoading()) {
      this.emailForm.markAllAsTouched();
      return;
    }

    this.beginRequest();
    this.authService
      .forgotPassword(this.emailForm.getRawValue().email.trim())
      .pipe(
        finalize(() => this.isLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ message }) => this.successMessage.set(message),
        error: (error: HttpErrorResponse) => this.handleError(error),
      });
  }

  protected resetPassword(): void {
    if (this.resetPasswordForm.invalid || this.isLoading()) {
      this.resetPasswordForm.markAllAsTouched();
      return;
    }

    const token = this.route.snapshot.queryParamMap.get('token');
    const { password, passwordConfirmation } = this.resetPasswordForm.getRawValue();
    if (!token) {
      this.errorMessage.set('Link de redefinição inválido ou incompleto.');
      return;
    }
    if (password !== passwordConfirmation) {
      this.errorMessage.set('As senhas informadas não coincidem.');
      return;
    }

    this.beginRequest();
    this.authService
      .resetPassword({ token, newPassword: password })
      .pipe(
        finalize(() => this.isLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ message }) => {
          this.successMessage.set(message);
          this.resetPasswordForm.reset();
        },
        error: (error: HttpErrorResponse) => this.handleError(error),
      });
  }

  protected async startGoogleLogin(): Promise<void> {
    if (this.isLoading() || this.isPreparingGoogleLogin()) return;

    this.errorMessage.set(null);
    let authorizationCode: string;
    try {
      authorizationCode = await this.googleIdentityService.requestAuthorizationCode();
    } catch (error: unknown) {
      // Fechar a janela do Google é desistir, não erro: o botão volta a funcionar em silêncio.
      if (!(error instanceof GoogleLoginCancelledError)) {
        this.errorMessage.set(GOOGLE_LOGIN_ERROR_MESSAGE);
      }
      return;
    }

    this.beginRequest();
    this.authService
      .loginWithGoogleCode(authorizationCode)
      .pipe(
        finalize(() => this.isLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => void this.router.navigateByUrl(this.safeReturnUrl()),
        error: (error: HttpErrorResponse) => {
          // 503: o servidor está sem o login com Google configurado e explica isso na resposta.
          const problem = error.error as ApiProblemDetails | null;
          this.errorMessage.set(
            error.status === 503 && problem?.title ? problem.title : GOOGLE_LOGIN_ERROR_MESSAGE,
          );
        },
      });
  }

  private confirmEmail(): void {
    const token = this.route.snapshot.queryParamMap.get('token');
    if (!token) {
      this.errorMessage.set('Link de confirmação inválido ou incompleto.');
      return;
    }

    this.beginRequest();
    this.authService
      .confirmEmail(token)
      .pipe(
        finalize(() => this.isLoading.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: ({ message }) => this.successMessage.set(message),
        error: (error: HttpErrorResponse) => this.handleError(error),
      });
  }

  private async prepareGoogleLogin(): Promise<void> {
    try {
      this.isPreparingGoogleLogin.set(true);
      await this.googleIdentityService.prepare(environment.googleClientId);
    } catch {
      // Script bloqueado ou indisponível: esconde o botão em vez de abrir a página com erro.
      this.isGoogleAvailable.set(false);
    } finally {
      this.isPreparingGoogleLogin.set(false);
    }
  }

  private beginRequest(): void {
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.pendingConfirmationEmail.set(null);
    this.isLoading.set(true);
  }

  private safeReturnUrl(): string {
    return safeReturnUrl(this.route.snapshot.queryParamMap.get('returnUrl'));
  }

  private handleError(error: HttpErrorResponse): void {
    const problem = error.error as ApiProblemDetails | null;
    const validationMessage = problem?.errors
      ? Object.values(problem.errors).flat().at(0)
      : undefined;
    this.errorMessage.set(
      validationMessage ?? problem?.detail ?? problem?.title ?? DEFAULT_ERROR_MESSAGE,
    );
  }

  private isAuthPageMode(value: unknown): value is AuthPageMode {
    return (
      value === 'confirm-email' ||
      value === 'forgot-password' ||
      value === 'login' ||
      value === 'register' ||
      value === 'reset-password'
    );
  }
}
