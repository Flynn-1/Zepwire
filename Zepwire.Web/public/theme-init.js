try {
  const root = document.documentElement;
  const savedScheme = localStorage.getItem('color-scheme');
  const meta = document.querySelector('meta[name="color-scheme"]');
  if (meta && savedScheme) meta.setAttribute('content', savedScheme);

  const rawSnap = localStorage.getItem('at_theme_snapshot');
  if (rawSnap) {
    const snap = JSON.parse(rawSnap);
    if (snap && snap.id) root.setAttribute('data-theme', snap.id);
    if (typeof snap.isDark === 'boolean') {
      root.classList.toggle('dark', snap.isDark);
      root.classList.toggle('light', !snap.isDark);
    }
    if (snap.scheme) {
      root.style.colorScheme = snap.scheme;
      if (meta) meta.setAttribute('content', snap.scheme);
    }
    if (snap.vars && typeof snap.vars === 'object') {
      for (const [k, v] of Object.entries(snap.vars)) {
        if (typeof v === 'string') root.style.setProperty(k, v);
      }
    }
  } else if (savedScheme === 'dark') {
    root.classList.add('dark');
    root.style.colorScheme = 'dark';
    root.style.setProperty('--bg-app', '#0c0e14');
    root.style.setProperty('--bg-surface', '#131620');
  }
} catch {
  // Best-effort initial theme restoration
}
