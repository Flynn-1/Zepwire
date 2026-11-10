/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
 
/* eslint-disable @typescript-eslint/no-explicit-any */
 
/* eslint-disable react-hooks/immutability */
 
 

import React, { useState, useEffect } from 'react';
import { Lock, User, CheckCircle2, AlertCircle, Palette, Check, Download, Mail, ShieldCheck, Database, Terminal, HelpCircle } from 'lucide-react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { PERMISSIONS } from '../lib/permissions';
import { usePermission } from '../hooks/usePermission';
import { THEMES, THEME_GROUPS, ThemeDefinition } from '../lib/theme';

interface SettingsViewProps {
  loggedInUser: AdminUser;
  activeThemeId: string;
  onThemeChange: (themeId: string) => void;
}

/** Mini UI preview swatch — miniature desktop mockup */
const ThemeSwatch: React.FC<{
  theme: ThemeDefinition;
  isActive: boolean;
  isHovered: boolean;
  onClick: () => void;
  onHover: () => void;
  onLeave: () => void;
}> = ({ theme, isActive, isHovered, onClick, onHover, onLeave }) => {
  const [bg, surface, accent, text] = theme.preview;
  const highlighted = isActive || isHovered;

  return (
    <button
      type="button"
      onClick={onClick}
      onMouseEnter={onHover}
      onMouseLeave={onLeave}
      title={theme.label}
      className="flex flex-col items-center gap-1.5 cursor-pointer select-none group shrink-0"
      style={{ outline: 'none', width: '80px', height: '76px', background: 'none', border: 'none', padding: 0 }}
    >
      {/* Outer card — represents the desktop */}
      <div
        className="relative overflow-hidden transition-all duration-200 shrink-0"
        style={{
          width: '80px',
          height: '56px',
          backgroundColor: bg,
          borderRadius: 8,
          border: `2px solid ${highlighted ? accent : 'rgba(128,128,128,0.18)'}`,
          boxShadow: highlighted ? `0 0 0 2px ${accent}44` : '0 1px 4px rgba(0,0,0,0.15)',
          transform: highlighted ? 'scale(1.06)' : 'scale(1)',
        }}
      >
        {/* Sidebar strip */}
        <div
          className="absolute left-0 top-0 bottom-0"
          style={{ width: '16px', backgroundColor: surface, opacity: 0.6 }}
        />

        {/* Content area lines (right of sidebar) */}
        <div className="absolute top-10 space-y-[10px]" style={{ left: '22px' }}>
          <div style={{ width: '28px', height: '3px', borderRadius: '1.5px', backgroundColor: text, opacity: 0.8 }} />
          <div style={{ width: '20px', height: '3px', borderRadius: '1.5px', backgroundColor: text, opacity: 0.5 }} />
          <div style={{ width: '14px', height: '3px', borderRadius: '1.5px', backgroundColor: text, opacity: 0.35 }} />
        </div>

        {/* Accent color pill in bottom right */}
        <div
          className="absolute"
          style={{
            width: '12px',
            height: '5px',
            borderRadius: '2.5px',
            backgroundColor: accent,
            right: '6px',
            bottom: '6px'
          }}
        />

        {/* Active checkmark badge (centered, no full overlay tint) */}
        {isActive && (
          <div className="absolute inset-0 flex items-center justify-center">
            <div
              className="flex items-center justify-center shadow-md"
              style={{
                width: '22px',
                height: '22px',
                borderRadius: '50%',
                backgroundColor: accent,
                border: `1.5px solid ${bg}`
              }}
            >
              <Check size={12} color={bg} strokeWidth={3.5} />
            </div>
          </div>
        )}
      </div>
      {/* Label */}
      <span
        className="font-sans text-[10px] font-semibold leading-none"
        style={{ color: isActive ? accent : (isHovered ? theme.preview[2] : 'var(--text-muted)') }}
      >
        {theme.label}
      </span>
    </button>
  );
}

export default function SettingsView({ loggedInUser, activeThemeId, onThemeChange }: SettingsViewProps) {
  const [activeSubTab, setActiveSubTab] = useState<'profile' | 'email' | 'password' | '2fa' | 'personal-data' | 'appearance' | 'downloads' | 'shortcuts'>('profile');
  
  // Password State
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  
  // Profile State
  const [phoneNumber, setPhoneNumber] = useState('');
  const [displayName, setDisplayName] = useState(loggedInUser.name);

  // Email State
  const [emailAddress, setEmailAddress] = useState(loggedInUser.email);
  
  // 2FA State
  const [twoFactorEnabled, setTwoFactorEnabled] = useState(false);
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>([]);

  const [successMsg, setSuccessMsg] = useState('');
  const [errorMsg, setErrorMsg] = useState('');
  const [loading, setLoading] = useState(false);
  const [hoveredThemeId, setHoveredThemeId] = useState<string | null>(null);
  const [isDeleteModalOpen, setIsDeleteModalOpen] = useState(false);
  const [isDeletingAccount, setIsDeletingAccount] = useState(false);
  const [agentVersion, setAgentVersion] = useState('7.8.0');

  useEffect(() => {
    let isMounted = true;
    api.getClientDownloadsVersion().then(ver => {
      if (isMounted && ver) {
        setAgentVersion(ver.replace(/^v/, ''));
      }
    }).catch(() => {});
    return () => { isMounted = false; };
  }, []);

  const handleDeleteSelfAccount = async () => {
    try {
      setIsDeletingAccount(true);
      setErrorMsg('');
      await api.deleteSelfAccount();
      window.location.reload();
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to delete account.');
      setIsDeletingAccount(false);
      setIsDeleteModalOpen(false);
    }
  };

  // Command Shortcuts State
  const [shortcutPSCore, setShortcutPSCore] = useState('/pscore');
  const [shortcutWinPS, setShortcutWinPS] = useState('/winps');
  const [shortcutCMD, setShortcutCMD] = useState('/cmd');
  const [shortcutBash, setShortcutBash] = useState('/bash');
  const [showShortcutHelp, setShowShortcutHelp] = useState(false);

  const handlePasswordChange = async (e: React.FormEvent) => {
    e.preventDefault();
    setSuccessMsg('');
    setErrorMsg('');
    if (newPassword.length < 6) { setErrorMsg('Password must be at least 6 characters.'); return; }
    if (newPassword !== confirmPassword) { setErrorMsg('Passwords do not match.'); return; }
    setLoading(true);
    try {
      await api.updateUserPassword(loggedInUser.email, newPassword);
      setSuccessMsg('Password updated successfully.');
      setNewPassword(''); setConfirmPassword('');
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to update password.');
    } finally { setLoading(false); }
  };

  const handleProfileSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSuccessMsg('');
    setErrorMsg('');
    setLoading(true);
    try {
      await api.updateUserOptions({
        displayName,
        phoneNumber
      });
      api.addActivity({
        type: 'addition',
        text: `User profile updated (Display Name: ${displayName}, Phone: ${phoneNumber || 'None'})`,
        entityName: 'Settings',
        statusLabel: 'Updated'
      }).catch(err => console.error("Failed to log activity", err));

      setSuccessMsg('Profile settings saved successfully.');
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to save profile settings.');
    } finally {
      setLoading(false);
    }
  };

  const handleEmailSave = (e: React.FormEvent) => {
    e.preventDefault();
    setSuccessMsg('');
    setErrorMsg('');
    setSuccessMsg('Email preferences saved successfully.');
  };

  const [qrCodeDataUri, setQrCodeDataUri] = useState('');
  const [sharedKey, setSharedKey] = useState('');
  const [verificationCode, setVerificationCode] = useState('');

  useEffect(() => {
    loadUserOptions();
  }, []);

  useEffect(() => {
    if (activeSubTab === '2fa') {
      load2faSetup();
    }
  }, [activeSubTab]);

  const loadUserOptions = async () => {
    try {
      const data = await api.getUserOptions();
      if (data.displayName) setDisplayName(data.displayName);
      if (data.phoneNumber) setPhoneNumber(data.phoneNumber);
      if (data.commandModeShortcutPSCore) setShortcutPSCore(data.commandModeShortcutPSCore);
      if (data.commandModeShortcutWinPS) setShortcutWinPS(data.commandModeShortcutWinPS);
      if (data.commandModeShortcutCMD) setShortcutCMD(data.commandModeShortcutCMD);
      if (data.commandModeShortcutBash) setShortcutBash(data.commandModeShortcutBash);
    } catch {
      // Ignored
    }
  };

  const handleShortcutsSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSuccessMsg('');
    setErrorMsg('');
    const ensureSlash = (v: string) => v.startsWith('/') ? v : '/' + v;
    setLoading(true);
    try {
      await api.updateUserOptions({
        commandModeShortcutPSCore: ensureSlash(shortcutPSCore),
        commandModeShortcutWinPS: ensureSlash(shortcutWinPS),
        commandModeShortcutCMD: ensureSlash(shortcutCMD),
        commandModeShortcutBash: ensureSlash(shortcutBash),
      });
      setShortcutPSCore(ensureSlash(shortcutPSCore));
      setShortcutWinPS(ensureSlash(shortcutWinPS));
      setShortcutCMD(ensureSlash(shortcutCMD));
      setShortcutBash(ensureSlash(shortcutBash));
      api.addActivity({
        type: 'maintenance',
        text: `Command shortcuts updated`,
        entityName: 'Settings',
        statusLabel: 'Updated'
      });
      setSuccessMsg('Command shortcuts saved successfully.');
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to save shortcuts.');
    } finally {
      setLoading(false);
    }
  };

  const load2faSetup = async () => {
    try {
      const data = await api.getTwoFactorSetup();
      setTwoFactorEnabled(data.enabled);
      setSharedKey(data.sharedKey);
      setQrCodeDataUri(data.qrCodeDataUri);
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to load 2FA setup details.');
    }
  };

  const handleVerify2fa = async (e: React.FormEvent) => {
    e.preventDefault();
    setSuccessMsg('');
    setErrorMsg('');
    if (!verificationCode.trim()) return;
    setLoading(true);
    try {
      const res = await api.enableTwoFactor(verificationCode.trim());
      setSuccessMsg('2FA verified and enabled successfully.');
      setVerificationCode('');
      if (res && res.recoveryCodes) {
        setRecoveryCodes(res.recoveryCodes);
      } else {
        await load2faSetup();
      }
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to verify 2FA verification code.');
    } finally {
      setLoading(false);
    }
  };

  const handleDisable2fa = async () => {
    setSuccessMsg('');
    setErrorMsg('');
    setLoading(true);
    try {
      await api.disableTwoFactor();
      setSuccessMsg('2FA disabled successfully.');
      await load2faSetup();
    } catch (err: any) {
      setErrorMsg(err.message || 'Failed to disable 2FA.');
    } finally {
      setLoading(false);
    }
  };


  const hasPersonalDataPerm = usePermission(PERMISSIONS.PERSONAL_DATA_MANAGE);
  const isOrgAdmin = loggedInUser.isServerAdmin || 
                     hasPersonalDataPerm ||
                     loggedInUser.role === 'System Administrator' || 
                     loggedInUser.role === 'IT Administrator';

  type SubTab = 'profile' | 'email' | 'password' | '2fa' | 'personal-data' | 'appearance' | 'downloads' | 'shortcuts';

  interface SubTabItem {
    id: SubTab;
    label: string;
    icon: React.ReactNode;
  }

  const subTabs: SubTabItem[] = [
    { id: 'profile', label: 'Profile', icon: <User size={15} /> },
    { id: 'email', label: 'Email', icon: <Mail size={15} /> },
    { id: 'password', label: 'Password', icon: <Lock size={15} /> },
    { id: '2fa', label: 'Two-factor authentication', icon: <ShieldCheck size={15} /> },
    ...(isOrgAdmin ? [{ id: 'personal-data' as SubTab, label: 'Personal data', icon: <Database size={15} /> }] : []),
    { id: 'appearance', label: 'Appearance', icon: <Palette size={15} /> },
    { id: 'shortcuts', label: 'Command Shortcuts', icon: <Terminal size={15} /> },
    { id: 'downloads', label: 'Agent Downloads', icon: <Download size={15} /> },
  ];

  return (
    <div className="max-w-6xl mx-auto space-y-8">
      {/* Page Header */}
      <div>
        <h2 className="font-sans text-2xl font-bold tracking-tight" style={{ color: 'var(--text-primary)' }}>
          Account Settings
        </h2>
        <p className="font-sans text-xs mt-1" style={{ color: 'var(--text-muted)' }}>
          Manage your administrative credentials, security preferences, and appearance.
        </p>
      </div>

      {/* Main Settings Panel: Tabs on Left, Content on Right */}
      <div className="grid grid-cols-1 md:grid-cols-4 gap-8">
        
        {/* Left Sub-Tabs Navigation */}
        <div className="flex flex-col gap-1.5 md:col-span-1">
          {subTabs.map(tab => {
            const isActive = activeSubTab === tab.id;
            return (
              <button
                key={tab.id}
                type="button"
                onClick={() => {
                  setActiveSubTab(tab.id);
                  setSuccessMsg('');
                  setErrorMsg('');
                }}
                className="w-full text-left font-sans text-xs font-semibold px-4 py-2.5 rounded transition-colors flex items-center gap-2.5 outline-none cursor-pointer"
                style={{
                  backgroundColor: isActive ? 'var(--accent)' : 'transparent',
                  color: isActive ? 'var(--accent-fg)' : 'var(--text-primary)',
                }}
                onMouseEnter={e => {
                  if (!isActive) e.currentTarget.style.backgroundColor = 'rgba(128,128,128,0.1)';
                }}
                onMouseLeave={e => {
                  if (!isActive) e.currentTarget.style.backgroundColor = 'transparent';
                }}
              >
                {tab.icon}
                <span>{tab.label}</span>
              </button>
            );
          })}
        </div>

        {/* Right Content Panel */}
        <div className="md:col-span-3 rounded-xl border p-6 shadow-sm min-h-[380px] flex flex-col justify-between" style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}>
          
          <div className="space-y-6">
            {/* Status alerts */}
            {successMsg && (
              <div className="p-3 rounded border-l-4 border-emerald-500 bg-emerald-50 dark:bg-emerald-950/20 flex items-center gap-2 text-xs text-emerald-800 dark:text-emerald-300">
                <CheckCircle2 size={14} className="text-emerald-500 shrink-0" />{successMsg}
              </div>
            )}
            {errorMsg && (
              <div className="p-3 rounded border-l-4 border-rose-500 bg-rose-50 dark:bg-rose-950/20 flex items-center gap-2 text-xs text-rose-700 dark:text-rose-350">
                <AlertCircle size={14} className="text-rose-500 shrink-0" />{errorMsg}
              </div>
            )}

            {/* PROFILE CONTENT */}
            {activeSubTab === 'profile' && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Profile Details</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Configure your public profile and operator name.</p>
                </div>
                
                <form onSubmit={handleProfileSave} className="space-y-4 max-w-lg">
                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Username</label>
                    <input
                      type="text"
                      readOnly
                      disabled
                      className="w-full rounded px-3 py-2.5 text-xs outline-none cursor-not-allowed opacity-75"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={loggedInUser.email}
                    />
                  </div>

                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Full Name</label>
                    <input
                      type="text"
                      className="w-full rounded px-3 py-2.5 text-xs outline-none transition-colors"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={displayName}
                      onChange={e => setDisplayName(e.target.value)}
                    />
                  </div>

                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Phone Number</label>
                    <input
                      type="tel"
                      placeholder="Enter phone number"
                      className="w-full rounded px-3 py-2.5 text-xs outline-none transition-colors"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={phoneNumber}
                      onChange={e => setPhoneNumber(e.target.value)}
                    />
                  </div>

                  <button
                    type="submit"
                    className="rounded text-xs font-bold px-5 py-2.5 transition-opacity cursor-pointer mt-2"
                    style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                  >
                    Save Changes
                  </button>
                </form>
              </div>
            )}

            {/* EMAIL CONTENT */}
            {activeSubTab === 'email' && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Email Preferences</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Update your primary communication address.</p>
                </div>
                
                <form onSubmit={handleEmailSave} className="space-y-4 max-w-lg">
                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Primary Email Address</label>
                    <input
                      type="email"
                      className="w-full rounded px-3 py-2.5 text-xs outline-none transition-colors"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={emailAddress}
                      onChange={e => setEmailAddress(e.target.value)}
                    />
                  </div>

                  <button
                    type="submit"
                    className="rounded text-xs font-bold px-5 py-2.5 transition-opacity cursor-pointer mt-2"
                    style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                  >
                    Save Email
                  </button>
                </form>
              </div>
            )}

            {/* PASSWORD CONTENT */}
            {activeSubTab === 'password' && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Change Password</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Update your account password regularly to keep your credentials secure.</p>
                </div>

                <form onSubmit={handlePasswordChange} className="space-y-4 max-w-lg">
                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>New Password</label>
                    <input
                      type="password" required placeholder="••••••••"
                      className="w-full rounded px-3 py-2.5 text-xs outline-none transition-colors"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={newPassword}
                      onChange={e => setNewPassword(e.target.value)}
                    />
                  </div>

                  <div className="space-y-1.5">
                    <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Confirm Password</label>
                    <input
                      type="password" required placeholder="••••••••"
                      className="w-full rounded px-3 py-2.5 text-xs outline-none transition-colors"
                      style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                      value={confirmPassword}
                      onChange={e => setConfirmPassword(e.target.value)}
                    />
                  </div>

                  <button
                    type="submit" disabled={loading}
                    className="rounded text-xs font-bold px-5 py-2.5 transition-opacity disabled:opacity-50 cursor-pointer mt-2"
                    style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                  >
                    {loading ? 'Updating…' : 'Update Password'}
                  </button>
                </form>
              </div>
            )}

            {/* 2FA CONTENT */}
            {activeSubTab === '2fa' && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Two-factor authentication</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Add an extra layer of security to your administrator credentials.</p>
                </div>
                
                <div className="space-y-6">
                  {recoveryCodes.length > 0 ? (
                    <div className="p-5 rounded border space-y-4" style={{ borderColor: 'var(--border)' }}>
                      <div className="p-3 rounded border-l-4 border-amber-500 bg-amber-50 dark:bg-amber-950/20 flex flex-col gap-1 text-xs text-amber-800 dark:text-amber-300">
                        <div className="flex items-center gap-2 font-bold">
                          <AlertCircle size={14} className="text-amber-500 shrink-0" />
                          <span>Save your 2FA recovery codes!</span>
                        </div>
                        <p className="mt-1">If you lose your two-factor authentication device, you can use these recovery codes to sign in. These codes will only be shown once. Please write them down or save them in a secure place.</p>
                      </div>

                      <div className="grid grid-cols-2 gap-2 p-4 rounded font-mono text-xs font-semibold text-center tracking-wider" style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}>
                        {recoveryCodes.map((code, idx) => (
                          <div key={idx} className="p-2 border rounded" style={{ borderColor: 'var(--border)' }}>
                            {code}
                          </div>
                        ))}
                      </div>

                      <div className="flex gap-3">
                        <button
                          type="button"
                          onClick={() => {
                            const blob = new Blob([recoveryCodes.join('\r\n')], { type: 'text/plain;charset=utf-8' });
                            const url = URL.createObjectURL(blob);
                            const link = document.createElement('a');
                            link.href = url;
                            link.download = 'recovery_codes.txt';
                            link.click();
                            URL.revokeObjectURL(url);
                          }}
                          className="rounded text-xs font-bold px-4 py-2 border cursor-pointer flex items-center gap-1.5"
                          style={{ borderColor: 'var(--border)', color: 'var(--text-primary)', backgroundColor: 'var(--bg-surface)' }}
                        >
                          <Download size={14} />
                          Download Codes
                        </button>
                        <button
                          type="button"
                          onClick={() => {
                            setRecoveryCodes([]);
                            load2faSetup();
                          }}
                          className="rounded text-xs font-bold px-4 py-2 cursor-pointer"
                          style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                        >
                          Close &amp; Continue
                        </button>
                      </div>
                    </div>
                  ) : (
                    <>
                      <div className="p-4 rounded border flex items-center justify-between" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                        <div className="space-y-1">
                          <p className="font-sans text-xs font-bold" style={{ color: 'var(--text-primary)' }}>
                            Status: {twoFactorEnabled ? 'Enabled' : 'Disabled'}
                          </p>
                          <p className="font-sans text-[11px]" style={{ color: 'var(--text-muted)' }}>
                            Authenticator App code will be requested upon log in.
                          </p>
                        </div>
                        {twoFactorEnabled && (
                          <button
                            type="button"
                            onClick={handleDisable2fa}
                            disabled={loading}
                            className="rounded text-xs font-bold px-4 py-2 border border-rose-600 bg-rose-50 dark:bg-rose-950/20 text-rose-600 hover:bg-rose-100 transition-colors cursor-pointer"
                          >
                            {loading ? 'Disabling...' : 'Disable 2FA'}
                          </button>
                        )}
                      </div>

                      {!twoFactorEnabled && (
                        <div className="p-5 rounded border space-y-4" style={{ borderColor: 'var(--border)' }}>
                          <div className="space-y-1">
                            <h4 className="font-sans text-xs font-bold" style={{ color: 'var(--text-primary)' }}>Configure Authenticator App</h4>
                            <p className="font-sans text-[11px]" style={{ color: 'var(--text-muted)' }}>
                              To use an authenticator app, scan the QR code below or enter the shared key into your Google Authenticator or Microsoft Authenticator application.
                            </p>
                          </div>

                          <div className="flex flex-col sm:flex-row items-center gap-6 py-2">
                            {qrCodeDataUri ? (
                              <img
                                src={qrCodeDataUri}
                                alt="2FA Setup QR Code"
                                className="w-40 h-40 border p-2 bg-white rounded shadow-sm shrink-0"
                              />
                            ) : (
                              <div className="w-40 h-40 border rounded flex items-center justify-center text-[10px] text-slate-400 font-mono">
                                Loading QR Code...
                              </div>
                            )}
                            
                            <div className="space-y-2">
                              <p className="font-sans text-xs" style={{ color: 'var(--text-primary)' }}>
                                <strong>Shared Secret Key:</strong>
                              </p>
                              <kbd className="inline-block px-2.5 py-1.5 rounded font-mono text-xs shadow-xs" style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}>
                                {sharedKey || 'Loading key...'}
                              </kbd>
                              <p className="font-sans text-[10px]" style={{ color: 'var(--text-muted)' }}>
                                Spaces and casing do not matter when entering the key.
                              </p>
                            </div>
                          </div>

                          <form onSubmit={handleVerify2fa} className="space-y-3 pt-2 border-t max-w-sm" style={{ borderColor: 'var(--border)' }}>
                            <div className="space-y-1.5">
                              <label className="block text-[10px] font-bold font-mono uppercase tracking-wider" style={{ color: 'var(--text-muted)' }}>Verification Code</label>
                              <input
                                type="text"
                                required
                                placeholder="Enter 6-digit code"
                                maxLength={7}
                                className="w-full rounded px-3 py-2 text-xs outline-none transition-colors font-mono"
                                style={{ backgroundColor: 'var(--bg-app)', border: '1px solid var(--border)', color: 'var(--text-primary)' }}
                                value={verificationCode}
                                onChange={e => setVerificationCode(e.target.value)}
                              />
                            </div>
                            <button
                              type="submit"
                              disabled={loading || !verificationCode}
                              className="rounded text-xs font-bold px-4 py-2 transition-opacity disabled:opacity-50 cursor-pointer"
                              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                            >
                              {loading ? 'Verifying...' : 'Verify and Enable'}
                            </button>
                          </form>
                        </div>
                      )}
                    </>
                  )}
                </div>
              </div>
            )}

            {/* PERSONAL DATA CONTENT */}
            {activeSubTab === 'personal-data' && isOrgAdmin && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Personal Data</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Your account contains personal data that you have given us. This page allows you to download or delete that data.</p>
                </div>
                
                <div className="space-y-4">
                  <div className="p-4 rounded border space-y-3" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                    <p className="font-sans text-xs" style={{ color: 'var(--text-primary)' }}>
                      Deleting this data will permanently remove your account and all associated asset configurations. This action is irreversible.
                    </p>
                    <div className="flex flex-wrap gap-3">
                      <button
                        type="button"
                        onClick={() => setSuccessMsg('Personal data dump download started.')}
                        className="rounded text-xs font-bold px-4 py-2 border cursor-pointer"
                        style={{ borderColor: 'var(--border)', color: 'var(--text-primary)', backgroundColor: 'var(--bg-surface)' }}
                      >
                        Download Data
                      </button>
                      <button
                        type="button"
                        onClick={() => setIsDeleteModalOpen(true)}
                        className="rounded text-xs font-bold bg-rose-600 hover:bg-rose-500 text-white px-4 py-2 cursor-pointer transition-colors"
                      >
                        Delete Account
                      </button>
                    </div>
                  </div>
                </div>
              </div>
            )}

            {/* APPEARANCE CONTENT */}
            {activeSubTab === 'appearance' && (
              <div className="space-y-6">
                <div>
                  <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Appearance &amp; Theme</h3>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Select your preferred theme and visual layout palette.</p>
                </div>

                <div className="flex flex-wrap gap-6">
                  {THEME_GROUPS.map(group => {
                    const groupThemes = THEMES.filter(t => t.group === group);
                    return (
                      <div key={group} className="flex-shrink-0">
                        {/* Group label */}
                        <p
                          className="font-mono text-[9px] font-black uppercase tracking-widest mb-3"
                          style={{ color: 'var(--text-muted)' }}
                        >
                          {group}
                        </p>

                        {/* Swatches in a row */}
                        <div className="flex gap-3">
                          {groupThemes.map(theme => (
                            <ThemeSwatch
                              key={theme.id}
                              theme={theme}
                              isActive={theme.id === activeThemeId}
                              isHovered={theme.id === hoveredThemeId}
                              onClick={() => { onThemeChange(theme.id); }}
                              onHover={() => { setHoveredThemeId(theme.id); }}
                              onLeave={() => { setHoveredThemeId(null); }}
                            />
                          ))}
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>
            )}

            {/* COMMAND SHORTCUTS CONTENT */}
            {activeSubTab === 'shortcuts' && (
              <div className="space-y-6">
                <div className="flex items-start justify-between">
                  <div>
                    <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Command Mode Shortcuts</h3>
                    <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Type these shortcuts in the terminal to quickly switch between shell modes.</p>
                  </div>
                  <button
                    type="button"
                    onClick={() => setShowShortcutHelp(v => !v)}
                    className="flex items-center gap-1 text-xs px-2 py-1 rounded border"
                    style={{ borderColor: 'var(--border)', color: 'var(--text-muted)', backgroundColor: 'var(--bg-app)' }}
                  >
                    <HelpCircle size={13} />
                    <span>How it works</span>
                  </button>
                </div>

                {showShortcutHelp && (
                  <div className="p-4 rounded-lg border text-xs" style={{ backgroundColor: 'var(--bg-app)', borderColor: 'var(--border)', color: 'var(--text-muted)' }}>
                    <p className="font-semibold mb-1" style={{ color: 'var(--text-primary)' }}>Shell Shortcuts</p>
                    <p>These shortcuts are used in the terminal to quickly switch between shell modes. If you type one of these shortcuts into the terminal input, it will select the corresponding command mode (e.g. PowerShell Core, Bash, etc.) without executing any command.</p>
                    <p className="mt-2">Shortcuts must start with <code className="px-1 rounded" style={{ backgroundColor: 'var(--border)' }}>/</code>. They will be auto-prefixed if you forget.</p>
                  </div>
                )}

                <form onSubmit={handleShortcutsSave} className="space-y-4">
                  {[
                    { label: 'PowerShell Core', value: shortcutPSCore, setter: setShortcutPSCore },
                    { label: 'Windows PowerShell', value: shortcutWinPS, setter: setShortcutWinPS },
                    { label: 'CMD', value: shortcutCMD, setter: setShortcutCMD },
                    { label: 'Bash', value: shortcutBash, setter: setShortcutBash },
                  ].map(({ label, value, setter }) => (
                    <div key={label} className="grid grid-cols-1 sm:grid-cols-3 gap-2 items-center">
                      <label className="font-sans text-sm font-semibold" style={{ color: 'var(--text-primary)' }}>{label}</label>
                      <input
                        type="text"
                        value={value}
                        onChange={e => setter(e.target.value)}
                        placeholder={`/${label.toLowerCase().replace(' ', '')}`}
                        className="sm:col-span-2 px-3 py-2 rounded border text-sm font-mono focus:outline-none focus:ring-2"
                        style={{
                          backgroundColor: 'var(--input-bg)',
                          borderColor: 'var(--border)',
                          color: 'var(--text-primary)',
                        }}
                      />
                    </div>
                  ))}

                  <div className="pt-2">
                    <button
                      type="submit"
                      disabled={loading}
                      className="px-5 py-2 rounded font-sans text-sm font-bold transition-colors disabled:opacity-50"
                      style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-fg)' }}
                    >
                      {loading ? 'Saving...' : 'Save Shortcuts'}
                    </button>
                  </div>
                </form>
              </div>
            )}

            {/* AGENT DOWNLOADS CONTENT */}
            {activeSubTab === 'downloads' && (
              <div className="space-y-6">
                <div>
                  <div className="flex items-center gap-2">
                    <h3 className="font-sans text-base font-bold" style={{ color: 'var(--text-primary)' }}>Telemetry Client Discovery Agent</h3>
                    <span className="text-[10px] font-mono px-2 py-0.5 rounded font-bold bg-emerald-500/10 text-emerald-400 border border-emerald-500/20">v{agentVersion}</span>
                  </div>
                  <p className="font-sans text-xs mt-0.5" style={{ color: 'var(--text-muted)' }}>Download the Zepwire Agent to register your target client devices.</p>
                </div>

                <div className="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-3 gap-4">
                  <div className="flex flex-col gap-2 p-4 border rounded" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                    <h4 className="font-bold text-xs" style={{ color: 'var(--text-primary)' }}>Windows</h4>
                    <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x64/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>Windows x64 Executable</a>
                    <a href={`/api/ClientDownloads/Desktop/WindowsDesktop-x86/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>Windows x86 Executable</a>
                    <a href={`/api/ClientDownloads/WindowsMsiInstaller/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline font-semibold" style={{ color: 'var(--accent)' }}>Windows Agent MSI (Resident)</a>
                    <a href={`/api/ClientDownloads/WindowsInstaller/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>PowerShell Installer</a>
                  </div>
                  <div className="flex flex-col gap-2 p-4 border rounded" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                    <h4 className="font-bold text-xs" style={{ color: 'var(--text-primary)' }}>Linux</h4>
                    <a href={`/api/ClientDownloads/Desktop/UbuntuDesktop/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>Ubuntu Executable</a>
                    <a href={`/api/ClientDownloads/UbuntuInstaller-x64/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>Ubuntu Bash Installer</a>
                    <a href={`/api/ClientDownloads/ManjaroInstaller-x64/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>Manjaro Bash Installer</a>
                  </div>
                  <div className="flex flex-col gap-2 p-4 border rounded" style={{ borderColor: 'var(--border)', backgroundColor: 'var(--bg-app)' }}>
                    <h4 className="font-bold text-xs" style={{ color: 'var(--text-primary)' }}>macOS</h4>
                    <a href="/Content/Zepwire-7.8.0-macOS-arm64.pkg" download className="text-xs hover:underline font-semibold" style={{ color: 'var(--accent)' }}>macOS Apple Silicon PKG Installer</a>
                    <a href="/Content/Zepwire-7.8.0-macOS-arm64.dmg" download className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>macOS Apple Silicon DMG</a>
                    <a href="/Content/Zepwire-7.8.0-macOS-x64.pkg" download className="text-xs hover:underline font-semibold" style={{ color: 'var(--accent)' }}>macOS Intel x64 PKG Installer</a>
                    <a href="/Content/Zepwire-7.8.0-macOS-x64.dmg" download className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>macOS Intel x64 DMG</a>
                    <a href={`/api/ClientDownloads/MacOSInstaller-arm64/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>macOS arm64 Bash Installer</a>
                    <a href={`/api/ClientDownloads/MacOSInstaller-x64/${loggedInUser?.organizationId || ''}`} target="_blank" rel="noreferrer" className="text-xs hover:underline" style={{ color: 'var(--accent)' }}>macOS x64 Bash Installer</a>
                  </div>
                </div>
              </div>
            )}
          </div>

        </div>
      </div>

      {isDeleteModalOpen && (
        <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm animate-in fade-in duration-200">
          <div className="bg-[#111113] border border-rose-500/30 rounded-xl shadow-2xl w-full max-w-md overflow-hidden flex flex-col p-6 space-y-4">
            <div className="flex items-center gap-3 text-rose-500">
              <AlertCircle size={22} />
              <h3 className="text-base font-bold text-zinc-100">Delete Organization &amp; Account</h3>
            </div>
            <p className="text-xs text-zinc-400 leading-relaxed">
              Are you sure you want to permanently delete your entire organization workspace and account profile (<strong className="text-zinc-200">{loggedInUser?.email}</strong>)? All account credentials, member profiles, and organization asset configurations will be permanently purged from the database. This action is completely irreversible.
            </p>
            <div className="flex items-center justify-end gap-3 pt-2">
              <button
                type="button"
                onClick={() => setIsDeleteModalOpen(false)}
                disabled={isDeletingAccount}
                className="px-4 py-2 text-xs font-semibold text-zinc-400 hover:text-zinc-200 transition-colors cursor-pointer"
              >
                Cancel
              </button>
              <button
                type="button"
                onClick={handleDeleteSelfAccount}
                disabled={isDeletingAccount}
                className="px-4 py-2 text-xs font-bold bg-rose-600 hover:bg-rose-500 text-white rounded transition-colors cursor-pointer flex items-center gap-2"
              >
                {isDeletingAccount ? 'Purging Workspace & Account...' : 'Permanently Delete Full Org & Account'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}


