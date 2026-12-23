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
            let favicon = document.querySelector<HTMLLinkElement>('link[rel="icon"]');
            if (!favicon && document.head) {
                favicon = document.createElement('link');
                favicon.rel = 'icon';
                document.head.appendChild(favicon);
            }
            if (favicon) {
                favicon.type = 'image/png';
                favicon.href = iconHref;
            }

            document.querySelectorAll<HTMLImageElement>('img.sidebar-logo').forEach((img) => {
                img.src = iconHref;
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
    }
}

window.addEventListener('DOMContentLoaded', () => {
    void applyViewerBranding();
    ViewerApp.Init();
});
