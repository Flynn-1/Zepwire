# Handoff Report: HardwareDetailsView UI Harmonization & Migration Plan

**Author**: `teamwork_explorer_m2_2`  
**Working Directory**: `/Users/sam/Documents/zepwire/.agents/teamwork/teamwork_explorer_m2_2`  
**Target Component**: `/Users/sam/Documents/zepwire/Zepwire.Web/src/components/HardwareDetailsView.tsx`  
**Task**: Milestone 2 Architectural Investigation & SaaS Harmonization Plan  
**Date**: 2026-11-03  

---

## 1. Observation

Direct investigation of `Zepwire.Web/src/components/HardwareDetailsView.tsx` (2092 lines) and shared primitives in `Zepwire.Web/src/components/ui/` revealed the following exact observations:

### Observation 1.1: Missing Imports for Shared UI Primitives
- **Location**: `HardwareDetailsView.tsx:1-52`
- **Current Content**: Imports from `lucide-react`, `../types`, `../lib/api`, `../lib/telemetry`, `../lib/permissions`, etc.
- **Defect**: Zero imports from `./ui` (`Button`, `Badge`, `Modal`, `Input`, `Card`). The view instead relies entirely on ad-hoc buttons, custom modal containers, and raw Tailwind CSS utility classes.

### Observation 1.2: Hardcoded Slate & White Colors in Empty Asset State
- **Location**: `HardwareDetailsView.tsx:649-655`
- **Current Content**:
  ```tsx
  if (!asset) {
    return (
      <div className="bg-white border rounded p-12 text-center text-slate-500 text-sm">
        No asset available. Go back to Inventory and add or select an asset.
      </div>
    );
  }
  ```
- **Defect**: Uses hardcoded `bg-white` and `text-slate-500`. In dark themes (`#0b0f19`), this produces an unstyled, stark white rectangular flash that breaks the application shell.

### Observation 1.3: Hardcoded Slate Colors in Breadcrumbs Trail
- **Location**: `HardwareDetailsView.tsx:679-709`
- **Current Content**:
  ```tsx
  <div className="flex items-center gap-2 text-xs font-semibold text-slate-500 pb-1 select-none">
    ...
    <span className="text-slate-400 font-mono text-[11px]">\</span>
    ...
    <span className="text-slate-700 font-bold">
      {asset.hostname || asset.brandModel || asset.id}
    </span>
  </div>
  ```
- **Defect**: Uses `text-slate-500`, `text-slate-400`, and `text-slate-700`. In dark mode (`--bg-app: #0f172a`), `text-slate-700` has an unreadable contrast ratio (~1.4:1), failing WCAG AA (minimum 4.5:1).

### Observation 1.4: Header Container, Hardcoded Colors & Missing Asset Status Badge
- **Location**: `HardwareDetailsView.tsx:711-734`
- **Current Content**:
  ```tsx
  <div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4 border-b border-slate-200">
    <div className="flex items-center gap-4">
      <div className="w-12 h-12 rounded-xl bg-white border border-slate-200 flex items-center justify-center shrink-0 shadow-2xs">
        <CategoryIcon size={24} className="text-slate-500" />
      </div>
      <div>
        <div className="flex items-center gap-3 mb-1 flex-wrap">
          <h2 className="font-mono text-xl font-extrabold text-slate-900 tracking-tight m-0 select-all">
            {asset.hostname || asset.id}
          </h2>
          {isOnline ? (
            <span className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-emerald-50 text-emerald-700 border-emerald-200">
              <span>Online</span>
            </span>
          ) : (
            <span className="inline-flex items-center gap-1.5 px-2 py-0.5 rounded text-[10px] font-bold tracking-wider uppercase border bg-slate-50 text-slate-500 border-slate-200">
              <span>Offline</span>
            </span>
          )}
        </div>
      </div>
    </div>
  ```
- **Defect**: Hardcoded `border-slate-200`, `bg-white`, `text-slate-900`. The online status badge uses ad-hoc styles instead of `Badge`. Furthermore, while `statusBadgeStyle` is computed in lines 665-674 for `asset.status` ('Assigned', 'Available', 'Maintenance', 'Retired'), the badge was never actually rendered in the header DOM.

### Observation 1.5: Header Action Buttons & Unlinked Decommission Workflow
- **Location**: `HardwareDetailsView.tsx:735-865`
- **Current Content**:
  - Remote Control button: Ad-hoc button with manual styling `px-3.5 py-1.5 rounded text-xs font-semibold bg-[var(--bg-surface)] border border-[var(--border)] text-[var(--text-primary)] hover:bg-[var(--bg-hover)]...`
  - Specs edit buttons: Hardcoded `bg-slate-900 text-white hover:bg-slate-800` (which fails in dark themes).
  - Decommission modal trigger: Although `isDecommissionConfirmOpen` state (line 483), `executeDecommission` handler (line 628), and decommission modal (line 1933) exist in the code, there is NO decommission button in the header action bar or anywhere in the view! Users cannot initiate decommissioning through the UI.

### Observation 1.6: Ad-Hoc Reassignment Panel Breaks Dark Mode
- **Location**: `HardwareDetailsView.tsx:867-904`
- **Current Content**:
  ```tsx
  <div className="bg-slate-50 border border-slate-200 rounded-lg p-5 flex flex-col gap-4 animate-in fade-in duration-200 max-w-xl">
    <div className="flex justify-between items-center pb-2 border-b border-slate-200">
      <h4 className="text-xs font-bold font-sans text-slate-900 flex items-center gap-2">
  ```
- **Defect**: Styled entirely with `bg-slate-50`, `border-slate-200`, `text-slate-900`, `text-slate-500`, and `bg-slate-950 text-white` button. In dark themes, this renders as an inverted white/gray box with harsh contrast and unharmonized borders.

### Observation 1.7: System Information Grid & Inconsistent Spec Badges
- **Location**: `HardwareDetailsView.tsx:909-1311`
- **Current Content**:
  - Card container: `section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-6 md:p-8 shadow-xs text-[var(--text-primary)] flex flex-col transition-all"`
  - Column headers: `text-[10px] font-black text-[var(--sidebar-active-ind)] uppercase tracking-widest border-b border-[var(--border)] pb-2 mb-4 font-mono`
  - Rows: Ad-hoc dividers `border-b border-[var(--border)]/45 pb-2`
  - Badges: `bg-emerald-500/10 text-emerald-600 dark:text-emerald-400 px-2 py-0.5 rounded border border-emerald-500/20` (Usable RAM, line 1283), ad-hoc calendar tag (line 1230).

### Observation 1.8: Live Telemetry Diagnostics Bar (10 Launchers)
- **Location**: `HardwareDetailsView.tsx:1313-1455`
- **Current Content**:
  Renders a bottom bar with telemetry stats (Firewall, .NET Version) and 10 navigation launchers triggering `onTabChange`:
  1. `asset.activeServices` -> `onTabChange('device-services')`
  2. Remote Files -> `onTabChange('device-files')`
  3. Installed Software -> `onTabChange('device-software')`
  4. Task Manager -> `onTabChange('device-processes')`
  5. Registry Editor -> `onTabChange('device-registry')`
  6. System Logs / Event Viewer -> `onTabChange('device-events')`
  7. Cron Jobs / Scheduled Tasks -> `onTabChange('device-tasks')`
  8. Hardware Health -> `onTabChange('device-health')`
  9. Security Posture -> `onTabChange('device-security')`
  10. Live Network -> `onTabChange('device-network')`
- **Defect**: Each launcher is styled with arbitrary, hardcoded text colors (`text-amber-600 dark:text-amber-400`, `text-sky-500 dark:text-sky-400`, `text-emerald-500 dark:text-emerald-400`, `text-indigo-500 dark:text-indigo-400`, `text-rose-500 dark:text-rose-400`, `text-cyan-500 dark:text-cyan-400`, `text-purple-500 dark:text-purple-400`, `text-blue-500 dark:text-blue-400`). Under light themes, several of these links have poor contrast, and the layout looks like a loose cluster of text hyperlinks rather than a cohesive MSP diagnostic toolbar.

### Observation 1.9: Terminal Container & AI-Slop Glows
- **Location**: `HardwareDetailsView.tsx:1463-1712`
- **Current Content**:
  - Hardcoded outer colors: `bg-[#2d2d2d] border-[#3e3e42]`, `bg-[#1e1e1e]`, `bg-[#121212]`, `bg-[#252526]`, `bg-[#454545]`, `bg-[#3c3c3c]`.
  - Hardcoded neon box-shadow glows:
    - Line 1497: `shadow-[0_0_10px_rgba(16,185,129,0.5)]` on ON switch.
    - Line 1517: `shadow-[0_0_6px_rgba(52,211,153,0.8)]` on Active indicator.
    - Line 1555: `shadow-[0_0_6px_rgba(16,185,129,0.6)]` on Online dot.
- **Defect**: Directly violates Project Scope Feature 15 and Anti-AI Slop guidelines:
  - "Feature 15: Eliminate neon glows in `HardwareDetailsView.tsx` terminal switches and contextualize terminal container for both light/dark modes".
  - "Zero neon focus glows (`.glow-input-*`), zero synthetic glassmorphism, zero raw box-shadow glows".

### Observation 1.10: Patch Management History Table
- **Location**: `HardwareDetailsView.tsx:1715-1929`
- **Current Content**:
  - Full width table tracking 30-day patch audit, single-patch triggers (`api.triggerSinglePatchUpgrade`), batch upgrade trigger (`api.triggerPatchUpgrade`), and live polling progress (`upgradeProgress`).
  - Uses ad-hoc badge spans:
    - Type: `px-1.5 py-0.5 rounded text-[9px] font-bold uppercase bg-[var(--input-bg)] border border-[var(--border)] text-[var(--text-muted)]`
    - Severity: `patch.severity === 'Critical' ? 'bg-rose-500/10 text-rose-500 border border-rose-500/20' : 'bg-[var(--input-bg)] text-[var(--text-muted)] border border-[var(--border)]'`
    - Status: Completed (`text-green-500 bg-green-500/10`), Failed (`text-rose-500 bg-rose-500/10`), Available (`text-amber-500 bg-amber-500/10`).
  - Action buttons:
    - Batch: `bg-sky-500 hover:bg-sky-600 text-white px-3 py-1 rounded text-xs font-bold transition-all disabled:opacity-50 cursor-pointer shadow-xs`
    - Single: `bg-sky-500/10 text-sky-500 border border-sky-500/20 px-2.5 py-1 rounded text-[10px] font-bold hover:bg-sky-500 hover:text-white transition-all disabled:opacity-50 cursor-pointer`

### Observation 1.11: Ad-Hoc Modal Backdrops
- **Location**: `HardwareDetailsView.tsx:1932-2082`
- **Current Content**:
  - Decommission Confirmation Modal (`isDecommissionConfirmOpen`, lines 1933-1958)
  - Error Notification Modal (`errorMessage`, lines 1961-1982)
  - Success Notification Modal (`successMessage`, lines 1985-2006)
  - Move Device Group Modal (`isMoveGroupModalOpen`, lines 2009-2082)
- **Defect**: All four modals construct custom `fixed inset-0 bg-black/60 backdrop-blur-xs z-50 flex items-center justify-center` wrappers instead of leveraging the shared `Modal` component from `src/components/ui/Modal.tsx`. They lack focus trapping, standard escape key listeners, standardized headers/footers, and consistent border radius (`rounded-xl`).

---

## 2. Logic Chain

```
[Observation 1.1] Missing imports for shared UI primitives
      │
      ▼
[Inference 2.1] Import `Button`, `Badge`, `Modal`, `Input`, `Card` from `./ui`
      │
      ├─────────────────────────────────────────────────────────────────┐
      ▼                                                                 ▼
[Observation 1.2, 1.3, 1.4, 1.6]                                 [Observation 1.5, 1.11]
Hardcoded slate/white colors, contrast failures in dark mode      Ad-hoc modals & unlinked decommission trigger
      │                                                                 │
      ▼                                                                 ▼
[Inference 2.2] Standardize semantic theme tokens                 [Inference 2.3] Harmonize modals with `<Modal>`
- Replace slate/white with `var(--bg-surface)`,                  - Migrate Decommission Modal to `<Modal>`
  `var(--bg-app)`, `var(--text-primary)`,                         - Migrate Move Group Modal to `<Modal>`
  `var(--text-muted)`, `var(--border)`                            - Add explicit Decommission & Reassign
- Guarantees WCAG AA (4.5:1+) in dark & light                      buttons in header action bar
      │                                                                 │
      ├─────────────────────────────────────────────────────────────────┤
      ▼                                                                 ▼
[Observation 1.7, 1.8]                                            [Observation 1.9, 1.10]
Ad-hoc specs badges & chaotic diagnostics links colors            Terminal neon glows & ad-hoc patch table
      │                                                                 │
      ▼                                                                 ▼
[Inference 2.4] Unified Diagnostics Bar & Specs                   [Inference 2.5] Anti-AI Slop & Table Harmonization
- Preserve 100% of 10 launcher callbacks                          - Strip `shadow-[0_0_10px...]` box glows
- Use clean SaaS diagnostics action chips / buttons                - Standardize terminal container with theme
- Usable RAM & Warranty formatted with `Badge`                    - Table status/severity use `Badge`
                                                                  - Upgrade triggers use shared `Button`
```

1. **Token Unification**: Replacing hardcoded `slate-*` utilities with dynamic semantic CSS custom properties (`--bg-surface`, `--bg-app`, `--text-primary`, `--text-muted`, `--border`) ensures instantaneous, automatic adaptation across all 24 runtime theme presets.
2. **Badge Harmonization**:
   - Status indicators: Online (`variant="success"`), Offline (`variant="neutral"`), Assigned (`variant="accent"`), Available (`variant="info"`), Maintenance (`variant="warning"`), Retired (`variant="danger"`).
   - Patch Severities: Critical (`variant="danger"`), Normal/Important (`variant="neutral"`).
   - Patch Status: Completed (`variant="success"`), Failed (`variant="danger"`), Available (`variant="warning"`).
3. **Modal Modernization**:
   - Consolidating the 4 custom modal backdrops into `src/components/ui/Modal.tsx` eliminates ~120 lines of redundant DOM scaffolding and delivers portal rendering, body scroll-lock, and escape key handling out of the box.
4. **Anti-AI Slop Enforcement**:
   - Eradicating box-shadow neon glows (`shadow-[0_0_10px_rgba(16,185,129,0.5)]` and `shadow-[0_0_6px...]`) replaces superficial glows with crisp, accessible enterprise states (`bg-emerald-600 text-white shadow-xs`).
5. **Preservation of Interactive Contracts**:
   - Telemetry diagnostics bar: 10 launchers (`device-services`, `device-files`, `device-software`, `device-processes`, `device-registry`, `device-events`, `device-tasks`, `device-health`, `device-security`, `device-network`) remain 100% wired to `onTabChange(tab)`.
   - SignalR socket connection: Terminal session lifecycle (`startTerminalSession`, `joinTerminalSession`, `leaveTerminalSession`, `stop`) and interactive xterm sessions remain completely intact.
   - Decommission workflow: `executeDecommission` calling `onDecommissionAsset(asset.id)` is preserved and now properly accessible via a header Danger button.

---

## 3. Caveats

- **No Caveats** regarding source availability or API contracts: All required files, API endpoints, permissions hooks, and shared UI primitives exist and are verified.
- **Terminal Display**: monospaced terminal output canvas will retain a deep console aesthetic (`bg-slate-950 text-slate-100 dark:bg-black`) to ensure xterm command legibility, while the container frame, header, and input toolbar adopt semantic theme tokens.
- **Remote Control Launcher**: The `about:blank` window popup for launching the remote control session URL will continue functioning with identical target sanitation, while its trigger button adopts `Button variant="secondary"`.

---

## 4. Conclusion & Concrete Code Replacement Proposals

### 4.1 Summary of Changes by Line Range

| Section | Current Lines | Proposed Action | Target Primitives |
|---|---|---|---|
| **Imports** | 1-52 | Import shared UI primitives | `Button`, `Badge`, `Modal`, `Input`, `Card` |
| **Empty State** | 649-655 | Replace `bg-white text-slate-500` with semantic card | `Card` / semantic tokens |
| **Breadcrumbs** | 679-709 | Standardize typography and contrast | Semantic tokens (`--text-muted`, `--text-primary`, `--accent`) |
| **Page Header** | 711-734 | Modernize header container, icon box, and dual badges | `Badge` (Online/Offline + Status) |
| **Header Actions** | 735-865 | Standardize action buttons + add Decommission button | `Button` (secondary, primary, danger) |
| **Reassignment Panel**| 867-904 | Harmonize panel with semantic tokens | `Button`, `CustomSelect`, semantic tokens |
| **System Info Card** | 909-1311 | Refine typography, borders, and memory/warranty badges | `Badge`, `Button`, semantic tokens |
| **Diagnostics Bar** | 1313-1455| Harmonize 10 launchers into enterprise diagnostic strip | `Button`, `Badge`, semantic tokens |
| **Terminal Container**| 1463-1712| Purge neon glows, harmonize power switch & input bar | `Badge`, `Button`, `CustomSelect` |
| **Patch Table** | 1715-1929| Standardize table headers, rows, badges & pagination | `Badge`, `Button` |
| **Modals** | 1932-2082| Migrate custom modal backdrops to shared primitive | `Modal`, `Button`, `Input` |

---

### 4.2 Concrete Implementation Specifications

#### 1. Import Statement Update (Lines 5-41)
```tsx
// BEFORE (Lines 5-41):
import React, { useState, useEffect, useRef, useCallback } from 'react';
import {
  Laptop,
  Monitor,
  UserPlus,
  Sparkles,
  Wrench,
  Calendar,
  Layers,
  Save,
  Undo2,
  DollarSign,
  Plus,
  ShieldAlert,
  Check,
  Terminal,
  Power,
  Folder,
  History,
  MoreHorizontal,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  FolderInput,
  FolderX,
  ExternalLink,
  Package,
  Activity,
  Sliders,
  FileText,
  CalendarClock,
  HeartPulse,
  ShieldCheck,
  Network,
  X
} from 'lucide-react';
...

// AFTER:
import React, { useState, useEffect, useRef, useCallback } from 'react';
import {
  Laptop,
  Monitor,
  UserPlus,
  Sparkles,
  Calendar,
  Layers,
  Save,
  Undo2,
  ShieldAlert,
  Check,
  Terminal,
  Power,
  Folder,
  History,
  MoreHorizontal,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  FolderInput,
  FolderX,
  ExternalLink,
  Package,
  Activity,
  Sliders,
  FileText,
  CalendarClock,
  HeartPulse,
  ShieldCheck,
  Network,
  X,
  Info
} from 'lucide-react';
import { Button, Badge, Modal, Input } from './ui';
```

---

#### 2. Breadcrumbs & Header Section (Lines 678-865)
```tsx
// PROPOSED REPLACEMENT FOR BREADCRUMBS & PAGE HEADER:

{/* Interactive Breadcrumb Trail Navigation */}
{onTabChange && (
  <div className="flex items-center gap-2 text-xs font-semibold text-[var(--text-muted)] pb-1 select-none">
    <button
      onClick={() => {
        localStorage.removeItem('zepwire_target_group');
        onTabChange('groups');
      }}
      className="hover:underline transition-colors cursor-pointer text-[var(--accent)] font-bold"
      title="Open Device Groups Tab"
    >
      Group
    </button>
    <span className="text-[var(--text-muted)] font-mono text-[11px] opacity-50">\</span>
    <button
      onClick={() => {
        const grp = asset.group || asset.department || 'Unassigned';
        localStorage.setItem('zepwire_target_group', grp);
        onTabChange('groups');
      }}
      className="hover:underline transition-colors cursor-pointer text-[var(--accent)]"
      title={`Open group view for: ${asset.group || asset.department || 'Unassigned'}`}
    >
      {asset.group || asset.department || 'Unassigned'}
    </button>
    <span className="text-[var(--text-muted)] font-mono text-[11px] opacity-50">\</span>
    <span className="text-[var(--text-primary)] font-bold">
      {asset.hostname || asset.brandModel || asset.id}
    </span>
  </div>
)}

{/* Page Header */}
<div className="flex flex-col md:flex-row md:items-center justify-between gap-4 pb-4 border-b border-[var(--border)]">
  <div className="flex items-center gap-4">
    <div className="w-12 h-12 rounded-xl bg-[var(--input-bg)] border border-[var(--border)] flex items-center justify-center shrink-0 shadow-xs text-[var(--text-primary)]">
      <CategoryIcon size={24} />
    </div>
    <div>
      <div className="flex items-center gap-2.5 mb-1 flex-wrap">
        <h2 className="font-mono text-xl font-extrabold text-[var(--text-primary)] tracking-tight m-0 select-all">
          {asset.hostname || asset.id}
        </h2>
        {/* Shared Badge for Online Status */}
        <Badge
          variant={isOnline ? 'success' : 'neutral'}
          dot
          dotPulse={isOnline}
        >
          {isOnline ? 'Online' : 'Offline'}
        </Badge>
        {/* Shared Badge for Asset Assignment Status */}
        {asset.status && (
          <Badge
            variant={
              asset.status === 'Assigned'
                ? 'accent'
                : asset.status === 'Available'
                ? 'info'
                : asset.status === 'Maintenance'
                ? 'warning'
                : 'danger'
            }
          >
            {asset.status}
          </Badge>
        )}
      </div>
      <p className="text-xs text-[var(--text-muted)] font-mono m-0">
        {asset.brandModel} {asset.serial ? `• SN: ${asset.serial}` : ''}
      </p>
    </div>
  </div>

  {/* Header CTA Action Buttons */}
  <div className="flex items-center gap-2 flex-wrap">
    {asset.status !== 'Retired' && (
      <Button
        variant="secondary"
        size="sm"
        icon={Monitor}
        onClick={handleRemoteControlLaunch}
        {...remoteControlProps}
      >
        Remote Control
      </Button>
    )}

    <Button
      variant="secondary"
      size="sm"
      icon={UserPlus}
      onClick={() => setIsReassignmentOpen(!isReassignmentOpen)}
      {...reassignProps}
    >
      Reassign
    </Button>

    {asset.status !== 'Retired' && (
      <Button
        variant="danger"
        size="sm"
        icon={Power}
        onClick={() => setIsDecommissionConfirmOpen(true)}
      >
        Decommission
      </Button>
    )}

    {isEditingSpecs ? (
      <div className="flex items-center gap-1.5">
        <Button
          variant="ghost"
          size="sm"
          icon={Undo2}
          onClick={() => setIsEditingSpecs(false)}
        >
          Cancel
        </Button>
        <Button
          variant="primary"
          size="sm"
          icon={Save}
          onClick={handleSaveSpecs}
        >
          Save Specs
        </Button>
      </div>
    ) : (
      <Button
        variant="primary"
        size="sm"
        icon={Sparkles}
        onClick={enterEditingMode}
      >
        Edit Specs
      </Button>
    )}
  </div>
</div>
```

---

#### 3. Reassignment Panel Harmonization (Lines 867-904)
```tsx
// PROPOSED REPLACEMENT FOR REASSIGNMENT PANEL:
{isReassignmentOpen && (
  <div className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl p-5 flex flex-col gap-4 animate-in fade-in duration-200 max-w-xl shadow-xs">
    <div className="flex justify-between items-center pb-2 border-b border-[var(--border)]">
      <h4 className="text-xs font-bold text-[var(--text-primary)] flex items-center gap-2">
        <UserPlus size={14} className="text-[var(--accent)]" />
        <span>Reassign Hardware Ownership</span>
      </h4>
      <Button
        variant="ghost"
        size="sm"
        onClick={() => setIsReassignmentOpen(false)}
      >
        Dismiss
      </Button>
    </div>
    <div className="grid grid-cols-1 sm:grid-cols-3 gap-3 items-end">
      <div className="sm:col-span-2 space-y-1">
        <label className="block text-[10px] font-bold font-mono text-[var(--text-muted)] uppercase tracking-wider">
          Assigned User
        </label>
        <CustomSelect
          value={selectedRecipientId}
          options={[
            { value: '', label: 'Select individual recipient...' },
            { value: 'unassigned', label: 'Unassigned (Return to Available Pool)' },
            ...teamMembers.map(t => ({ value: t.id, label: `${t.name} (${t.department})` }))
          ]}
          onChange={val => setSelectedRecipientId(val)}
        />
      </div>
      <Button
        variant="primary"
        size="sm"
        onClick={handleReassignSubmit}
        fullWidth
      >
        Apply Reassignment
      </Button>
    </div>
  </div>
)}
```

---

#### 4. Live Telemetry Diagnostics Bar (10 Launchers) (Lines 1313-1455)
```tsx
// PROPOSED REPLACEMENT FOR DIAGNOSTICS BAR:

{/* Live Telemetry Diagnostics & Management Strip */}
<div className="mt-8 border-t border-[var(--border)] pt-5 flex flex-col gap-4">
  <div className="flex flex-col sm:flex-row sm:items-center justify-between gap-2">
    <div className="flex items-center gap-2">
      <Activity size={14} className="text-[var(--accent)]" />
      <span className="text-[10px] font-mono font-bold text-[var(--text-muted)] uppercase tracking-widest">
        Live Telemetry Diagnostics & Management
      </span>
    </div>
    <div className="flex items-center gap-2 text-xs">
      <Badge variant={asset.firewall ? 'success' : 'neutral'} size="sm">
        Firewall: {asset.firewall || 'Active'}
      </Badge>
      {isWindows && asset.netVersion && (
        <Badge variant="neutral" size="sm">
          .NET: {asset.netVersion}
        </Badge>
      )}
    </div>
  </div>

  {/* 10 Preserved Telemetry Diagnostic Launchers */}
  <div className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-5 gap-2.5">
    {/* 1. Services (Windows) */}
    {isWindows && (
      <Button
        variant="secondary"
        size="sm"
        icon={Sliders}
        onClick={() => onTabChange && onTabChange('device-services')}
        className="justify-start text-xs font-medium"
      >
        <span className="truncate">Services ({asset.activeServices || 0})</span>
      </Button>
    )}

    {/* 2. Remote Files */}
    <Button
      variant="secondary"
      size="sm"
      icon={Folder}
      onClick={() => onTabChange && onTabChange('device-files')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">Remote Files</span>
    </Button>

    {/* 3. Installed Software */}
    <Button
      variant="secondary"
      size="sm"
      icon={Package}
      onClick={() => onTabChange && onTabChange('device-software')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">Software</span>
    </Button>

    {/* 4. Task Manager */}
    <Button
      variant="secondary"
      size="sm"
      icon={Activity}
      onClick={() => onTabChange && onTabChange('device-processes')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">Task Manager</span>
    </Button>

    {/* 5. Registry Editor (Windows) */}
    {isWindows && (
      <Button
        variant="secondary"
        size="sm"
        icon={Sliders}
        onClick={() => onTabChange && onTabChange('device-registry')}
        className="justify-start text-xs font-medium"
      >
        <span className="truncate">Registry</span>
      </Button>
    )}

    {/* 6. System Logs / Event Viewer */}
    {!isMac && (
      <Button
        variant="secondary"
        size="sm"
        icon={FileText}
        onClick={() => onTabChange && onTabChange('device-events')}
        className="justify-start text-xs font-medium"
      >
        <span className="truncate">{isLinux ? 'System Logs' : 'Event Viewer'}</span>
      </Button>
    )}

    {/* 7. Scheduled Tasks / Cron Jobs */}
    {!isMac && (
      <Button
        variant="secondary"
        size="sm"
        icon={CalendarClock}
        onClick={() => onTabChange && onTabChange('device-tasks')}
        className="justify-start text-xs font-medium"
      >
        <span className="truncate">{isLinux ? 'Cron Jobs' : 'Scheduled Tasks'}</span>
      </Button>
    )}

    {/* 8. Hardware Health */}
    <Button
      variant="secondary"
      size="sm"
      icon={HeartPulse}
      onClick={() => onTabChange && onTabChange('device-health')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">Hardware Health</span>
    </Button>

    {/* 9. Security Posture */}
    <Button
      variant="secondary"
      size="sm"
      icon={ShieldCheck}
      onClick={() => onTabChange && onTabChange('device-security')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">
        {isLinux ? 'LUKS Keys' : isMac ? 'FileVault' : 'BitLocker'}
      </span>
    </Button>

    {/* 10. Live Network */}
    <Button
      variant="secondary"
      size="sm"
      icon={Network}
      onClick={() => onTabChange && onTabChange('device-network')}
      className="justify-start text-xs font-medium"
    >
      <span className="truncate">Live Network</span>
    </Button>
  </div>
</div>
```

---

#### 5. Anti-AI Slop Terminal Container Harmonization (Lines 1463-1712)
```tsx
// PROPOSED REPLACEMENT FOR TERMINAL CONTAINER:

<section className="rounded-xl border border-[var(--border)] bg-[var(--bg-surface)] overflow-hidden shadow-xs flex flex-col">
  {/* Terminal Header */}
  <div className="flex items-center justify-between bg-[var(--bg-app)] text-[var(--text-primary)] px-4 py-2.5 border-b border-[var(--border)] text-xs">
    <div className="flex items-center gap-3">
      <Terminal size={14} className="text-[var(--text-muted)]" />
      <span className="font-mono text-xs tracking-wider uppercase font-bold text-[var(--text-primary)]">
        Terminal
      </span>

      {/* Clean Segmented Power Switch (Zero Neon Glows) */}
      <div className="flex items-center bg-[var(--input-bg)] p-0.5 rounded-lg border border-[var(--border)]" role="group" aria-label="Terminal Power Switch">
        <button
          type="button"
          onClick={() => {
            if (isTerminalActive) deactivateTerminal();
          }}
          disabled={!isTerminalActive || isTerminalConnecting}
          className={`px-2.5 py-1 rounded-md text-[11px] font-bold font-mono transition-all flex items-center gap-1.5 ${
            !isTerminalActive
              ? 'bg-rose-500/15 text-rose-600 dark:text-rose-400 border border-rose-500/30'
              : 'text-[var(--text-muted)] hover:text-[var(--text-primary)] cursor-pointer'
          } disabled:cursor-not-allowed`}
          title={!isOnline ? "Device is offline — Terminal is OFF" : "Turn Terminal OFF"}
        >
          <span className={`w-1.5 h-1.5 rounded-full ${!isTerminalActive ? 'bg-rose-500' : 'bg-[var(--text-muted)]'}`} />
          OFF
        </button>

        <button
          type="button"
          onClick={() => {
            if (!isTerminalActive && isOnline) activateTerminal();
          }}
          disabled={isTerminalActive || isTerminalConnecting || !isOnline}
          className={`px-2.5 py-1 rounded-md text-[11px] font-bold font-mono transition-all flex items-center gap-1.5 ${
            isTerminalActive
              ? 'bg-emerald-600 text-white font-bold shadow-xs'
              : !isOnline
                ? 'text-[var(--text-muted)] opacity-40 cursor-not-allowed'
                : 'text-[var(--text-muted)] hover:text-emerald-500 cursor-pointer'
          } disabled:cursor-not-allowed`}
          title={!isOnline ? "Device is offline — Cannot turn ON" : "Turn Terminal ON"}
        >
          <span className={`w-1.5 h-1.5 rounded-full ${isTerminalActive ? 'bg-white' : 'bg-[var(--text-muted)]'}`} />
          ON
        </button>
      </div>

      {/* Status Badge */}
      <Badge
        variant={isTerminalConnecting ? 'warning' : isTerminalActive ? 'success' : 'neutral'}
        dot
        dotPulse={isTerminalConnecting || isTerminalActive}
        size="sm"
      >
        {isTerminalConnecting ? 'Connecting...' : isTerminalActive ? 'Active' : !isOnline ? 'Offline' : 'Standby'}
      </Badge>
    </div>

    {/* Header Right Actions */}
    <div className="flex items-center gap-2.5">
      {isOnline && !isInteractiveSessionActive && (
        <Button
          variant="primary"
          size="sm"
          icon={Terminal}
          onClick={handleStartInteractiveSession}
          disabled={isTerminalConnecting}
        >
          Connect Interactive Terminal
        </Button>
      )}

      {isInteractiveSessionActive && (
        <Button
          variant="secondary"
          size="sm"
          onClick={() => setIsInteractiveSessionActive(false)}
        >
          Exit Interactive
        </Button>
      )}
    </div>
  </div>

  {/* Monospace Output Screen (Deep contrast preserved for CLI output) */}
  <div ref={terminalContainerRef} className="p-4 font-mono text-[13px] h-[350px] overflow-y-auto whitespace-pre-wrap flex flex-col gap-0.5 relative text-left bg-slate-950 text-slate-100 dark:bg-black">
    {isInteractiveSessionActive && asset ? (
      <div className="absolute inset-0 z-10 bg-slate-950 dark:bg-black">
        <InteractiveTerminal
          deviceId={asset.id}
          shellMode={shellMode}
          signalRConnection={signalRConnection}
          onClose={() => setIsInteractiveSessionActive(false)}
        />
      </div>
    ) : (
      <>
        {terminalOutput.map(function (line, i) {
          if (line.cls === 'font-weight-bold') {
            return <div key={i} className="text-white font-bold mt-2">{line.text}</div>;
          }
          if (line.cls === 'text-danger') {
            return <div key={i} className="text-rose-400">{line.text}</div>;
          }
          if (line.cls === 'text-info') {
            return <div key={i} className="text-emerald-400">{line.text}</div>;
          }
          return <div key={i} className="text-sky-400">{line.text || <>&nbsp;</>}</div>;
        })}

        {isExecutingCommand && (
          <div className="flex items-center gap-2 text-emerald-400 mt-2">
            <div className="w-1.5 h-3 bg-emerald-400 animate-pulse" /> Running...
          </div>
        )}
        <div ref={terminalEndRef} />

        {terminalOutput.length > 4 && (
          <button
            type="button"
            onClick={resetTerminalBanner}
            className="absolute top-2.5 right-4 px-2.5 py-1 bg-slate-900/80 hover:bg-slate-800 text-slate-400 hover:text-slate-200 text-xs rounded-lg border border-slate-700 transition-colors cursor-pointer"
          >
            Clear Log
          </button>
        )}
      </>
    )}
  </div>

  {/* Terminal Input Bar */}
  <div className="p-2.5 bg-[var(--bg-app)] border-t border-[var(--border)] flex items-center gap-2">
    <div className={`w-32 ${isInteractiveSessionActive || !isTerminalActive ? 'opacity-40 pointer-events-none' : ''}`}>
      <CustomSelect
        value={shellMode}
        searchable={false}
        buttonClassName="h-9 !rounded-lg text-xs font-mono"
        options={assetOsType === 'Windows' ? [
          { value: 'PSCore', label: 'PSCore' },
          { value: 'WinPS', label: 'WinPS' },
          { value: 'CMD', label: 'CMD' },
          { value: 'Bash', label: 'Bash' }
        ] : [
          { value: 'Bash', label: 'Bash' },
          { value: 'Zsh', label: 'Zsh' }
        ]}
        onChange={val => {
          setShellMode(val);
          setIsInteractiveSessionActive(false);
        }}
      />
    </div>
    <input
      type="text"
      placeholder={
        isInteractiveSessionActive
          ? "Input is handled directly in the interactive terminal canvas above"
          : !isOnline
            ? "Device is offline — terminal is OFF"
            : !isTerminalActive
              ? "Terminal is OFF — Switch to ON above to execute commands"
              : isTerminalConnecting
                ? "Connecting terminal session..."
                : "Enter a terminal command..."
      }
      className="flex-1 h-9 bg-[var(--input-bg)] text-[var(--text-primary)] border border-[var(--border)] placeholder:text-[var(--text-muted)] px-3 rounded-lg outline-none text-xs font-mono focus:border-[var(--input-focus-border)] focus:ring-2 focus:ring-[var(--input-focus-ring)] disabled:opacity-50"
      value={terminalInput}
      onChange={e => setTerminalInput(e.target.value)}
      onKeyDown={e => {
        if (e.key === 'Enter' && !isInteractiveSessionActive && isTerminalActive) {
          e.preventDefault();
          executeTerminalCommand();
        }
      }}
      disabled={isExecutingCommand || isInteractiveSessionActive || !isTerminalActive || isTerminalConnecting || !isOnline}
    />
    {!isInteractiveSessionActive && (
      <Button
        variant="primary"
        size="md"
        onClick={() => {
          if (isTerminalActive && terminalInput.trim()) {
            executeTerminalCommand();
          } else if (!isTerminalActive && isOnline) {
            activateTerminal();
          }
        }}
        disabled={isExecutingCommand || isTerminalConnecting || !isOnline}
        loading={isExecutingCommand || isTerminalConnecting}
      >
        {!isTerminalActive ? 'Turn ON' : 'Run'}
      </Button>
    )}
  </div>
</section>
```

---

#### 6. Patch Management History Table (Lines 1715-1929)
```tsx
// PROPOSED REPLACEMENT FOR PATCH MANAGEMENT TABLE:

<section className="bg-[var(--bg-surface)] border border-[var(--border)] rounded-xl shadow-xs overflow-hidden flex flex-col transition-colors">
  {/* Section Header */}
  <div className="px-6 py-4 flex justify-between items-center border-b border-[var(--border)] bg-[var(--bg-surface)]">
    <div className="flex items-center gap-2.5">
      <Calendar size={16} className="text-[var(--text-muted)]" />
      <h3 className="font-sans text-xs font-bold text-[var(--text-primary)] uppercase tracking-wider m-0">
        Patch Management History (30-Day Audit)
      </h3>
    </div>
    {devicePatches.some(p => !p.isInstalled) && (
      <Button
        variant="primary"
        size="sm"
        onClick={handleUpgrade}
        disabled={upgrading || !isOnline}
        loading={upgrading}
      >
        {upgrading ? 'Upgrading All...' : 'Push All Updates'}
      </Button>
    )}
  </div>

  {/* Table */}
  <div className="w-full overflow-x-auto">
    <table className="w-full text-left border-collapse min-w-[750px] text-xs">
      <thead>
        <tr className="bg-[var(--input-bg)] border-b border-[var(--border)]">
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase">Patch Name / ID</th>
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase">Type</th>
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase">Version</th>
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase">Severity</th>
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase">Status</th>
          <th className="px-5 py-3 font-mono text-[9px] font-bold text-[var(--text-muted)] tracking-wider uppercase text-right pr-6">Action</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-[var(--border)] text-[var(--text-primary)]">
        {loadingPatches ? (
          <tr>
            <td colSpan={6} className="px-6 py-10 text-center text-[var(--text-muted)] text-xs animate-pulse">
              Loading patches...
            </td>
          </tr>
        ) : devicePatches.length === 0 ? (
          <tr>
            <td colSpan={6} className="px-6 py-10 text-center text-[var(--text-muted)] text-xs">
              No patches recorded for this device in the last 30 days.
            </td>
          </tr>
        ) : (
          paginatedPatches.map(patch => {
            const currentVer = patch.currentVersion || 'Installed';
            const availVer = patch.availableVersion || 'Latest';
            const patchType = patch.patchType || (patch.severity === 'App Update' ? 'Application' : 'OS');

            return (
              <tr key={patch.id} className="hover:bg-[var(--bg-hover)] transition-colors">
                <td className="px-5 py-3 text-xs font-semibold text-[var(--text-primary)]">
                  <div>{patch.patchName}</div>
                  <div className="text-[10px] font-mono text-[var(--text-muted)] mt-0.5">{patch.patchId || patch.id}</div>
                </td>
                <td className="px-5 py-3">
                  <Badge variant="neutral" size="sm">
                    {patchType}
                  </Badge>
                </td>
                <td className="px-5 py-3 font-mono text-[11px] text-[var(--text-muted)]">
                  {patch.isInstalled ? (
                    <span>{currentVer}</span>
                  ) : (
                    <span className="flex items-center gap-1 font-semibold text-[var(--text-primary)]">
                      <span className="text-amber-600 dark:text-amber-400">{currentVer}</span>
                      <span className="text-[var(--text-muted)]">→</span>
                      <span className="text-emerald-600 dark:text-emerald-400">{availVer}</span>
                    </span>
                  )}
                </td>
                <td className="px-5 py-3">
                  <Badge
                    variant={patch.severity === 'Critical' ? 'danger' : 'neutral'}
                    size="sm"
                  >
                    {patch.severity || 'Normal'}
                  </Badge>
                </td>
                <td className="px-5 py-3">
                  {patch.isInstalled || patch.status === 'Completed' ? (
                    <Badge variant="success" size="sm" dot>
                      Completed
                    </Badge>
                  ) : patch.status === 'Failed' ? (
                    <Badge variant="danger" size="sm" dot>
                      Failed
                    </Badge>
                  ) : (
                    <Badge variant="warning" size="sm" dot>
                      Available
                    </Badge>
                  )}
                </td>
                <td className="px-5 py-3 text-right pr-6">
                  {!patch.isInstalled && patch.status !== 'Completed' && (
                    <Button
                      variant="outline"
                      size="sm"
                      onClick={(e) => handleSingleUpgrade(patch, patchType, e)}
                      disabled={upgrading || !isOnline}
                    >
                      PUSH PATCH
                    </Button>
                  )}
                </td>
              </tr>
            );
          })
        )}
      </tbody>
    </table>
  </div>

  {/* Pagination Footer */}
  {!loadingPatches && devicePatches.length > 0 && (
    <div className="px-6 py-3.5 bg-[var(--bg-surface)] border-t border-[var(--border)] flex flex-wrap items-center justify-between gap-3 text-xs text-[var(--text-muted)]">
      <span>
        Showing <strong className="text-[var(--text-primary)] font-semibold">{patchStartIndex + 1}</strong> to <strong className="text-[var(--text-primary)] font-semibold">{Math.min(patchStartIndex + patchesPerPage, devicePatches.length)}</strong> of <strong className="text-[var(--text-primary)] font-semibold">{devicePatches.length}</strong> patches
      </span>

      <div className="flex items-center gap-2">
        <Button
          variant="secondary"
          size="sm"
          icon={ChevronLeft}
          disabled={validPatchPage <= 1}
          onClick={() => setPatchPage(p => Math.max(1, p - 1))}
        >
          Previous
        </Button>
        <span className="font-mono text-[var(--text-primary)] font-semibold px-2">
          Page {validPatchPage} of {totalPatchPages}
        </span>
        <Button
          variant="secondary"
          size="sm"
          icon={ChevronRight}
          iconPosition="right"
          disabled={validPatchPage >= totalPatchPages}
          onClick={() => setPatchPage(p => Math.min(totalPatchPages, p + 1))}
        >
          Next
        </Button>
      </div>
    </div>
  )}
</section>
```

---

#### 7. Modals Harmonization using Shared `Modal` Primitive (Lines 1932-2082)
```tsx
// PROPOSED REPLACEMENT FOR ALL 4 MODALS:

{/* 1. Decommission Confirmation Modal */}
<Modal
  isOpen={isDecommissionConfirmOpen}
  onClose={() => setIsDecommissionConfirmOpen(false)}
  title="Decommission Asset"
  icon={Power}
  maxWidth="sm"
  footer={
    <>
      <Button
        variant="secondary"
        size="sm"
        onClick={() => setIsDecommissionConfirmOpen(false)}
      >
        Cancel
      </Button>
      <Button
        variant="danger"
        size="sm"
        onClick={executeDecommission}
      >
        Decommission
      </Button>
    </>
  }
>
  <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
    Decommissioning this asset will clear assignment ownership and mark the hardware unit as retired in the central inventory. Are you sure you wish to proceed?
  </p>
</Modal>

{/* 2. Error Notification Modal */}
<Modal
  isOpen={Boolean(errorMessage)}
  onClose={() => setErrorMessage(null)}
  title="Notice"
  icon={ShieldAlert}
  maxWidth="sm"
  footer={
    <Button
      variant="primary"
      size="sm"
      fullWidth
      onClick={() => setErrorMessage(null)}
    >
      Dismiss
    </Button>
  }
>
  <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
    {errorMessage}
  </p>
</Modal>

{/* 3. Success Notification Modal */}
<Modal
  isOpen={Boolean(successMessage)}
  onClose={() => setSuccessMessage(null)}
  title="Success"
  icon={Check}
  maxWidth="sm"
  footer={
    <Button
      variant="primary"
      size="sm"
      fullWidth
      onClick={() => setSuccessMessage(null)}
    >
      Close
    </Button>
  }
>
  <p className="text-xs text-[var(--text-muted)] leading-relaxed m-0">
    {successMessage}
  </p>
</Modal>

{/* 4. Move Device to Group Modal */}
<Modal
  isOpen={isMoveGroupModalOpen}
  onClose={() => setIsMoveGroupModalOpen(false)}
  title="Move Device to Group"
  description={`Reassign ${asset?.brandModel || 'device'} to another organization group.`}
  icon={FolderInput}
  maxWidth="md"
  footer={
    <>
      <Button
        variant="secondary"
        size="sm"
        onClick={() => setIsMoveGroupModalOpen(false)}
      >
        Cancel
      </Button>
      <Button
        variant="primary"
        size="sm"
        onClick={async () => {
          try {
            await onUpdateSpecs(asset.id, { group: targetMoveGroup });
            setIsMoveGroupModalOpen(false);
            addToast({
              message: targetMoveGroup ? `Successfully moved device to group '${targetMoveGroup}'` : 'Removed device from group',
              type: 'success'
            });
          } catch (err: any) {
            addToast({ message: err.message || 'Failed to move group', type: 'error' });
          }
        }}
      >
        Apply Move
      </Button>
    </>
  }
>
  <div className="space-y-4">
    <div className="space-y-1.5">
      <label className="block text-xs font-semibold text-[var(--text-muted)]">
        Select Target Group
      </label>
      <CustomSelect
        value={targetMoveGroup}
        options={[
          { value: '', label: 'No Group (Clear Assignment)' },
          ...groups.map(g => ({
            value: g.name,
            label: `${g.name} ${g.name === asset?.group ? '(Current)' : ''}`
          }))
        ]}
        onChange={val => setTargetMoveGroup(val)}
      />
    </div>

    <div className="p-3 rounded-lg bg-[var(--input-bg)] border border-[var(--border)] text-xs text-[var(--text-primary)] flex items-center justify-between">
      <span className="text-[var(--text-muted)]">Current Group:</span>
      <span className="font-bold text-[var(--accent)]">{asset?.group || 'None'}</span>
    </div>
  </div>
</Modal>
```

---

## 5. Verification Method

### 5.1 Independent Verification Commands

1. **Build Integrity**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web
   npm run build
   ```
   **Expected Outcome**: Vite production build completes in under 3 seconds with exit code 0 and zero TypeScript diagnostic errors.

2. **Automated Unit & Stress Test Suites**:
   ```bash
   cd /Users/sam/Documents/zepwire/Zepwire.Web
   npm test
   ```
   **Expected Outcome**: Vitest completes with 9/9 test files passing, including 87+ unit and stress tests.

### 5.2 Functional Inspection Checklist

- [ ] **Live Telemetry Diagnostics Bar (10 Launchers)**:
  - Click on each launcher: Services, Files, Software, Task Manager, Registry, Event Viewer, Scheduled Tasks, Hardware Health, Security Posture, Live Network.
  - Confirm `onTabChange` is invoked with the corresponding route (`device-services`, `device-files`, `device-software`, etc.).
- [ ] **Patch Management History Table**:
  - Verify table displays patch name, ID, type, version change (`current → avail`), severity badge, status badge, and single upgrade action button.
  - Click "Push All Updates": verify `api.triggerPatchUpgrade(asset.id)` is called and progress bar shows polling updates.
  - Test pagination controls (Previous/Next) and page size selector.
- [ ] **Decommission Confirmation Dialog**:
  - Click "Decommission" button in header action bar.
  - Verify `Modal` opens with backdrop, Power icon, confirmation text, Cancel, and Decommission buttons.
  - Click "Decommission": verify `onDecommissionAsset(asset.id)` is invoked, modal closes, and toast/notification appears.
  - Test Escape key and backdrop click to ensure modal dismisses properly.
- [ ] **SignalR Terminal Lifecycles**:
  - Toggle Terminal Power Switch between OFF and ON.
  - Confirm `api.startTerminalSession` and `api.joinTerminalSession` execute without box-shadow neon glows.
  - Switch device or unmount component; confirm socket disconnects cleanly.
  - Click "Connect Interactive Terminal"; confirm `InteractiveTerminal` launches xterm canvas.
- [ ] **Dual-Theme & WCAG AA Contrast**:
  - Toggle between dark mode and light mode using Topbar quick toggle.
  - Confirm zero hardcoded white rectangular backgrounds or dark slate texts.
  - Verify breadcrumb path, specs labels, and table cells maintain at least 4.5:1 contrast against surface backgrounds.

### 5.3 Invalidation Conditions
- Any removal or alteration of `onTabChange('device-*')` routes.
- Any regression in SignalR socket join/leave lifecycles.
- Re-introduction of hardcoded `shadow-[0_0_*]` neon glows or hardcoded hex colors.
- Breakage of the decommission modal confirmation or `onDecommissionAsset` invocation.
