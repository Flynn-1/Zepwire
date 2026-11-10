/**
 * CO-1 · Privacy Policy page (static content)
 *
 * Rendered when the URL hash is "#/privacy-policy". Outlines:
 *  - What data Zepwire collects
 *  - How it is used and retained
 *  - GDPR / CCPA rights (access, deletion, portability)
 *  - Contact information
 */
import { Shield, Lock, Trash2, Globe, Mail, ChevronRight } from 'lucide-react';

interface Section {
  icon: React.ReactNode;
  title: string;
  body: React.ReactNode;
}

const sections: Section[] = [
  {
    icon: <Lock size={16} />,
    title: 'Data We Collect',
    body: (
      <ul className="list-disc list-inside space-y-1" role="list">
        <li><strong>Account data:</strong> email address, display name, hashed password.</li>
        <li><strong>Device telemetry:</strong> hostname, OS version, hardware specs, IP address, patch status.</li>
        <li><strong>Script execution logs:</strong> command text, exit codes, output, timestamp, and initiating user.</li>
        <li><strong>Audit logs:</strong> user actions (login, logout, admin changes) with timestamps.</li>
        <li><strong>Session cookies:</strong> ASP.NET Core authentication cookie (essential, HTTP-only, secure).</li>
      </ul>
    ),
  },
  {
    icon: <Shield size={16} />,
    title: 'How We Use Your Data',
    body: (
      <ul className="list-disc list-inside space-y-1" role="list">
        <li>Authentication and authorisation within your Zepwire organisation.</li>
        <li>Remote device management, monitoring, and alerting.</li>
        <li>Security auditing and incident investigation.</li>
        <li>Product improvement (anonymised aggregate usage data only).</li>
      </ul>
    ),
  },
  {
    icon: <Globe size={16} />,
    title: 'Data Sharing',
    body: (
      <p>
        Zepwire does <strong>not</strong> sell or share personal data with third parties for marketing purposes.
        Data may be shared with hosting infrastructure providers (cloud storage, SMTP) strictly as data processors
        under appropriate data processing agreements.
      </p>
    ),
  },
  {
    icon: <Lock size={16} />,
    title: 'Data Retention',
    body: (
      <ul className="list-disc list-inside space-y-1" role="list">
        <li>Account data is retained for the duration of your account and deleted within 30 days of account deletion.</li>
        <li>Script execution results and audit logs are retained for 90 days by default (configurable by your organisation admin).</li>
        <li>Session cookies expire on browser close or after 8 hours of inactivity.</li>
      </ul>
    ),
  },
  {
    icon: <Trash2 size={16} />,
    title: 'Your Rights (GDPR / CCPA)',
    body: (
      <>
        <p className="mb-2">
          EU residents (under GDPR) and California residents (under CCPA) have the following rights:
        </p>
        <ul className="list-disc list-inside space-y-1" role="list">
          <li><strong>Right of Access:</strong> Request a copy of the personal data we hold about you.</li>
          <li><strong>Right to Rectification:</strong> Request correction of inaccurate data.</li>
          <li><strong>Right to Erasure (Article 17):</strong> Request deletion of your personal data. To exercise this right, use the{' '}
            <a href="#/data-deletion-request" className="underline" style={{ color: '#6366f1' }}>
              data deletion request form
            </a>.
          </li>
          <li><strong>Right to Portability:</strong> Request an export of your data in a machine-readable format.</li>
          <li><strong>Right to Object:</strong> Object to processing of your data for particular purposes.</li>
        </ul>
        <p className="mt-2 text-xs" style={{ opacity: 0.7 }}>
          Requests are processed within 30 days. Your organisation admin may have additional controls.
        </p>
      </>
    ),
  },
  {
    icon: <Mail size={16} />,
    title: 'Contact',
    body: (
      <p>
        For privacy-related enquiries, contact your organisation's Zepwire administrator or the data controller
        listed in your organisation's privacy notice. For self-hosted instances, the data controller is the
        organisation that operates the Zepwire server.
      </p>
    ),
  },
];

export function PrivacyPolicyView() {
  return (
    <div className="max-w-3xl mx-auto py-8 px-2">
      {/* Header */}
      <div className="flex items-center gap-3 mb-8">
        <div
          className="w-10 h-10 rounded-xl flex items-center justify-center flex-shrink-0"
          style={{ backgroundColor: 'rgba(99,102,241,0.12)', color: '#6366f1' }}
          aria-hidden="true"
        >
          <Shield size={20} />
        </div>
        <div>
          <h1 className="text-xl font-bold" style={{ color: 'var(--text-primary)' }}>
            Privacy Policy
          </h1>
          <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
            Last updated: October 2026 &mdash; GDPR &amp; CCPA compliant
          </p>
        </div>
      </div>

      <p className="text-sm mb-8 leading-relaxed" style={{ color: 'var(--text-muted)' }}>
        This Privacy Policy describes how Zepwire (the &quot;Service&quot;) collects, uses, and protects
        personal data when you or your organisation uses the platform. Zepwire is a self-hosted Remote
        Monitoring &amp; Management (RMM) tool — the data controller is the organisation operating
        the Zepwire server, not the Zepwire project maintainers.
      </p>

      {/* Sections */}
      <div className="space-y-6">
        {sections.map((section, i) => (
          <div
            key={i}
            className="rounded-xl border p-5"
            style={{
              backgroundColor: 'var(--bg-surface)',
              borderColor: 'var(--border)',
            }}
          >
            <h2
              className="flex items-center gap-2 text-sm font-semibold mb-3"
              style={{ color: 'var(--text-primary)' }}
            >
              <span
                className="w-7 h-7 rounded-lg flex items-center justify-center"
                style={{ backgroundColor: 'rgba(99,102,241,0.10)', color: '#6366f1' }}
                aria-hidden="true"
              >
                {section.icon}
              </span>
              {section.title}
            </h2>
            <div className="text-xs leading-relaxed" style={{ color: 'var(--text-muted)' }}>
              {section.body}
            </div>
          </div>
        ))}
      </div>

      {/* Back navigation */}
      <div className="mt-8">
        <button
          type="button"
          onClick={() => (window.location.hash = '#/')}
          className="flex items-center gap-1 text-xs hover:underline transition-colors"
          style={{ color: '#6366f1' }}
          aria-label="Return to dashboard"
        >
          <ChevronRight size={14} className="rotate-180" aria-hidden="true" />
          Return to dashboard
        </button>
      </div>
    </div>
  );
}

export default PrivacyPolicyView;
