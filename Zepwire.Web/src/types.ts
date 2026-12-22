/**
 * @license
 * SPDX-License-Identifier: Apache-2.0
 */


export type AssetCategory = 'Windows' | 'macOS' | 'Linux';

export type AssetStatus = 'Assigned' | 'Available' | 'Maintenance' | 'Retired';

export interface Asset {
  id: string; // e.g. "LPT-2041"
  brandModel: string; // e.g. "Apple MacBook Pro 16\""
  specSummary: string; // e.g. "M3 Max, 64GB RAM"
  serial: string;
  status: AssetStatus;
  assignedTo: string; // User Name or "Unassigned" or "IT Dept"
  assignedToAvatar?: string; // Avatar URL or null
  category: AssetCategory;
  group?: string;
  hostname?: string;
  cpu: string;
  ram: string;
  storage: string;
  display: string;
  macAddress: string;
  purchaseDate: string; // YYYY-MM-DD
  warrantyExpiration: string; // YYYY-MM-DD
  cost: number;
  department?: string; // e.g. "Engineering Dept."
  assignedDate?: string; // YYYY-MM-DD
  duration?: string; // e.g. "8 Months"
  lastSeen?: string; // Heartbeat timestamp
  tags?: string;
  notes?: string;
  // New System Information properties
  os?: string;
  architecture?: string;
  windowsVersion?: string;
  windowsDisplayVersion?: string;
  windowsInstallationType?: string;
  lastUser?: string;
  domain?: string;
  antivirus?: string;
  manufacturer?: string;
  model?: string;
  motherboard?: string;
  processor?: string;
  cores?: string;
  memoryUsable?: string;
  bios?: string;
  biosReleaseDate?: string;
  displayAdapters?: string[];
  firewall?: string;
  netVersion?: string;
  activeServices?: number;
  lastSync?: string;
  // Live telemetry from DB (updated by agent)
  usedMemory?: number;        // GB used
  usedStorage?: number;       // GB used
  cpuUtilization?: number;    // 0-100 percent
  publicIp?: string | null;
  ip?: string | null;
  agentVersion?: string | null;
  drives?: { name: string; totalSize: number; freeSpace: number }[];
}

export interface MaintenanceLog {
  id: string;
  assetId: string;
  date: string;
  serviceType: string;
  technician: string;
  cost: string;
  notes?: string;
  actionPerformed?: string;
  technicianName?: string;
}

export interface RecentActivity {
  id: string;
  type:
    | 'Authentication'
    | 'CommandExecution'
    | 'App Added'
    | 'App Removed'
    | 'App Update'
    | 'OS Update'
    | 'Session Active'
    | 'Session Deactive'
    | 'Provisioned'
    | 'Script Dispatched'
    | 'assignment'
    | 'maintenance'
    | 'addition'
    | 'return'
    | 'error'
    | string;
  text: string;
  entityName: string;
  statusLabel?: string;
  timeAgo: string;
  createdAt: string;
  actorEmail?: string;
  actorName?: string;
  organizationID?: string;
}

export interface AdminUser {
  id?: string;
  name: string;
  firstName?: string;
  lastName?: string;
  username?: string;
  email: string;
  avatar: string;
  role: string;
  organizationId: string;
  isAdministrator?: boolean;
  isServerAdmin?: boolean;
  isRootServerAdmin?: boolean;
  isMspAccount?: boolean;
  twoFactorEnabled?: boolean;
  allowedTabs?: string[];
  allowedPermissions?: string[];
  messageOfTheDay?: string;
  themeId?: string;
}

export interface TeamMember {
  id: string;
  name: string;
  email: string;
  avatar: string;
  department: string;
}

export interface WebhookEndpoint {
  id: string;
  url: string;
  name?: string;
  secretToken?: string;
  isEnabled: boolean;
  organizationId: string;
  createdOn: string;
}

export interface RemediationPolicy {
  id: string;
  name: string;
  isEnabled: boolean;
  alertType: string;
  savedScriptId: string;
  organizationID: string;
  targetOs?: string;
}

export interface DevicePatch {
  id: string;
  deviceId: string;
  deviceSerialNumber: string;
  patchId?: string;
  patchName: string;
  description?: string;
  installedOn: string;
  isInstalled: boolean;
  severity?: string;
  currentVersion?: string;
  availableVersion?: string;
  status?: string;
  patchType?: string;
  updatedOn?: string;
  progressStatus?: string;
  progressPercent?: number;
}

/**
 * Sorts patches so that the latest / most recent patch appears at the top.
 * 1. Actionable pending updates are placed at the top.
 * 2. Compares update/install timestamps (newest first).
 * 3. Compares parsed semantic / numeric version numbers (higher/newer version first).
 * 4. Fallback to title comparison.
 */
export function comparePatchesLatestFirst(a: DevicePatch, b: DevicePatch): number {
  if (!a.isInstalled && b.isInstalled) return -1;
  if (a.isInstalled && !b.isInstalled) return 1;

  const getTimestamp = (p: DevicePatch): number => {
    const raw = p.updatedOn || p.installedOn || (p as unknown as Record<string, unknown>).createdOn || (p as unknown as Record<string, unknown>).CreatedOn || (p as unknown as Record<string, unknown>).UpdatedOn;
    if (!raw || typeof raw !== 'string') return 0;
    const time = new Date(raw).getTime();
    return isNaN(time) ? 0 : time;
  };

  const timeA = getTimestamp(a);
  const timeB = getTimestamp(b);

  if (timeA !== timeB && Math.abs(timeA - timeB) > 60000) {
    return timeB - timeA;
  }

  const extractVersionParts = (p: DevicePatch): number[] | null => {
    const candidates = [
      p.availableVersion,
      p.currentVersion,
      p.patchName,
      (p as unknown as Record<string, unknown>).title as string | undefined,
      p.patchId
    ];

    for (const c of candidates) {
      if (!c) continue;
      const match = c.match(/\b(\d+(?:\.\d+)+)\b/);
      if (match) {
        const nums = match[1].split('.').map(part => parseInt(part, 10));
        if (nums.every(n => !isNaN(n))) {
          return nums;
        }
      }
    }
    return null;
  };

  const verA = extractVersionParts(a);
  const verB = extractVersionParts(b);

  if (verA && verB) {
    const maxLen = Math.max(verA.length, verB.length);
    for (let i = 0; i < maxLen; i++) {
      const partA = verA[i] ?? 0;
      const partB = verB[i] ?? 0;
      if (partA !== partB) {
        return partB - partA;
      }
    }
  }

  if (verA && !verB) return -1;
  if (!verA && verB) return 1;

  if (timeA !== timeB) {
    return timeB - timeA;
  }

  return (b.patchName || '').localeCompare(a.patchName || '');
}
