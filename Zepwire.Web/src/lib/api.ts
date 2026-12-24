/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */

import * as signalR from '@microsoft/signalr';
import { AdminUser, Asset } from '../types';

export const API_URL = '';

function getFetchOptions(method: string = 'GET', body?: any, isJson: boolean = true): RequestInit {
  const headers: Record<string, string> = {
    'X-Requested-With': 'XMLHttpRequest'
  };
  if (isJson) {
    headers['Content-Type'] = 'application/json';
  }
  const activeOrgId = localStorage.getItem('activeOrgId');
  if (activeOrgId) {
    headers['X-OrganizationId'] = activeOrgId;
  }

  return {
    method,
    headers,
    credentials: 'include', // Important for sending/receiving .NET Auth cookies
    ...(body ? { body: isJson ? JSON.stringify(body) : body } : {})
  };
}

/**
 * Converts a failed fetch Response into a clean Error.
 * Guards against raw HTML error pages (e.g. Cloudflare 504) being shown to users.
 */
async function parseErrorResponse(res: Response, fallbackMessage: string): Promise<never> {
  const errText = await res.text();
  const isHtml = errText.trimStart().startsWith('<');
  if (isHtml) {
    const msg =
      res.status === 504
        ? 'Gateway timeout — the device agent took too long to respond. Ensure the device is online and try again.'
        : res.status === 502
        ? 'Bad gateway — the server could not be reached. Check your network connection.'
        : `Server error (${res.status}). Please try again.`;
    throw new Error(msg);
  }
  throw new Error(errText || fallbackMessage);
}

export const api = {
  // Generic HTTP helpers
  async get(endpoint: string, options?: RequestInit): Promise<Response> {
    const defaultOptions = getFetchOptions('GET');
    return fetch(`${API_URL}${endpoint}`, {
      ...defaultOptions,
      ...options,
      headers: {
        ...(defaultOptions.headers as Record<string, string>),
        ...(options?.headers as Record<string, string>),
      },
    });
  },

  async post(endpoint: string, body?: any, options?: RequestInit): Promise<Response> {
    const defaultOptions = getFetchOptions('POST', body);
    return fetch(`${API_URL}${endpoint}`, {
      ...defaultOptions,
      ...options,
      headers: {
        ...(defaultOptions.headers as Record<string, string>),
        ...(options?.headers as Record<string, string>),
      },
    });
  },

  async put(endpoint: string, body?: any, options?: RequestInit): Promise<Response> {
    const defaultOptions = getFetchOptions('PUT', body);
    return fetch(`${API_URL}${endpoint}`, {
      ...defaultOptions,
      ...options,
      headers: {
        ...(defaultOptions.headers as Record<string, string>),
        ...(options?.headers as Record<string, string>),
      },
    });
  },

  async delete(endpoint: string, options?: RequestInit): Promise<Response> {
    const defaultOptions = getFetchOptions('DELETE');
    return fetch(`${API_URL}${endpoint}`, {
      ...defaultOptions,
      ...options,
      headers: {
        ...(defaultOptions.headers as Record<string, string>),
        ...(options?.headers as Record<string, string>),
      },
    });
  },

  // Auth
  async login(credentials: any) {
    const res = await fetch(`${API_URL}/api/Login`, getFetchOptions('POST', { Email: credentials.email, Password: credentials.password }));

    if (!res.ok) {
      const errorText = await res.text();
      if (errorText.includes("two-factor")) {
        return { requires2fa: true };
      }
      if (res.status === 400) {
        try {
          const parsed = JSON.parse(errorText);
          if (parsed.detail) {
            throw new Error(parsed.detail);
          }
          if (parsed.error) {
            throw new Error(typeof parsed.error === 'string' ? parsed.error : JSON.stringify(parsed.error));
          }
          if (parsed.message) {
            throw new Error(parsed.message);
          }
          if (parsed.title && parsed.title !== 'Bad Request') {
            throw new Error(parsed.title);
          }
        } catch (e: any) {
          if (e.message && !e.message.includes('JSON') && e.message !== errorText) throw e;
        }
        throw new Error("Incorrect email or password. This account does not exist or has been removed.");
      }
      throw new Error(errorText || "Invalid credentials or server error");
    }

    // Check for special handshake responses (requiresAdminApproval / mustChangePassword)
    const contentType = res.headers.get('content-type');
    if (contentType && contentType.includes('application/json')) {
      try {
        const data = await res.json();
        if (data.requiresAdminApproval) {
          return { requiresAdminApproval: true, message: data.message };
        }
        if (data.mustChangePassword) {
          return { 
            mustChangePassword: true, 
            email: data.email, 
            setupToken: data.setupToken, 
            message: data.message 
          };
        }
        if (data.requiresTwoFactorSetup) {
          return {
            requiresTwoFactorSetup: true,
            setupToken: data.setupToken,
            sharedKey: data.sharedKey,
            qrCodeDataUri: data.qrCodeDataUri,
            allowedMethods: data.allowedMethods,
            message: data.message
          };
        }
        if (data.requires2fa) {
          return {
            requires2fa: true,
            enrolledMethods: data.enrolledMethods,
            allowSelfServiceReset: !!data.allowSelfServiceReset
          };
        }
      } catch { /* proceed to normal session establishment */ }
    }

    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);
    localStorage.removeItem('session_login_time');
    this.trackSessionActivity();

    const user = await this.getMe();
    this.scheduleSilentSessionRefresh();
    return {
      token: dummyToken,
      user: user
    };
  },

  trackSessionActivity() {
    if ((window as any)._zepwireActivityTracked) return;
    (window as any)._zepwireActivityTracked = true;
    (window as any)._zepwireLastActivityAt = Date.now();
    const markActive = () => {
      (window as any)._zepwireLastActivityAt = Date.now();
    };
    window.addEventListener('pointerdown', markActive, { passive: true });
    window.addEventListener('keydown', markActive, { passive: true });
  },

  broadcastAuthEvent(event: 'logout') {
    try {
      if (typeof BroadcastChannel !== 'undefined') {
        const ch = new BroadcastChannel('zepwire_auth');
        ch.postMessage({ type: event, ts: Date.now() });
        ch.close();
      }
    } catch {
      // ignore if BroadcastChannel unavailable
    }
  },

  onAuthEvent(handler: (event: 'logout') => void): () => void {
    if (typeof BroadcastChannel === 'undefined') return () => {};
    try {
      const ch = new BroadcastChannel('zepwire_auth');
      const listener = (msg: MessageEvent) => {
        if (msg?.data?.type === 'logout') {
          handler('logout');
        }
      };
      ch.addEventListener('message', listener);
      return () => {
        ch.removeEventListener('message', listener);
        ch.close();
      };
    } catch {
      return () => {};
    }
  },

  scheduleSilentSessionRefresh() {
    if ((window as any)._zepwireRefreshTimer) {
      clearTimeout((window as any)._zepwireRefreshTimer);
    }
    const meta = (window as any)._zepwireSessionMeta as {
      idleTimeoutSeconds?: number;
      absoluteExpiresAt?: string | null;
    } | undefined;
    const idleTimeoutMs = (meta?.idleTimeoutSeconds ?? 1800) * 1000;
    const absoluteExpiresMs = meta?.absoluteExpiresAt ? Date.parse(meta.absoluteExpiresAt) : 0;
    // Ping while active at half the idle window (capped at 10m) so the server sliding cookie stays fresh.
    const checkIntervalMs = Math.min(Math.max(Math.floor(idleTimeoutMs / 2), 60_000), 10 * 60 * 1000);

    (window as any)._zepwireRefreshTimer = setTimeout(async () => {
      const lastActivity = Number((window as any)._zepwireLastActivityAt || Date.now());
      const now = Date.now();

      if (absoluteExpiresMs > 0 && now >= absoluteExpiresMs) {
        this.broadcastAuthEvent('logout');
        return;
      }

      if (now - lastActivity <= idleTimeoutMs) {
        try {
          await this.getMe();
        } catch {
          this.broadcastAuthEvent('logout');
          return;
        }
      }
      this.scheduleSilentSessionRefresh();
    }, checkIntervalMs);
  },

  async completeAdminPasswordSetup(email: string, newPassword: string, setupToken: string) {
    const res = await fetch(`${API_URL}/api/Login/CompleteAdminPasswordSetup`, getFetchOptions('POST', {
      Email: email,
      NewPassword: newPassword,
      SetupToken: setupToken
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to set password.");
    }
    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);
    const user = await this.getMe();
    return {
      token: dummyToken,
      user: user
    };
  },

  async verify2fa(code: string, rememberDevice = false, useRecoveryCode = false) {
    const endpoint = useRecoveryCode ? 'TwoFactorRecoverySignIn' : 'TwoFactorSignIn';
    const res = await fetch(`${API_URL}/api/Login/${endpoint}`, getFetchOptions('POST', { Code: code, RememberDevice: rememberDevice }));

    if (!res.ok) {
      const errorText = await res.text();
      throw new Error(errorText || "Invalid 2FA verification code.");
    }

    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);

    const user = await this.getMe();
    return {
      token: dummyToken,
      user: user
    };
  },

  async completeTwoFactorSetup(setupToken: string, code: string, rememberDevice = false) {
    const res = await fetch(`${API_URL}/api/Login/CompleteTwoFactorSetup`, getFetchOptions('POST', { SetupToken: setupToken, Code: code, RememberDevice: rememberDevice }));

    if (!res.ok) {
      let errorText = await res.text();
      try {
        const parsed = JSON.parse(errorText);
        if (parsed?.message) errorText = parsed.message;
      } catch { /* plain text */ }
      throw new Error(errorText || "Failed to verify 2FA setup code.");
    }

    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);
    localStorage.removeItem('session_login_time');
    this.trackSessionActivity();

    const user = await this.getMe();
    this.scheduleSilentSessionRefresh();
    return {
      token: dummyToken,
      user: user
    };
  },

  async publicRegisterUser(data: { name: string; email: string; password: string; role?: string; isMsp?: boolean }) {
    const res = await fetch(`${API_URL}/api/Login/Register`, getFetchOptions('POST', {
      Name: data.name,
      Email: data.email,
      Password: data.password,
      Role: data.role || 'IT Administrator',
      IsMsp: data.isMsp || false
    }));

    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Registration failed");
    }

    return await res.json();
  },

  async confirmEmail(email: string, token: string) {
    const res = await fetch(`${API_URL}/api/Login/ConfirmEmail`, getFetchOptions('POST', {
      Email: email,
      Token: token
    }));

    if (!res.ok) {
      await parseErrorResponse(res, 'Invalid or expired confirmation token.');
    }

    const contentType = res.headers.get('content-type');
    if (contentType && contentType.includes('application/json')) {
      return await res.json();
    }
    return {};
  },

  async getRegistrationEnabled(): Promise<{ enabled: boolean; allowPublicRegistration: boolean; enableMspFeatures: boolean; messageOfTheDay: string }> {
    try {
      const res = await fetch(`${API_URL}/api/Login/RegistrationEnabled`, getFetchOptions('GET'));
      if (!res.ok) return { enabled: true, allowPublicRegistration: true, enableMspFeatures: false, messageOfTheDay: '' };
      const data = await res.json();
      return {
        enabled: data.enabled ?? true,
        allowPublicRegistration: data.allowPublicRegistration ?? true,
        enableMspFeatures: data.enableMspFeatures ?? false,
        messageOfTheDay: data.messageOfTheDay ?? ''
      };
    } catch {
      return { enabled: true, allowPublicRegistration: true, enableMspFeatures: false, messageOfTheDay: '' };
    }
  },

  async getMotd(): Promise<string> {
    try {
      const res = await fetch(`${API_URL}/api/SystemInfo/Motd`);
      if (res.ok) {
        const data = await res.json();
        return data.message || '';
      }
      return '';
    } catch {
      return '';
    }
  },

  async getServerVersion(): Promise<string> {
    try {
      const res = await fetch(`${API_URL}/api/SystemInfo/Version`);
      if (res.ok) {
        const text = await res.text();
        if (text && text.trim()) return text.trim();
      }
    } catch {
      // ignore
    }
    return '7.8.0';
  },

  async getClientDownloadsVersion(): Promise<string> {
    try {
      const res = await fetch(`${API_URL}/api/ClientDownloads/version`);
      if (res.ok) {
        const data = await res.json();
        if (data?.version) return data.version;
      }
    } catch {
      // ignore
    }
    return this.getServerVersion();
  },

  async logout(options?: { broadcast?: boolean }) {
    localStorage.removeItem('at_auth_token');
    localStorage.removeItem('session_login_time');
    localStorage.removeItem('privacy_accepted');
    localStorage.removeItem('zep_asset_categories');
    localStorage.removeItem('zepwire_recent_assets');
    localStorage.removeItem('zepwire_current_tab');
    localStorage.removeItem('zepwire_selected_asset');
    localStorage.removeItem('activeOrgId');
    try {
      sessionStorage.removeItem('zepwire_current_tab');
      sessionStorage.removeItem('zepwire_selected_asset');
    } catch { /* ignore */ }
    (window as any)._zepwireSessionMeta = undefined;
    if ((window as any)._zepwireRefreshTimer) {
      clearTimeout((window as any)._zepwireRefreshTimer);
    }
    if (options?.broadcast !== false) {
      this.broadcastAuthEvent('logout');
    }
    try {
      await fetch(`${API_URL}/api/Login/Logout`, getFetchOptions('POST'));
    } catch { /* ignore logout errors */ }
  },

  async getMe(): Promise<AdminUser> {
    const res = await fetch(`${API_URL}/api/Login/Me`, getFetchOptions('GET'));
    if (!res.ok) {
      localStorage.removeItem('at_auth_token');
      throw new Error("Not authenticated");
    }
    const data = await res.json();
    const sessionMeta = data.session || data.Session;
    if (sessionMeta) {
      (window as any)._zepwireSessionMeta = {
        idleTimeoutSeconds: sessionMeta.idleTimeoutSeconds ?? sessionMeta.IdleTimeoutSeconds ?? 1800,
        absoluteExpiresAt: sessionMeta.absoluteExpiresAt ?? sessionMeta.AbsoluteExpiresAt ?? null,
      };
    }

    return {
      id: data.id,
      name: data.name,
      email: data.email,
      role: data.role || (data.isServerAdmin ? "IT Administrator" : "Support Technician"),
      avatar: "https://images.unsplash.com/photo-1472099645785-5658abf4ff4e?auto=format&fit=crop&w=256&q=80",
      organizationId: data.organizationId,
      isAdministrator: !!(data.isAdministrator ?? data.IsAdministrator),
      isServerAdmin: !!data.isServerAdmin,
      isRootServerAdmin: !!(data.isRootServerAdmin ?? data.IsRootServerAdmin),
      isMspAccount: data.isMspAccount,
      allowedTabs: data.allowedTabs || [],
      allowedPermissions: data.allowedPermissions || [],
      messageOfTheDay: data.messageOfTheDay || data.MessageOfTheDay || '',
      themeId: data.themeId || data.ThemeId || undefined,
    };
  },


  async getTwoFactorSetup() {
    const res = await fetch(`${API_URL}/api/Login/TwoFactorSetup`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch 2FA setup info");
    return await res.json();
  },

  async enableTwoFactor(code: string) {
    const res = await fetch(`${API_URL}/api/Login/TwoFactorEnable`, getFetchOptions('POST', { Code: code }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to verify 2FA code");
    }
    return await res.json();
  },

  async disableTwoFactor(verification?: { password?: string; code?: string }) {
    const payload = verification
      ? { Password: verification.password, Code: verification.code }
      : undefined;
    const res = await fetch(`${API_URL}/api/Login/TwoFactorDisable`, getFetchOptions('POST', payload));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to disable 2FA");
    }
    return true;
  },

  async generateRecoveryCodes(verification: { password?: string; code?: string }) {
    const res = await fetch(`${API_URL}/api/Login/GenerateRecoveryCodes`, getFetchOptions('POST', {
      Password: verification.password,
      Code: verification.code
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to generate recovery codes");
    }
    return await res.json();
  },

  async getTwoFactorMethods() {
    const res = await fetch(`${API_URL}/api/Login/TwoFactorMethods`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch 2FA methods");
    return await res.json();
  },

  async sendEmailTwoFactorCode(setupToken?: string) {
    const res = await fetch(`${API_URL}/api/Login/SendEmailTwoFactorCode`, getFetchOptions('POST', setupToken ? { SetupToken: setupToken } : {}));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to send Email 2FA code");
    }
    return await res.json();
  },

  async verifyEmailTwoFactor(code: string, options?: { setupToken?: string; rememberDevice?: boolean; enableEmail2fa?: boolean }) {
    const res = await fetch(`${API_URL}/api/Login/VerifyEmailTwoFactor`, getFetchOptions('POST', {
      Code: code,
      SetupToken: options?.setupToken,
      RememberDevice: !!options?.rememberDevice,
      EnableEmail2fa: !!options?.enableEmail2fa
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Invalid or expired Email 2FA code");
    }
    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);
    localStorage.removeItem('session_login_time');
    this.trackSessionActivity();
    const user = await this.getMe();
    this.scheduleSilentSessionRefresh();
    return { token: dummyToken, user };
  },

  async disableEmailTwoFactor() {
    const res = await fetch(`${API_URL}/api/Login/DisableEmailTwoFactor`, getFetchOptions('POST', {}));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to disable Email 2FA");
    }
    return await res.json();
  },

  async registerPasskey(deviceName?: string, setupToken?: string, rememberDevice = false) {
    if (!window.PublicKeyCredential) {
      throw new Error("WebAuthn / Passkeys are not supported in this browser.");
    }
    const b64ToBuf = (b64u: string) => {
      const s = b64u.replace(/-/g, '+').replace(/_/g, '/');
      const pad = s + '='.repeat((4 - (s.length % 4)) % 4);
      const bin = atob(pad);
      const bytes = new Uint8Array(bin.length);
      for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
      return bytes.buffer;
    };
    const bufToB64 = (buf: ArrayBuffer) => {
      const bytes = new Uint8Array(buf);
      let bin = '';
      for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
      return btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    };

    const optRes = await fetch(`${API_URL}/api/Login/PasskeyRegisterOptions`, getFetchOptions('POST', setupToken ? { SetupToken: setupToken } : {}));
    if (!optRes.ok) {
      const errText = await optRes.text();
      throw new Error(errText || "Failed to start passkey registration");
    }
    const opts = await optRes.json();

    const cred = (await navigator.credentials.create({
      publicKey: {
        challenge: b64ToBuf(opts.challenge),
        rp: opts.rp,
        user: {
          id: b64ToBuf(opts.user.id),
          name: opts.user.name,
          displayName: opts.user.displayName
        },
        pubKeyCredParams: opts.pubKeyCredParams,
        excludeCredentials: (opts.excludeCredentials || []).map((c: any) => ({
          type: c.type,
          id: b64ToBuf(c.id)
        })),
        authenticatorSelection: { userVerification: 'preferred' },
        timeout: 60000
      }
    })) as PublicKeyCredential | null;

    if (!cred) throw new Error("Passkey registration was cancelled.");
    const response = cred.response as AuthenticatorAttestationResponse;

    const completeRes = await fetch(`${API_URL}/api/Login/PasskeyRegisterComplete`, getFetchOptions('POST', {
      CredentialId: bufToB64(cred.rawId),
      ClientDataJSON: bufToB64(response.clientDataJSON),
      AttestationObject: bufToB64(response.attestationObject),
      DeviceName: deviceName || 'Passkey / Security Key',
      SetupToken: setupToken,
      RememberDevice: rememberDevice
    }));
    if (!completeRes.ok) {
      const errText = await completeRes.text();
      throw new Error(errText || "Failed to complete passkey registration");
    }
    const data = await completeRes.json();

    if (setupToken) {
      const dummyToken = "zepwire_cookie_active";
      localStorage.setItem('at_auth_token', dummyToken);
      localStorage.setItem('session_login_time', Date.now().toString());
      this.trackSessionActivity();
      const user = await this.getMe();
      this.scheduleSilentSessionRefresh();
      return { ...data, token: dummyToken, user };
    }
    return data;
  },

  async loginWithPasskey(rememberDevice = false) {
    if (!window.PublicKeyCredential) {
      throw new Error("WebAuthn / Passkeys are not supported in this browser.");
    }
    const b64ToBuf = (b64u: string) => {
      const s = b64u.replace(/-/g, '+').replace(/_/g, '/');
      const pad = s + '='.repeat((4 - (s.length % 4)) % 4);
      const bin = atob(pad);
      const bytes = new Uint8Array(bin.length);
      for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
      return bytes.buffer;
    };
    const bufToB64 = (buf: ArrayBuffer) => {
      const bytes = new Uint8Array(buf);
      let bin = '';
      for (let i = 0; i < bytes.length; i++) bin += String.fromCharCode(bytes[i]);
      return btoa(bin).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
    };

    const optRes = await fetch(`${API_URL}/api/Login/PasskeyLoginOptions`, getFetchOptions('POST', {}));
    if (!optRes.ok) {
      const errText = await optRes.text();
      throw new Error(errText || "Failed to start passkey sign-in");
    }
    const opts = await optRes.json();

    const assertion = (await navigator.credentials.get({
      publicKey: {
        challenge: b64ToBuf(opts.challenge),
        rpId: opts.rpId,
        allowCredentials: (opts.allowCredentials || []).map((c: any) => ({
          type: c.type,
          id: b64ToBuf(c.id)
        })),
        userVerification: 'preferred',
        timeout: 60000
      }
    })) as PublicKeyCredential | null;

    if (!assertion) throw new Error("Passkey sign-in was cancelled.");
    const response = assertion.response as AuthenticatorAssertionResponse;

    const completeRes = await fetch(`${API_URL}/api/Login/PasskeyLoginComplete`, getFetchOptions('POST', {
      CredentialId: bufToB64(assertion.rawId),
      ClientDataJSON: bufToB64(response.clientDataJSON),
      AuthenticatorData: bufToB64(response.authenticatorData),
      Signature: bufToB64(response.signature),
      RememberDevice: rememberDevice
    }));
    if (!completeRes.ok) {
      const errText = await completeRes.text();
      throw new Error(errText || "Passkey verification failed");
    }

    const dummyToken = "zepwire_cookie_active";
    localStorage.setItem('at_auth_token', dummyToken);
    localStorage.removeItem('session_login_time');
    this.trackSessionActivity();
    const user = await this.getMe();
    this.scheduleSilentSessionRefresh();
    return { token: dummyToken, user };
  },

  async deletePasskey(credentialId: string) {
    const res = await fetch(`${API_URL}/api/Login/Passkey/${encodeURIComponent(credentialId)}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to remove passkey");
    }
    return await res.json();
  },

  async requestSelfService2FAReset() {
    const res = await fetch(`${API_URL}/api/Login/RequestSelfService2FAReset`, getFetchOptions('POST', {}));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to send self-service 2FA reset code");
    }
    return await res.json();
  },

  async verifySelfService2FAReset(code: string) {
    const res = await fetch(`${API_URL}/api/Login/VerifySelfService2FAReset`, getFetchOptions('POST', { Code: code }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Invalid or expired reset verification code");
    }
    return await res.json();
  },

  // Users
  async getOrgUsersRaw(): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GetOrganizationUsers`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch users");
    const rawData = await res.json();
    return Array.isArray(rawData) ? rawData : (rawData?.$values || []);
  },

  async getUsers(): Promise<AdminUser[]> {
    try {
      const data = await this.getOrgUsersRaw();
      return data.map((u: any) => {
        let role = u.userOptions?.role || u.role;
        if (u.isServerAdmin || u.isRootServerAdmin) {
          role = 'Server Administrator';
        } else if (!role) {
          if (u.isAdministrator) {
            role = 'IT Administrator';
          } else if (u.isL1Technician) {
            role = 'Support Technician';
          } else {
            role = 'System Administrator';
          }
        }
        const firstName = u.userOptions?.firstName ?? undefined;
        const lastName = u.userOptions?.lastName ?? undefined;
        const combinedName = [firstName, lastName].filter(Boolean).join(' ');
        return {
          id: u.id,
          email: u.email,
          name: u.userOptions?.displayName || combinedName || u.email,
          firstName,
          lastName,
          username: u.userName ?? undefined,
          role: role,
          isServerAdmin: !!u.isServerAdmin,
          isRootServerAdmin: !!u.isRootServerAdmin,
          twoFactorEnabled: !!u.twoFactorEnabled
        };
      });
    } catch (e) {
      console.warn("getUsers API failed, falling back:", e);
      return [];
    }
  },

  async resetUserTwoFactor(
    userIdOrEmail: string,
    method?: 'all' | 'totp' | 'email' | 'passkeys' | 'passkey',
    credentialId?: string,
    revokeSessions?: boolean
  ) {
    let endpoint = 'ResetUserTwoFactor';
    if (method === 'totp') endpoint = 'ResetUserTwoFactorTotp';
    else if (method === 'email') endpoint = 'ResetUserTwoFactorEmail';
    else if (method === 'passkey' || method === 'passkeys') endpoint = 'ResetUserTwoFactorPasskeys';

    const params = new URLSearchParams();
    if (credentialId && (method === 'passkey' || method === 'passkeys')) {
      params.set('credentialId', credentialId);
    }
    if (typeof revokeSessions === 'boolean') {
      params.set('revokeSessions', String(revokeSessions));
    }
    const qs = params.toString() ? `?${params.toString()}` : '';
    const res = await fetch(`${API_URL}/api/OrganizationManagement/${endpoint}/${encodeURIComponent(userIdOrEmail)}${qs}`, getFetchOptions('POST'));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to reset two-factor authentication.");
    }
    return await res.json();
  },

  async revokeUserSessions(userIdOrEmail: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/RevokeUserSessions/${encodeURIComponent(userIdOrEmail)}`, getFetchOptions('POST'));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to revoke active sessions.");
    }
    return await res.json();
  },

  async getAuthPolicies() {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/AuthPolicies`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to fetch authentication policies");
    }
    return await res.json();
  },

  async saveAuthPolicy(policy: {
    id?: string;
    name: string;
    description?: string;
    isDefault?: boolean;
    require2FA: boolean;
    allowAuthenticatorApp: boolean;
    allowEmailOtp: boolean;
    allowPasskey: boolean;
    allowSelfService2FAReset: boolean;
    rememberDeviceDays: number;
  }) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/AuthPolicies`, getFetchOptions('POST', policy));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to save authentication policy");
    }
    return await res.json();
  },

  async deleteAuthPolicy(policyId: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/AuthPolicies/${encodeURIComponent(policyId)}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to delete authentication policy");
    }
    return await res.json();
  },

  async getUserAuthPolicy(userIdOrEmail: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/UserAuthPolicy/${encodeURIComponent(userIdOrEmail)}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to fetch user authentication policy");
    }
    return await res.json();
  },

  async assignUserAuthPolicy(userIdOrEmail: string, authPolicyId: string | null) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/UserAuthPolicy/${encodeURIComponent(userIdOrEmail)}`, getFetchOptions('POST', { AuthPolicyId: authPolicyId }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to assign authentication policy");
    }
    return await res.json();
  },

  async registerUser(userData: any) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/RegisterUser`, getFetchOptions('POST', {
      Email: userData.email,
      Password: userData.password,
      Name: userData.name,
      Role: userData.role
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to register user");
    }
    return await res.json();
  },

  async updateUserProfile(payload: {
    userId?: string;
    currentEmail?: string;
    firstName: string;
    lastName: string;
    email: string;
  }) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/UpdateUserProfile`, getFetchOptions('PUT', {
      UserId: payload.userId || '',
      CurrentEmail: payload.currentEmail || '',
      FirstName: payload.firstName,
      LastName: payload.lastName,
      Email: payload.email,
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to update user profile");
    }
    return await res.json();
  },

  async updateUserRole(email: string, newRole: string) {
    window.dispatchEvent(new CustomEvent('zepwire_user_roles_updated', { detail: { email, newRole } }));

    try {
      const users = await this.getOrgUsersRaw();
      const user = users.find((u: any) => u.email.toLowerCase() === email.toLowerCase());
      if (user) {
        const res = await fetch(`${API_URL}/api/OrganizationManagement/UpdateUserRole`, getFetchOptions('PUT', {
          UserId: user.id,
          Role: newRole
        }));
        if (!res.ok) {
          const errText = await res.text();
          throw new Error(errText || "Failed to update user role");
        }
      }
    } catch (e) {
      console.warn("UpdateUserRole API call failed:", e);
      throw e;
    }
    return true;
  },

  async getRolePermissions() {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GetRolePermissions`, getFetchOptions('GET'));
    if (res.ok) {
      const config = await res.json();
      if (config && config.permissions) {
        return config;
      }
    }
    return null;
  },

  async saveRolePermissions(config: any) {
    window.dispatchEvent(new CustomEvent('zepwire_permissions_updated', { detail: config }));
    const res = await fetch(`${API_URL}/api/OrganizationManagement/SaveRolePermissions`, getFetchOptions('POST', config));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to save role permissions");
    }
  },

  // SECURITY: Triggers server-side OTP generation. The OTP is stored in the server
  // cache and NEVER returned to the client. Always shows a generic success message.
  async sendResetOtp(email: string) {
    const res = await fetch(`${API_URL}/api/Login/SendResetOtp`, getFetchOptions('POST', { Email: email }));
    // Always returns 200 server-side (anti-enumeration). We don't throw on error here.
    if (res.status === 429) {
      throw new Error("Too many requests. Please wait before trying again.");
    }
    return true;
  },

  // SECURITY: Validates OTP server-side and resets password atomically.
  // The OTP is consumed immediately upon successful validation (single-use).
  async verifyResetOtp(email: string, otp: string, newPassword: string) {
    const res = await fetch(`${API_URL}/api/Login/VerifyResetOtp`, getFetchOptions('POST', {
      Email: email,
      Otp: otp,
      NewPassword: newPassword
    }));
    if (!res.ok) {
      if (res.status === 429) {
        throw new Error("Too many incorrect attempts. Please request a new code.");
      }
      let errMsg = "Invalid or expired verification code.";
      try {
        const body = await res.json();
        if (body?.error) errMsg = body.error;
      } catch { /* ignore JSON parse failure */ }
      throw new Error(errMsg);
    }
    return await res.json();
  },

  /** @deprecated Admin-only password reset via authenticated session. */
  async updateUserPassword(email: string, newPass: string) {
    const res = await fetch(`${API_URL}/api/Login/ResetPassword`, getFetchOptions('POST', { Email: email, NewPassword: newPass }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to reset password.");
    }
    return await res.json();
  },

  async deleteUser(email: string) {
    const users = await this.getOrgUsersRaw();
    const user = users.find((u: any) => u.email.toLowerCase() === email.toLowerCase());
    if (!user) throw new Error("User not found");
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeleteUser/${user.id}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete user");
    return true;
  },

  async deleteSelfAccount() {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeleteSelfAccount`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to delete account");
    }
    try {
      localStorage.removeItem('at_auth_token');
      localStorage.removeItem('zepwire_role_permissions');
      localStorage.removeItem('zepwire_user_roles');
    } catch { /* ignore */ }
    return true;
  },

  // Team Members
  async getTeamMembers() {
    const res = await fetch(`${API_URL}/api/TeamMembers`, getFetchOptions('GET'));
    if (!res.ok) return [];
    return await res.json();
  },
  async addTeamMember(memberData: any) {
    const res = await fetch(`${API_URL}/api/TeamMembers`, {
      ...getFetchOptions('POST'),
      body: JSON.stringify(memberData)
    });
    if (!res.ok) throw new Error("Failed to add team member");
    return await res.json();
  },

  async getOrgAssetMetadata(): Promise<{ overrides: Record<string, any>; manualAssets: any[]; groups: { id: string; name: string }[] }> {
    try {
      const res = await fetch(`${API_URL}/api/Devices/metadata`, getFetchOptions('GET'));
      if (res.ok) {
        const data = await res.json();
        return {
          overrides: data?.overrides && typeof data.overrides === 'object' ? data.overrides : {},
          manualAssets: Array.isArray(data?.manualAssets) ? data.manualAssets : [],
          groups: Array.isArray(data?.groups) ? data.groups : [],
        };
      }
    } catch {
      return { overrides: {}, manualAssets: [], groups: [] };
    }
    return { overrides: {}, manualAssets: [], groups: [] };
  },

  async saveOrgAssetMetadata(meta: { overrides: Record<string, any>; manualAssets: any[]; groups: { id: string; name: string }[] }) {
    try {
      await fetch(`${API_URL}/api/Devices/metadata`, getFetchOptions('PUT', meta));
    } catch {
      return;
    }
    localStorage.removeItem('zep_asset_overrides');
    localStorage.removeItem('zep_manual_assets');
    localStorage.removeItem('zep_asset_groups');
  },

  async getAssets() {
    const meta = await this.getOrgAssetMetadata();
    const overrides: Record<string, any> = meta.overrides;
    const manualAssets: any[] = meta.manualAssets;
    localStorage.removeItem('zep_asset_overrides');
    localStorage.removeItem('zep_manual_assets');

    let devices: any[] = [];
    try {
      const res = await fetch(`${API_URL}/api/Devices`, getFetchOptions());
      if (!res.ok) throw new Error("Failed to fetch devices");
      const rawData = await res.json();
      devices = Array.isArray(rawData) ? rawData : (rawData?.$values || []);
    } catch (err) {
      console.warn('Failed to fetch real devices, showing manual assets only:', err);
    }

    // Build a set of real device IDs so we can deduplicate
    const realDeviceIds = new Set(devices.map((d: any) => d.id));

    const mappedRealDevices = devices.map((d: any) => {
      const ramGB = d.totalMemory ? Math.round(d.totalMemory) : 0;
      const storageGB = d.totalStorage ? Math.round(d.totalStorage) : 0;
      const ov = overrides[d.id] || {};
      const rawOs = `${ov.os ?? d.osDescription ?? d.platform ?? ''} ${d.manufacturer ?? ''} ${d.deviceModel ?? ''}`.toLowerCase();
      const osCategory = rawOs.includes('mac') || rawOs.includes('darwin') || rawOs.includes('osx') || rawOs.includes('apple')
        ? 'macOS'
        : rawOs.includes('linux') || rawOs.includes('ubuntu') || rawOs.includes('debian') || rawOs.includes('fedora') || rawOs.includes('centos') || rawOs.includes('arch')
          ? 'Linux'
          : 'Windows';

      return {
        id: d.id,
        brandModel: d.alias || ov.brandModel || (d.manufacturer ? `${d.manufacturer} ${d.deviceModel}` : d.deviceModel || d.deviceName || "Unknown Device"),
        specSummary: `${d.osDescription || d.platform}, ${ramGB}GB RAM`,
        serial: ov.serial ?? (d.serialNumber || d.id.substring(0, 8).toUpperCase()),
        status: ov.status ?? 'Available',
        assignedTo: ov.assignedTo ?? (d.currentUser || 'Unassigned'),
        assignedToAvatar: ov.assignedToAvatar,
        category: osCategory,
        group: d.deviceGroup?.name || undefined,
        cpu: d.processorCount ? `${d.processorCount} Cores` : 'Unknown',
        ram: `${ramGB} GB`,
        storage: `${storageGB} GB`,
        display: "N/A",
        macAddress: (d.macAddresses && d.macAddresses.length > 0) ? d.macAddresses[0] : "N/A",
        purchaseDate: ov.purchaseDate ?? (d.lastOnline ? new Date(d.lastOnline).toLocaleDateString() : new Date().toLocaleDateString()),
        warrantyExpiration: ov.warrantyExpiration ?? "N/A",
        cost: ov.cost ?? 0,
        hostname: ov.hostname ?? d.deviceName,
        department: ov.department,
        assignedDate: ov.assignedDate ?? '',
        duration: ov.duration ?? '',
        tags: ov.tags,
        notes: ov.notes,
        lastSeen: d.isOnline ? new Date().toISOString() : (d.lastOnline ? new Date(d.lastOnline).toISOString() : new Date(0).toISOString()),
        os: ov.os ?? d.osDescription ?? d.platform ?? (d.osType || "Unknown"),
        architecture: ov.architecture ?? (d.is64Bit ? "64 bit" : "32 bit"),
        windowsVersion: ov.windowsVersion ?? d.windowsVersion ?? null,
        windowsDisplayVersion: ov.windowsDisplayVersion ?? d.windowsDisplayVersion ?? null,
        windowsInstallationType: ov.windowsInstallationType ?? d.windowsInstallationType ?? null,
        lastUser: ov.lastUser ?? d.currentUser ?? "Unknown",
        domain: ov.domain ?? (d.domainName || "N/A"),
        antivirus: ov.antivirus ?? d.antivirusProduct ?? "Unknown",
        manufacturer: ov.manufacturer ?? (d.manufacturer || "Unknown"),
        model: ov.model ?? (d.deviceModel || "Unknown"),
        motherboard: ov.motherboard ?? d.motherboard ?? "Unknown",
        processor: ov.processor ?? d.processorName ?? "Unknown",
        cores: ov.cores ?? (d.processorCount ? String(d.processorCount) : "N/A"),
        memoryUsable: ov.memoryUsable ?? (d.totalMemory ? `${d.totalMemory.toFixed(1)} GB` : "N/A"),
        bios: ov.bios ?? d.biosVersion ?? "N/A",
        biosReleaseDate: ov.biosReleaseDate ?? d.biosReleaseDate ?? "N/A",
        displayAdapters: ov.displayAdapters ? (Array.isArray(ov.displayAdapters) ? ov.displayAdapters : (typeof ov.displayAdapters === 'string' ? ov.displayAdapters.split(',').map((x: string) => x.trim()) : (d.displayAdapters ? d.displayAdapters.split(',').map((x: string) => x.trim()) : []))) : (d.displayAdapters ? d.displayAdapters.split(',').map((x: string) => x.trim()) : []),
        firewall: ov.firewall ?? d.firewallStatus ?? "N/A",
        netVersion: ov.netVersion ?? d.netVersion ?? "N/A",
        activeServices: ov.activeServices ?? d.activeServices ?? null,
        lastSync: ov.lastSync ?? new Date(d.lastOnline || Date.now()).toISOString(),
        usedMemory: d.usedMemory ?? 0,
        usedStorage: d.usedStorage ?? 0,
        cpuUtilization: d.cpuUtilization ?? 0,
        publicIp: d.publicIP ?? d.publicIp ?? null,
        ip: d.publicIP ?? d.publicIp ?? d.ip ?? null,
        agentVersion: d.agentVersion ?? null,
        drives: d.drives ?? [],
        _isManual: false,
      };
    });

    // Append manual assets (CSV-imported) that don't overlap with real devices
    const mappedManualAssets = manualAssets
      .filter((m: any) => !realDeviceIds.has(m.id))
      .map((m: any) => {
        const ov = overrides[m.id] || {};
        return {
          ...m,
          ...ov,
          _isManual: true,
          // Manual devices are always "Offline" for telemetry since they have no agent
          lastSeen: m.lastSeen || new Date(Date.now() - 90 * 24 * 60 * 60 * 1000).toISOString(),
        };
      });

    return [...mappedRealDevices, ...mappedManualAssets];
  },
  async addAsset(assetData: any) {
    const meta = await this.getOrgAssetMetadata();
    const fullAsset = {
      ...assetData,
      _isManual: true,
      lastSeen: new Date(Date.now() - 90 * 24 * 60 * 60 * 1000).toISOString()
    };
    meta.manualAssets = [...meta.manualAssets.filter((a: any) => a.id !== assetData.id), fullAsset];
    await this.saveOrgAssetMetadata(meta);
    window.dispatchEvent(new CustomEvent('zepwire_assets_updated'));
    window.dispatchEvent(new Event('storage'));

    try {
      const me = await this.getMe();
      const payload = {
        DeviceID: assetData.id,
        DeviceAlias: assetData.brandModel,
        DeviceGroupName: assetData.group,
        OrganizationID: me.organizationId
      };
      const res = await fetch(`${API_URL}/api/Devices`, {
        ...getFetchOptions('POST', payload)
      });
      if (res.ok) {
        return await res.json();
      }
    } catch (e) {
      console.warn("Backend device registration failed (saved locally):", e);
    }
    return fullAsset;
  },
  async updateAsset(id: string, assetData: any) {
    const meta = await this.getOrgAssetMetadata();
    meta.overrides[id] = { ...(meta.overrides[id] || {}), ...assetData };
    await this.saveOrgAssetMetadata(meta);

    if (assetData.brandModel !== undefined || assetData.group !== undefined) {
      try {
        const me = await this.getMe();
        const payload = {
          DeviceID: id,
          DeviceAlias: assetData.brandModel,
          DeviceGroupName: assetData.group,
          OrganizationID: me.organizationId
        };
        const res = await fetch(`${API_URL}/api/Devices`, {
          ...getFetchOptions('PUT', payload)
        });
        if (!res.ok) {
          console.warn('Backend device update failed (non-fatal):', await res.text());
        }
      } catch (err) {
        console.warn('Backend device update error (non-fatal):', err);
      }
    }
    return { id, ...assetData };
  },
  async deleteAsset(id: string) {
    const meta = await this.getOrgAssetMetadata();
    const nextManual = meta.manualAssets.filter((m: any) => m.id !== id);
    if (nextManual.length !== meta.manualAssets.length) {
      meta.manualAssets = nextManual;
      delete meta.overrides[id];
      await this.saveOrgAssetMetadata(meta);
      return true;
    }
    const res = await fetch(`${API_URL}/api/Devices/${id}`, getFetchOptions('DELETE'));
    if (!res.ok && res.status !== 404) {
      return await parseErrorResponse(res, "Failed to delete device");
    }
    if (meta.overrides[id]) {
      delete meta.overrides[id];
      await this.saveOrgAssetMetadata(meta);
    }
    return true;
  },
  async updateDeviceTags(id: string, tags: string) {
    const meta = await this.getOrgAssetMetadata();
    meta.overrides[id] = { ...(meta.overrides[id] || {}), tags };
    await this.saveOrgAssetMetadata(meta);
    try {
      const res = await fetch(`${API_URL}/api/Devices/${id}/Tags`, getFetchOptions('PUT', tags));
      if (!res.ok) console.warn('Backend tags update failed (non-fatal):', await res.text());
    } catch (err) {
      console.warn('Backend tags update error (non-fatal):', err);
    }
    return true;
  },
  async updateDeviceNotes(id: string, notes: string) {
    const meta = await this.getOrgAssetMetadata();
    meta.overrides[id] = { ...(meta.overrides[id] || {}), notes };
    await this.saveOrgAssetMetadata(meta);
    try {
      const res = await fetch(`${API_URL}/api/Devices/${id}/Notes`, getFetchOptions('PUT', notes));
      if (!res.ok) console.warn('Backend notes update failed (non-fatal):', await res.text());
    } catch (err) {
      console.warn('Backend notes update error (non-fatal):', err);
    }
    return true;
  },

  // Scripting / Terminal
  async executeCommand(deviceId: string, shell: string, command: string) {
    const baseOpts = getFetchOptions('POST', undefined, false);
    const res = await fetch(`${API_URL}/api/Scripting/ExecuteCommand/${shell}/${deviceId}`, {
      ...baseOpts,
      headers: {
        ...(baseOpts.headers as Record<string, string>),
        'Content-Type': 'text/plain'
      },
      body: command
    });

    if (!res.ok) {
      throw new Error("Command execution failed. Device might be offline or command timed out.");
    }
    return await res.json(); // returns ScriptResult
  },
  async startTerminalSession(
    onOutputReceived: (text: string, className: string) => void,
    onDataReceived?: (data: string) => void,
    onSessionStarted?: (sessionId: string) => void,
    onSessionEnded?: () => void
  ) {
    const connection = new signalR.HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/viewer`, {
        withCredentials: true
      })
      .configureLogging(signalR.LogLevel.Warning)
      .withAutomaticReconnect()
      .build();

    connection.on("TerminalOutput", (text: string, className: string) => {
      onOutputReceived(text, className || "");
    });

    if (onDataReceived) {
      connection.on("TerminalDataReceived", onDataReceived);
    }
    if (onSessionStarted) {
      connection.on("TerminalSessionStarted", onSessionStarted);
    }
    if (onSessionEnded) {
      connection.on("TerminalSessionEnded", onSessionEnded);
    }

    await connection.start();
    return connection;
  },

  async joinTerminalSession(connection: signalR.HubConnection, deviceId: string) {
    if (connection && connection.state === signalR.HubConnectionState.Connected) {
      try {
        await connection.invoke("JoinTerminalSession", deviceId);
      } catch (err) {
        console.warn("Failed to join terminal session group:", err);
      }
    }
  },

  async leaveTerminalSession(connection: signalR.HubConnection, deviceId: string) {
    if (connection && connection.state === signalR.HubConnectionState.Connected) {
      try {
        await connection.invoke("LeaveTerminalSession", deviceId);
      } catch (err) {
        console.warn("Failed to leave terminal session group:", err);
      }
    }
  },

  async executeCommandSignalR(connection: signalR.HubConnection, deviceId: string, shell: string, command: string) {
    // 0 = PS Core, 1 = WinPS, 2 = Bash, 3 = CMD (Assuming enum mapping based on usual defaults, but let's send string if possible)
    // Actually, ExecuteCommandOnAgent takes a ScriptingShell enum.
    let shellEnum = 3; // CMD
    if (shell === 'PSCore') shellEnum = 0;
    if (shell === 'WinPS') shellEnum = 1;
    if (shell === 'Bash') shellEnum = 2;

    await connection.invoke("ExecuteCommandOnAgent", deviceId, shellEnum, command, true);
  },

  async startInteractiveTerminal(connection: signalR.HubConnection, deviceId: string, shell: string) {
    await connection.invoke("StartInteractiveTerminal", deviceId, shell);
  },

  async sendTerminalInput(connection: signalR.HubConnection, deviceId: string, sessionId: string, base64Data: string) {
    await connection.invoke("SendTerminalInput", deviceId, sessionId, base64Data);
  },

  async resizeTerminal(connection: signalR.HubConnection, deviceId: string, sessionId: string, cols: number, rows: number) {
    await connection.invoke("ResizeTerminal", deviceId, sessionId, cols, rows);
  },

  async stopInteractiveTerminal(connection: signalR.HubConnection, deviceId: string, sessionId: string) {
    if (connection && connection.state === 'Connected') {
      await connection.invoke("StopInteractiveTerminal", deviceId, sessionId);
    }
  },

  // Remote Control
  async startRemoteControl(deviceId: string) {
    const res = await fetch(`${API_URL}/api/RemoteControl/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) {
      throw new Error("Failed to initialize remote control session. Device might be offline.");
    }
    return await res.text(); // returns the URL string
  },

  // Wake Device (Wake-on-LAN via SignalR viewer hub)
  async wakeDevice(connection: any, deviceId: string) {
    // Send WakeDevice request via the existing terminal/viewer hub
    await connection.invoke("WakeDevice", deviceId);
  },

  // Uninstall Agent via SignalR viewer hub
  async uninstallAgent(connection: any, deviceId: string) {
    await connection.invoke("UninstallAgents", [deviceId]);
  },
  // Upload File to Device via REST
  async uploadFileToDevice(deviceId: string, file: File, onProgress?: (pct: number) => void): Promise<string[]> {
    return new Promise<string[]>((resolve, reject) => {
      const formData = new FormData();
      formData.append('files', file);
      formData.append('file', file);
      formData.append('deviceId', deviceId);

      const xhr = new XMLHttpRequest();
      xhr.open('POST', `${API_URL}/api/FileSharing`);
      xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
      const activeOrgId = localStorage.getItem('activeOrgId');
      if (activeOrgId) {
        xhr.setRequestHeader('X-OrganizationId', activeOrgId);
      }
      xhr.withCredentials = true;

      if (onProgress) {
        xhr.upload.addEventListener('progress', (e) => {
          if (e.lengthComputable) {
            onProgress(Math.round((e.loaded / e.total) * 100));
          }
        });
      }

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          try {
            resolve(JSON.parse(xhr.responseText));
          } catch (e) {
            resolve([]);
          }
        } else {
          const errText = xhr.responseText || xhr.statusText || `${xhr.status}`;
          reject(new Error(`Upload failed: ${errText}`));
        }
      };
      xhr.onerror = () => reject(new Error('Network error during file upload'));
      xhr.send(formData);
    });
  },
  async getMaintenanceLogs() {
    const res = await fetch(`${API_URL}/api/MaintenanceLogs`, getFetchOptions('GET'));
    if (!res.ok) return [];
    return await res.json();
  },
  async addMaintenanceLog(logData: any) {
    const res = await fetch(`${API_URL}/api/MaintenanceLogs`, {
      ...getFetchOptions('POST'),
      body: JSON.stringify(logData)
    });
    if (!res.ok) throw new Error("Failed to add maintenance log");
    return await res.json();
  },
  async getCategories(): Promise<{ id: string; name: string }[]> {
    localStorage.removeItem('zep_asset_categories');
    return [
      { id: 'windows', name: 'Windows' },
      { id: 'macos', name: 'macOS' },
      { id: 'linux', name: 'Linux' },
    ];
  },

  async getGroups(): Promise<{ id: string; name: string }[]> {
    const meta = await this.getOrgAssetMetadata();
    localStorage.removeItem('zep_asset_groups');
    return meta.groups;
  },
  async addGroup(data: { name: string }): Promise<{ id: string; name: string }> {
    const meta = await this.getOrgAssetMetadata();
    if (meta.groups.some(g => g.name.toLowerCase() === data.name.toLowerCase())) {
      throw new Error('A group with that name already exists.');
    }
    const newGroup = { id: crypto.randomUUID(), name: data.name };
    meta.groups.push(newGroup);
    await this.saveOrgAssetMetadata(meta);
    return newGroup;
  },
  async updateGroup(id: string, data: { name: string }): Promise<{ id: string; name: string }> {
    const meta = await this.getOrgAssetMetadata();
    const idx = meta.groups.findIndex(g => g.id === id);
    if (idx === -1) throw new Error('Group not found.');
    if (meta.groups.some(g => g.id !== id && g.name.toLowerCase() === data.name.toLowerCase())) {
      throw new Error('A group with that name already exists.');
    }
    meta.groups[idx].name = data.name;
    await this.saveOrgAssetMetadata(meta);
    return meta.groups[idx];
  },
  async deleteGroup(id: string): Promise<boolean> {
    const meta = await this.getOrgAssetMetadata();
    meta.groups = meta.groups.filter(g => g.id !== id);
    await this.saveOrgAssetMetadata(meta);
    return true;
  },

  // Phase 2: Branding
  async getBranding(organizationId: string) {
    try {
      const fetchOpts = getFetchOptions('GET');
      if (organizationId) {
        (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
      }
      const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, fetchOpts);
      if (res.ok) {
        return await res.json();
      }
    } catch { /* ignore */ }
    return { product: "Zepwire", icon: null };
  },
  async updateBranding(organizationId: string, formData: FormData) {
    const fetchOpts = getFetchOptions('POST', formData, false);
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, fetchOpts);
    if (!res.ok) throw new Error("Failed to save branding");
  },
  async resetBranding(organizationId: string) {
    const fetchOpts = getFetchOptions('DELETE');
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/Branding/${encodeURIComponent(organizationId)}`, fetchOpts);
    if (!res.ok) throw new Error("Failed to reset branding");
  },

  // Phase 2: Server Config
  async getServerConfig() {
    const res = await fetch(`${API_URL}/api/ServerConfig`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch server config");
    return await res.json();
  },
  async saveServerConfig(config: any) {
    const res = await fetch(`${API_URL}/api/ServerConfig`, getFetchOptions('POST', config));
    if (!res.ok) throw new Error("Failed to save server config");
  },
  async testSmtpSettings(config: any) {
    const res = await fetch(`${API_URL}/api/ServerConfig/TestSmtp`, getFetchOptions('POST', config));
    if (!res.ok) throw new Error("SMTP test failed");
  },

  // Phase 2: Organization
  async getOrganization(id: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement?_t=${Date.now()}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch organization");
    return await res.json();
  },
  async getRecordings(deviceId?: string) {
    const url = deviceId 
      ? `${API_URL}/api/Recordings?deviceId=${encodeURIComponent(deviceId)}&_t=${Date.now()}`
      : `${API_URL}/api/Recordings?_t=${Date.now()}`;
    const res = await fetch(url, getFetchOptions('GET'));
    if (!res.ok) {
      return await parseErrorResponse(res, "Failed to load session recordings");
    }
    return await res.json();
  },
  async getOrgConfig(orgId?: string) {
    const fetchOpts = getFetchOptions('GET');
    if (orgId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = orgId;
    }
    const res = await fetch(`${API_URL}/api/OrganizationManagement/Config?_t=${Date.now()}`, fetchOpts);
    if (!res.ok) return { allowApiLogin: false, require2FA: false, enforceAttendedAccess: false, remoteControlRequiresAuthentication: true, remoteControlNotifyUser: true, enableRemoteControlRecording: false, recordingRetentionDays: 60, bannedDevices: [] };
    return await res.json();
  },
  async saveOrgConfig(config: any, orgId?: string) {
    const fetchOpts = getFetchOptions('POST', config);
    if (orgId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = orgId;
    }
    const res = await fetch(`${API_URL}/api/OrganizationManagement/Config`, fetchOpts);
    if (!res.ok) return await parseErrorResponse(res, "Failed to save organization config");
    return true;
  },
  async getOrgAgentStats(orgId?: string): Promise<{ totalDevices: number; onlineDevices: number; outdatedDevices: number; currentVersion: string }> {
    const fetchOpts = getFetchOptions('GET');
    if (orgId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = orgId;
    }
    const res = await fetch(`${API_URL}/api/OrganizationManagement/AgentStats?_t=${Date.now()}`, fetchOpts);
    if (!res.ok) return { totalDevices: 0, onlineDevices: 0, outdatedDevices: 0, currentVersion: '1.0' };
    return await res.json();
  },
  async updateOrgOutdatedAgents(orgId?: string): Promise<{ updatedCount: number }> {
    const fetchOpts = getFetchOptions('POST');
    if (orgId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = orgId;
    }
    const res = await fetch(`${API_URL}/api/OrganizationManagement/UpdateOutdatedAgents`, fetchOpts);
    if (!res.ok) return await parseErrorResponse(res, "Failed to trigger agent updates");
    return await res.json();
  },
  async updateOrganizationName(_id: string, name: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/Name`, getFetchOptions('PUT', name));
    if (!res.ok) throw new Error("Failed to update org name");
    return true;
  },
  async getAllOrganizations(): Promise<{ organizations: { id: string; name: string; isDefault: boolean; deviceCount: number; userCount: number }[]; maxOrgCount: number; currentOrgCount: number; isMultiOrgEnabled: boolean }> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/AllOrganizations?_t=${Date.now()}`, getFetchOptions('GET'));
    if (!res.ok) return { organizations: [], maxOrgCount: 1, currentOrgCount: 1, isMultiOrgEnabled: false };
    return await res.json();
  },
  async createOrganization(name: string): Promise<{ id: string; name: string; isDefault: boolean }> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/CreateOrganization`, getFetchOptions('POST', { name }));
    if (!res.ok) return await parseErrorResponse(res, "Failed to create organization");
    return await res.json();
  },
  async deleteOrganization(orgId: string): Promise<boolean> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/${orgId}`, getFetchOptions('DELETE'));
    if (!res.ok) return await parseErrorResponse(res, "Failed to delete organization");
    return true;
  },
  async setOrganizationDefault(isDefault: boolean) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/SetDefault`, getFetchOptions('PUT', isDefault));
    if (!res.ok) throw new Error("Failed to update default status");
    return true;
  },
  async generateInvite(id: string) {
    return new Promise(resolve => setTimeout(() => resolve(`${window.location.origin}/invite?id=${id}-xyz`), 500));
  },

  // Phase 3: API Keys
  async getApiKeys(organizationId?: string) {
    const fetchOpts = getFetchOptions('GET');
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/ApiKeys`, fetchOpts);
    if (!res.ok) {
      if (res.status === 403) return [];
      throw new Error("Failed to fetch API keys");
    }
    return await res.json();
  },
  async createApiKey(name: string, organizationId?: string, scope: number = 1, expiresAt?: string | null) {
    const payload: Record<string, unknown> = { Name: name, Scope: scope };
    if (expiresAt) {
      payload.ExpiresAt = expiresAt;
    }
    const fetchOpts = getFetchOptions('POST', payload);
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/ApiKeys`, fetchOpts);
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to create API key");
    }
    return await res.json(); // returns { Secret, Message }
  },
  async renameApiKey(id: string, newName: string, organizationId?: string) {
    const fetchOpts = getFetchOptions('PUT', { NewName: newName });
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${id}/rename`, fetchOpts);
    if (!res.ok) throw new Error("Failed to rename API key");
    return await res.json();
  },
  async deleteApiKey(id: string, organizationId?: string) {
    const fetchOpts = getFetchOptions('DELETE');
    if (organizationId) {
      (fetchOpts.headers as Record<string, string>)['X-OrganizationId'] = organizationId;
    }
    const res = await fetch(`${API_URL}/api/ApiKeys/${id}`, fetchOpts);
    if (!res.ok) throw new Error("Failed to delete API key");
    return await res.json();
  },

  // Deploy / Custom Binaries
  async uploadCustomBinary(arch: 'x64' | 'x86', file: File) {
    const formData = new FormData();
    formData.append('file', file);
    const res = await fetch(`${API_URL}/api/custom-binaries/win-${arch}/desktop`, getFetchOptions('POST', formData, false));
    if (!res.ok) throw new Error(`Failed to upload ${arch} binary`);
  },

  // Phase 3: Scripts
  async getSavedScripts() {
    const res = await fetch(`${API_URL}/api/ScriptsApi`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch saved scripts");
    return await res.json();
  },
  async getSavedScript(id: string) {
    const res = await fetch(`${API_URL}/api/ScriptsApi/${id}`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch saved script detail");
    return await res.json();
  },
  async saveScript(script: any) {
    const res = await fetch(`${API_URL}/api/ScriptsApi`, getFetchOptions('POST', script));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to save script");
    }
    return await res.json();
  },
  async deleteScript(id: string) {
    const res = await fetch(`${API_URL}/api/ScriptsApi/${id}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete script");
    return await res.json();
  },
  async runScript(scriptId: string, deviceIds: string[], deviceGroupIds: string[], runOnNextConnect: boolean, runAsSystem: boolean = true, viewerConnectionId?: string) {
    const res = await fetch(`${API_URL}/api/ScriptsApi/run`, getFetchOptions('POST', {
      ScriptId: scriptId,
      DeviceIds: deviceIds,
      DeviceGroupIds: deviceGroupIds,
      RunOnNextConnect: runOnNextConnect,
      RunAsSystem: runAsSystem,
      ViewerConnectionId: viewerConnectionId ?? null
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to run script");
    }
    return await res.json();
  },
  async getScriptHistory() {
    const res = await fetch(`${API_URL}/api/ScriptResults/history`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch script history");
    return await res.json();
  },
  async getScriptSchedules() {
    const res = await fetch(`${API_URL}/api/ScriptsApi/schedules`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch script schedules");
    return await res.json();
  },
  async saveScriptSchedule(schedule: any) {
    const res = await fetch(`${API_URL}/api/ScriptsApi/schedules`, getFetchOptions('POST', schedule));
    if (!res.ok) throw new Error("Failed to save schedule");
    return await res.json();
  },
  async deleteScriptSchedule(id: number) {
    const res = await fetch(`${API_URL}/api/ScriptsApi/schedules/${id}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete schedule");
    return await res.json();
  },
  async getScriptDeviceGroups() {
    const res = await fetch(`${API_URL}/api/ScriptsApi/device-groups`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch device groups");
    return await res.json();
  },
  async getScriptDevices() {
    const res = await fetch(`${API_URL}/api/ScriptsApi/devices`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch devices for scripting");
    return await res.json();
  },

  // Phase 3: Server Logs
  async queryServerLogs(fromDate: string, toDate: string, messageFilter?: string, logLevel?: string) {
    const query = new URLSearchParams({
      fromDate,
      toDate,
      ...(messageFilter ? { messageFilter } : {}),
      ...(logLevel ? { logLevel } : {})
    });
    const res = await fetch(`${API_URL}/api/ServerLogs/Query?${query.toString()}`, getFetchOptions());
    if (!res.ok) throw new Error("Failed to fetch server logs");
    return await res.json(); // string[]
  },
  async clearServerLogs() {
    const res = await fetch(`${API_URL}/api/ServerLogs/Clear`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to clear server logs");
    return await res.json();
  },

  // ── User Options / Command Shortcuts ─────────────────────────────────────
  async getUserOptions() {
    const res = await fetch(`${API_URL}/api/UserOptions`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch user options");
    return await res.json();
  },
  async updateUserOptions(options: {
    displayName?: string;
    phoneNumber?: string;
    commandModeShortcutPSCore?: string;
    commandModeShortcutWinPS?: string;
    commandModeShortcutCMD?: string;
    commandModeShortcutBash?: string;
    themeId?: string;
  }) {
    const res = await fetch(`${API_URL}/api/UserOptions`, getFetchOptions('POST', options));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to update user options");
    }
    return true;
  },

  async getEnrollmentTokens() {
    const res = await fetch(`${API_URL}/api/Devices/enrollment-tokens`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to fetch enrollment tokens");
    }
    return await res.json();
  },
  async createEnrollmentToken(payload: { label: string; defaultDeviceGroupId?: string; expiresAt?: string; maxUses?: number | null }) {
    const res = await fetch(`${API_URL}/api/Devices/enrollment-tokens`, getFetchOptions('POST', payload));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to create enrollment token");
    }
    return await res.json();
  },
  async revokeEnrollmentToken(tokenId: string) {
    const res = await fetch(`${API_URL}/api/Devices/enrollment-tokens/${encodeURIComponent(tokenId)}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to revoke enrollment token");
    }
    return await res.json();
  },
  async deleteEnrollmentToken(tokenId: string) {
    const res = await fetch(`${API_URL}/api/Devices/enrollment-tokens/${encodeURIComponent(tokenId)}/permanent`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to delete enrollment token");
    }
    return await res.json();
  },
  async revealEnrollmentToken(tokenId: string): Promise<{ token: string }> {
    const res = await fetch(`${API_URL}/api/Devices/enrollment-tokens/${encodeURIComponent(tokenId)}/reveal`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to reveal enrollment token");
    }
    return await res.json();
  },
  async getPendingEnrollments() {
    const res = await fetch(`${API_URL}/api/Devices/pending-enrollments`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to fetch pending enrollments");
    }
    return await res.json();
  },
  async approvePendingEnrollment(id: string) {
    const res = await fetch(`${API_URL}/api/Devices/pending-enrollments/${encodeURIComponent(id)}/approve`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to approve pending enrollment");
    }
    return await res.json();
  },
  async dismissPendingEnrollment(id: string) {
    const res = await fetch(`${API_URL}/api/Devices/pending-enrollments/${encodeURIComponent(id)}/dismiss`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to dismiss pending enrollment");
    }
    return true;
  },

  // ── Phase 1.2: Device Tags & Notes (persisted via asset overrides) ──────────
  async getDeviceDetails(deviceId: string) {
    const res = await fetch(`${API_URL}/api/Devices/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch device details");
    return await res.json();
  },
  async getDeviceRemoteLogs(deviceId: string): Promise<string[]> {
    const res = await fetch(`${API_URL}/api/DeviceLogs/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch device remote logs");
    return await res.json();
  },
  async deleteDeviceRemoteLogs(deviceId: string) {
    const res = await fetch(`${API_URL}/api/DeviceLogs/${deviceId}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete device remote logs");
    return true;
  },
  async getDeviceScriptHistory(deviceId: string): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/ScriptResults?deviceId=${encodeURIComponent(deviceId)}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch device script history");
    return await res.json();
  },

  // ── Phase 1.3 & 1.4: Device Groups + User-Group Assignment ──────────────
  async getDeviceGroupsForOrg(): Promise<{ id: string; name: string }[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeviceGroup?_t=${Date.now()}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch device groups");
    const data = await res.json();
    const arr = Array.isArray(data) ? data : (data.$values || []);
    return arr.map((x: any) => ({
      id: x.id || x.ID,
      name: x.name || x.Name
    }));
  },
  async createDeviceGroup(name: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeviceGroup`, getFetchOptions('POST', { Name: name }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to create device group");
    }
    return await res.json();
  },
  async deleteDeviceGroup(id: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeviceGroup`, getFetchOptions('DELETE', id));
    if (!res.ok) throw new Error("Failed to delete device group");
    return true;
  },
  async setUserDeviceGroups(userId: string, groupIds: string[]) {
    const currentGroups = await this.getUserDeviceGroups(userId);
    const toAdd = groupIds.filter(id => !currentGroups.includes(id));
    const toRemove = currentGroups.filter(id => !groupIds.includes(id));

    for (const groupId of toAdd) {
      const res = await fetch(`${API_URL}/api/OrganizationManagement/DeviceGroup/${groupId}/Users/`, getFetchOptions('POST', userId));
      if (!res.ok) throw new Error("Failed to assign device group to user");
    }
    for (const groupId of toRemove) {
      const res = await fetch(`${API_URL}/api/OrganizationManagement/DeviceGroup/${groupId}/Users/`, getFetchOptions('DELETE', userId));
      if (!res.ok) throw new Error("Failed to remove device group from user");
    }
    return true;
  },
  async getUserDeviceGroups(userId: string): Promise<string[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/UserDeviceGroups/${userId}`, getFetchOptions('GET'));
    if (!res.ok) return [];
    return await res.json();
  },

  // ── Phase 1.4: Org Users + Invitations (real API) ────────────────────
  async getOrgUsers(): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GetOrganizationUsers`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch org users");
    return await res.json();
  },
  async setOrgUserIsAdmin(userId: string, isAdmin: boolean) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/ChangeIsAdmin/${userId}`, getFetchOptions('POST', isAdmin));
    if (!res.ok) throw new Error("Failed to update admin status");
    return true;
  },
  async resetOrgUserPassword(userId: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GenerateResetUrl/${userId}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to reset user password");
    return true;
  },
  async deleteOrgUser(userId: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeleteUser/${userId}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete user");
    return true;
  },
  async getOrgInvites(): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GetPendingInvitations`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch invitations");
    return await res.json();
  },
  async sendOrgInvite(email: string, isAdmin: boolean) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/SendInvite`, getFetchOptions('POST', { InvitedUser: email, IsAdmin: isAdmin }));
    if (!res.ok) throw new Error("Failed to send invitation");
    return await res.json();
  },
  async deleteOrgInvite(inviteId: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/DeleteInvite/${inviteId}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete invitation");
    return true;
  },

  // ── Phase 1.5: Server Admins + Stats ──────────────────────────────────
  async getServerAdmins(): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/ServerConfig/Admins`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch server administrators");
    return await res.json();
  },
  async createServerAdmin(email: string, name: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/ServerConfig/CreateAdmin`, getFetchOptions('POST', { Email: email, Name: name }));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to invite server admin");
    }
    return await res.json();
  },
  async regenerateAdminOtp(userId: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/ServerConfig/RegenerateAdminOtp/${userId}`, getFetchOptions('POST'));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to regenerate OTP");
    }
    return await res.json();
  },
  async approveServerAdmin(userId: string): Promise<boolean> {
    const res = await fetch(`${API_URL}/api/ServerConfig/ApproveAdmin/${userId}`, getFetchOptions('POST'));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to approve server admin");
    }
    return true;
  },
  async deleteServerAdmin(userId: string): Promise<boolean> {
    const res = await fetch(`${API_URL}/api/ServerConfig/DeleteAdmin/${userId}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const err = await res.text();
      throw new Error(err || "Failed to delete server admin");
    }
    return true;
  },
  async getAllUsersForAdmin(): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/GetAllUsers`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to fetch all users");
    return await res.json();
  },
  async setServerAdmin(userId: string, isServerAdmin: boolean) {
    const res = await fetch(`${API_URL}/api/ServerConfig/SetIsServerAdmin`, getFetchOptions('PUT', { UserId: userId, IsServerAdmin: isServerAdmin }));
    if (!res.ok) throw new Error("Failed to update server admin status");
    return true;
  },
  async getServerStats(): Promise<{ devicesOnline: number; devicesOutdated: number; devicesTotal: number; activeUsers: number }> {
    const res = await fetch(`${API_URL}/api/ServerConfig/Stats`, getFetchOptions('GET'));
    if (!res.ok) {
      throw new Error(`Stats API returned ${res.status}`);
    }
    return await res.json();
  },
  async getServerTenantsDirectory(): Promise<{
    totalOrganizations: number;
    totalRootOrganizations: number;
    totalMspProviders: number;
    totalSingleTenants: number;
    totalChildOrganizations: number;
    totalDevices: number;
    totalUsers: number;
    tenants: {
      id: string;
      name: string;
      isDefault: boolean;
      isMspAccount: boolean;
      subscriptionLicense: string;
      deviceCount: number;
      userCount: number;
      primaryAdminEmail: string;
      childWorkspaces: {
        id: string;
        name: string;
        deviceCount: number;
        userCount: number;
      }[];
    }[];
  }> {
    const res = await fetch(`${API_URL}/api/ServerConfig/TenantsDirectory`, getFetchOptions('GET'));
    if (!res.ok) {
      throw new Error(`TenantsDirectory API returned ${res.status}`);
    }
    return await res.json();
  },
  async updateAllOutdatedDevices() {
    const res = await fetch(`${API_URL}/api/ServerConfig/UpdateAllOutdated`, getFetchOptions('POST'));
    if (!res.ok) throw new Error("Failed to trigger device updates");
    return true;
  },

  // ── Phase 4: Invites / Join Organization ─────────────────────────────
  async joinOrganization(inviteId: string) {
    const res = await fetch(`${API_URL}/api/OrganizationManagement/Join/${inviteId}`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || "Failed to join organization");
    }
    return await res.json();
  },

  // ── Webhooks ─────────────────────────────────────────────────────────
  async getWebhooks() {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Webhook/${orgId}`, getFetchOptions('GET'));
    if (!res.ok) {
      if (res.status === 403) return [];
      throw new Error("Failed to get webhooks");
    }
    return await res.json();
  },
  async createWebhook(webhook: any) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Webhook/${orgId}`, getFetchOptions('POST', webhook));
    if (!res.ok) throw new Error("Failed to create webhook");
    return await res.json();
  },
  async deleteWebhook(webhookId: string) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Webhook/${orgId}/${webhookId}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete webhook");
    return true;
  },

  // ── Auto-Remediation ───────────────────────────────────────────────────
  async getRemediationPolicies() {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Remediation/${orgId}`, getFetchOptions('GET'));
    if (!res.ok) {
      if (res.status === 403) return [];
      throw new Error("Failed to get remediation policies");
    }
    return await res.json();
  },
  async createRemediationPolicy(policy: any) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Remediation/${orgId}`, getFetchOptions('POST', policy));
    if (!res.ok) throw new Error("Failed to create remediation policy");
    return await res.json();
  },
  async deleteRemediationPolicy(policyId: string) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Remediation/${orgId}/${policyId}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete remediation policy");
    return true;
  },

  // ── Patch Management ───────────────────────────────────────────────────
  async getDevicePatches() {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Patch/${orgId}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to get device patches");
    return await res.json();
  },
  async triggerPatchUpgrade(deviceId: string) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Patch/${orgId}/upgrade/${deviceId}`, getFetchOptions('POST'));
    if (!res.ok) {
      const errData = await res.json().catch(() => null);
      throw new Error(errData?.message || errData?.Message || "Failed to trigger upgrade");
    }
    return await res.json();
  },
  async getPatchUpgradeProgress(deviceId: string) {
    const orgId = localStorage.getItem('activeOrgId') || (await this.getMe())?.organizationId || '0';
    const res = await fetch(`${API_URL}/api/Patch/${orgId}/progress/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) return { status: 'Idle', percent: 0, active: false };
    return await res.json();
  },
  async getDevicePatchHistory(deviceId: string) {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Patch/${orgId}/device/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error("Failed to get device patch history");
    return await res.json();
  },
  async triggerSinglePatchUpgrade(deviceId: string, patchId: string, patchType: string = 'Application') {
    const me = await this.getMe();
    const orgId = localStorage.getItem('activeOrgId') || me.organizationId;
    const res = await fetch(`${API_URL}/api/Patch/${orgId}/upgrade-app/${deviceId}`, getFetchOptions('POST', JSON.stringify({ patchId, patchType })));
    if (!res.ok) {
      const errData = await res.json().catch(() => null);
      throw new Error(errData?.message || errData?.Message || "Failed to trigger single patch upgrade");
    }
    return await res.json();
  },

  // ── Activities & Maintenance ───────────────────────────────────────────
  async getActivities(userOnly: boolean = false) {
    const res = await fetch(`${API_URL}/api/Activities?userOnly=${userOnly}&t=${Date.now()}`, getFetchOptions('GET'));
    if (!res.ok) return [];
    return await res.json();
  },
  async deleteLogsBefore(dateString: string) {
    const res = await fetch(`${API_URL}/api/Activities/Before?date=${encodeURIComponent(dateString)}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error("Failed to delete old logs");
    return await res.json();
  },
  async addActivity(activityData: any) {
    try {
      const activeOrgId = localStorage.getItem('activeOrgId');
      const enrichedData = {
        type: activityData?.type || 'maintenance',
        text: activityData?.text || 'System Activity',
        entityName: activityData?.entityName || 'System',
        statusLabel: activityData?.statusLabel || 'Logged',
        timeAgo: activityData?.timeAgo || 'Just now',
        ...activityData,
        organizationID: activityData?.organizationID || activeOrgId || 'auto'
      };
      const res = await fetch(`${API_URL}/api/Activities`, {
        ...getFetchOptions('POST'),
        body: JSON.stringify(enrichedData)
      });
      if (!res.ok) {
        console.warn("Failed to record activity log on server, status:", res.status);
        return false;
      }
      return await res.json();
    } catch (e) {
      console.warn("Failed to send activity log:", e);
      return false;
    }
  },

  // ── Self Service Apps ───────────────────────────────────────────────────
  async getSelfServiceApps(deviceId?: string, organizationId?: string): Promise<any[]> {
    const queryParams = new URLSearchParams();
    if (deviceId) queryParams.set('deviceId', deviceId);
    if (organizationId) queryParams.set('organizationId', organizationId);
    const queryString = queryParams.toString();
    const url = `${API_URL}/api/SelfServiceApps${queryString ? '?' + queryString : ''}`;
    const res = await fetch(url, getFetchOptions('GET'));
    if (!res.ok) {
      if (res.status === 403) return [];
      throw new Error('Failed to fetch self service apps');
    }
    const data = await res.json();
    return Array.isArray(data) ? data : (data.$values || []);
  },

  async addSelfServiceApp(app: {
    name: string;
    description: string;
    downloadUrl: string;
    category?: string | null;
    uninstallPath?: string | null;
    uninstallArguments?: string | null;
    targetGroupId?: string | null;
    targetOS?: string | null;
    targetArchitecture?: string | null;
    organizationID?: string | null;
    sha256Hash?: string | null;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceApps`, getFetchOptions('POST', app));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to add self service app');
    }
    return await res.json();
  },

  async updateSelfServiceApp(id: string, app: {
    name: string;
    description: string;
    downloadUrl: string;
    category?: string | null;
    uninstallPath?: string | null;
    uninstallArguments?: string | null;
    targetGroupId?: string | null;
    targetOS?: string | null;
    targetArchitecture?: string | null;
    organizationID?: string | null;
    sha256Hash?: string | null;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceApps/${id}`, getFetchOptions('PUT', app));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to update self service app');
    }
    return await res.json();
  },

  async deleteSelfServiceApp(id: string): Promise<boolean> {
    const res = await fetch(`${API_URL}/api/SelfServiceApps/${id}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to delete self service app');
    }
    return true;
  },

  async uploadSelfServiceInstaller(file: File, onProgress?: (pct: number) => void): Promise<{ downloadUrl: string; sha256Hash: string }> {
    return new Promise<{ downloadUrl: string; sha256Hash: string }>((resolve, reject) => {
      const formData = new FormData();
      formData.append('file', file);

      const xhr = new XMLHttpRequest();
      xhr.open('POST', `${API_URL}/api/SelfServiceApps/upload`);
      xhr.withCredentials = true;
      xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');

      if (onProgress) {
        xhr.upload.addEventListener('progress', (e) => {
          if (e.lengthComputable) {
            onProgress(Math.round((e.loaded / e.total) * 100));
          }
        });
      }

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          try {
            const result = JSON.parse(xhr.responseText);
            resolve({
              downloadUrl: result.downloadUrl || result.DownloadUrl || (typeof result === 'string' ? result : ''),
              sha256Hash: result.sha256Hash || result.SHA256Hash || ''
            });
          } catch {
            reject(new Error('Invalid response from upload endpoint'));
          }
        } else {
          reject(new Error(xhr.responseText || `Upload failed: ${xhr.statusText || xhr.status}`));
        }
      };
      xhr.onerror = () => reject(new Error('Network error during installer upload'));
      xhr.send(formData);
    });
  },

  async getSoftwareTemplates(params: { q?: string; platform?: string; page?: number; pageSize?: number }): Promise<{
    items: Array<{
      id: string;
      source: string;
      name: string;
      token?: string;
      description: string;
      version: string;
      platform: string;
      architecture: string;
      category: string;
      downloadUrl: string;
      sha256Hash?: string;
      homepage?: string;
      iconUrl?: string;
    }>;
    total: number;
    page: number;
    pageSize: number;
    status: {
      totalCount: number;
      macCount: number;
      windowsCount: number;
      linuxCount: number;
      isSyncing: boolean;
      lastSyncedAtUtc?: string;
      lastError?: string;
    };
  }> {
    const qs = new URLSearchParams();
    if (params.q) qs.set('q', params.q);
    if (params.platform) qs.set('platform', params.platform);
    qs.set('page', String(params.page ?? 1));
    qs.set('pageSize', String(params.pageSize ?? 24));
    const res = await fetch(`${API_URL}/api/SoftwareTemplates?${qs.toString()}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load software templates');
    return res.json();
  },

  async syncSoftwareTemplates(): Promise<{
    totalCount: number;
    macCount: number;
    windowsCount: number;
    linuxCount: number;
    isSyncing: boolean;
    lastSyncedAtUtc?: string;
    lastError?: string;
  }> {
    const res = await fetch(`${API_URL}/api/SoftwareTemplates/sync`, getFetchOptions('POST'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to sync software templates');
    return res.json();
  },

  async publishSoftwareTemplate(templateId: string, targetGroupId?: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/SoftwareTemplates/publish`, getFetchOptions('POST', {
      templateId,
      targetGroupId: targetGroupId || undefined,
    }));
    if (!res.ok) {
      const text = await res.text();
      try {
        const parsed = JSON.parse(text);
        throw new Error(parsed.message || text || 'Failed to publish template');
      } catch {
        throw new Error(text || 'Failed to publish template');
      }
    }
    return res.json();
  },

  async getSelfServiceHistory(status = 'All', limit = 200): Promise<any[]> {
    const qs = new URLSearchParams({ status, limit: String(limit) });
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/history?${qs.toString()}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load deployment history');
    return res.json();
  },

  async getSelfServiceApprovals(status = 'All'): Promise<any[]> {
    const qs = new URLSearchParams({ status });
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/approvals?${qs.toString()}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load approval requests');
    return res.json();
  },

  async approveSelfServiceRequest(id: string, note?: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/approvals/${encodeURIComponent(id)}/approve`, getFetchOptions('POST', { note }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to approve request');
    return res.json();
  },

  async denySelfServiceRequest(id: string, note?: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/approvals/${encodeURIComponent(id)}/deny`, getFetchOptions('POST', { note }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to deny request');
    return res.json();
  },

  async getSelfServiceApprovalPolicies(): Promise<{ approvalRequiredAppIds: string[] }> {
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/policies`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load approval policies');
    return res.json();
  },

  async toggleSelfServiceApprovalPolicy(appId: string, requiresApproval: boolean): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/policies/toggle`, getFetchOptions('POST', { appId, requiresApproval }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to update approval policy');
    return res.json();
  },

  async getSelfServiceFeatured(): Promise<{
    featuredAppIds: string[];
    autoRotateSeconds: number;
    badgeText?: string;
    gradientStart?: string;
    gradientEnd?: string;
    backgroundImageUrl?: string | null;
    customBanners?: Array<{
      id: string;
      badgeText: string;
      title: string;
      subtitle: string;
      buttonText?: string | null;
      actionUrl?: string | null;
      gradientStart?: string | null;
      gradientEnd?: string | null;
      backgroundImageUrl?: string | null;
    }>;
  }> {
    const res = await fetch(`${API_URL}/api/SelfServiceApps/featured`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load featured showcase');
    return res.json();
  },

  async saveSelfServiceFeatured(payload: {
    featuredAppIds: string[];
    autoRotateSeconds: number;
    badgeText?: string;
    gradientStart?: string;
    gradientEnd?: string;
    backgroundImageUrl?: string | null;
    customBanners?: Array<{
      id: string;
      badgeText: string;
      title: string;
      subtitle: string;
      buttonText?: string | null;
      actionUrl?: string | null;
      gradientStart?: string | null;
      gradientEnd?: string | null;
      backgroundImageUrl?: string | null;
    }>;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/featured`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to save featured showcase');
    return res.json();
  },

  async uploadFeaturedBackground(file: File): Promise<{ backgroundImageUrl: string }> {
    const formData = new FormData();
    formData.append('file', file);
    const res = await fetch(`${API_URL}/api/SelfServiceWorkflow/featured/background`, {
      method: 'POST',
      credentials: 'include',
      headers: { 'X-Requested-With': 'XMLHttpRequest' },
      body: formData,
    });
    if (!res.ok) throw new Error(await res.text() || 'Failed to upload background image');
    return res.json();
  },

  async installSelfServiceApp(deviceId: string, appName: string, downloadUrl: string): Promise<void> {
    const absoluteUrl = downloadUrl.startsWith('/')
      ? `${window.location.origin}${downloadUrl}`
      : downloadUrl;
    const res = await fetch(`${API_URL}/api/SelfServiceApps/install`, getFetchOptions('POST', {
      DeviceId: deviceId,
      Name: appName,
      DownloadUrl: absoluteUrl,
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to trigger self service installation');
    }
  },

  async uninstallSelfServiceApp(deviceId: string, appName: string, uninstallPath: string, uninstallArguments?: string): Promise<void> {
    const res = await fetch(`${API_URL}/api/SelfServiceApps/uninstall`, getFetchOptions('POST', {
      DeviceId: deviceId,
      Name: appName,
      UninstallPath: uninstallPath,
      UninstallArguments: uninstallArguments || '',
    }));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to trigger self service uninstallation');
    }
  },

  // ── Apple MDM ───────────────────────────────────────────────────────────
  async getMdmConfig(organizationId?: string): Promise<any> {
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_URL}/api/Mdm/config${query}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load MDM configuration');
    return await res.json();
  },

  async uploadMdmPushCert(file: File, password: string, organizationId?: string): Promise<any> {
    const formData = new FormData();
    formData.append('file', file);
    formData.append('password', password);
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const opts = getFetchOptions('POST');
    delete (opts.headers as any)['Content-Type'];
    const res = await fetch(`${API_URL}/api/Mdm/config/push-cert${query}`, {
      ...opts,
      body: formData,
    });
    if (!res.ok) throw new Error(await res.text() || 'Failed to upload APNs push certificate');
    return await res.json();
  },

  async getMdmDevices(organizationId?: string): Promise<any[]> {
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_URL}/api/Mdm/devices${query}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load MDM devices');
    const data = await res.json();
    return Array.isArray(data) ? data : (data.$values || []);
  },

  async getMdmDeviceCommands(udid: string): Promise<any[]> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/commands`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to load MDM command history');
    const data = await res.json();
    return Array.isArray(data) ? data : (data.$values || []);
  },

  async pushMdmPppc(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-pppc`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push PPPC permissions');
    return await res.json();
  },

  async pushMdmFileVault(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-filevault`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push FileVault policy');
    return await res.json();
  },

  async pushMdmCustomProfile(udid: string, file: File): Promise<any> {
    const formData = new FormData();
    formData.append('file', file);
    const opts = getFetchOptions('POST');
    delete (opts.headers as any)['Content-Type'];
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-custom-profile`, {
      ...opts,
      body: formData,
    });
    if (!res.ok) throw new Error(await res.text() || 'Failed to push custom profile');
    return await res.json();
  },

  async syncMdmDevice(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/sync`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to sync MDM device');
    return await res.json();
  },

  async lockMdmDevice(udid: string, pin: string, message?: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/lock`, getFetchOptions('POST', { Pin: pin, Message: message || '' }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to lock MDM device');
    return await res.json();
  },

  async restartMdmDevice(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/restart`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to restart MDM device');
    return await res.json();
  },

  async eraseMdmDevice(udid: string, pin: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/erase`, getFetchOptions('POST', { Pin: pin }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to erase MDM device');
    return await res.json();
  },

  async disenrollMdmDevice(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/disenroll`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to disenroll MDM device');
    return await res.json();
  },

  async deleteMdmDevice(udid: string): Promise<void> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to delete MDM device record');
  },

  async updateMdmSettings(autoPushPppcOnEnroll: boolean, organizationId?: string): Promise<any> {
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_URL}/api/Mdm/config/settings${query}`, getFetchOptions('POST', { AutoPushPppcOnEnroll: autoPushPppcOnEnroll }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to update MDM settings');
    return await res.json();
  },

  async refreshMdmProfiles(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/refresh-profiles`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to refresh installed profiles');
    return await res.json();
  },

  async removeMdmProfile(udid: string, identifier: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/remove-profile`, getFetchOptions('POST', { Identifier: identifier }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to remove profile');
    return await res.json();
  },

  async checkMdmUpdates(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/check-updates`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to check macOS updates');
    return await res.json();
  },

  async installMdmUpdates(udid: string, productKey?: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/install-updates`, getFetchOptions('POST', { ProductKey: productKey || '' }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to schedule macOS updates');
    return await res.json();
  },

  async pushMdmSecurityPolicy(udid: string, policy: {
    enableFirewall: boolean;
    enableStealthMode: boolean;
    enforceGatekeeper: boolean;
    minPasscodeLength: number;
    maxInactivityMinutes: number;
    lockAgentLoginItem: boolean;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-security`, getFetchOptions('POST', policy));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push security policy');
    return await res.json();
  },

  async pushMdmRestrictions(udid: string, policy: {
    allowAirDrop: boolean;
    allowCloudDocumentSync: boolean;
    allowCamera: boolean;
    allowSafariAutoFill: boolean;
    osUpdateDeferralDays: number;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-restrictions`, getFetchOptions('POST', policy));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push restrictions policy');
    return await res.json();
  },

  async pushMdmWifi(udid: string, wifi: {
    ssid: string;
    encryptionType: string;
    password: string;
    autoJoin: boolean;
    isHidden: boolean;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-wifi`, getFetchOptions('POST', wifi));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push Wi-Fi profile');
    return await res.json();
  },

  async getMdmTemplates(organizationId?: string): Promise<any[]> {
    const query = organizationId ? `?organizationId=${encodeURIComponent(organizationId)}` : '';
    const res = await fetch(`${API_URL}/api/Mdm/templates${query}`, getFetchOptions('GET'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to fetch MDM policy templates');
    return await res.json();
  },

  async createMdmTemplate(template: {
    name: string;
    policyType: string;
    payloadJson: string;
    autoApplyOnEnroll: boolean;
    organizationId?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/templates`, getFetchOptions('POST', template));
    if (!res.ok) throw new Error(await res.text() || 'Failed to create MDM policy template');
    return await res.json();
  },

  async updateMdmTemplate(id: string, template: {
    name?: string;
    policyType?: string;
    payloadJson?: string;
    autoApplyOnEnroll: boolean;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/templates/${encodeURIComponent(id)}`, getFetchOptions('PUT', template));
    if (!res.ok) throw new Error(await res.text() || 'Failed to update MDM policy template');
    return await res.json();
  },

  async deleteMdmTemplate(id: string): Promise<void> {
    const res = await fetch(`${API_URL}/api/Mdm/templates/${encodeURIComponent(id)}`, getFetchOptions('DELETE'));
    if (!res.ok) throw new Error(await res.text() || 'Failed to delete MDM policy template');
  },

  async deployMdmTemplate(id: string, udids: string[]): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/templates/${encodeURIComponent(id)}/deploy`, getFetchOptions('POST', { udids }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to deploy MDM policy template');
    return await res.json();
  },

  async bulkMdmAction(udids: string[], action: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/bulk`, getFetchOptions('POST', { udids, action }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to run bulk MDM action');
    return await res.json();
  },

  async installMdmApp(payload: {
    udids: string[];
    pkgUrl: string;
    title?: string;
    bundleId?: string;
    bundleVersion?: string;
    sha256?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/install-app`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to queue InstallApplication');
    return await res.json();
  },

  async refreshMdmUsers(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/refresh-users`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to refresh local users');
    return await res.json();
  },

  async unlockMdmUser(udid: string, userName: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/unlock-user`, getFetchOptions('POST', { userName }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to unlock user account');
    return await res.json();
  },

  async createMdmLocalUser(udid: string, payload: {
    userName: string;
    fullName: string;
    password: string;
    isAdmin: boolean;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/create-user`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to create local user');
    return await res.json();
  },

  async resetMdmUserPassword(udid: string, payload: {
    userName: string;
    newPassword: string;
    adminUser?: string;
    adminPassword?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/reset-password`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to reset user password');
    return await res.json();
  },

  async refreshMdmApps(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/refresh-apps`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to query installed applications');
    return await res.json();
  },

  async removeMdmApp(udid: string, identifier: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/remove-app`, getFetchOptions('POST', { identifier }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to remove application');
    return await res.json();
  },

  async refreshMdmCerts(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/refresh-certs`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to query installed certificates');
    return await res.json();
  },

  async shutdownMdmDevice(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/shutdown`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to queue shutdown command');
    return await res.json();
  },

  async getMdmActivationLockBypass(udid: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/activation-lock-bypass`, getFetchOptions('POST', {}));
    if (!res.ok) throw new Error(await res.text() || 'Failed to request activation lock bypass code');
    return await res.json();
  },

  async pushMdmVpn(udid: string, payload: {
    name: string;
    serverAddress: string;
    remoteIdentifier: string;
    localIdentifier?: string;
    sharedSecret?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-vpn`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push VPN profile');
    return await res.json();
  },

  async pushMdmProxy(udid: string, payload: {
    proxyType: 'Manual' | 'Auto';
    proxyServer?: string;
    proxyPort?: number;
    pacUrl?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/push-proxy`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to push HTTP proxy profile');
    return await res.json();
  },

  async updateMdmUserRole(udid: string, userName: string, makeAdmin: boolean): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/user-role`, getFetchOptions('POST', { userName, makeAdmin }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to update user group');
    return await res.json();
  },

  async renameMdmUser(udid: string, payload: {
    oldUserName: string;
    newUserName?: string;
    newFullName?: string;
  }): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/rename-user`, getFetchOptions('POST', payload));
    if (!res.ok) throw new Error(await res.text() || 'Failed to rename user');
    return await res.json();
  },

  async deleteMdmUser(udid: string, userName: string): Promise<any> {
    const res = await fetch(`${API_URL}/api/Mdm/devices/${encodeURIComponent(udid)}/delete-user`, getFetchOptions('POST', { userName }));
    if (!res.ok) throw new Error(await res.text() || 'Failed to delete user');
    return await res.json();
  },

  async getServices(deviceId: string, signal?: AbortSignal): Promise<any[]> {
    const options = { ...getFetchOptions('GET'), ...(signal ? { signal } : {}) };
    const res = await fetch(`${API_URL}/api/Services/${deviceId}`, options);
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have administrator permissions to access services.');
      }
      if (res.status === 504) {
        throw new Error('Request timed out waiting for agent response');
      }
      return await parseErrorResponse(res, 'Failed to retrieve services');
    }
    return await res.json();
  },
  async controlService(deviceId: string, serviceName: string, action: string, startupType?: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Services/${deviceId}/control`, getFetchOptions('POST', {
      ServiceName: serviceName,
      Action: action,
      StartupType: startupType
    }));
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have administrator permissions to control services.');
      }
      return await parseErrorResponse(res, 'Failed to control service');
    }
    return await res.json();
  },

  async getFleetSoftware(forceRefresh: boolean = false, signal?: AbortSignal): Promise<any[]> {
    const options = { ...getFetchOptions('GET'), ...(signal ? { signal } : {}) };
    const url = `${API_URL}/api/Software/fleet${forceRefresh ? '?refresh=true' : ''}`;
    const res = await fetch(url, options);
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to access installed software.');
      }
      return await parseErrorResponse(res, 'Failed to retrieve fleet software inventory');
    }
    return await res.json();
  },

  async getSoftware(deviceId: string, forceRefresh: boolean = false, signal?: AbortSignal): Promise<any[]> {
    const options = { ...getFetchOptions('GET'), ...(signal ? { signal } : {}) };
    const url = `${API_URL}/api/Software/${deviceId}${forceRefresh ? '?refresh=true' : ''}`;
    const res = await fetch(url, options);
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to access installed software.');
      }
      if (res.status === 504) {
        throw new Error('Request timed out waiting for agent response');
      }
      return await parseErrorResponse(res, 'Failed to retrieve installed software');
    }
    return await res.json();
  },

  async uninstallSoftware(deviceId: string, name: string, uninstallString?: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Software/${deviceId}/uninstall`, getFetchOptions('POST', {
      Name: name,
      UninstallString: uninstallString
    }));
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to uninstall software.');
      }
      return await parseErrorResponse(res, 'Failed to initiate uninstallation');
    }
    return await res.json();
  },

  async getProcesses(deviceId: string, signal?: AbortSignal): Promise<any[]> {
    const options = { ...getFetchOptions('GET'), ...(signal ? { signal } : {}) };
    const res = await fetch(`${API_URL}/api/Processes/${deviceId}`, options);
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to view processes.');
      }
      if (res.status === 504) {
        throw new Error('Request timed out waiting for agent process response');
      }
      return await parseErrorResponse(res, 'Failed to retrieve processes');
    }
    const contentType = res.headers.get('content-type') || '';
    if (!contentType.includes('application/json')) {
      const text = await res.text();
      if (text.trim().startsWith('<!DOCTYPE') || text.trim().startsWith('<html')) {
        throw new Error('Processes API endpoint not reachable. Please restart the backend server (dotnet run) to register new controllers.');
      }
      throw new Error(text || 'Failed to parse processes response');
    }
    return await res.json();
  },

  async killProcess(deviceId: string, processId: number, processName?: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Processes/${deviceId}/kill`, getFetchOptions('POST', {
      ProcessId: processId,
      ProcessName: processName
    }));
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to terminate processes.');
      }
      return await parseErrorResponse(res, 'Failed to terminate process');
    }
    return await res.json();
  },

  // Remote Registry Editor API
  async getRegistryKey(deviceId: string, keyPath: string = '', signal?: AbortSignal): Promise<{ keyPath: string; subKeys: string[]; values: any[]; error?: string }> {
    const url = keyPath ? `${API_URL}/api/Registry/${deviceId}?keyPath=${encodeURIComponent(keyPath)}` : `${API_URL}/api/Registry/${deviceId}`;
    const options = { ...getFetchOptions('GET'), ...(signal ? { signal } : {}) };
    const res = await fetch(url, options);
    if (!res.ok) {
      if (res.status === 401) {
        throw new Error('Unauthorized: Your session may have expired. Please refresh and log in again.');
      }
      if (res.status === 403) {
        throw new Error('Forbidden: You do not have permissions to view the registry.');
      }
      if (res.status === 504) {
        throw new Error('Request timed out waiting for agent registry response');
      }
      return await parseErrorResponse(res, 'Failed to retrieve registry key');
    }
    const contentType = res.headers.get('content-type') || '';
    if (!contentType.includes('application/json')) {
      const text = await res.text();
      if (text.trim().startsWith('<!DOCTYPE') || text.trim().startsWith('<html')) {
        throw new Error('Registry API endpoint not reachable. Please restart the backend server (dotnet run) to register new controllers.');
      }
      throw new Error(text || 'Failed to parse registry response');
    }
    return await res.json();
  },

  async createRegistryKey(deviceId: string, parentPath: string, keyName: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Registry/${deviceId}/create-key`, getFetchOptions('POST', {
      ParentPath: parentPath,
      KeyName: keyName
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to modify the registry.');
      return await parseErrorResponse(res, 'Failed to create registry key');
    }
    return await res.json();
  },

  async deleteRegistryKey(deviceId: string, keyPath: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Registry/${deviceId}/delete-key`, getFetchOptions('POST', {
      KeyPath: keyPath
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to modify the registry.');
      return await parseErrorResponse(res, 'Failed to delete registry key');
    }
    return await res.json();
  },

  async setRegistryValue(deviceId: string, keyPath: string, valueName: string, valueType: string, valueData: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Registry/${deviceId}/set-value`, getFetchOptions('POST', {
      KeyPath: keyPath,
      ValueName: valueName,
      ValueType: valueType,
      ValueData: valueData
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to modify the registry.');
      return await parseErrorResponse(res, 'Failed to save registry value');
    }
    return await res.json();
  },

  async deleteRegistryValue(deviceId: string, keyPath: string, valueName: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/Registry/${deviceId}/delete-value`, getFetchOptions('POST', {
      KeyPath: keyPath,
      ValueName: valueName
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to modify the registry.');
      return await parseErrorResponse(res, 'Failed to delete registry value');
    }
    return await res.json();
  },

  // Remote File Manager API
  async getRemoteDirectory(deviceId: string, path?: string): Promise<{ currentPath: string; items: any[] }> {
    const url = path ? `${API_URL}/api/FileManager/${deviceId}?path=${encodeURIComponent(path)}` : `${API_URL}/api/FileManager/${deviceId}`;
    const res = await fetch(url, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch directory contents');
    }
    return await res.json();
  },

  async deleteRemoteItem(deviceId: string, path: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}?path=${encodeURIComponent(path)}`, getFetchOptions('DELETE'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to delete remote item');
    }
    return await res.json();
  },

  downloadRemoteFile(deviceId: string, path: string, onProgress?: (e: ProgressEvent) => void): Promise<void> {
    return new Promise((resolve, reject) => {
      const xhr = new XMLHttpRequest();
      xhr.open('GET', `${API_URL}/api/FileManager/${deviceId}/download?path=${encodeURIComponent(path)}`, true);
      xhr.withCredentials = true;
      xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
      const activeOrgId = localStorage.getItem('activeOrgId');
      if (activeOrgId) {
        xhr.setRequestHeader('X-OrganizationId', activeOrgId);
      }
      xhr.responseType = 'blob';

      if (onProgress) {
        xhr.onprogress = onProgress;
      }

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          const blob = xhr.response;
          const fileName = path.split(/[/\\]/).pop() || 'downloaded_file';
          const url = window.URL.createObjectURL(blob);
          const a = document.createElement('a');
          a.href = url;
          a.download = fileName;
          document.body.appendChild(a);
          a.click();
          window.URL.revokeObjectURL(url);
          document.body.removeChild(a);
          resolve();
        } else {
          const reader = new FileReader();
          reader.onload = () => reject(new Error((reader.result as string) || 'Failed to download remote file'));
          reader.onerror = () => reject(new Error('Failed to download remote file'));
          reader.readAsText(xhr.response);
        }
      };

      xhr.onerror = () => reject(new Error('Network error during download'));
      xhr.send();
    });
  },

  uploadRemoteFile(deviceId: string, targetPath: string, file: File, onProgress?: (e: ProgressEvent) => void): Promise<any> {
    return new Promise((resolve, reject) => {
      const formData = new FormData();
      formData.append('file', file);
      formData.append('targetDirectory', targetPath);

      const xhr = new XMLHttpRequest();
      xhr.open('POST', `${API_URL}/api/FileManager/${deviceId}/upload`, true);
      xhr.withCredentials = true;
      xhr.setRequestHeader('X-Requested-With', 'XMLHttpRequest');
      const activeOrgId = localStorage.getItem('activeOrgId');
      if (activeOrgId) {
        xhr.setRequestHeader('X-OrganizationId', activeOrgId);
      }

      if (onProgress) {
        xhr.upload.onprogress = onProgress;
      }

      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          try {
            resolve(JSON.parse(xhr.responseText));
          } catch {
            resolve(xhr.responseText);
          }
        } else {
          reject(new Error(xhr.responseText || 'Failed to upload file to remote device'));
        }
      };

      xhr.onerror = () => reject(new Error('Network error during upload'));
      xhr.send(formData);
    });
  },

  async renameRemoteItem(deviceId: string, path: string, newName: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}/rename?path=${encodeURIComponent(path)}&newName=${encodeURIComponent(newName)}`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to rename item');
    }
    return await res.json();
  },

  async moveRemoteItem(deviceId: string, sourcePath: string, destPath: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}/move?sourcePath=${encodeURIComponent(sourcePath)}&destPath=${encodeURIComponent(destPath)}`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to move item');
    }
    return await res.json();
  },

  async copyRemoteItem(deviceId: string, sourcePath: string, destPath: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}/copy?sourcePath=${encodeURIComponent(sourcePath)}&destPath=${encodeURIComponent(destPath)}`, getFetchOptions('POST'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to copy item');
    }
    return await res.json();
  },

  async createRemoteDirectory(deviceId: string, path: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}/create-directory?path=${encodeURIComponent(path)}`, getFetchOptions('POST'));
    if (!res.ok) return parseErrorResponse(res, 'Failed to create directory');
    return await res.json();
  },

  async createRemoteFile(deviceId: string, path: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/FileManager/${deviceId}/create-file?path=${encodeURIComponent(path)}`, getFetchOptions('POST'));
    if (!res.ok) return parseErrorResponse(res, 'Failed to create file');
    return await res.json();
  },

  // Event Viewer API
  async getEventLogs(deviceId: string, channel: string = 'System', level?: string, max: number = 100, query?: string): Promise<{ channel: string; count: number; logs: any[]; error?: string }> {
    const params = new URLSearchParams();
    if (channel) params.append('channel', channel);
    if (level && level !== 'All') params.append('level', level);
    if (max) params.append('max', max.toString());
    if (query) params.append('query', query);

    const res = await fetch(`${API_URL}/api/EventLogs/${deviceId}?${params.toString()}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch event logs');
    }
    return await res.json();
  },

  async clearEventLog(deviceId: string, channel: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/EventLogs/${deviceId}/clear`, getFetchOptions('POST', {
      Channel: channel
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to clear event logs.');
      return await parseErrorResponse(res, 'Failed to clear event log');
    }
    return await res.json();
  },

  // Scheduled Tasks API
  async getScheduledTasks(deviceId: string, folder: string = '\\'): Promise<{ folder: string; count: number; tasks: any[]; error?: string }> {
    const res = await fetch(`${API_URL}/api/ScheduledTasks/${deviceId}?folder=${encodeURIComponent(folder)}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch scheduled tasks');
    }
    return await res.json();
  },

  async runScheduledTask(deviceId: string, taskPath: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/ScheduledTasks/${deviceId}/run`, getFetchOptions('POST', {
      TaskPath: taskPath
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to run scheduled tasks.');
      return await parseErrorResponse(res, 'Failed to run scheduled task');
    }
    return await res.json();
  },

  async setScheduledTaskState(deviceId: string, taskPath: string, enable: boolean): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/ScheduledTasks/${deviceId}/state`, getFetchOptions('POST', {
      TaskPath: taskPath,
      Enable: enable
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to modify scheduled tasks.');
      return await parseErrorResponse(res, 'Failed to update scheduled task state');
    }
    return await res.json();
  },

  async deleteScheduledTask(deviceId: string, taskPath: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/ScheduledTasks/${deviceId}/delete`, getFetchOptions('POST', {
      TaskPath: taskPath
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to delete scheduled tasks.');
      return await parseErrorResponse(res, 'Failed to delete scheduled task');
    }
    return await res.json();
  },

  async createScheduledTask(deviceId: string, taskData: { taskName: string; actionPath: string; arguments?: string; triggerType?: string; startTime?: string; runAsSystem?: boolean }): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/ScheduledTasks/${deviceId}/create`, getFetchOptions('POST', {
      TaskName: taskData.taskName,
      ActionPath: taskData.actionPath,
      Arguments: taskData.arguments,
      TriggerType: taskData.triggerType || 'DAILY',
      StartTime: taskData.startTime || '00:00',
      RunAsSystem: taskData.runAsSystem ?? true
    }));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to create scheduled tasks.');
      return await parseErrorResponse(res, 'Failed to create scheduled task');
    }
    return await res.json();
  },

  // Hardware Health & Telemetry API
  async getHardwareHealth(deviceId: string): Promise<{ battery?: any; disks?: any[]; thermals?: any[]; error?: string }> {
    const res = await fetch(`${API_URL}/api/HardwareHealth/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch hardware health telemetry');
    }
    return await res.json();
  },

  // Security Posture & BitLocker API
  async getSecurityPosture(deviceId: string): Promise<{ score?: number; volumes?: any[]; antivirus?: any[]; firewall?: any[]; hardwareSecurity?: any; error?: string }> {
    const res = await fetch(`${API_URL}/api/SecurityAudit/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch security posture');
    }
    return await res.json();
  },

  async getBitLockerRecoveryKey(deviceId: string, drive: string = 'C:'): Promise<{ success: boolean; drive: string; keyId?: string; recoveryKey?: string; retrievedAt?: string; error?: string }> {
    const res = await fetch(`${API_URL}/api/SecurityAudit/${deviceId}/recovery-key?drive=${encodeURIComponent(drive)}`, getFetchOptions('GET'));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to access BitLocker recovery keys.');
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch recovery key');
    }
    return await res.json();
  },

  // Live Network & Port Diagnostics API
  async getNetworkDiagnostics(deviceId: string): Promise<{ adapters?: any[]; sockets?: any[]; totalSockets?: number; timestamp?: string; error?: string }> {
    const res = await fetch(`${API_URL}/api/NetworkDiag/${deviceId}`, getFetchOptions('GET'));
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to fetch network diagnostics');
    }
    return await res.json();
  },

  async flushDnsCache(deviceId: string): Promise<{ success: boolean; message: string }> {
    const res = await fetch(`${API_URL}/api/NetworkDiag/${deviceId}/flush-dns`, getFetchOptions('POST'));
    if (!res.ok) {
      if (res.status === 403) throw new Error('Forbidden: You do not have permissions to flush DNS cache.');
      const errText = await res.text();
      throw new Error(errText || 'Failed to flush DNS cache');
    }
    return await res.json();
  },

  async runPing(deviceId: string, targetHost: string, count: number = 4): Promise<{ success: boolean; target: string; output: string[] }> {
    const res = await fetch(`${API_URL}/api/NetworkDiag/${deviceId}/ping`, {
      ...getFetchOptions('POST'),
      body: JSON.stringify({ targetHost, count })
    });
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to execute ping');
    }
    return await res.json();
  },

  async runTraceroute(deviceId: string, targetHost: string): Promise<{ success: boolean; target: string; output: string[] }> {
    const res = await fetch(`${API_URL}/api/NetworkDiag/${deviceId}/traceroute`, {
      ...getFetchOptions('POST'),
      body: JSON.stringify({ targetHost })
    });
    if (!res.ok) {
      const errText = await res.text();
      throw new Error(errText || 'Failed to execute traceroute');
    }
    return await res.json();
  },
};
