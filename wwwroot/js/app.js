// app.js — shared across all pages

// ── Auth guard ───────────────────────────────────────────────
(function authGuard() {
    const publicPaths = ['/account/login'];
    const path = window.location.pathname.toLowerCase();
    if (publicPaths.includes(path)) return;

    const token = localStorage.getItem('jwt');
    if (!token) { window.location.href = '/Account/Login'; return; }

    // Check expiry
    try {
        const payload = JSON.parse(atob(token.split('.')[1]));
        if (payload.exp * 1000 < Date.now()) {
            localStorage.clear();
            window.location.href = '/Account/Login';
        }
    } catch (e) { window.location.href = '/Account/Login'; }

    // Set username in topbar
    const username = localStorage.getItem('username');
    const el = document.getElementById('topbarUsername');
    if (el && username) el.textContent = username;
})();

// ── Sidebar hamburger toggle ─────────────────────────────────
document.addEventListener('DOMContentLoaded', function () {
    const hamburger = document.getElementById('topnav-hamburger-icon');
    const sidebar   = document.querySelector('.app-menu');
    const overlay   = document.querySelector('.vertical-overlay');

    if (hamburger) {
        hamburger.addEventListener('click', function () {
            sidebar?.classList.toggle('show');
            overlay?.classList.toggle('show');
        });
    }
    if (overlay) {
        overlay.addEventListener('click', function () {
            sidebar?.classList.remove('show');
            overlay?.classList.remove('show');
        });
    }

    // Mark active nav link
    const currentPath = window.location.pathname.toLowerCase();
    document.querySelectorAll('#navbar-nav .menu-link, #navbar-nav .nav-link').forEach(link => {
        const href = link.getAttribute('href')?.toLowerCase();
        if (href && currentPath.startsWith(href) && href !== '/') {
            link.classList.add('active');
            // Expand parent collapse
            const parent = link.closest('.collapse');
            if (parent) { parent.classList.add('show'); }
        }
        if (href === '/' && currentPath === '/') {
            link.classList.add('active');
        }
    });

    // Module search
    const modules = [
        { name: 'Home / Dashboard',      url: '/' },
        { name: 'Quick View',            url: '/QuickView' },
        { name: 'Live Status',           url: '/Maps/LiveStatus' },
        { name: 'Live Tracking',         url: '/Maps/LiveTracking' },
        { name: 'History Tracking',      url: '/Maps/History' },
        { name: 'Speed Report',          url: '/ReportView/Speed' },
        { name: 'Stoppage Report',       url: '/ReportView/Stoppage' },
        { name: 'Idle Report',           url: '/ReportView/Idle' },
        { name: 'Distance Report',       url: '/ReportView/Distance' },
        { name: 'Geofence Report',       url: '/ReportView/Geofence' },
        { name: 'Movement Detailed',     url: '/ReportView/MovementDetail' },
        { name: 'Event Details',         url: '/ReportView/Events' },
        { name: 'Performance Report',    url: '/ReportView/Performance' },
        { name: 'Day Summary Report',    url: '/ReportView/DaySummary' },
        { name: 'Month Summary Report',  url: '/ReportView/MonthSummary' },
    ];

    const searchInput  = document.getElementById('moduleSearch');
    const searchResults = document.getElementById('searchResults');

    if (searchInput) {
        searchInput.addEventListener('input', function () {
            const q = this.value.trim().toLowerCase();
            if (!q) { searchResults.style.display = 'none'; return; }

            const matches = modules.filter(m => m.name.toLowerCase().includes(q));
            if (!matches.length) { searchResults.style.display = 'none'; return; }

            searchResults.innerHTML = matches.map(m =>
                `<a class="dropdown-item" href="${m.url}" style="font-size:13px;">${m.name}</a>`
            ).join('');
            searchResults.style.display = 'block';
        });

        document.addEventListener('click', e => {
            if (!searchInput.contains(e.target))
                searchResults.style.display = 'none';
        });
    }
});

// ── Global SignalR alert handler ─────────────────────────────
window.setupAlertHub = function (conn) {
    conn.on('Alert', data => {
        const badge   = document.getElementById('discount');
        const list    = document.getElementById('alertsList');
        if (badge) {
            const current = parseInt(badge.textContent) || 0;
            badge.textContent = current + 1;
            badge.style.display = 'block';
        }
        if (list) {
            const item = document.createElement('div');
            item.className = 'alert alert-warning mb-1 py-1 px-2';
            item.style.fontSize = '11px';
            item.innerHTML = `<strong>${data.alertType}:</strong> ${data.vehicleNo} — ${data.message}
                <br><small class="text-muted">${new Date().toLocaleTimeString('en-IN')}</small>`;
            list.prepend(item);
            // Keep max 10 alerts
            while (list.children.length > 10) list.lastChild.remove();
        }
    });
};
