export interface GoogleAuthorizationCodeResult {
  readonly code?: string;
  readonly error?: string;
}

/** Popup failures reported by Google Identity Services, outside the normal callback. */
export interface GoogleCodeClientError {
  readonly type: string;
  readonly message?: string;
}

export interface GoogleCodeClientConfig {
  readonly client_id: string;
  readonly scope: string;
  readonly ux_mode?: 'popup' | 'redirect';
  readonly callback: (response: GoogleAuthorizationCodeResult) => void;
  /**
   * Called when the popup could not open or was closed before the person chose an account
   * (`popup_failed_to_open`, `popup_closed`). Without it the pending request never settles.
   */
  readonly error_callback?: (error: GoogleCodeClientError) => void;
}

export interface GoogleCodeClient {
  requestCode(): void;
}

export interface GoogleOAuth2 {
  initCodeClient(config: GoogleCodeClientConfig): GoogleCodeClient;
}

export interface GoogleIdentityGlobal {
  readonly accounts: {
    readonly oauth2: GoogleOAuth2;
  };
}

declare global {
  interface Window {
    google?: GoogleIdentityGlobal;
  }
}
