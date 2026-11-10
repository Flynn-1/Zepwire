# Handoff Report — App Shell, Navigation & Topbar Synchronization

## 1. Observation

Direct code observations across `Zepwire.Web/src/App.tsx`, `Sidebar.tsx`, `Topbar.tsx`, and supporting assets:

### 1.1 `Zepwire.Web/src/App.tsx`
- **Session Verification Flash** (`App.tsx:958-967`):
  ```tsx
  if (isLoading) {
    return (
      <div className="min-h-screen flex items-center justify-center bg-slate-900 text-white font-sans text-xs">
        <div className="flex flex-col items-center gap-3">
          <div className="w-6 h-6 border-2 border-indigo-500 border-t-transparent rounded-full animate-spin"></div>
          <span>Verifying session...</span>
        </div>
      </div>
    );
  }
  ```
  Hardcoded `bg-slate-900 text-white` flashes a dark screen on refresh even when a light theme is active. The spinner uses hardcoded `border-indigo-500`.
- **Tab Suspense Loading Fallback** (`App.tsx:76-90`):
  ```tsx
  <div className="w-5 h-5 border-2 border-indigo-500 border-t-transparent rounded-full animate-spin" aria-hidden="true" />
  ```
  Hardcoded `border-indigo-500` instead of semantic accent token.
- **Unmatched Route Fallback** (`App.tsx:912-916`):
  ```tsx
  default:
    return (
      <div className="bg-white border rounded p-12 text-center text-slate-500 text-sm">
        Page template context not found for: {currentTab}
      </div>
    );
  ```
  Hardcoded `bg-white` and `text-slate-500` without theme tokens; in dark mode renders a blinding white card.
- **Global Error Notice Dialog** (`App.tsx:1043-1065`):
  ```tsx
  {globalError && (
    <div className="fixed inset-0 bg-slate-900/60 backdrop-blur-xs z-55 flex items-center justify-center p-4">
      <div className="bg-white rounded-xl shadow-2xl border border-slate-200 max-w-sm w-full p-6 text-center space-y-4 animate-in zoom-in-95 duration-200">
        <div className="w-12 h-12 rounded-full bg-rose-50 text-rose-600 flex items-center justify-center mx-auto">
          <ShieldAlert size={24} />
        </div>
        <div>
          <h4 className="text-base font-bold text-slate-900">Notice</h4>
          <p className="text-xs text-slate-500 mt-1">{globalError}</p>
        </div>
        <div className="pt-2">
          <button
            type="button"
            onClick={() => setGlobalError(null)}
            className="w-full py-2 bg-slate-950 text-white rounded text-xs font-bold hover:bg-slate-800 transition-colors cursor-pointer"
          >
            Dismiss
          </button>
        </div>
      </div>
    </div>
  )}
  ```
  Hardcoded ad-hoc modal with `bg-white`, `text-slate-900`, `border-slate-200`, and `bg-slate-950 text-white` button. Bypasses the shared design system modal architecture.
- **Remote Control Form Card** (`App.tsx:1093-1156`):
  Submit button uses hardcoded `#3b82f6` (`style={{ backgroundColor: '#3b82f6' }}`).

### 1.2 `Zepwire.Web/src/components/Sidebar.tsx`
- **Brand Area Alignment** (`Sidebar.tsx:173-181`):
  Height is `h-[64px]`, matching `Topbar.tsx:303` height `h-[64px]`. Background gradient uses `--sidebar-brand-from` and `--sidebar-brand-to`.
- **Width Consistency** (`Sidebar.tsx:165` & `App.tsx:1012`):
  `w-[180px]` matches `App.tsx` container offset `md:ml-[180px] w-full md:w-[calc(100%-180px)]`.
- **Font Size Inconsistency**:
  - `Inventory` button (`Sidebar.tsx:233`): `<span className="flex-1 font-semibold text-xs">Inventory</span>` (12px, semibold).
  - All other items (`Sidebar.tsx:339`): `className="w-full flex items-center gap-3 px-3 py-2.5 rounded-lg text-[10px] font-medium ..."` (10px, medium).
- **Imperative JS DOM Mutation on Hover** (`Sidebar.tsx:210-221, 266-277, 311-322, 346-357`):
  ```tsx
  onMouseEnter={e => {
    if (!isActive) {
      (e.currentTarget as HTMLElement).style.backgroundColor = 'var(--sidebar-hover-bg)';
      (e.currentTarget as HTMLElement).style.color = 'var(--text-primary)';
    }
  }}
  onMouseLeave={e => {
    if (!isActive) {
      (e.currentTarget as HTMLElement).style.backgroundColor = 'transparent';
      (e.currentTarget as HTMLElement).style.color = 'var(--sidebar-text)';
    }
  }}
  ```
  Imperatively mutating DOM element style objects directly overrides React's render loop and causes style persistence glitches when route states change.
- **Sidebar Footer Links** (`Sidebar.tsx:376-415`):
  Plain buttons using inline styles with hardcoded `#ef4444` (Logout) and `#3b82f6` (About) and JS `opacity: 0.7` handlers instead of semantic enterprise nav buttons with icons.
- **Test Contract**:
  `src/components/OrganizationView.test.tsx:116-131` asserts:
  `expect(screen.getByText('Organization')).toBeInTheDocument();`
  `expect(screen.queryByText('Branding')).not.toBeInTheDocument();`
  `expect(screen.queryByText('API Keys')).not.toBeInTheDocument();`

### 1.3 `Zepwire.Web/src/components/Topbar.tsx`
- **Severe Light-Theme Contrast Bug in Multi-Org Dropdown** (`Topbar.tsx:664`):
  ```tsx
  isActive
    ? 'bg-sky-500/15 text-sky-400 font-bold'
    : 'hover:bg-slate-500/10 text-slate-300'
  ```
  In light themes (`light`, `paper`, `mono`, `vanilla`, `sun`, `cloud`, `alabaster`), `text-slate-300` on a light background has a contrast ratio of ~1.4:1, completely failing WCAG AA.
- **Hardcoded Colors in Topbar Trigger and Actions** (`Topbar.tsx:624, 628, 667, 701, 721`):
  `text-sky-400`, `bg-sky-500/10 text-sky-400`, `text-slate-400`, `bg-sky-600 hover:bg-sky-500 text-white`.
- **Search Dropdown Badge Styling** (`Topbar.tsx:487`):
  `className="text-[11px] font-mono px-2 py-0.5 rounded bg-slate-100 dark:bg-slate-800 text-slate-500"`.
- **Ad-Hoc Modals in Topbar** (`Topbar.tsx:712-786` & `Topbar.tsx:789-831`):
  Two custom modals for "Add Client Organization" and "Delete Client Workspace" with custom backdrop `bg-slate-900/60` and `bg-slate-950/75`, duplicated close buttons, and hardcoded `bg-sky-600` / `bg-rose-600`.
- **Missing Topbar Features**:
  - No User Profile Pill showing active user avatar, name, and role.
  - No Quick Theme Toggle button to switch between light and dark or quick-select themes without navigating away to Settings.

### 1.4 Test & Build Verification Commands
- `cd Zepwire.Web && npm test`: 6 test files, 25 tests pass in 17.76s.
- `cd Zepwire.Web && npm run build`: Vite build compiles 37 chunks with zero errors in 2.61s.

---

## 2. Logic Chain

1. **Ad-Hoc Modal Unification**:
   - `teamwork_explorer_m1_2` created `Modal.tsx`, `Button.tsx`, and `Input.tsx` in `src/components/ui/`.
   - `App.tsx` has one ad-hoc modal (Notice dialog, lines 1043-1065) and `Topbar.tsx` has two ad-hoc modals (Add Organization, lines 712-786, and Delete Organization, lines 789-831).
   - Replacing all three ad-hoc modals with `<Modal>` and `<Button>` eliminates 120+ lines of duplicated backdrop/portal code, adheres to the atomic design system, and guarantees 100% theme support.

2. **Contrast & Theme Token Harmonization**:
   - `Topbar.tsx:664`'s `text-slate-300` on light background is unreadable. Mapping text color to `var(--text-primary)` (or `text-text-primary`) and hover to `var(--bg-hover)` guarantees WCAG AA compliance across all 24 themes.
   - Replacing hardcoded sky/indigo tokens with theme accent (`var(--accent)`, `var(--sidebar-active-bg)`, `var(--sidebar-active-txt)`) ensures the MSP pill, spinners, and buttons adapt dynamically.

3. **Declarative Navigation & Enterprise Styling**:
   - Imperative DOM manipulation via `onMouseEnter`/`onMouseLeave` in `Sidebar.tsx` violates React's unidirectional data flow. Transitioning to Tailwind hover utilities (`hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]`) eliminates stale inline style bugs.
   - Standardizing nav item font sizes from mismatched `10px` vs `12px` to a consistent `12px font-medium` (`text-xs`) with `w-1 rounded-r-full` accent indicator ensures crisp typography matching modern enterprise SaaS standards (Linear, Datadog, Raycast).
   - Converting the plain text buttons in the sidebar footer to structured action items with `lucide-react` icons (`User`/`Settings`, `Info`, `LogOut`) provides visual balance.

4. **Preservation of Contracts & Active States**:
   - Preserving `allowedTabs` filtering, `adminUser.isServerAdmin` checks, and exclusion of top-level `Branding`/`API Keys` satisfies `OrganizationView.test.tsx` line 116.
   - Retaining `zepwire_org_switched` custom events, localStorage `activeOrgId`, and `onRefreshAllData` ensures MSP multi-tenancy switching remains completely seamless.

---

## 3. Caveats

- **No Caveats**: All 25 existing Vitest tests and the Vite build were executed and verified against the existing codebase.
- The sidebar width `w-[180px]` must remain synchronized between `Sidebar.tsx:165` and `App.tsx:1012` (`md:ml-[180px] w-full md:w-[calc(100%-180px)]`) to avoid viewport overflow or layout shift.

---

## 4. Conclusion & Concrete Implementation Specifications

### Specification 1: `Zepwire.Web/src/App.tsx`

#### 1. Import Shared UI Primitives
```tsx
import { Modal } from './components/ui/Modal';
import { Button } from './components/ui/Button';
```

#### 2. Synchronize Loading Screens & Fallbacks
- **`TabLoadingFallback`**:
  ```tsx
  function TabLoadingFallback() {
    return (
      <div
        className="flex items-center justify-center min-h-[40vh] gap-3 text-xs"
        style={{ color: 'var(--text-muted)' }}
        role="status"
        aria-live="polite"
        aria-label="Loading page content"
      >
        <div
          className="w-5 h-5 border-2 border-t-transparent rounded-full animate-spin"
          style={{ borderColor: 'var(--accent)', borderTopColor: 'transparent' }}
          aria-hidden="true"
        />
        Loading…
      </div>
    );
  }
  ```
- **`isLoading` Session Screen**:
  ```tsx
  if (isLoading) {
    return (
      <div
        className="min-h-screen flex items-center justify-center font-sans text-xs"
        style={{ backgroundColor: 'var(--bg-app)', color: 'var(--text-muted)' }}
      >
        <div className="flex flex-col items-center gap-3">
          <div
            className="w-6 h-6 border-2 border-t-transparent rounded-full animate-spin"
            style={{ borderColor: 'var(--accent)', borderTopColor: 'transparent' }}
          />
          <span>Verifying session...</span>
        </div>
      </div>
    );
  }
  ```
- **Default 404 Tab Card**:
  ```tsx
  default:
    return (
      <div
        className="rounded-xl border p-12 text-center text-sm"
        style={{
          backgroundColor: 'var(--bg-surface)',
          borderColor: 'var(--border)',
          color: 'var(--text-muted)',
        }}
      >
        Page template context not found for: {currentTab}
      </div>
    );
  ```

#### 3. Replace Ad-Hoc Notice Dialog with Shared `Modal`
Replace lines 1043-1065:
```tsx
{/* Global Error Notice Modal */}
<Modal
  isOpen={!!globalError}
  onClose={() => setGlobalError(null)}
  title="Notice"
  maxWidth="sm"
  footer={
    <Button
      variant="primary"
      fullWidth
      onClick={() => setGlobalError(null)}
    >
      Dismiss
    </Button>
  }
>
  <div className="text-center space-y-3 py-2">
    <div className="w-12 h-12 rounded-full bg-rose-500/10 text-rose-500 flex items-center justify-center mx-auto border border-rose-500/20">
      <ShieldAlert size={24} />
    </div>
    <p className="text-xs" style={{ color: 'var(--text-muted)' }}>
      {globalError}
    </p>
  </div>
</Modal>
```

#### 4. Pass Theme Toggle and Logout to `Topbar`
In `App.tsx` (line 1015):
```tsx
<Topbar 
  searchQuery={searchQuery} 
  onSearchChange={setSearchQuery} 
  onTabChange={setCurrentTab}
  assets={assets}
  currentTab={currentTab}
  selectedAssetId={selectedAssetId}
  onSelectAsset={(assetId, tab) => handleSelectAssetAndTab(assetId, tab)}
  loggedInUser={loggedInUser}
  onRefreshAllData={refreshData}
  activeThemeId={activeThemeId}
  onThemeChange={(id) => { applyTheme(id); setActiveThemeId(id); }}
  onLogout={handleLogout}
/>
```

---

### Specification 2: `Zepwire.Web/src/components/Sidebar.tsx`

#### 1. Add Lucide Icons for Footer
```tsx
import {
  Home,
  CloudDownload,
  Monitor,
  UploadCloud,
  TerminalSquare,
  Info,
  Briefcase,
  FileText,
  Wrench,
  Menu,
  X,
  Package,
  Users,
  ShieldAlert,
  Layers,
  ChevronDown,
  ChevronRight,
  Building2,
  Settings,
  LogOut,
} from 'lucide-react';
```

#### 2. Declarative Navigation Item Styling
Standardize typography to `text-xs font-medium` across all items. Remove manual `onMouseEnter`/`onMouseLeave` JS event handlers in favor of declarative styling:
```tsx
{/* Nav Item Component */}
<button
  key={item.id}
  type="button"
  onClick={() => { onTabChange(item.id); setMobileMenuOpen(false); }}
  className={`w-full flex items-center gap-3 px-3 py-2.5 rounded-lg text-xs transition-all duration-150 relative text-left group cursor-pointer ${
    isActive
      ? 'font-semibold'
      : 'font-medium text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
  }`}
  style={{
    backgroundColor: isActive ? 'var(--sidebar-active-bg)' : 'transparent',
    color: isActive ? 'var(--sidebar-active-txt)' : undefined,
  }}
  aria-label={item.label}
  aria-current={isActive ? 'page' : undefined}
>
  {isActive && (
    <span
      className="absolute left-0 top-1.5 bottom-1.5 w-1 rounded-r-full"
      style={{ backgroundColor: 'var(--sidebar-active-ind)' }}
      aria-hidden="true"
    />
  )}
  <Icon
    size={16}
    aria-hidden="true"
    style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)', flexShrink: 0 }}
  />
  <span className="flex-1 truncate">{item.label}</span>
</button>
```

#### 3. Modernized Footer Navigation
Replace lines 376-415 with structured icon buttons:
```tsx
{/* Bottom footer — enterprise utility links */}
<div
  className="flex-shrink-0 px-2.5 py-3 space-y-1"
  style={{ borderTop: '1px solid var(--border)' }}
>
  <button
    type="button"
    onClick={() => { onTabChange('account'); setMobileMenuOpen(false); }}
    className={`w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium transition-colors cursor-pointer text-left ${
      currentTab === 'account'
        ? 'font-semibold'
        : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
    }`}
    style={{
      backgroundColor: currentTab === 'account' ? 'var(--sidebar-active-bg)' : 'transparent',
      color: currentTab === 'account' ? 'var(--sidebar-active-txt)' : undefined,
    }}
    aria-label="Account settings"
  >
    <Settings size={15} style={{ color: currentTab === 'account' ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
    <span className="truncate">Settings</span>
  </button>

  <button
    type="button"
    onClick={() => { onTabChange('about'); setMobileMenuOpen(false); }}
    className={`w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium transition-colors cursor-pointer text-left ${
      currentTab === 'about'
        ? 'font-semibold'
        : 'text-[var(--sidebar-text)] hover:bg-[var(--sidebar-hover-bg)] hover:text-[var(--text-primary)]'
    }`}
    style={{
      backgroundColor: currentTab === 'about' ? 'var(--sidebar-active-bg)' : 'transparent',
      color: currentTab === 'about' ? 'var(--sidebar-active-txt)' : undefined,
    }}
    aria-label="About Zepwire"
  >
    <Info size={15} style={{ color: currentTab === 'about' ? 'var(--sidebar-active-txt)' : 'var(--sidebar-icon)' }} />
    <span className="truncate">About</span>
  </button>

  <button
    type="button"
    onClick={() => onLogout && onLogout()}
    className="w-full flex items-center gap-2.5 px-3 py-2 rounded-lg text-xs font-medium text-rose-500 hover:bg-rose-500/10 transition-colors cursor-pointer text-left"
    aria-label="Log out of Zepwire"
  >
    <LogOut size={15} className="text-rose-500" />
    <span className="truncate">Sign Out</span>
  </button>
</div>
```

---

### Specification 3: `Zepwire.Web/src/components/Topbar.tsx`

#### 1. Import Shared Primitives
```tsx
import { Modal } from './ui/Modal';
import { Button } from './ui/Button';
import { Input } from './ui/Input';
import { Badge } from './ui/Badge';
import { Sun, Moon, LogOut, Settings as SettingsIcon } from 'lucide-react';
```

#### 2. Enhanced `TopbarProps` Interface
```tsx
interface TopbarProps {
  searchQuery?: string;
  onSearchChange?: (query: string) => void;
  onTabChange: (tab: string) => void;
  assets?: Asset[];
  currentTab?: string;
  selectedAssetId?: string | null;
  onSelectAsset?: (assetId: string, tab: string) => void;
  loggedInUser?: AdminUser | null;
  onRefreshAllData?: () => void;
  activeThemeId?: string;
  onThemeChange?: (themeId: string) => void;
  onLogout?: () => void;
}
```

#### 3. Harmonize MSP Dropdown Item Styling
Replace line 664 (`text-slate-300` bug) with:
```tsx
<div
  key={org.id}
  onClick={() => handleSwitchOrg(org.id)}
  className={`w-full flex items-center justify-between px-2.5 py-2 rounded-lg text-xs transition-colors cursor-pointer text-left group ${
    isActive
      ? 'bg-[var(--sidebar-active-bg)] text-[var(--sidebar-active-txt)] font-semibold'
      : 'text-[var(--text-primary)] hover:bg-[var(--bg-hover)]'
  }`}
>
  <div className="flex items-center gap-2 truncate">
    <Building size={13} style={{ color: isActive ? 'var(--sidebar-active-txt)' : 'var(--text-muted)' }} />
    <span className="truncate">{org.name}</span>
    {org.isDefault && (
      <Badge variant="neutral" className="text-[9px] px-1 py-0">Primary</Badge>
    )}
  </div>
  <div className="flex items-center gap-1.5 shrink-0 ml-2">
    <span className="text-[10px] font-mono text-[var(--text-muted)]">{org.deviceCount} PCs</span>
    {isActive && <Check size={13} style={{ color: 'var(--sidebar-active-txt)' }} />}
    {!org.isDefault && (
      <button
        type="button"
        onClick={(e) => handleDeleteOrg(org.id, org.name, e)}
        title={`Delete ${org.name}`}
        className="opacity-0 group-hover:opacity-100 hover:text-rose-500 hover:bg-rose-500/10 p-1 rounded transition-all cursor-pointer"
      >
        <Trash2 size={12} />
      </button>
    )}
  </div>
</div>
```

#### 4. Replace Topbar Ad-Hoc Modals with Shared `Modal`
- **Add Client Organization Modal**:
  ```tsx
  <Modal
    isOpen={showNewOrgModal}
    onClose={() => setShowNewOrgModal(false)}
    title="Add Client Organization"
    icon={Building}
    maxWidth="md"
    footer={
      <>
        <Button variant="secondary" onClick={() => setShowNewOrgModal(false)}>
          Cancel
        </Button>
        <Button
          variant="primary"
          onClick={handleCreateOrg as any}
          disabled={creatingOrg || !newOrgName.trim()}
          loading={creatingOrg}
        >
          Create Organization
        </Button>
      </>
    }
  >
    {createOrgError && (
      <div className="p-3 mb-3 rounded-lg bg-rose-500/10 border border-rose-500/20 text-rose-500 text-xs flex items-center gap-2">
        <AlertCircle size={14} className="shrink-0" />
        <span>{createOrgError}</span>
      </div>
    )}
    <form onSubmit={handleCreateOrg} className="space-y-4">
      <Input
        label="ORGANIZATION NAME"
        placeholder="e.g. Acme Corporation"
        maxLength={25}
        required
        value={newOrgName}
        onChange={(e) => setNewOrgName(e.target.value)}
        autoFocus
      />
      <div className="flex justify-between items-center text-xs text-[var(--text-muted)] pt-1">
        <span>Tier Capacity:</span>
        <span className="font-mono font-bold text-[var(--accent)]">
          {multiOrgData?.currentOrgCount} / {multiOrgData?.maxOrgCount} Workspaces Used
        </span>
      </div>
    </form>
  </Modal>
  ```
- **Delete Client Workspace Confirmation Modal**:
  ```tsx
  <Modal
    isOpen={Boolean(orgToDelete)}
    onClose={() => setOrgToDelete(null)}
    title="Delete Client Workspace"
    icon={AlertTriangle}
    maxWidth="md"
    footer={
      <>
        <Button
          variant="secondary"
          disabled={deletingOrg}
          onClick={() => setOrgToDelete(null)}
        >
          Cancel
        </Button>
        <Button
          variant="danger"
          loading={deletingOrg}
          onClick={handleConfirmDeleteOrg}
          icon={Trash2}
        >
          Delete Workspace
        </Button>
      </>
    }
  >
    <div className="space-y-2">
      <p className="text-xs leading-relaxed text-[var(--text-muted)]">
        Are you sure you want to permanently delete{' '}
        <strong className="text-rose-500 font-semibold">"{orgToDelete?.name}"</strong> and all
        associated devices? This action cannot be undone.
      </p>
    </div>
  </Modal>
  ```

#### 5. User Profile Pill & Quick Theme Toggle in Topbar Right Actions
In `Topbar.tsx` right section:
```tsx
{/* Right Actions Block */}
<div className="flex items-center gap-2.5 ml-4">
  {/* Multi-Org MSP Switcher (when applicable) */}
  {loggedInUser?.isMspAccount && multiOrgData?.isMultiOrgEnabled && ...}

  {/* Quick Theme Toggle Button */}
  <button
    type="button"
    onClick={() => {
      const nextTheme = (activeThemeId === 'dark' || document.documentElement.classList.contains('dark'))
        ? 'light'
        : 'dark';
      onThemeChange?.(nextTheme);
    }}
    className="p-2 rounded-lg border text-[var(--text-muted)] hover:text-[var(--text-primary)] hover:bg-[var(--bg-hover)] transition-colors cursor-pointer shrink-0"
    style={{ borderColor: 'var(--border)' }}
    title="Toggle dark/light theme"
    aria-label="Toggle dark/light theme"
  >
    {document.documentElement.classList.contains('dark') ? <Sun size={15} /> : <Moon size={15} />}
  </button>

  {/* User Profile Pill */}
  {loggedInUser && (
    <div className="relative" ref={userMenuRef}>
      <button
        type="button"
        onClick={() => setShowUserMenu(p => !p)}
        className="flex items-center gap-2 h-9 px-2.5 rounded-lg border text-xs transition-colors cursor-pointer"
        style={{
          borderColor: 'var(--border)',
          backgroundColor: 'var(--input-bg)',
          color: 'var(--text-primary)',
        }}
        aria-label="User profile menu"
      >
        <div className="w-5 h-5 rounded-full bg-[var(--accent)] text-[var(--accent-fg)] flex items-center justify-center font-bold text-[10px] shrink-0">
          {loggedInUser.name ? loggedInUser.name.charAt(0).toUpperCase() : 'U'}
        </div>
        <span className="font-semibold truncate max-w-[100px]">{loggedInUser.name}</span>
        <ChevronDown size={11} className="text-[var(--text-muted)]" />
      </button>

      {/* User Menu Dropdown */}
      {showUserMenu && (
        <div
          className="absolute right-0 top-full mt-2 w-56 rounded-xl border shadow-xl p-1.5 z-50 animate-in fade-in zoom-in-95 duration-150"
          style={{ backgroundColor: 'var(--bg-surface)', borderColor: 'var(--border)' }}
        >
          <div className="px-3 py-2 border-b" style={{ borderColor: 'var(--border)' }}>
            <p className="text-xs font-semibold text-[var(--text-primary)] truncate">{loggedInUser.name}</p>
            <p className="text-[11px] text-[var(--text-muted)] truncate">{loggedInUser.email}</p>
            <Badge variant="accent" className="mt-1 text-[9px] px-1.5 py-0">{loggedInUser.role}</Badge>
          </div>
          <div className="py-1 space-y-0.5">
            <button
              type="button"
              onClick={() => { onTabChange('account'); setShowUserMenu(false); }}
              className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] text-left cursor-pointer"
            >
              <SettingsIcon size={14} className="text-[var(--text-muted)]" />
              <span>Settings</span>
            </button>
            <button
              type="button"
              onClick={() => { onTabChange('about'); setShowUserMenu(false); }}
              className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-[var(--text-primary)] hover:bg-[var(--bg-hover)] text-left cursor-pointer"
            >
              <Info size={14} className="text-[var(--text-muted)]" />
              <span>About Zepwire</span>
            </button>
          </div>
          <div className="pt-1 border-t" style={{ borderColor: 'var(--border)' }}>
            <button
              type="button"
              onClick={() => { setShowUserMenu(false); onLogout?.(); }}
              className="w-full flex items-center gap-2 px-3 py-1.5 rounded-lg text-xs text-rose-500 hover:bg-rose-500/10 text-left cursor-pointer"
            >
              <LogOut size={14} />
              <span>Sign Out</span>
            </button>
          </div>
        </div>
      )}
    </div>
  )}
</div>
```

---

## 5. Verification Method

### 5.1 Verification Commands
1. **Automated Test Suite**:
   ```bash
   cd Zepwire.Web && npm test
   ```
   **Expected Result**: All 6 test suites and 25 unit/integration tests pass with 0 failures, including `OrganizationView.test.tsx` which tests `Sidebar`.
2. **Production Build & Type Check**:
   ```bash
   cd Zepwire.Web && npm run build
   ```
   **Expected Result**: Vite build compiles without any TypeScript or styling errors in `<3.0s`.

### 5.2 Specific Files to Inspect
- `Zepwire.Web/src/App.tsx`: Verify Notice modal renders `<Modal>` and no ad-hoc modals exist. Verify loading fallback has no hardcoded dark slate or indigo colors.
- `Zepwire.Web/src/components/Sidebar.tsx`: Verify font size consistency (`text-xs font-medium`), absence of JS DOM style mutations, clean enterprise footer, and preservation of `Organization` nav link.
- `Zepwire.Web/src/components/Topbar.tsx`: Verify MSP organization menu items use `var(--text-primary)` (not `text-slate-300`), Add/Delete modals use `<Modal>`, User Profile Pill renders with initials, and Theme Toggle switches light/dark modes cleanly.

### 5.3 Invalidation Conditions
- Any removal of the `Organization` nav link or addition of top-level `Branding`/`API Keys` in `Sidebar.tsx` (violates `OrganizationView.test.tsx:116`).
- Any hardcoded `#3b82f6`, `#ef4444`, `text-slate-300`, or `bg-slate-900` remaining in `App.tsx`, `Sidebar.tsx`, or `Topbar.tsx` shell elements.
- Viewport horizontal scrolling caused by mismatched sidebar width between `Sidebar.tsx` and `App.tsx`.
