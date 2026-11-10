# Milestone 3 Explorer Handoff: ServerConfigView Investigation

**Author**: `teamwork_explorer_m3_2`  
**Target View**: `Zepwire.Web/src/components/ServerConfigView.tsx`  
**Recipient**: `b7126dd0-e392-496e-a29d-f1333cb8885b` (Parent / Orchestrator)  
**Date**: 2026-11-03T10:05:00Z  

---

## 1. Observation

### Target File & Dependencies
- **Primary Component**: `Zepwire.Web/src/components/ServerConfigView.tsx` (1,925 lines, 90,323 bytes).
- **Existing Test File**: `Zepwire.Web/src/components/ServerConfigView.test.tsx` (169 lines, 2 passing tests).
- **Pre-existing Backup**: `Zepwire.Web/src/components/ServerConfigView.backup.tsx` (1,439 lines).
- **Shared UI Primitives**: Located at `Zepwire.Web/src/components/ui/` (`Button.tsx`, `Badge.tsx`, `Input.tsx`, `Modal.tsx`, `Card.tsx`). Currently, `ServerConfigView.tsx` **imports 0 primitives** from `src/components/ui`.

### Inline Styles (`style={{ ... }}`)
A search across `ServerConfigView.tsx` identified **74 occurrences** of raw `style={{ ... }}` blocks, including:
- Lines 287, 311, 364, 407, 425, 608, 630, 650, 668, 712, 748, 773, 835, 855, 869, 928, 942, 1002, 1016, 1076, 1105, 1159, 1192, 1331, 1348, 1367, 1386, 1405, 1424, 1443, 1461, 1504, 1532:
  `style={{ color: 'var(--text-muted)' }}`
- Lines 304, 355, 451, 468, 496, 524, 541, 582, 606, 627, 648, 685, 705, 770, 832, 852, 893, 966, 988, 1040, 1062, 1102, 1154, 1161, 1175, 1178, 1181, 1184, 1208, 1327, 1361, 1380, 1399, 1418, 1437, 1455, 1474, 1501, 1529:
  `style={{ color: 'var(--text-primary)' }}`
- Lines 327, 436, 604, 625, 646, 744, 865, 892, 910, 938, 965, 982, 1012, 1039, 1055, 1153, 1171, 1189, 1360, 1379, 1398, 1417, 1436, 1454, 1473, 1491, 1549, 1571, 1593, 1611, 1651, 1695, 1806, 1824, 1871:
  `style={{ borderColor: 'var(--border)' }}` or composite border properties.
- Lines 350, 576, 679, 765, 847, 891, 909, 964, 981, 1038, 1054, 1093, 1318, 1519, 1695, 1871:
  `style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}`.
- Lines 403, 743, 820, 865, 938, 1012, 1173, 1491, 1549, 1571, 1593, 1611, 1651:
  `style={{ backgroundColor: 'var(--bg-app, rgba(0,0,0,0.1))' }}` or `rgba(0,0,0,0.05)`.
- Lines 603, 624, 645, 743, 805, 1152, 1359, 1378, 1397, 1416, 1435, 1453, 1472, 1805, 1823:
  `style={{ backgroundColor: 'var(--input-bg, rgba(0,0,0,0.05))', border: '1px solid var(--border)', color: 'var(--text-primary)' }}`.

### Raw Tailwind Color Classes
- **Sky Palette (65 occurrences)**:
  - Header: `bg-sky-500/10`, `border-sky-500/20`, `text-sky-400` (lines 299, 307).
  - Primary action button: `bg-sky-600 hover:bg-sky-500 text-white` (lines 339, 1122, 1749, 1785, 1845).
  - Navigation tab active state: `bg-sky-600 text-white shadow-xs` (lines 448, 465, 493, 521, 538).
  - Section icons & accents: `text-sky-400` (lines 354, 580, 683, 722, 768, 850, 1100, 1213, 1222, 1325, 1480, 1527, 1556, 1560, 1578, 1582, 1600, 1604, 1627, 1634, 1666, 1673, 1700, 1737).
  - Feature banner & input focus states: `bg-sky-500/5`, `border-sky-500/20`, `focus:ring-sky-500` (lines 601, 622, 643, 695, 701, 708, 741, 816, 829, 889, 962, 1036, 1150, 1357, 1376, 1395, 1414, 1433, 1451, 1470, 1498, 1803, 1821).
  - Modal OTP banner: `bg-sky-500/10 border-sky-500/30 text-sky-200` (lines 1729, 1830).
- **Slate Palette (54 occurrences)**:
  - Modal backdrops: `bg-slate-950/70 backdrop-blur-xs` (line 1692), `bg-slate-950/75` (line 1868).
  - Modal internal borders: `border-slate-200 dark:border-slate-800` (lines 1698, 1892), `border-t border-slate-200 dark:border-slate-800` (lines 1623, 1662).
  - Text colors: `text-slate-900 dark:text-white` (lines 1553, 1575, 1597, 1616, 1655, 1704, 1878), `text-slate-400` (lines 920, 1112, 1144, 1294, 1556, 1558, 1578, 1580, 1600, 1602, 1619, 1621, 1641, 1658, 1660, 1680, 1720, 1735, 1794, 1813, 1838, 1881, 1896).
  - Interactive states: `hover:bg-slate-500/10` (lines 326, 363, 449, 466, 494, 522, 539), `hover:bg-slate-500/5` (lines 914, 986, 1060, 1207).

### Custom Ad-hoc Modals
Two distinct modals exist as raw inline `fixed inset-0` overlays:
1. **Invite Server Administrator / OTP Display Modal** (lines 1691–1864):
   - Condition: `isAddModalOpen`.
   - Dual-state:
     - State A (Invite form): inputs for `newAdminEmail`, `newAdminName`; "Cancel" and "Generate OTP & Invite" actions.
     - State B (`createdOtpResult` present): displays generated 1-Time Password, copy-to-clipboard action, security warning about 24h expiration and Pending Approval status, "Done" button.
2. **Revoke Server Administrator Confirmation Modal** (lines 1867–1921):
   - Condition: `Boolean(revokeTarget)`.
   - Prompts confirmation to revoke `revokeTarget.email`, displays high-risk warning, "Cancel" and "Revoke Access" actions.

### Existing Tests and Functional Contracts
`ServerConfigView.test.tsx` defines tests verifying:
1. Sub-tab switching between 5 tabs using `data-testid`:
   - `server-config-subtab-overview` (renders text "General Server Settings", MOTD input).
   - `server-config-subtab-security` (renders text "Global Security & Transport Policies", banned IP '198.51.100.24', proxy '10.0.0.1', CORS origin 'https://portal.zepwire.test').
   - `server-config-subtab-admins` (renders 'admin@zepwire.com', 'secops@zepwire.com', 'Approve').
   - `server-config-subtab-smtp` (renders text "Global SMTP Relay Settings", SMTP host 'smtp.zepwire.test').
   - `server-config-subtab-packages` (renders text "Agent Distribution Packages & Raw Payloads", 'Zepwire-Win-x64.zip').
2. Live Fleet Telemetry summary strip:
   - "Devices Online", value '12', "Update All" button.
3. Save configuration contract:
   - Button with `data-testid="server-config-save-btn"`.
   - Submission invokes `api.saveServerConfig(...)` with modified fields.
   - Success feedback message: `"Server configuration saved successfully."`.

### Baseline Verification Commands Run
- `cd Zepwire.Web && npm test -- ServerConfigView`: **2 passed in 1.90s** (Exit 0).
- `cd Zepwire.Web && npx tsc --noEmit`: **0 diagnostic errors** (Exit 0).
- `cd Zepwire.Web && npx vite build`: **Built in 2.16s** (Exit 0).
- `cd Zepwire.Web && npx eslint src/components/ServerConfigView.tsx`: **0 errors, 0 warnings** (Exit 0).

---

## 2. Logic Chain

1. **Card Primitive Migration (`<Card>`)**:
   - Observations show 7 container cards built with ad-hoc `rounded-2xl p-6 shadow-sm` and `style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border)' }}`.
   - Mapping:
     - Live Fleet Telemetry -> `<Card>` container with `<CardHeader>` containing title "Server Overview & Live Fleet Telemetry", icon `Activity`, and Refresh button. Metric tiles inside map to sub-cards with `bg-[var(--bg-app)] border-[var(--border)] rounded-lg p-3.5`.
     - Sub-tab 1 Card A -> `<Card title="General Server Settings" subtitle="Configure retention lifecycle, concurrent agent update throttling, and default portal appearance." icon={Sliders}>`.
     - Sub-tab 1 Card B -> `<Card title="Multi-Tenancy & Portal Broadcast" subtitle="Control MSP Partner Portal registration and global technician announcements." icon={Sparkles}>`.
     - Sub-tab 2 Section 1 -> `<Card title="Global Security & Transport Policies" subtitle="Enforce server-wide authentication requirements, TLS transport hardening, and diagnostic event logging." icon={Shield}>`.
     - Sub-tab 2 Section 2 -> `<Card title="Network & Security Lists (Server-Wide)" subtitle="Manage IP blocklists, trusted reverse proxy gateways, and cross-origin resource sharing (CORS) policies." icon={Globe}>` with 3 sub-cards for Banned IPs, Known Proxies, and Trusted CORS.
     - Sub-tab 3 Table container -> `<Card>` holding admin header, search bar, and data table.
     - Sub-tab 4 SMTP Settings -> `<Card title="Global SMTP Relay Settings" subtitle="Configure outbound email delivery for user invitations, password resets, and automated alert notifications." icon={Mail} actions={<Button variant="outline" size="sm" onClick={handleTestSmtp} loading={testingSmtp}>Test SMTP</Button>}>`.
     - Sub-tab 5 Packages -> `<Card title="Agent Distribution Packages & Raw Payloads (.zip)" subtitle="Direct access to raw agent update binaries and platform packages for administrative testing and custom deployments." icon={Package}>` with grid of 5 download cards using `hoverable`.

2. **Input Primitive Migration (`<Input>`)**:
   - Observations show raw `<input>` elements manually styling `var(--input-bg)` and `focus:ring-sky-500`.
   - Mapping:
     - General settings inputs (`dataRetentionInDays`, `maxConcurrentUpdates`, `maxOrganizationCount`) -> `<Input type="number" label="..." helperText="..." />`.
     - MOTD input (`messageOfTheDay`) -> `<Input placeholder="Broadcast message..." leftIcon={Radio} ... />`.
     - Network list inputs (`newBannedIp`, `newProxy`, `newCors`) -> `<Input ... />`.
     - Admin search input (`adminSearchQuery`) -> `<Input leftIcon={Search} placeholder="Search server administrator by email..." ... />`.
     - SMTP inputs (`smtpDisplayName`, `smtpEmail`, `smtpLocalDomain`, `smtpHost`, `smtpPort`, `smtpUserName`, `smtpPassword`) -> `<Input ... />`.
     - Admin modal inputs (`newAdminEmail`, `newAdminName`) -> `<Input ... />`.
   - Rationale: Standardizes height (`h-9`), padding, borders, and theme focus rings (`var(--input-focus-ring)`) across both light and dark themes.

3. **Button Primitive Migration (`<Button>`)**:
   - Observations show raw `<button>` elements with inconsistent styles (`bg-sky-600`, `bg-rose-600`, `hover:bg-slate-500/10`).
   - Mapping:
     - Header Save -> `<Button variant="primary" size="md" icon={Save} loading={saving} data-testid="server-config-save-btn">Save Configuration</Button>`.
     - Header Reload -> `<Button variant="outline" size="md" icon={RefreshCw} loading={statsLoading || adminsLoading} onClick={...}>Reload</Button>`.
     - Telemetry Refresh -> `<Button variant="ghost" size="sm" icon={RefreshCw} loading={statsLoading} onClick={loadServerStats}>Refresh Metrics</Button>`.
     - Outdated Update All -> `<Button variant="danger" size="sm" loading={updatingOutdated} onClick={handleUpdateAllOutdated}>Update All</Button>`.
     - List Action buttons (Ban IP, Add Proxy, Add CORS) -> `<Button variant="danger" size="sm" icon={Ban}>Ban IP</Button>`, `<Button variant="primary" size="sm">Add</Button>`.
     - Sub-tab Navigation -> standardized tab button styling using theme accent tokens (`bg-[var(--accent)] text-[var(--accent-fg)]` when active, `hover:bg-[var(--bg-hover)] text-[var(--text-primary)]` when inactive).
     - Admin Actions:
       - Invite Server Admin -> `<Button variant="primary" size="sm" icon={Plus} onClick={...}>Invite Server Admin</Button>`.
       - Approve -> `<Button variant="primary" size="sm" icon={UserCheck} loading={actionLoadingId === admin.id} onClick={...}>Approve</Button>`.
       - New OTP -> `<Button variant="outline" size="sm" icon={RefreshCw} loading={actionLoadingId === admin.id} onClick={...}>New OTP</Button>`.
       - Revoke -> `<Button variant="ghost" size="sm" icon={Trash2} onClick={...} title="Revoke and delete administrator" />`.
     - SMTP Test -> `<Button variant="outline" size="sm" onClick={handleTestSmtp} loading={testingSmtp}>Test SMTP</Button>`.

4. **Badge Primitive Migration (`<Badge>`)**:
   - Header tag -> `<Badge variant="accent">Global Infrastructure</Badge>`.
   - Security network rules count -> `<Badge variant="neutral">{networkRulesCount}</Badge>`.
   - Admin pending approvals pill -> `<Badge variant="warning" dot dotPulse>{pendingApprovalsCount} Pending Approval</Badge>`.
   - Admin total count -> `<Badge variant="neutral">{serverAdmins.length}</Badge>`.
   - Privilege tiers:
     - Root -> `<Badge variant="warning"><Crown size={11} className="mr-1 inline" /> ROOT</Badge>`.
     - Server Admin -> `<Badge variant="neutral">SERVER ADMIN</Badge>`.
   - Admin account status:
     - Pending Approval -> `<Badge variant="warning" dot dotPulse>Pending Approval</Badge>`.
     - Awaiting Login -> `<Badge variant="info">Awaiting Login</Badge>`.
     - OTP Expired -> `<Badge variant="danger">OTP Expired</Badge>`.
     - Active -> `<Badge variant="success" dot>Active</Badge>`.
   - Feature flags:
     - MVP Toggle -> `<Badge variant="accent" size="sm">MVP TOGGLE</Badge>`.
     - Server Admin Only -> `<Badge variant="neutral">Server Admin Only</Badge>`.

5. **Modal Primitive Migration (`<Modal>`)**:
   - Replace both raw backdrop `fixed inset-0` modals with the shared `<Modal>` component:
     - **Admin Invite & OTP Modal**:
       ```tsx
       <Modal
         isOpen={isAddModalOpen}
         onClose={() => {
           setIsAddModalOpen(false);
           setCreatedOtpResult(null);
         }}
         title={createdOtpResult ? '1-Time Password Generated' : 'Invite Server Administrator (Root Only)'}
         description={
           createdOtpResult
             ? 'Share credentials with the new administrator'
             : 'Invite a new server administrator via Root Admin invitation and OTP provisioning'
         }
         icon={KeyRound}
         maxWidth="md"
         footer={
           createdOtpResult ? (
             <Button
               variant="primary"
               size="sm"
               onClick={() => {
                 setIsAddModalOpen(false);
                 setCreatedOtpResult(null);
               }}
             >
               Done
             </Button>
           ) : (
             <>
               <Button variant="secondary" size="sm" onClick={() => setIsAddModalOpen(false)}>
                 Cancel
               </Button>
               <Button
                 variant="primary"
                 size="sm"
                 type="submit"
                 form="create-admin-form"
                 loading={isSubmittingAdmin}
                 icon={KeyRound}
               >
                 Generate OTP &amp; Invite
               </Button>
             </>
           )
         }
       >
         {/* Body */}
       </Modal>
       ```
     - **Revoke Server Admin Confirmation Modal**:
       ```tsx
       <Modal
         isOpen={Boolean(revokeTarget)}
         onClose={() => setRevokeTarget(null)}
         title="Revoke Server Administrator Access"
         icon={ShieldAlert}
         maxWidth="md"
         footer={
           <>
             <Button variant="secondary" size="sm" onClick={() => setRevokeTarget(null)}>
               Cancel
             </Button>
             <Button
               variant="danger"
               size="sm"
               loading={actionLoadingId === revokeTarget?.id}
               onClick={confirmRevokeAdmin}
               icon={Trash2}
             >
               Revoke Access
             </Button>
           </>
         }
       >
         {/* Revoke confirmation message and risk banner */}
       </Modal>
       ```

6. **Preservation of Critical Test Strings and Data Attributes**:
   - `data-testid="server-config-save-btn"` MUST be attached to the Save Configuration button.
   - `data-testid="server-config-subtab-overview"`, `server-config-subtab-security`, `server-config-subtab-admins`, `server-config-subtab-smtp`, `server-config-subtab-packages` MUST be attached to the 5 sub-tab buttons.
   - Exact text headers:
     - `'General Server Settings'`
     - `'Global Security & Transport Policies'`
     - `'Global SMTP Relay Settings'`
     - `'Agent Distribution Packages & Raw Payloads'`
     - `'Devices Online'`, `'Update All'`
     - `'Server configuration saved successfully.'`
   - These ensure complete test continuity with `ServerConfigView.test.tsx`.

---

## 3. Caveats

1. **Clipboard API**: The OTP copy functionality relies on `navigator.clipboard.writeText`. Ensure fallback or defensive checks in non-secure test contexts (mocked or handled cleanly without crashing).
2. **Password Reveal Toggle**: In the SMTP tab, the password input features an eye toggle (`Eye` / `EyeOff`) that toggles `showSmtpPassword`. If using `<Input>`, the right icon or toggle button can be placed via `rightIcon` or custom slot.
3. **CustomSelect Component**: The `theme` field in General Server Settings uses `<CustomSelect>`. In Milestone 1, `CustomSelect.tsx` was already harmonized to theme variables, so keeping `<CustomSelect>` integrated here is fully compatible.
4. **Enter Key Submission in Lists**: The 3 list inputs (`bannedDevices`, `knownProxies`, `trustedCorsOrigins`) listen to `onKeyDown={(e) => { if (e.key === 'Enter') ... }}`. This behavior must be preserved when migrating to `<Input>`.

---

## 4. Conclusion

`ServerConfigView.tsx` is completely ready for implementation by the worker agent.
- All 74 inline style attributes and 119 raw `sky-*` / `slate-*` utilities have been cataloged and mapped to semantic design tokens (`--bg-surface`, `--bg-app`, `--border`, `--text-primary`, `--text-muted`, `--accent`, `--accent-fg`).
- The 7 view panels/containers map directly to `<Card>`.
- All form controls map cleanly to `<Input>`.
- All action triggers map cleanly to `<Button>`.
- All status tags and counters map to `<Badge>`.
- Both custom modal dialogs map cleanly to `<Modal>`.
- All contracts tested in `ServerConfigView.test.tsx` are fully enumerated and documented for zero-regression implementation.

---

## 5. Verification Method

To independently verify this investigation and validate downstream implementation:

1. **Verify Existing Tests**:
   ```bash
   cd Zepwire.Web && npm test -- ServerConfigView
   ```
   *Expected Output*: 1 test file passed, 2 tests passed.

2. **Verify TypeScript Compilation**:
   ```bash
   cd Zepwire.Web && npx tsc --noEmit
   ```
   *Expected Output*: Exit code 0, no diagnostic errors.

3. **Verify Production Build**:
   ```bash
   cd Zepwire.Web && npx vite build
   ```
   *Expected Output*: Exit code 0, `ServerConfigView` chunk emitted in `../Server/wwwroot/assets/`.

4. **Verify Inline Style Eradication (Post-Implementation Audit)**:
   ```bash
   grep -n "style={{" Zepwire.Web/src/components/ServerConfigView.tsx
   ```
   *Expected Post-Implementation*: 0 matches.

5. **Verify Modal Component Usage**:
   ```bash
   grep -n "<Modal" Zepwire.Web/src/components/ServerConfigView.tsx
   ```
   *Expected Post-Implementation*: 2 occurrences (Admin OTP modal and Revoke modal).
