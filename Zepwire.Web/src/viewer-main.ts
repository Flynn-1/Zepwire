import { ViewerApp } from './lib/viewer-engine/App';

async function applyViewerBranding() {
    try {
        const params = new URLSearchParams(window.location.search);
        let orgId = params.get('organizationId') || params.get('orgId') || '';

        if (!orgId) {
            try {
                const rawUser = localStorage.getItem('zepwire_user') || localStorage.getItem('user');
                if (rawUser) {
                    const parsed = JSON.parse(rawUser);
                    orgId = parsed?.organizationID || parsed?.organizationId || '';
                }
            } catch {
                // Ignore invalid or inaccessible localStorage JSON.
            }
        }

        const headers: Record<string, string> = {};
        if (orgId) {
            headers['X-OrganizationId'] = orgId;
        }

        const endpoint = orgId
            ? `/api/Branding/${encodeURIComponent(orgId)}`
            : '/api/Branding';

        const res = await fetch(endpoint, { credentials: 'include', headers });
        if (!res.ok) return;
        const data = await res.json();

        const iconHref = data?.icon ? `data:image/png;base64,${data.icon}` : '';
        if (iconHref) {
            const setFavicon = (href: string) => {
                if (!document.head) return;
                document.querySelectorAll('link[rel="icon"], link[rel="shortcut icon"]').forEach(el => el.remove());
                const favicon = document.createElement('link');
                favicon.rel = 'icon';
                favicon.type = 'image/png';
                favicon.sizes = '64x64';
                favicon.href = href;
                document.head.appendChild(favicon);
            };
            const img = new Image();
            img.onload = () => {
                try {
                    const canvas = document.createElement('canvas');
                    canvas.width = 64;
                    canvas.height = 64;
                    const ctx = canvas.getContext('2d');
                    if (ctx) {
                        const scale = Math.min(64 / img.width, 64 / img.height);
                        const dw = img.width * scale;
                        const dh = img.height * scale;
                        ctx.drawImage(img, (64 - dw) / 2, (64 - dh) / 2, dw, dh);
                        setFavicon(canvas.toDataURL('image/png'));
                        return;
                    }
                } catch {
                    // Fall back to original iconHref if canvas export fails.
                }
                setFavicon(iconHref);
            };
            img.onerror = () => setFavicon('/ZepwireIcon.png');
            img.src = iconHref;

            document.querySelectorAll<HTMLImageElement>('img.sidebar-logo').forEach((imgEl) => {
                imgEl.src = iconHref;
            });
        }

        const product = (data?.product || '').trim();
        if (product) {
            document.querySelectorAll<HTMLElement>('.sidebar-app-name').forEach((el) => {
                el.textContent = product;
            });
            document.querySelectorAll<HTMLImageElement>('img.sidebar-logo').forEach((img) => {
                img.alt = product;
            });
        }
    } catch {
        // Viewer falls back to default branding on fetch failure.
    }
}

window.addEventListener('DOMContentLoaded', () => {
    void applyViewerBranding();
    ViewerApp.Init();
});
