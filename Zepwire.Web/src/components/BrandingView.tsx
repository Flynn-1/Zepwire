/* Legacy lint rules disabled for legacy code (pragmatic scoping) */
 
/* eslint-disable react-hooks/exhaustive-deps */
/* eslint-disable react-hooks/immutability */
/* eslint-disable @typescript-eslint/no-unused-vars */
 
 
 

import { useState, useEffect, useRef } from 'react';
import { AdminUser } from '../types';
import { api } from '../lib/api';
import { RefreshCw, Save } from 'lucide-react';
import { usePermissionProps } from '../hooks/usePermission';
import { PERMISSIONS, isOrganizationAdmin } from '../lib/permissions';
import { Button, Input, Modal, Card, cn } from './ui';

export default function BrandingView({
  adminUser,
  activeOrgId: propActiveOrgId,
}: {
  adminUser: AdminUser;
  activeOrgId?: string;
}) {
  const [activeOrgId, setActiveOrgId] = useState<string>(
    () => propActiveOrgId || localStorage.getItem('activeOrgId') || adminUser.organizationId
  );
  const { allowed: hasBrandingPermission, disabledProps: brandingDisabledProps } = usePermissionProps(PERMISSIONS.BRANDING_VIEW);
  const canManageBranding = isOrganizationAdmin(adminUser) && hasBrandingPermission;
  const [productName, setProductName] = useState('Zepwire');
  const [currentIcon, setCurrentIcon] = useState<string | null>(null);
  const [newIconFile, setNewIconFile] = useState<File | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<{ text: string, type: 'success' | 'error' } | null>(null);
  const [showResetConfirm, setShowResetConfirm] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (propActiveOrgId) {
      setActiveOrgId(propActiveOrgId);
    }
  }, [propActiveOrgId]);

  useEffect(() => {
    const handleOrgSwitch = (e: Event) => {
      const customEvent = e as CustomEvent<{ orgId?: string }>;
      const newOrg = customEvent.detail?.orgId || localStorage.getItem('activeOrgId') || adminUser.organizationId;
      setActiveOrgId(newOrg);
    };
    window.addEventListener('zepwire_org_switched', handleOrgSwitch);
    return () => window.removeEventListener('zepwire_org_switched', handleOrgSwitch);
  }, [adminUser.organizationId]);

  useEffect(() => {
    loadBranding();
  }, [activeOrgId, adminUser.organizationId]);

  const loadBranding = async () => {
    setLoading(true);
    try {
      const data = await api.getBranding(activeOrgId);
      setProductName(data.product || 'Zepwire');
      setCurrentIcon(data.icon ? `data:image/png;base64,${data.icon}` : null);
    } catch (err) {
      console.error(err);
    }
    setLoading(false);
  };

  const handleFileChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    if (e.target.files && e.target.files[0]) {
      const file = e.target.files[0];
      if (file.size > 5 * 1024 * 1024) {
        setMessage({ text: "File size must be under 5 MB.", type: 'error' });
        if (fileInputRef.current) fileInputRef.current.value = "";
        return;
      }
      setNewIconFile(file);
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!canManageBranding) {
      setMessage({ text: "Only organization administrators can modify branding.", type: 'error' });
      return;
    }
    setSaving(true);
    setMessage(null);
    try {
      const formData = new FormData();
      formData.append("productName", productName);
      if (newIconFile) {
        formData.append("icon", newIconFile);
      }
      await api.updateBranding(activeOrgId, formData);
      setMessage({ text: "Branding saved successfully.", type: 'success' });
      
      if (newIconFile) {
        const reader = new FileReader();
        reader.onload = (e) => setCurrentIcon(e.target?.result as string);
        reader.readAsDataURL(newIconFile);
        setNewIconFile(null);
      }
      window.dispatchEvent(new CustomEvent('zepwire_branding_updated', { detail: { orgId: activeOrgId } }));
    } catch (err) {
      setMessage({ text: "Failed to save branding.", type: 'error' });
    }
    setSaving(false);
  };

  const handleReset = () => {
    if (!canManageBranding) return;
    setShowResetConfirm(true);
  };

  const confirmReset = async () => {
    if (!canManageBranding) return;
    setShowResetConfirm(false);
    setSaving(true);
    try {
      await api.resetBranding(activeOrgId);
      setCurrentIcon(null);
      setProductName("Zepwire");
      setMessage({ text: "Branding reset to defaults.", type: 'success' });
      if (fileInputRef.current) fileInputRef.current.value = "";
      setNewIconFile(null);
      window.dispatchEvent(new CustomEvent('zepwire_branding_updated', { detail: { orgId: activeOrgId } }));
    } catch (err) {
      setMessage({ text: "Failed to reset branding.", type: 'error' });
    }
    setSaving(false);
  };

  if (loading) {
    return <div className="p-8 text-[var(--text-muted)] text-center font-sans text-xs">Loading branding settings...</div>;
  }

  return (
    <div className="max-w-3xl mx-auto space-y-8">
      <div>
        <h2 className="font-sans text-2xl font-bold text-[var(--text-primary)] tracking-tight">Branding</h2>
        <p className="font-sans text-xs text-[var(--text-muted)] mt-1">Customize the portal product name and icon.</p>
      </div>

      <Card
        title="Brand Settings"
        subtitle="Manage custom portal identity and display assets"
      >
        <form onSubmit={handleSubmit} className="space-y-6">
          <Input 
            label="Product Name"
            type="text" 
            required 
            maxLength={25}
            disabled={!canManageBranding}
            value={productName}
            onChange={(e) => setProductName(e.target.value)}
          />

          <div>
            <label className="block text-xs font-semibold text-[var(--text-primary)] mb-2 select-none">
              Portal Icon
            </label>
            <div className="flex items-center gap-6 p-4 bg-[var(--bg-app)] border border-[var(--border)] rounded-xl">
              <div className="shrink-0 bg-[var(--bg-surface)] p-2 rounded-lg border border-[var(--border)] shadow-xs">
                {currentIcon ? (
                  <img src={currentIcon} alt="Brand Icon" className="w-16 h-16 object-contain" />
                ) : (
                  <div className="w-16 h-16 bg-[var(--input-bg)] flex items-center justify-center rounded text-[var(--text-muted)] font-bold text-xs text-center border border-[var(--border)]">
                    Default<br/>Icon
                  </div>
                )}
              </div>

              <div className="flex-1">
                <input 
                  type="file" 
                  accept="image/png"
                  ref={fileInputRef}
                  disabled={!canManageBranding}
                  onChange={handleFileChange}
                  className="w-full bg-[var(--bg-surface)] border border-[var(--border)] rounded-lg px-3 py-2 text-xs text-[var(--text-primary)] focus:outline-none focus:ring-2 focus:ring-[var(--input-focus-ring)] file:mr-4 file:py-1.5 file:px-3 file:rounded-md file:border-0 file:text-xs file:font-semibold file:bg-[var(--accent)]/10 file:text-[var(--accent)] hover:file:bg-[var(--accent)]/20 transition-colors disabled:opacity-50 cursor-pointer"
                />
                <p className="text-xs text-[var(--text-muted)] mt-2 font-medium">Maximum file size: 5 MB. PNG format only.</p>
              </div>
            </div>
          </div>

          <div className="pt-4 flex justify-between items-center border-t border-[var(--border)]">
            <div>
              {message && (
                <div
                  className={cn(
                    'px-4 py-2 rounded-lg font-sans text-xs border',
                    message.type === 'success'
                      ? 'bg-emerald-500/10 text-emerald-500 border-emerald-500/20'
                      : 'bg-rose-500/10 text-rose-500 border-rose-500/20'
                  )}
                >
                  {message.text}
                </div>
              )}
            </div>
            <div className="flex justify-end gap-3">
              <Button 
                type="button" 
                variant="outline"
                onClick={handleReset}
                icon={RefreshCw}
                {...brandingDisabledProps}
                disabled={saving || !canManageBranding}
              >
                Reset
              </Button>
              <Button 
                type="submit" 
                variant="primary"
                icon={Save}
                loading={saving}
                {...brandingDisabledProps}
                disabled={saving || !canManageBranding}
              >
                Submit
              </Button>
            </div>
          </div>
        </form>
      </Card>

      <Modal
        isOpen={showResetConfirm}
        onClose={() => setShowResetConfirm(false)}
        title="Reset Branding?"
        description="Are you sure you want to reset the branding to default? This action cannot be undone."
        maxWidth="sm"
        footer={
          <div className="flex items-center justify-end gap-3">
            <Button 
              type="button" 
              variant="outline"
              onClick={() => setShowResetConfirm(false)}
            >
              Cancel
            </Button>
            <Button 
              type="button" 
              variant="danger"
              onClick={confirmReset}
            >
              Reset to Default
            </Button>
          </div>
        }
      >
        <p className="text-xs text-[var(--text-muted)]">
          Resetting will restore the default product name &quot;Zepwire&quot; and remove any custom uploaded portal icon.
        </p>
      </Modal>
    </div>
  );
}



