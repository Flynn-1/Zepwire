/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
/* eslint-disable @typescript-eslint/no-explicit-any */
/* eslint-disable @typescript-eslint/no-unused-vars */






/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */

import React, { useState, useEffect, useRef } from 'react';
import { Building2, Globe, Terminal } from 'lucide-react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import AnnouncementBanner from './AnnouncementBanner';

interface LoginViewProps {
  onLoginSuccess: (user: AdminUser) => void;
  existingUsers: Array<{ email: string; password?: string; name: string; avatar?: string; role?: string }>;
  onRegisterUser: (user: { email: string; password?: string; name: string; role: string }) => void;
  isMspPortal?: boolean;
  onTogglePortalType?: (isMsp: boolean) => void;
}

type AuthMode = 'login' | 'register' | 'forgot' | 'otp' | 'login-2fa' | 'setup-2fa' | 'reset-2fa';

interface TerminalLine {
  text: string;
  type: 'info' | 'success' | 'warning' | 'error';
  time: string;
}

export default function LoginView({
  onLoginSuccess,
  existingUsers,
  onRegisterUser,
  isMspPortal = false,
  onTogglePortalType
}: LoginViewProps) {
  const [mode, setMode] = useState<AuthMode>('login');
  const [enableMspFeatures, setEnableMspFeatures] = useState<boolean>(false);
  const [serverMotd, setServerMotd] = useState<string>('');
  const [mspMode, setMspMode] = useState<boolean>(isMspPortal || window.location.hash.startsWith('#/msp'));
  const [isInitialSetup, setIsInitialSetup] = useState<boolean>(false);

  // Probe server configuration for registration and MSP features
  useEffect(() => {
    api.getRegistrationEnabled().then((res: any) => {
      setEnableMspFeatures(res.enableMspFeatures ?? true);
      if (res.messageOfTheDay) {
        setServerMotd(res.messageOfTheDay);
      }
      if (res.isInitialSetup) {
        setIsInitialSetup(true);
        setMode('register');
      }
      if (res.enableMspFeatures === false) {
        setMspMode(false);
        if (window.location.hash.startsWith('#/msp')) {
          window.location.hash = '#/login';
          onTogglePortalType?.(false);
        }
      }
    }).catch(() => { });
  }, [onTogglePortalType]);

  // Inputs
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [name, setName] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');

  // OTP states — NOTE: OTP is never stored or displayed client-side.
  // The server generates and validates the OTP securely.
  const [otpSentEmail, setOtpSentEmail] = useState('');
  const [enteredOtp, setEnteredOtp] = useState('');
  const [otpError, setOtpError] = useState('');

  // Server Admin 1-Time Password Handshake States
  const [requiresAdminApprovalNotice, setRequiresAdminApprovalNotice] = useState<string | null>(null);
  const [mustSetPermanentPassword, setMustSetPermanentPassword] = useState(false);
  const [setupEmail, setSetupEmail] = useState('');
  const [setupToken, setSetupToken] = useState('');
  const [permPassword, setPermPassword] = useState('');
  const [confirmPermPassword, setConfirmPermPassword] = useState('');

  // Mandatory 2FA Enrollment & Trusted Device States
  const [twoFactorSetupData, setTwoFactorSetupData] = useState<{
    setupToken: string;
    sharedKey: string;
    qrCodeDataUri: string;
    allowedMethods?: { authenticatorApp: boolean; emailOtp: boolean; passkey: boolean };
    message?: string;
  } | null>(null);
  const [setup2faCode, setSetup2faCode] = useState('');
  const [copiedSetupKey, setCopiedSetupKey] = useState(false);
  const [rememberDevice, setRememberDevice] = useState(false);
  const [useRecoveryCode, setUseRecoveryCode] = useState(false);
  const [setupMethod, setSetupMethod] = useState<'totp' | 'email' | 'passkey'>('totp');
  const [login2faMethod, setLogin2faMethod] = useState<'totp' | 'email' | 'passkey'>('totp');
  const [enrolled2faMethods, setEnrolled2faMethods] = useState<{ authenticatorApp: boolean; emailOtp: boolean; passkey: boolean }>({
    authenticatorApp: true,
    emailOtp: false,
    passkey: false
  });
  const [allowSelfServiceReset, setAllowSelfServiceReset] = useState(false);
  const [email2faCodeSent, setEmail2faCodeSent] = useState(false);
  const [passkeyDeviceName, setPasskeyDeviceName] = useState('');
  const [reset2faCode, setReset2faCode] = useState('');

  // UI state Helpers
  const [showPassword, setShowPassword] = useState(false);
  const [showNewPassword, setShowNewPassword] = useState(false);
  const [errorMessage, setErrorMessage] = useState('');
  const [successMessage, setSuccessMessage] = useState('');
  const [loading, setLoading] = useState(false);

  // Live clock state
  const [liveTime, setLiveTime] = useState('--:--:--');

  // Terminal log animation state
  const [terminalLines, setTerminalLines] = useState<TerminalLine[]>([]);
  const terminalEndRef = useRef<HTMLDivElement>(null);

  const allowedRoles = [
    'IT Administrator',
    'Support Technician',
    'System Administrator',
    'Network Engineer',
    'IT Security Specialist',
    'Server Administrator',
    'Root Server Administrator'
  ];

  // Clock effect
  useEffect(() => {
    const updateClock = () => {
      const now = new Date();
      setLiveTime(now.toLocaleTimeString('en-US', { hour12: false }));
    };
    updateClock();
    const interval = setInterval(updateClock, 1000);
    return () => clearInterval(interval);
  }, []);

  // Terminal Boot Sequence Effect
  useEffect(() => {
    let active = true;
    const runSequence = async () => {
      let coreVersion = '7.8.0';
      try {
        const ver = await api.getServerVersion();
        if (ver) coreVersion = ver.replace(/^v/, '');
      } catch (err) {
        void err;
      }

      const bootSequence = [
        { text: `Initializing Zepwire Core v${coreVersion}...`, delay: 200, type: 'info' },
        { text: "Establishing secure TLS 1.3 tunnel...", delay: 300, type: 'info' },
        { text: "[OK] Connection secured.", delay: 200, type: 'success' },
        { text: "Loading organizational policies...", delay: 300, type: 'info' },
        { text: "[OK] Policies verified.", delay: 200, type: 'success' },
        { text: "Checking node distribution health...", delay: 400, type: 'info' },
        { text: "[OK] 0 nodes offline. 12 total active.", delay: 200, type: 'success' },
        { text: "Awaiting administrator credentials...", delay: 300, type: 'warning' }
      ] as const;

      setTerminalLines([]);
      for (const step of bootSequence) {
        if (!active) break;
        await new Promise(resolve => setTimeout(resolve, step.delay));
        const timeStr = new Date().toLocaleTimeString('en-US', { hour12: false });
        setTerminalLines(prev => [...prev, { text: step.text, type: step.type, time: timeStr }]);
      }
    };

    runSequence();
    return () => {
      active = false;
    };
  }, []);

  // Auto-scroll terminal
  useEffect(() => {
    terminalEndRef.current?.scrollIntoView({ behavior: 'smooth' });
  }, [terminalLines]);

  const addTerminalLine = (text: string, type: TerminalLine['type']) => {
    const timeStr = new Date().toLocaleTimeString('en-US', { hour12: false });
    setTerminalLines(prev => [...prev, { text, type, time: timeStr }]);
  };

  const clearMessages = () => {
    setErrorMessage('');
    setSuccessMessage('');
    setOtpError('');
    setRequiresAdminApprovalNotice(null);
  };

  const handleLoginSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();
    setLoading(true);
    addTerminalLine(`POST /auth/admin/verify (attempt: ${email})`, 'info');

    try {
      const data = await api.login({ email, password });

      if (data.requires2fa) {
        const methods = data.enrolledMethods || { authenticatorApp: true, emailOtp: false, passkey: false };
        setEnrolled2faMethods(methods);
        setAllowSelfServiceReset(!!data.allowSelfServiceReset);
        setLogin2faMethod(methods.authenticatorApp ? 'totp' : methods.emailOtp ? 'email' : 'passkey');
        setUseRecoveryCode(false);
        setEmail2faCodeSent(false);
        setEnteredOtp('');
        setMode('login-2fa');
        setLoading(false);
        addTerminalLine("[MFA REQUIRED] Two-factor verification pending.", 'warning');
        return;
      }

      if (data.requiresAdminApproval) {
        setRequiresAdminApprovalNotice(data.message || 'Temporary credentials verified. Awaiting authorization approval from the primary Server Administrator.');
        addTerminalLine("[APPROVAL PENDING] 1-Time credentials verified. Awaiting Server Administrator authorization.", 'warning');
        setLoading(false);
        return;
      }

      if (data.mustChangePassword) {
        setMustSetPermanentPassword(true);
        setSetupEmail(data.email || email);
        setSetupToken(data.setupToken || '');
        addTerminalLine("[INITIAL SETUP] Temporary credentials verified. Permanent password setup required.", 'info');
        setLoading(false);
        return;
      }

      if (data.requiresTwoFactorSetup) {
        const allowed = data.allowedMethods || { authenticatorApp: true, emailOtp: true, passkey: true };
        setTwoFactorSetupData({
          setupToken: data.setupToken,
          sharedKey: data.sharedKey,
          qrCodeDataUri: data.qrCodeDataUri,
          allowedMethods: allowed,
          message: data.message,
        });
        setSetupMethod(allowed.authenticatorApp ? 'totp' : allowed.emailOtp ? 'email' : 'passkey');
        setEmail2faCodeSent(false);
        setSetup2faCode('');
        setPasskeyDeviceName('');
        setCopiedSetupKey(false);
        setMode('setup-2fa');
        addTerminalLine("[MFA ENROLLMENT REQUIRED] Two-factor authentication setup required by policy.", 'warning');
        setLoading(false);
        return;
      }

      const userRoleStr = data.user.role || '';
      const isITTeam = allowedRoles.includes(userRoleStr) ||
        data.user.isServerAdmin ||
        userRoleStr.toLowerCase().includes('it ') ||
        userRoleStr.toLowerCase().includes('technician') ||
        userRoleStr.toLowerCase().includes('admin') ||
        userRoleStr.toLowerCase().includes('engineer');

      if (!isITTeam) {
        api.logout();
        setErrorMessage('Access Denied: This system portal is strictly restricted to IT Team members.');
        addTerminalLine("[ACCESS DENIED] Unauthorized role attempt.", 'error');
        setLoading(false);
        return;
      }

      addTerminalLine("[ACCESS GRANTED] Session initialized.", 'success');
      onLoginSuccess(data.user);
    } catch (err: any) {
      setErrorMessage(err.message || 'Incorrect credentials or login failed.');
      addTerminalLine("[AUTH FAILED] Invalid credentials supplied.", 'error');
    } finally {
      setLoading(false);
    }
  };

  const handlePermanentPasswordSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();

    if (permPassword.length < 12) {
      setErrorMessage('Password must be at least 12 characters.');
      return;
    }
    if (permPassword !== confirmPermPassword) {
      setErrorMessage('Passwords do not match.');
      return;
    }

    setLoading(true);
    addTerminalLine(`POST /auth/admin/password/commit (user: ${setupEmail})`, 'info');

    try {
      const data = await api.completeAdminPasswordSetup(setupEmail, permPassword, setupToken);
      addTerminalLine("[SETUP COMPLETE] Permanent credentials committed. Session activated.", 'success');
      setMustSetPermanentPassword(false);
      onLoginSuccess(data.user);
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to establish permanent password.');
      addTerminalLine("[SETUP FAILED] Could not commit credentials.", 'error');
    } finally {
      setLoading(false);
    }
  };

  const handle2faSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();
    setLoading(true);
    addTerminalLine("POST /auth/mfa/verify", 'info');

    try {
      const data =
        login2faMethod === 'email'
          ? await api.verifyEmailTwoFactor(enteredOtp, { rememberDevice })
          : await api.verify2fa(enteredOtp, rememberDevice, useRecoveryCode);

      const userRoleStr = data.user.role || '';
      const isITTeam = allowedRoles.includes(userRoleStr) ||
        userRoleStr.toLowerCase().includes('it ') ||
        userRoleStr.toLowerCase().includes('technician') ||
        userRoleStr.toLowerCase().includes('admin') ||
        userRoleStr.toLowerCase().includes('engineer');

      if (!isITTeam) {
        api.logout();
        setErrorMessage('Access Denied: This system portal is strictly restricted to IT Team members.');
        addTerminalLine("[ACCESS DENIED] MFA passed, but unauthorized role.", 'error');
        setLoading(false);
        return;
      }

      addTerminalLine("[MFA PASSED] Access authorized.", 'success');
      onLoginSuccess(data.user);
    } catch (err: any) {
      setErrorMessage(err.message || 'Incorrect verification code.');
      addTerminalLine("[MFA FAILED] Incorrect security code.", 'error');
    } finally {
      setLoading(false);
    }
  };

  const handleComplete2faSetupSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!twoFactorSetupData?.setupToken) {
      setErrorMessage('2FA setup session expired. Please sign in again.');
      setMode('login');
      return;
    }
    const cleanCode = setup2faCode.replace(/\D/g, '');
    if (cleanCode.length !== 6) {
      setErrorMessage('Please enter the 6-digit verification code from your authenticator app.');
      return;
    }

    clearMessages();
    setLoading(true);
    addTerminalLine("POST /auth/mfa/enroll-complete", 'info');

    try {
      const data =
        setupMethod === 'email'
          ? await api.verifyEmailTwoFactor(cleanCode, { setupToken: twoFactorSetupData.setupToken, rememberDevice })
          : await api.completeTwoFactorSetup(twoFactorSetupData.setupToken, cleanCode, rememberDevice);

      const userRoleStr = data.user.role || '';
      const isITTeam = allowedRoles.includes(userRoleStr) ||
        data.user.isServerAdmin ||
        userRoleStr.toLowerCase().includes('it ') ||
        userRoleStr.toLowerCase().includes('technician') ||
        userRoleStr.toLowerCase().includes('admin') ||
        userRoleStr.toLowerCase().includes('engineer');

      if (!isITTeam) {
        api.logout();
        setErrorMessage('Access Denied: This system portal is strictly restricted to IT Team members.');
        addTerminalLine("[ACCESS DENIED] MFA enrolled, but unauthorized role.", 'error');
        setLoading(false);
        return;
      }

      addTerminalLine("[MFA ENROLLED] Two-factor authentication enabled. Session authorized.", 'success');
      setTwoFactorSetupData(null);
      setSetup2faCode('');
      onLoginSuccess(data.user);
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to verify authenticator code.');
      addTerminalLine("[MFA ENROLLMENT FAILED] Verification rejected.", 'error');
    } finally {
      setLoading(false);
    }
  };

  const handleRegisterSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();
    addTerminalLine("POST /auth/register/request", 'info');

    if (!name.trim() || !email.trim() || !password.trim()) {
      setErrorMessage('Please fill in all required fields.');
      return;
    }
    if (password.length < 12) {
      setErrorMessage('Password must be at least 12 characters long.');
      return;
    }

    setLoading(true);
    try {
      const res = await api.publicRegisterUser({
        name: name.trim(),
        email: email.trim(),
        password,
        role: isInitialSetup ? 'Root Server Administrator' : (mspMode ? 'MSP Administrator' : 'IT Administrator'),
        isMsp: mspMode
      });
      setSuccessMessage(res.message || (isInitialSetup
        ? 'Root Server Administrator created successfully! Please sign in.'
        : 'Account created successfully! Please check your email to confirm your account before signing in.'));
      addTerminalLine(`[REGISTRATION OK] Account created for ${email}`, 'success');
      setIsInitialSetup(false);
      setMode('login');
      setPassword('');
    } catch (err: any) {
      setErrorMessage(err.message || 'Failed to create account.');
      addTerminalLine("[REGISTRATION FAILURE] " + (err.message || "Failed"), 'error');
    } finally {
      setLoading(false);
    }
  };

  // Step 1: Submit email → server generates & caches OTP securely (never returned to browser)
  const handleForgotSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();
    addTerminalLine(`POST /auth/recover (request: ${email})`, 'info');

    if (!email.trim()) {
      setErrorMessage('Please enter your company email address.');
      return;
    }

    setLoading(true);
    try {
      await api.sendResetOtp(email.trim());
      setOtpSentEmail(email.trim());
      setSuccessMessage('If that email is registered, a verification code has been sent. Check your inbox.');
      addTerminalLine(`[RECOVERY TOKEN DISPATCHED] OTP generated server-side for ${email}`, 'warning');
      setMode('otp');
    } catch (err: any) {
      setSuccessMessage('If that email is registered, a verification code has been sent. Check your inbox.');
      setMode('otp');
      addTerminalLine("[RECOVERY] Request processed.", 'info');
    } finally {
      setLoading(false);
    }
  };

  // Step 2: OTP + new password submitted together → server validates OTP and resets password atomically
  const handleOtpAndResetSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    clearMessages();

    if (!enteredOtp.trim() || enteredOtp.trim().length !== 6) {
      setOtpError('Please enter the 6-digit verification code.');
      return;
    }
    if (newPassword.length < 12) {
      setOtpError('New password must be at least 12 characters.');
      return;
    }
    if (newPassword !== confirmPassword) {
      setOtpError('Passwords do not match.');
      return;
    }

    setLoading(true);
    addTerminalLine('POST /auth/password/reset', 'info');
    try {
      await api.verifyResetOtp(otpSentEmail, enteredOtp.trim(), newPassword);
      setSuccessMessage('Password reset successfully. You may now sign in.');
      addTerminalLine('[PASSWORD RESET SUCCESS] New passcode committed.', 'success');
      setNewPassword('');
      setConfirmPassword('');
      setEnteredOtp('');
      setEmail(otpSentEmail);
      setOtpSentEmail('');
      setMode('login');
    } catch (err: any) {
      setOtpError(err.message || 'Invalid or expired code. Please try again.');
      addTerminalLine('[OTP INVALID] Verification code rejected by server.', 'error');
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="fixed inset-0 overflow-y-auto no-scrollbar flex items-center justify-center p-4 md:p-8 font-sans antialiased selection:bg-sky-500 selection:text-white login-page-wrapper">

      <main className="w-full max-w-5xl md:h-[580px] bg-white dark:bg-[#111217] border border-slate-200 dark:border-slate-800 rounded-2xl shadow-2xl flex flex-col md:flex-row overflow-hidden relative z-10">

        {/* ==========================================
             LEFT SIDE: IT Admin / Terminal Vibe
             ========================================== */}
        <section className="w-full md:w-5/12 lg:w-1/2 bg-[#0D0E12] border-r border-slate-800 p-8 flex flex-col relative overflow-hidden hidden md:flex text-slate-200">

          {/* Logo area */}
          <div className="flex items-center gap-3 mb-12">
            <svg width="28" height="28" viewBox="0 0 32 32" fill="none">
              <image href="/ZepwireIcon.png" width="32" height="32" />
            </svg>
            <div>
              <h1 className="text-xl font-semibold tracking-wide text-white">Zepwire</h1>
              <p className="text-xs text-sky-400 font-medium leading-none mt-1">RMM Portal</p>
            </div>
          </div>

          <div className="flex-grow flex flex-col justify-center">
            <div className="mb-4">
              <h2 className="text-lg font-semibold text-white">Secure Gateway</h2>
              <p className="text-sm text-slate-400 mt-1">Authentication required to access the Command Center.</p>
            </div>

            {/* Simulated Boot Sequence / Terminal */}
            <div className="bg-[#08090B] border border-slate-800 rounded-lg p-4 font-mono text-xs text-slate-400 h-48 overflow-y-auto terminal-scroll relative">
              <div className="flex flex-col gap-1.5">
                {terminalLines.map((line, idx) => (
                  <div key={idx} className={
                    line.type === 'success' ? 'text-emerald-400' :
                      line.type === 'warning' ? 'text-amber-400' :
                        line.type === 'error' ? 'text-rose-400' :
                          'text-slate-400'
                  }>
                    <span className="opacity-50 mr-2">{line.time}</span> {line.text}
                  </div>
                ))}
              </div>
              <div className="mt-2 text-sky-400 flex items-center gap-2">
                <span>&gt;</span><span className="animate-blink block inline-block w-2 h-3 bg-sky-400 translate-y-[2px]"></span>
              </div>
            </div>
          </div>

          {/* Bottom Status Indicator */}
          <div className="mt-12 flex items-center gap-4 text-xs font-mono text-slate-400 border-t border-slate-800 pt-6">
            <div className="flex items-center gap-2 ml-auto">
              <span>{liveTime}</span>
            </div>
          </div>
        </section>

        {/* ==========================================
             RIGHT SIDE: The Login / Registration Form
             ========================================== */}
        <section className="w-full md:w-7/12 lg:w-1/2 p-8 lg:p-10 xl:p-12 flex flex-col md:overflow-y-auto no-scrollbar relative bg-white dark:bg-[#111217] text-slate-900 dark:text-slate-100">
          <div key={mode} className="w-full flex-1 flex flex-col animate-auth-step">

          {/* Mobile Logo (Only visible on small screens) */}
          <div className="flex items-center gap-3 mb-8 md:hidden">
            <svg width="24" height="24" viewBox="0 0 32 32" fill="none">
              <image href="/ZepwireIcon.png" width="32" height="32" />
            </svg>
            <h1 className="text-lg font-bold tracking-wide text-slate-900 dark:text-white">Zepwire <span className="text-sky-500 text-xs ml-1">RMM</span></h1>
          </div>

          {/* Broadcast Announcement Banner (Message of the Day) */}
          {serverMotd && (
            <div className="mb-5 rounded-lg overflow-hidden border border-sky-500/30">
              <AnnouncementBanner message={serverMotd} />
            </div>
          )}

          {/* Dual-Portal Selector (Standard vs MSP Partner) */}
          {enableMspFeatures && mode !== 'setup-2fa' && mode !== 'login-2fa' && mode !== 'reset-2fa' && (
            <div className="flex rounded-xl bg-slate-100 dark:bg-[#181A20] border border-slate-200 dark:border-slate-800 p-1 mb-6 text-xs font-semibold">
              <button
                type="button"
                onClick={() => {
                  setMspMode(false);
                  window.location.hash = '#/login';
                  onTogglePortalType?.(false);
                }}
                className={`flex-1 py-2 px-3 rounded-[14px] border transition-colors flex items-center justify-center gap-1.5 cursor-pointer ${!mspMode
                  ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold border-slate-200/60 dark:border-transparent'
                  : 'border-transparent text-slate-500 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200'
                  }`}
              >
                <Building2 size={15} strokeWidth={1.5} className="shrink-0" />
                <span>Standard Workspace</span>
              </button>
              <button
                type="button"
                onClick={() => {
                  setMspMode(true);
                  window.location.hash = '#/msp';
                  onTogglePortalType?.(true);
                }}
                className={`flex-1 py-2 px-3 rounded-[14px] border border-transparent transition-colors flex items-center justify-center gap-1.5 cursor-pointer ${mspMode
                  ? 'bg-sky-600 text-white shadow-xs font-semibold'
                  : 'text-slate-500 dark:text-slate-400 hover:text-slate-900 dark:hover:text-slate-200'
                  }`}
              >
                <Globe size={15} strokeWidth={1.5} className="shrink-0" />
                <span>MSP Partner Portal</span>
              </button>
            </div>
          )}

          <div className="mb-6 min-h-[76px]">
            <div className="flex items-center gap-2 mb-1.5">
              <h2 className="text-2xl font-semibold text-slate-900 dark:text-white">
                {mode === 'login' && (mspMode ? 'MSP Partner Sign In' : 'Sign in')}
                {mode === 'register' && (isInitialSetup ? 'Initial Server Setup' : (mspMode ? 'Provision MSP Partner Workspace' : 'Create operator profile'))}
                {mode === 'forgot' && 'Reset request'}
                {mode === 'otp' && 'Verify & Reset'}
                {mode === 'login-2fa' && '2FA Verification'}
                {mode === 'setup-2fa' && 'Set up 2FA'}
                {mode === 'reset-2fa' && 'Reset 2FA'}
              </h2>
            </div>
            <p className="text-sm text-slate-500 dark:text-slate-400">
              {mode === 'login' && (mspMode ? 'Manage your client workspace through MSP login portal' : 'Enter your company credentials to manage your network.')}
              {mode === 'register' && (isInitialSetup ? 'Configure the Root Server Administrator profile for this Zepwire instance.' : (mspMode ? 'Onboard a new multi-tenant MSP workspace.' : 'Configure custom access roles for the command portal.'))}
              {mode === 'forgot' && 'Provide authorization email to receive a recovery OTP.'}
              {mode === 'otp' && 'Enter the verification code sent to your email and set a new password.'}
              {mode === 'login-2fa' && 'Complete two-factor verification to access the portal.'}
              {mode === 'setup-2fa' && 'Your organization requires two-factor authentication before signing in.'}
              {mode === 'reset-2fa' && 'Enter the verification code sent to your email to reset your 2FA methods.'}
            </p>
          </div>

          {/* Initial Setup Info Banner */}
          {isInitialSetup && mode === 'register' && (
            <div className="mb-5 p-3.5 bg-sky-50 dark:bg-sky-950/30 border border-sky-200 dark:border-sky-800/40 text-sky-800 dark:text-sky-200 rounded-xl flex items-start gap-2.5 text-xs">
              <Terminal size={16} strokeWidth={1.5} className="shrink-0 mt-0.5 text-sky-600 dark:text-sky-400" />
              <div>
                <strong className="font-semibold block mb-0.5">Initialize Zepwire</strong>
                <span>Create your primary Root Server Administrator account below to initialize and unlock the system.</span>
              </div>
            </div>
          )}

          {/* Alerts */}
          {requiresAdminApprovalNotice && (
            <div className="mb-5 p-4 bg-amber-50 dark:bg-amber-500/10 border border-amber-200 dark:border-amber-500/30 text-amber-800 dark:text-amber-200 rounded-xl flex items-start gap-3 text-xs leading-relaxed">
              <div className="p-1.5 rounded-lg bg-amber-200/60 dark:bg-amber-500/20 text-amber-700 dark:text-amber-400 shrink-0 mt-0.5">
                <svg className="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                  <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 8v4l3 3m6-3a9 9 0 11-18 0 9 9 0 0118 0z" />
                </svg>
              </div>
              <div>
                <strong className="font-semibold block mb-1">Authorization Approval Pending</strong>
                <span>{requiresAdminApprovalNotice}</span>
              </div>
            </div>
          )}

          {errorMessage && (
            <div className="mb-5 p-3.5 bg-rose-50 dark:bg-rose-950/30 border border-rose-200 dark:border-rose-800/40 text-rose-700 dark:text-rose-200 rounded-xl flex items-start gap-2.5 text-xs">
              <svg className="h-4 w-4 text-rose-500 shrink-0 mt-0.5" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 9v2m0 4h.01m-6.938 4h13.856c1.54 0 2.502-1.667 1.732-3L13.732 4c-.77-1.333-2.694-1.333-3.464 0L3.34 16c-.77 1.333.192 3 1.732 3z" />
              </svg>
              <span>{errorMessage}</span>
            </div>
          )}

          {successMessage && (
            <div className="mb-5 p-3.5 bg-emerald-50 dark:bg-emerald-950/30 border border-emerald-200 dark:border-emerald-800/40 text-emerald-700 dark:text-emerald-200 rounded-xl flex items-start gap-2.5 text-xs">
              <svg className="h-4 w-4 text-emerald-500 shrink-0 mt-0.5" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M9 12l2 2 4-4m6 2a9 9 0 11-18 0 9 9 0 0118 0z" />
              </svg>
              <span>{successMessage}</span>
            </div>
          )}

          {/* ==========================================
                 PERMANENT PASSWORD SETUP MODE
                 ========================================== */}
          {mustSetPermanentPassword ? (
            <form onSubmit={handlePermanentPasswordSubmit} className="space-y-5">
              <div className="p-3 bg-sky-50 dark:bg-sky-950/30 border border-sky-200 dark:border-sky-800/40 rounded-xl text-xs text-sky-800 dark:text-sky-200">
                <span>Account approved for <strong>{setupEmail}</strong>. Please set your permanent administrator password to complete onboarding.</span>
              </div>

              <div className="space-y-2">
                <label htmlFor="perm-pw" className="text-sm font-medium text-slate-700 dark:text-slate-300">New Permanent Password</label>
                <input
                  type="password"
                  id="perm-pw"
                  name="new-password"
                  autoComplete="new-password"
                  required
                  placeholder="••••••••"
                  value={permPassword}
                  onChange={(e) => setPermPassword(e.target.value)}
                  className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700 rounded-lg py-2.5 px-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                />
              </div>

              <div className="space-y-2">
                <label htmlFor="confirm-perm-pw" className="text-sm font-medium text-slate-700 dark:text-slate-300">Confirm Permanent Password</label>
                <input
                  type="password"
                  id="confirm-perm-pw"
                  name="confirm-new-password"
                  autoComplete="new-password"
                  required
                  placeholder="••••••••"
                  value={confirmPermPassword}
                  onChange={(e) => setConfirmPermPassword(e.target.value)}
                  className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700 rounded-lg py-2.5 px-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                />
              </div>

              <button
                type="submit"
                disabled={loading}
                className="w-full py-2.5 bg-sky-600 hover:bg-sky-500 text-white rounded-lg text-sm font-bold transition-colors cursor-pointer shadow-xs disabled:opacity-50"
              >
                {loading ? 'Committing Credentials...' : 'Save Password & Sign In'}
              </button>
            </form>
          ) : mode === 'login' && (
            <form onSubmit={handleLoginSubmit} className="space-y-5">

              {/* Email Input */}
              <div className="space-y-2">
                <label htmlFor="email" className="text-sm font-medium text-slate-700 dark:text-slate-300">Email Address</label>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M16 12a4 4 0 10-8 0 4 4 0 008 0zm0 0v1.5a2.5 2.5 0 005 0V12a9 9 0 10-9 9m4.5-1.206a8.959 8.959 0 01-4.5 1.207" />
                    </svg>
                  </div>
                  <input type="email" id="email" name="email" autoComplete="username" spellCheck={false} required placeholder="example@example.com"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)} />
                </div>
              </div>

              {/* Password Input */}
              <div className="space-y-2">
                <div className="flex items-center justify-between">
                  <label htmlFor="password" className="text-sm font-medium text-slate-700 dark:text-slate-300">Password</label>
                  <a href="#" onClick={(e) => { e.preventDefault(); setMode('forgot'); clearMessages(); }} className="text-xs font-medium text-sky-600 dark:text-sky-400 hover:underline transition-colors">Forgot password?</a>
                </div>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor" aria-hidden="true">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z" />
                    </svg>
                  </div>
                  <input type={showPassword ? 'text' : 'password'} id="password" name="password" autoComplete="current-password" required placeholder="••••••••"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-10 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)} />

                  {/* Show/Hide Toggle */}
                  <button type="button" aria-label={showPassword ? 'Hide password' : 'Show password'} aria-pressed={showPassword} onClick={() => setShowPassword(!showPassword)} className="absolute inset-y-0 right-0 pr-3.5 flex items-center text-slate-400 dark:text-slate-500 hover:text-slate-700 dark:hover:text-slate-200 transition-colors">
                    <svg className="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      {showPassword ? (
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M13.875 18.825A10.05 10.05 0 0112 19c-4.478 0-8.268-2.943-9.543-7a9.97 9.97 0 011.563-3.029m5.858.908a3 3 0 114.243 4.243M9.878 9.878l4.242 4.242M9.88 9.88l-3.29-3.29m7.532 7.532l3.29 3.29M3 3l3.59 3.59m0 0A9.953 9.953 0 0112 5c4.478 0 8.268 2.943 9.543 7a10.025 10.025 0 01-4.132 5.411m0 0L21 21" />
                      ) : (
                        <>
                          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z" />
                          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M2.458 12C3.732 7.943 7.523 5 12 5c4.478 0 8.268 2.943 9.542 7-1.274 4.057-5.064 7-9.542 7-4.477 0-8.268-2.943-9.542-7z" />
                        </>
                      )}
                    </svg>
                  </button>
                </div>
              </div>

              {/* Remember Me */}
              <div className="flex items-center justify-between pt-1">
                <label className="flex items-center gap-2 cursor-pointer group">
                  <input
                    type="checkbox"
                    checked={rememberDevice}
                    onChange={(e) => setRememberDevice(e.target.checked)}
                    className="rounded border-slate-300 text-sky-600 focus:ring-sky-500"
                  />
                  <span className="text-sm text-slate-500 dark:text-slate-400 group-hover:text-slate-900 dark:group-hover:text-slate-200 transition-colors">Remember device</span>
                </label>
              </div>

              {/* Submit Button */}
              <button type="submit" id="submit-btn" disabled={loading} className="w-full mt-4 h-10 bg-sky-600 hover:bg-sky-500 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors duration-200 flex justify-center items-center gap-2 cursor-pointer disabled:opacity-50">
                <span>{loading ? 'Authenticating...' : 'Authorize Access'}</span>
                <svg className="w-4 h-4" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                  <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M14 5l7 7m0 0l-7 7m7-7H3" />
                </svg>
              </button>
            </form>
          )}

          {/* ==========================================
                 REGISTER MODE
                 ========================================== */}
          {mode === 'register' && (
            <form onSubmit={handleRegisterSubmit} className="space-y-5">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                {/* Operator Name */}
                <div className="space-y-2">
                  <label htmlFor="reg-name" className="text-sm font-medium text-slate-700 dark:text-slate-300">Operator Name</label>
                  <div className="relative">
                    <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                      <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M16 7a4 4 0 11-8 0 4 4 0 018 0zM12 14a7 7 0 00-7 7h14a7 7 0 00-7-7z" />
                      </svg>
                    </div>
                    <input type="text" id="reg-name" name="name" autoComplete="name" required placeholder="Richard Hendricks"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                      value={name}
                      onChange={(e) => setName(e.target.value)} />
                  </div>
                </div>

                {/* Email Input */}
                <div className="space-y-2">
                  <label htmlFor="reg-email" className="text-sm font-medium text-slate-700 dark:text-slate-300">Email Address</label>
                  <div className="relative">
                    <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                      <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor" aria-hidden="true">
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M16 12a4 4 0 10-8 0 4 4 0 008 0zm0 0v1.5a2.5 2.5 0 005 0V12a9 9 0 10-9 9m4.5-1.206a8.959 8.959 0 01-4.5 1.207" />
                      </svg>
                    </div>
                    <input type="email" id="reg-email" name="email" autoComplete="username" spellCheck={false} required placeholder="admin@zepwire.com"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                      value={email}
                      onChange={(e) => setEmail(e.target.value)} />
                  </div>
                </div>

                {/* Password Input */}
                <div className="space-y-2 sm:col-span-2">
                  <label htmlFor="reg-pw" className="text-sm font-medium text-slate-700 dark:text-slate-300">Security Passcode</label>
                  <div className="relative">
                    <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                      <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor" aria-hidden="true">
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z" />
                      </svg>
                    </div>
                    <input type="password" id="reg-pw" name="new-password" autoComplete="new-password" required placeholder="Minimum 6 characters"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                      value={password}
                      onChange={(e) => setPassword(e.target.value)} />
                  </div>
                </div>
              </div>

              <button type="submit" disabled={loading} className="w-full mt-4 bg-sky-600 hover:bg-sky-500 text-white font-semibold py-2.5 px-4 rounded-lg shadow-sm transition-colors cursor-pointer disabled:opacity-50">
                {loading ? 'Registering...' : (isInitialSetup ? 'Create Root Admin & Initialize' : 'Register Operator')}
              </button>
            </form>
          )}

          {/* ==========================================
                 FORGOT PASSWORD MODE
                 ========================================== */}
          {mode === 'forgot' && (
            <form onSubmit={handleForgotSubmit} className="space-y-5">
              <div className="space-y-2">
                <label htmlFor="forgot-email" className="text-sm font-medium text-slate-700 dark:text-slate-300">Authorized Email</label>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M16 12a4 4 0 10-8 0 4 4 0 008 0zm0 0v1.5a2.5 2.5 0 005 0V12a9 9 0 10-9 9m4.5-1.206a8.959 8.959 0 01-4.5 1.207" />
                    </svg>
                  </div>
                  <input type="email" id="forgot-email" name="email" autoComplete="username" spellCheck={false} required placeholder="admin@zepwire.com"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                    value={email}
                    onChange={(e) => setEmail(e.target.value)} />
                </div>
              </div>

              <button type="submit" disabled={loading} className="w-full mt-4 bg-sky-600 hover:bg-sky-500 text-white font-semibold py-2.5 px-4 rounded-lg shadow-sm transition-colors cursor-pointer disabled:opacity-50">
                {loading ? 'Transmitting OTP...' : 'Request OTP Code'}
              </button>

              <button type="button" onClick={() => { setMode('login'); clearMessages(); }} className="w-full text-xs font-semibold text-slate-500 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white transition-colors text-center pt-2">
                Back to sign in
              </button>
            </form>
          )}

          {/* ==========================================
                 VERIFY OTP + RESET PASSWORD (combined secure form)
                 ========================================== */}
          {mode === 'otp' && (
            <form onSubmit={handleOtpAndResetSubmit} className="space-y-5">
              {otpError && (
                <div className="mb-4 p-3 bg-rose-50 dark:bg-rose-950/30 border border-rose-200 dark:border-rose-800/40 text-rose-700 dark:text-rose-200 rounded-lg flex items-center gap-2 text-xs">
                  <svg className="h-4 w-4 text-rose-500 shrink-0" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 9v2m0 4h.01m-6.938 4h13.856c1.54 0 2.502-1.667 1.732-3L13.732 4c-.77-1.333-2.694-1.333-3.464 0L3.34 16c-.77 1.333.192 3 1.732 3z" />
                  </svg>
                  <span>{otpError}</span>
                </div>
              )}

              {/* OTP Input */}
              <div className="space-y-2">
                <label htmlFor="otp-code" className="text-sm font-medium text-slate-700 dark:text-slate-300">Enter 6-Digit Code</label>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M15 7a2 2 0 012 2m-5 8a2 2 0 01-2-2V9a2 2 0 012-2h3m-1 1v-1a2 2 0 012-2h2m-5 8H7a2 2 0 01-2-2V5a2 2 0 012-2h5a2 2 0 012 2v2" />
                    </svg>
                  </div>
                  <input type="text" id="otp-code" name="otp" inputMode="numeric" autoComplete="one-time-code" maxLength={6} pattern="\d{6}" required placeholder="000000"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-center tracking-[0.2em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                    value={enteredOtp}
                    onChange={(e) => setEnteredOtp(e.target.value.replace(/\D/g, ''))} />
                </div>
              </div>

              {/* New Password */}
              <div className="space-y-2">
                <label htmlFor="new-pw" className="text-sm font-medium text-slate-700 dark:text-slate-300">New Password</label>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor" aria-hidden="true">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z" />
                    </svg>
                  </div>
                  <input type={showNewPassword ? 'text' : 'password'} id="new-pw" name="new-password" autoComplete="new-password" required placeholder="Minimum 6 characters"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-10 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                    value={newPassword}
                    onChange={(e) => setNewPassword(e.target.value)} />
                  <button type="button" aria-label={showNewPassword ? 'Hide password' : 'Show password'} aria-pressed={showNewPassword} onClick={() => setShowNewPassword(!showNewPassword)} className="absolute inset-y-0 right-0 pr-3.5 flex items-center text-slate-400 dark:text-slate-500 hover:text-slate-700 dark:hover:text-slate-200 transition-colors">
                    <svg className="h-4 w-4" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      {showNewPassword ? (
                        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M13.875 18.825A10.05 10.05 0 0112 19c-4.478 0-8.268-2.943-9.543-7a9.97 9.97 0 011.563-3.029m5.858.908a3 3 0 114.243 4.243M9.878 9.878l4.242 4.242M9.88 9.88l-3.29-3.29m7.532 7.532l3.29 3.29M3 3l3.59 3.59m0 0A9.953 9.953 0 0112 5c4.478 0 8.268 2.943 9.543 7a10.025 10.025 0 01-4.132 5.411m0 0L21 21" />
                      ) : (
                        <>
                          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z" />
                          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M2.458 12C3.732 7.943 7.523 5 12 5c4.478 0 8.268 2.943 9.542 7-1.274 4.057-5.064 7-9.542 7-4.477 0-8.268-2.943-9.542-7z" />
                        </>
                      )}
                    </svg>
                  </button>
                </div>
              </div>

              {/* Confirm Password */}
              <div className="space-y-2">
                <label htmlFor="confirm-pw" className="text-sm font-medium text-slate-700 dark:text-slate-300">Confirm Password</label>
                <div className="relative">
                  <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                    <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                      <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M12 15v2m-6 4h12a2 2 0 002-2v-6a2 2 0 00-2-2H6a2 2 0 00-2 2v6a2 2 0 002 2zm10-10V7a4 4 0 00-8 0v4h8z" />
                    </svg>
                  </div>
                  <input type="password" id="confirm-pw" name="confirm-password" autoComplete="new-password" required placeholder="Repeat password"
                    className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500 transition-colors"
                    value={confirmPassword}
                    onChange={(e) => setConfirmPassword(e.target.value)} />
                </div>
              </div>

              <div className="flex gap-3 pt-2">
                <button type="button" onClick={() => { setMode('forgot'); clearMessages(); setEnteredOtp(''); setNewPassword(''); setConfirmPassword(''); }} className="w-1/3 border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white rounded-lg py-2.5 text-xs font-semibold transition-colors">
                  Back
                </button>
                <button type="submit" disabled={loading} className="w-2/3 bg-sky-600 hover:bg-sky-500 text-white font-semibold py-2.5 px-4 rounded-lg  text-xs transition-colors shadow-sm">
                  {loading ? 'Verifying...' : 'Reset Password'}
                </button>
              </div>
            </form>
          )}

          {/* ==========================================
                 LOGIN 2FA MODE
                 ========================================== */}
          {mode === 'login-2fa' && (
            <form onSubmit={handle2faSubmit} className="flex-1 flex flex-col space-y-4">
              {([enrolled2faMethods.authenticatorApp, enrolled2faMethods.emailOtp, enrolled2faMethods.passkey].filter(Boolean).length > 1) && (
                <div className="flex rounded-xl bg-slate-100 dark:bg-[#181A20] border border-slate-200 dark:border-slate-800 p-1 text-xs font-medium">
                  {enrolled2faMethods.authenticatorApp && (
                    <button
                      type="button"
                      onClick={() => { setLogin2faMethod('totp'); setUseRecoveryCode(false); setEnteredOtp(''); clearMessages(); }}
                      className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${login2faMethod === 'totp' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                    >
                      Authenticator
                    </button>
                  )}
                  {enrolled2faMethods.emailOtp && (
                    <button
                      type="button"
                      onClick={() => { setLogin2faMethod('email'); setUseRecoveryCode(false); setEnteredOtp(''); clearMessages(); }}
                      className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${login2faMethod === 'email' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                    >
                      Email 2FA
                    </button>
                  )}
                  {enrolled2faMethods.passkey && (
                    <button
                      type="button"
                      onClick={() => { setLogin2faMethod('passkey'); setUseRecoveryCode(false); setEnteredOtp(''); clearMessages(); }}
                      className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${login2faMethod === 'passkey' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                    >
                      Passkey
                    </button>
                  )}
                </div>
              )}

              {login2faMethod === 'passkey' ? (
                <div className="mt-auto space-y-4">
                  <div className="p-4 rounded-xl bg-slate-50 dark:bg-[#181A20] border border-slate-200 dark:border-slate-700/80 text-xs text-slate-600 dark:text-slate-300 leading-relaxed">
                    Verify your identity using your registered FIDO2 / WebAuthn passkey (Touch ID, Windows Hello, or security key).
                  </div>
                  <div className="flex gap-3 mb-12 pt-1">
                    <button type="button" onClick={() => { setMode('login'); clearMessages(); setEnteredOtp(''); setUseRecoveryCode(false); }} className="w-1/3 h-10 inline-flex items-center justify-center border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white rounded-lg text-sm font-semibold transition-colors">
                      Cancel
                    </button>
                    <button
                      type="button"
                      disabled={loading}
                      onClick={async () => {
                        clearMessages();
                        setLoading(true);
                        try {
                          const data = await api.loginWithPasskey(rememberDevice);
                          onLoginSuccess(data.user);
                        } catch (err: any) {
                          setErrorMessage(err.message || 'Passkey verification failed.');
                        } finally {
                          setLoading(false);
                        }
                      }}
                      className="w-2/3 h-10 inline-flex items-center justify-center bg-sky-600 hover:bg-sky-500 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors"
                    >
                      {loading ? 'Verifying...' : 'Verify with Passkey'}
                    </button>
                  </div>
                </div>
              ) : (
                <>
                  <div className="space-y-2 mt-auto">
                    {login2faMethod === 'email' && (
                      <div className="flex items-center justify-between pb-1">
                        <span className="text-xs text-slate-500 dark:text-slate-400">
                          {email2faCodeSent ? 'Code sent to your email.' : 'Request a 6-digit code via email.'}
                        </span>
                        <button
                          type="button"
                          disabled={loading}
                          onClick={async () => {
                            clearMessages();
                            setLoading(true);
                            try {
                              const res = await api.sendEmailTwoFactorCode();
                              setEmail2faCodeSent(true);
                              setSuccessMessage(res.message || 'Verification code sent.');
                            } catch (err: any) {
                              setErrorMessage(err.message || 'Failed to send email code.');
                            } finally {
                              setLoading(false);
                            }
                          }}
                          className="text-xs font-semibold text-sky-600 dark:text-sky-400 hover:underline cursor-pointer"
                        >
                          {email2faCodeSent ? 'Resend Code' : 'Send Code'}
                        </button>
                      </div>
                    )}

                    <div className="flex items-center justify-between">
                      <label htmlFor="twofa-code" className="text-sm font-medium text-slate-700 dark:text-slate-300">
                        {login2faMethod === 'email' ? 'Email Verification Code' : (useRecoveryCode ? 'Recovery Code' : 'Authentication Code')}
                      </label>
                      {login2faMethod === 'totp' && (
                        <button
                          type="button"
                          onClick={() => {
                            setUseRecoveryCode(!useRecoveryCode);
                            setEnteredOtp('');
                            clearMessages();
                          }}
                          className="text-xs font-medium text-sky-600 dark:text-sky-400 hover:underline"
                        >
                          {useRecoveryCode ? 'Use authenticator app' : 'Use a recovery code'}
                        </button>
                      )}
                    </div>
                    <div className="relative">
                      <div className="absolute inset-y-0 left-0 pl-3.5 flex items-center pointer-events-none">
                        <svg className="h-5 w-5 text-slate-400 dark:text-slate-500" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                          <path strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" d="M15 7a2 2 0 012 2m-5 8a2 2 0 01-2-2V9a2 2 0 012-2h3m-1 1v-1a2 2 0 012-2h2m-5 8H7a2 2 0 01-2-2V5a2 2 0 012-2h5a2 2 0 012 2v2" />
                        </svg>
                      </div>
                      {useRecoveryCode ? (
                        <input
                          type="text"
                          id="twofa-code"
                          name="recovery-code"
                          autoComplete="off"
                          required
                          placeholder="XXXXX-XXXXX"
                          className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-center tracking-[0.12em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                          value={enteredOtp}
                          onChange={(e) => setEnteredOtp(e.target.value.trim())}
                        />
                      ) : (
                        <input
                          type="text"
                          id="twofa-code"
                          name="otp"
                          inputMode="numeric"
                          autoComplete="one-time-code"
                          maxLength={6}
                          pattern="\d{6}"
                          required
                          placeholder="000000"
                          className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 pl-10 pr-3 text-center tracking-[0.2em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                          value={enteredOtp}
                          onChange={(e) => setEnteredOtp(e.target.value.replace(/\D/g, ''))}
                        />
                      )}
                    </div>
                  </div>

                  <div className="space-y-3 mb-12 pt-1">
                    <div className="flex gap-3">
                      <button type="button" onClick={() => { setMode('login'); clearMessages(); setEnteredOtp(''); setUseRecoveryCode(false); }} className="w-1/3 h-10 inline-flex items-center justify-center border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white rounded-lg text-sm font-semibold transition-colors">
                        Cancel
                      </button>
                      <button type="submit" disabled={loading} className="w-2/3 h-10 inline-flex items-center justify-center bg-sky-600 hover:bg-sky-500 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors">
                        {loading ? 'Verifying...' : 'Verify Code'}
                      </button>
                    </div>
                    {allowSelfServiceReset && (
                      <div className="text-center">
                        <button
                          type="button"
                          disabled={loading}
                          onClick={async () => {
                            clearMessages();
                            setLoading(true);
                            try {
                              const res = await api.requestSelfService2FAReset();
                              setReset2faCode('');
                              setSuccessMessage(res.message || 'Reset verification code sent to your email.');
                              setMode('reset-2fa');
                            } catch (err: any) {
                              setErrorMessage(err.message || 'Failed to initiate 2FA reset.');
                            } finally {
                              setLoading(false);
                            }
                          }}
                          className="text-xs font-medium text-sky-600 dark:text-sky-400 hover:underline cursor-pointer"
                        >
                          Lost your 2FA device? Reset authentication
                        </button>
                      </div>
                    )}
                  </div>
                </>
              )}
            </form>
          )}

          {/* ==========================================
                 SELF-SERVICE 2FA RESET MODE
                 ========================================== */}
          {mode === 'reset-2fa' && (
            <form
              onSubmit={async (e) => {
                e.preventDefault();
                clearMessages();
                setLoading(true);
                try {
                  const data = await api.verifySelfService2FAReset(reset2faCode);
                  if (data.requiresTwoFactorSetup) {
                    const allowed = data.allowedMethods || { authenticatorApp: true, emailOtp: true, passkey: true };
                    setTwoFactorSetupData({
                      setupToken: data.setupToken,
                      sharedKey: data.sharedKey,
                      qrCodeDataUri: data.qrCodeDataUri,
                      allowedMethods: allowed,
                      message: data.message,
                    });
                    setSetupMethod(allowed.authenticatorApp ? 'totp' : allowed.emailOtp ? 'email' : 'passkey');
                    setEmail2faCodeSent(false);
                    setSetup2faCode('');
                    setPasskeyDeviceName('');
                    setMode('setup-2fa');
                    setSuccessMessage('Previous 2FA reset. Set up your new 2FA method below.');
                  }
                } catch (err: any) {
                  setErrorMessage(err.message || 'Invalid or expired reset verification code.');
                } finally {
                  setLoading(false);
                }
              }}
              className="flex-1 flex flex-col space-y-4"
            >
              <div className="space-y-2 mt-auto">
                <label htmlFor="reset-twofa-code" className="text-sm font-medium text-slate-700 dark:text-slate-300">
                  Email Reset Code
                </label>
                <input
                  type="text"
                  id="reset-twofa-code"
                  inputMode="numeric"
                  maxLength={6}
                  pattern="\d{6}"
                  required
                  placeholder="000000"
                  className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 px-3 text-center tracking-[0.2em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                  value={reset2faCode}
                  onChange={(e) => setReset2faCode(e.target.value.replace(/\D/g, ''))}
                />
              </div>

              <div className="flex gap-3 mb-12 pt-1">
                <button
                  type="button"
                  onClick={() => { setMode('login-2fa'); clearMessages(); }}
                  className="w-1/3 h-10 inline-flex items-center justify-center border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white rounded-lg text-sm font-semibold transition-colors"
                >
                  Back
                </button>
                <button
                  type="submit"
                  disabled={loading || reset2faCode.length !== 6}
                  className="w-2/3 h-10 inline-flex items-center justify-center bg-sky-600 hover:bg-sky-500 disabled:opacity-50 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors"
                >
                  {loading ? 'Resetting...' : 'Verify & Reset 2FA'}
                </button>
              </div>
            </form>
          )}

          {/* ==========================================
                 MANDATORY 2FA ENROLLMENT MODE
                 ========================================== */}
          {mode === 'setup-2fa' && twoFactorSetupData && (
            <form onSubmit={handleComplete2faSetupSubmit} className="flex-1 flex flex-col space-y-4">
              {(() => {
                const allowed = twoFactorSetupData.allowedMethods || { authenticatorApp: true, emailOtp: true, passkey: true };
                const count = [allowed.authenticatorApp, allowed.emailOtp, allowed.passkey].filter(Boolean).length;
                if (count <= 1) return null;
                return (
                  <div className="flex rounded-xl bg-slate-100 dark:bg-[#181A20] border border-slate-200 dark:border-slate-800 p-1 text-xs font-medium">
                    {allowed.authenticatorApp && (
                      <button
                        type="button"
                        onClick={() => { setSetupMethod('totp'); setSetup2faCode(''); clearMessages(); }}
                        className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${setupMethod === 'totp' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                      >
                        Authenticator
                      </button>
                    )}
                    {allowed.emailOtp && (
                      <button
                        type="button"
                        onClick={() => { setSetupMethod('email'); setSetup2faCode(''); clearMessages(); }}
                        className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${setupMethod === 'email' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                      >
                        Email 2FA
                      </button>
                    )}
                    {allowed.passkey && (
                      <button
                        type="button"
                        onClick={() => { setSetupMethod('passkey'); clearMessages(); }}
                        className={`flex-1 py-1.5 px-2 rounded-lg transition-colors cursor-pointer ${setupMethod === 'passkey' ? 'bg-white dark:bg-slate-800 text-slate-900 dark:text-white shadow-xs font-semibold' : 'text-slate-500 dark:text-slate-400'}`}
                      >
                        Passkey
                      </button>
                    )}
                  </div>
                );
              })()}

              {setupMethod === 'totp' && (
                <>
                  <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-[#181A20] border border-slate-200 dark:border-slate-700/80 flex items-center gap-4">
                    <div className="p-2 bg-white rounded-xl border border-slate-200 shadow-xs shrink-0">
                      <img
                        src={twoFactorSetupData.qrCodeDataUri}
                        alt="2FA Authenticator QR Code"
                        className="w-32 h-32 block"
                      />
                    </div>

                    <div className="min-w-0 flex-1 space-y-2">
                      <p className="text-xs text-slate-600 dark:text-slate-300 leading-relaxed">
                        Scan the QR code with your authenticator app, or copy the setup key below.
                      </p>

                      <div className="space-y-1">
                        <div className="text-[11px] font-medium text-slate-500 dark:text-slate-400">
                          Manual setup key
                        </div>
                        <div className="flex items-center gap-1.5">
                          <code className="flex-1 min-w-0 px-2 py-1.5 rounded-lg bg-white dark:bg-[#0D0F14] border border-slate-200 dark:border-slate-700 font-mono text-[11px] text-slate-800 dark:text-slate-200 select-all truncate">
                            {twoFactorSetupData.sharedKey}
                          </code>
                          <button
                            type="button"
                            onClick={() => {
                              navigator.clipboard?.writeText(twoFactorSetupData.sharedKey).catch(() => {});
                              setCopiedSetupKey(true);
                              setTimeout(() => setCopiedSetupKey(false), 1800);
                            }}
                            className="px-2.5 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 text-xs font-medium text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800 transition-colors shrink-0"
                          >
                            {copiedSetupKey ? 'Copied' : 'Copy'}
                          </button>
                        </div>
                      </div>
                    </div>
                  </div>

                  <div className="space-y-2 mt-auto">
                    <label htmlFor="setup-twofa-code" className="text-sm font-medium text-slate-700 dark:text-slate-300">
                      Verification Code
                    </label>
                    <input
                      type="text"
                      id="setup-twofa-code"
                      name="otp"
                      inputMode="numeric"
                      autoComplete="one-time-code"
                      maxLength={6}
                      pattern="\d{6}"
                      required
                      placeholder="000000"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 px-3 text-center tracking-[0.2em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                      value={setup2faCode}
                      onChange={(e) => setSetup2faCode(e.target.value.replace(/\D/g, ''))}
                    />
                  </div>
                </>
              )}

              {setupMethod === 'email' && (
                <div className="mt-auto space-y-3">
                  <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-[#181A20] border border-slate-200 dark:border-slate-700/80 flex items-center justify-between gap-3">
                    <p className="text-xs text-slate-600 dark:text-slate-300 leading-relaxed">
                      Receive a 6-digit verification code via email to enable Email 2FA.
                    </p>
                    <button
                      type="button"
                      disabled={loading}
                      onClick={async () => {
                        clearMessages();
                        setLoading(true);
                        try {
                          const res = await api.sendEmailTwoFactorCode(twoFactorSetupData.setupToken);
                          setEmail2faCodeSent(true);
                          setSuccessMessage(res.message || 'Verification code sent.');
                        } catch (err: any) {
                          setErrorMessage(err.message || 'Failed to send verification email.');
                        } finally {
                          setLoading(false);
                        }
                      }}
                      className="px-3 py-1.5 rounded-lg border border-slate-300 dark:border-slate-700 text-xs font-semibold text-slate-700 dark:text-slate-200 hover:bg-slate-100 dark:hover:bg-slate-800 shrink-0 cursor-pointer"
                    >
                      {email2faCodeSent ? 'Resend' : 'Send Code'}
                    </button>
                  </div>
                  <div className="space-y-2">
                    <label htmlFor="setup-email-twofa-code" className="text-sm font-medium text-slate-700 dark:text-slate-300">
                      Email Verification Code
                    </label>
                    <input
                      type="text"
                      id="setup-email-twofa-code"
                      inputMode="numeric"
                      maxLength={6}
                      pattern="\d{6}"
                      required
                      placeholder="000000"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 px-3 text-center tracking-[0.2em] font-mono font-bold text-base text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                      value={setup2faCode}
                      onChange={(e) => setSetup2faCode(e.target.value.replace(/\D/g, ''))}
                    />
                  </div>
                </div>
              )}

              {setupMethod === 'passkey' && (
                <div className="mt-auto space-y-3">
                  <div className="p-3.5 rounded-xl bg-slate-50 dark:bg-[#181A20] border border-slate-200 dark:border-slate-700/80 text-xs text-slate-600 dark:text-slate-300 leading-relaxed">
                    Register a FIDO2 / WebAuthn passkey (Touch ID, Windows Hello, or hardware security key) to complete 2FA setup.
                  </div>
                  <div className="space-y-2">
                    <label htmlFor="setup-passkey-name" className="text-sm font-medium text-slate-700 dark:text-slate-300">
                      Passkey Label
                    </label>
                    <input
                      type="text"
                      id="setup-passkey-name"
                      placeholder="e.g. MacBook Touch ID"
                      className="w-full bg-slate-50 dark:bg-[#181A20] border border-slate-300 dark:border-slate-700/80 rounded-lg py-2.5 px-3 text-sm text-slate-900 dark:text-white placeholder-slate-400 dark:placeholder-slate-500 focus:outline-none focus:ring-2 focus:ring-sky-500/20 focus:border-sky-500"
                      value={passkeyDeviceName}
                      onChange={(e) => setPasskeyDeviceName(e.target.value)}
                    />
                  </div>
                </div>
              )}

              <div className="flex gap-3 mb-12 pt-1">
                <button
                  type="button"
                  onClick={() => {
                    setMode('login');
                    setTwoFactorSetupData(null);
                    setSetup2faCode('');
                    clearMessages();
                  }}
                  className="w-1/3 h-10 inline-flex items-center justify-center border border-slate-300 dark:border-slate-700 text-slate-600 dark:text-slate-400 hover:text-slate-900 dark:hover:text-white rounded-lg text-sm font-semibold transition-colors"
                >
                  Cancel
                </button>
                {setupMethod === 'passkey' ? (
                  <button
                    type="button"
                    disabled={loading}
                    onClick={async () => {
                      clearMessages();
                      setLoading(true);
                      try {
                        const res = await api.registerPasskey(passkeyDeviceName.trim() || 'Passkey / Security Key', twoFactorSetupData.setupToken, rememberDevice);
                        if (res.user) {
                          setTwoFactorSetupData(null);
                          onLoginSuccess(res.user);
                        }
                      } catch (err: any) {
                        setErrorMessage(err.message || 'Failed to register passkey.');
                      } finally {
                        setLoading(false);
                      }
                    }}
                    className="w-2/3 h-10 inline-flex items-center justify-center bg-sky-600 hover:bg-sky-500 disabled:opacity-50 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors"
                  >
                    {loading ? 'Registering...' : 'Register Passkey & Sign In'}
                  </button>
                ) : (
                  <button
                    type="submit"
                    disabled={loading || setup2faCode.length !== 6}
                    className="w-2/3 h-10 inline-flex items-center justify-center bg-sky-600 hover:bg-sky-500 disabled:opacity-50 text-white text-sm font-semibold px-4 rounded-lg shadow-sm transition-colors"
                  >
                    {loading ? 'Verifying...' : 'Verify & Sign In'}
                  </button>
                )}
              </div>
            </form>
          )}

          {mode !== 'setup-2fa' && mode !== 'login-2fa' && mode !== 'reset-2fa' && (
            <div className="mt-8 text-center">
              {mode === 'login' ? (
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  New to Zepwire?{' '}
                  <a
                    href="#"
                    onClick={(e) => { e.preventDefault(); setMode('register'); clearMessages(); }}
                    className="text-sky-600 dark:text-sky-400 hover:underline transition-colors font-semibold"
                  >
                    Create an account
                  </a>
                </p>
              ) : (
                <p className="text-xs text-slate-500 dark:text-slate-400">
                  Already have an account?{' '}
                  <a
                    href="#"
                    onClick={(e) => { e.preventDefault(); setMode('login'); clearMessages(); }}
                    className="text-sky-600 dark:text-sky-400 hover:underline transition-colors font-semibold"
                  >
                    Back to Sign In
                  </a>
                </p>
              )}
            </div>
          )}

          </div>
        </section>
      </main>
    </div>
  );
}



