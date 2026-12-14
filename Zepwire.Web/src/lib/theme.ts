/**
 * AssetTrack Pro – Theme System
 * Each theme defines a set of CSS custom property values applied via data-theme attribute.
 */

export interface ThemeDefinition {
  id: string;
  label: string;
  group: string;
  /** Preview colors: [background, surface, accent, text] */
  preview: [string, string, string, string];
  vars: Record<string, string>;
}

export const THEMES: ThemeDefinition[] = [
  // ── Basics ──────────────────────────────────────────────────────────────────
  {
    id: 'light',
    label: 'Light',
    group: 'Basics',
    preview: ['#f5f7fa', '#ffffff', '#0d9488', '#111827'],
    vars: {
      '--bg-app':       '#f5f7fa',
      '--bg-surface':   '#ffffff',
      '--bg-sidebar':   '#eef1f6',
      '--border':       'rgba(17, 24, 39, 0.09)',
      '--text-primary': '#111827',
      '--text-muted':   '#6b7487',
      '--accent':       '#111827',
      '--accent-fg':    '#ffffff',
      '--ring':         '#0d9488',
    }
  },
  {
    id: 'dark',
    label: 'Dark',
    group: 'Basics',
    preview: ['#0b0d14', '#11141c', '#eef0f5', '#14b8a6'],
    vars: {
      '--bg-app':       '#0b0d14',
      '--bg-surface':   '#11141c',
      '--bg-sidebar':   '#07080d',
      '--border':       'rgba(238, 240, 245, 0.09)',
      '--text-primary': '#eef0f5',
      '--text-muted':   '#7a8296',
      '--accent':       '#eef0f5',
      '--accent-fg':    '#0b0d14',
      '--ring':         '#14b8a6',
    }
  },

  // ── Paper / Carbon / Terminal ────────────────────────────────────────────────
  {
    id: 'paper',
    label: 'Paper',
    group: 'Paper / Carbon / Terminal',
    preview: ['#faf6f1', '#fffdf9', '#5c4a32', '#3d2b1f'],
    vars: {
      '--bg-app':       '#f5efe6',
      '--bg-surface':   '#fdf9f3',
      '--bg-sidebar':   '#ede4d4',
      '--border':       '#d6c9b4',
      '--text-primary': '#3d2b1f',
      '--text-muted':   '#8a7560',
      '--accent':       '#5c4a32',
      '--accent-fg':    '#fdf9f3',
      '--ring':         '#5c4a32',
    }
  },
  {
    id: 'carbon',
    label: 'Carbon',
    group: 'Paper / Carbon / Terminal',
    preview: ['#161616', '#262626', '#f4f4f4', '#e0e0e0'],
    vars: {
      '--bg-app':       '#161616',
      '--bg-surface':   '#262626',
      '--bg-sidebar':   '#161616',
      '--border':       '#393939',
      '--text-primary': '#f4f4f4',
      '--text-muted':   '#8d8d8d',
      '--accent':       '#f4f4f4',
      '--accent-fg':    '#161616',
      '--ring':         '#4589ff',
    }
  },
  {
    id: 'terminal',
    label: 'Terminal',
    group: 'Paper / Carbon / Terminal',
    preview: ['#0d0d0d', '#0d0d0d', '#00ff00', '#00cc00'],
    vars: {
      '--bg-app':       '#0d0d0d',
      '--bg-surface':   '#111111',
      '--bg-sidebar':   '#0a0a0a',
      '--border':       '#003300',
      '--text-primary': '#00ff00',
      '--text-muted':   '#009900',
      '--accent':       '#00ff00',
      '--accent-fg':    '#000000',
      '--ring':         '#00ff00',
    }
  },

  // ── Lights Out ───────────────────────────────────────────────────────────────
  {
    id: 'lights-out',
    label: 'Lights Out',
    group: 'Lights Out',
    preview: ['#000000', '#0a0a0a', '#ffffff', '#aaaaaa'],
    vars: {
      '--bg-app':       '#000000',
      '--bg-surface':   '#0a0a0a',
      '--bg-sidebar':   '#000000',
      '--border':       '#1a1a1a',
      '--text-primary': '#ffffff',
      '--text-muted':   '#666666',
      '--accent':       '#ffffff',
      '--accent-fg':    '#000000',
      '--ring':         '#ffffff',
    }
  },

  // ── Sunrise / Eclipse ────────────────────────────────────────────────────────
  {
    id: 'sunrise',
    label: 'Sunrise',
    group: 'Sunrise / Eclipse',
    preview: ['#fff7ed', '#ffffff', '#f97316', '#ea580c'],
    vars: {
      '--bg-app':       '#fff7ed',
      '--bg-surface':   '#ffffff',
      '--bg-sidebar':   '#ffedd5',
      '--border':       '#fed7aa',
      '--text-primary': '#431407',
      '--text-muted':   '#9a5a2a',
      '--accent':       '#f97316',
      '--accent-fg':    '#ffffff',
      '--ring':         '#f97316',
    }
  },
  {
    id: 'eclipse',
    label: 'Eclipse',
    group: 'Sunrise / Eclipse',
    preview: ['#18181b', '#27272a', '#facc15', '#eab308'],
    vars: {
      '--bg-app':       '#18181b',
      '--bg-surface':   '#27272a',
      '--bg-sidebar':   '#141417',
      '--border':       '#3f3f46',
      '--text-primary': '#fafafa',
      '--text-muted':   '#a1a1aa',
      '--accent':       '#facc15',
      '--accent-fg':    '#18181b',
      '--ring':         '#facc15',
    }
  },

  // ── Cloud / Charcoal ─────────────────────────────────────────────────────────
  {
    id: 'cloud',
    label: 'Cloud',
    group: 'Cloud / Charcoal',
    preview: ['#f0f4ff', '#ffffff', '#3b82f6', '#2563eb'],
    vars: {
      '--bg-app':       '#f0f4ff',
      '--bg-surface':   '#ffffff',
      '--bg-sidebar':   '#e8eeff',
      '--border':       '#bfdbfe',
      '--text-primary': '#1e3a5f',
      '--text-muted':   '#5b7fa6',
      '--accent':       '#3b82f6',
      '--accent-fg':    '#ffffff',
      '--ring':         '#3b82f6',
    }
  },
  {
    id: 'charcoal',
    label: 'Charcoal',
    group: 'Cloud / Charcoal',
    preview: ['#2b2b2b', '#3a3a3a', '#e2e2e2', '#b0b0b0'],
    vars: {
      '--bg-app':       '#2b2b2b',
      '--bg-surface':   '#3a3a3a',
      '--bg-sidebar':   '#222222',
      '--border':       '#4a4a4a',
      '--text-primary': '#e2e2e2',
      '--text-muted':   '#a0a0a0',
      '--accent':       '#e2e2e2',
      '--accent-fg':    '#2b2b2b',
      '--ring':         '#e2e2e2',
    }
  },

  // ── Obsidian / Neon ──────────────────────────────────────────────────────────
  {
    id: 'obsidian',
    label: 'Obsidian',
    group: 'Obsidian / Neon',
    preview: ['#0c0c0e', '#16161a', '#7f5af0', '#6b46e0'],
    vars: {
      '--bg-app':       '#0c0c0e',
      '--bg-surface':   '#16161a',
      '--bg-sidebar':   '#0a0a0c',
      '--border':       '#242629',
      '--text-primary': '#fffffe',
      '--text-muted':   '#72757e',
      '--accent':       '#7f5af0',
      '--accent-fg':    '#fffffe',
      '--ring':         '#7f5af0',
    }
  },
  {
    id: 'neon',
    label: 'Neon',
    group: 'Obsidian / Neon',
    preview: ['#050012', '#0d0023', '#ff00ff', '#00ffff'],
    vars: {
      '--bg-app':       '#050012',
      '--bg-surface':   '#0d0023',
      '--bg-sidebar':   '#030009',
      '--border':       '#1a003a',
      '--text-primary': '#ffffff',
      '--text-muted':   '#cc99ff',
      '--accent':       '#ff00ff',
      '--accent-fg':    '#050012',
      '--ring':         '#00ffff',
    }
  },
];

export const THEME_GROUPS = Array.from(new Set(THEMES.map(t => t.group)));

export const DEFAULT_THEME_ID = 'light';

export function applyTheme(themeId: string): void {
  const theme = THEMES.find(t => t.id === themeId) ?? THEMES[0];
  if (typeof document === 'undefined') return;
  const root = document.documentElement;

  // Set data-theme attribute
  root.setAttribute('data-theme', theme.id);

  // Apply all theme vars
  for (const [key, value] of Object.entries(theme.vars)) {
    root.style.setProperty(key, value);
  }

  // Determine if theme is dark (bg-app luminance check)
  const bgApp = theme.vars['--bg-app'] ?? '#f1f5f9';
  const isDark = parseInt(bgApp.slice(1, 3), 16) < 80;
  const resolvedScheme = isDark ? 'dark' : 'light';

  root.classList.toggle('dark', isDark);
  root.classList.toggle('light', !isDark);
  root.style.colorScheme = resolvedScheme;

  let colorSchemeMeta = document.querySelector<HTMLMetaElement>('meta[name="color-scheme"]');
  if (!colorSchemeMeta && document.head) {
    colorSchemeMeta = document.createElement('meta');
    colorSchemeMeta.name = 'color-scheme';
    document.head.appendChild(colorSchemeMeta);
  }
  if (colorSchemeMeta) {
    colorSchemeMeta.content = resolvedScheme;
  }

  // Semantic surfaces & cards
  const bgSurface = theme.vars['--bg-surface'] ?? '#ffffff';
  root.style.setProperty('--bg-card', bgSurface);
  root.style.setProperty('--surface-panel', bgSurface);

  // Hover / active overlays
  const hoverOverlay = isDark ? 'rgba(255,255,255,0.07)' : 'rgba(0,0,0,0.05)';
  const activeOverlay = isDark ? 'rgba(255,255,255,0.13)' : 'rgba(0,0,0,0.09)';
  root.style.setProperty('--bg-hover', hoverOverlay);
  root.style.setProperty('--bg-active', activeOverlay);
  root.style.setProperty('--surface-hover', hoverOverlay);

  // Input background — distinct surface step from card
  root.style.setProperty('--input-bg', isDark
    ? '#1a1e28'
    : '#eceff4');

  // Accent variants (use ring/signal color for active highlights when accent is off-white)
  const accentColor = theme.vars['--accent'] ?? '#111827';
  const signalColor = theme.vars['--ring'] ?? accentColor;
  root.style.setProperty('--accent-bg', `color-mix(in oklab, ${signalColor} 12%, transparent)`);
  root.style.setProperty('--accent-border', `color-mix(in oklab, ${signalColor} 30%, transparent)`);
  root.style.setProperty('--accent-transparent', `color-mix(in oklab, ${signalColor} 10%, transparent)`);

  // Text aliases
  root.style.setProperty('--text-secondary', theme.vars['--text-muted'] ?? '#64748b');
  root.style.setProperty('--text-h', theme.vars['--text-primary'] ?? '#0f172a');
  root.style.setProperty('--color-zep-border', theme.vars['--border'] ?? '#e2e8f0');

  // Sidebar brand gradient — always high contrast
  const bgSidebar = theme.vars['--bg-sidebar'] ?? '#ffffff';
  if (isDark) {
    root.style.setProperty('--sidebar-brand-from', bgApp);
    root.style.setProperty('--sidebar-brand-to',   bgSidebar);
  } else {
    root.style.setProperty('--sidebar-brand-from', '#1e293b');
    root.style.setProperty('--sidebar-brand-to',   '#0f172a');
  }

  // Sidebar active item — crisp raised surface step with signal highlight
  root.style.setProperty('--sidebar-active-bg',  isDark ? '#1a1e28' : '#ffffff');
  root.style.setProperty('--sidebar-active-txt', isDark ? '#eef0f5' : '#111827');
  root.style.setProperty('--sidebar-active-ind', signalColor);

  // Sidebar icon/text default
  root.style.setProperty('--sidebar-icon',      isDark ? '#71717a' : '#64748b');
  root.style.setProperty('--sidebar-text',      isDark ? '#d4d4d8' : '#334155');
  root.style.setProperty('--sidebar-hover-bg',  isDark ? 'rgba(255,255,255,0.06)' : 'rgba(0,0,0,0.04)');

  // Input focus ring uses ring color
  const ring = theme.vars['--ring'] ?? '#3b82f6';
  root.style.setProperty('--input-focus-border', ring);
  root.style.setProperty('--input-focus-ring',   `color-mix(in oklab, ${ring} 20%, transparent)`);

  try {
    localStorage.setItem('at_theme', themeId);
    localStorage.setItem('color-scheme', resolvedScheme);
    localStorage.setItem('at_theme_snapshot', JSON.stringify({
      id: theme.id,
      isDark,
      scheme: resolvedScheme,
      vars: {
        ...theme.vars,
        '--bg-card': bgSurface,
        '--surface-panel': bgSurface,
        '--input-bg': isDark ? '#1a1e28' : '#eceff4',
      },
    }));
  } catch {
    // ignore
  }
}

export function getSavedThemeId(): string {
  try {
    return localStorage.getItem('at_theme') ?? DEFAULT_THEME_ID;
  } catch {
    return DEFAULT_THEME_ID;
  }
}

// Initial theme application on script evaluation
if (typeof window !== 'undefined') {
  applyTheme(getSavedThemeId());
}
