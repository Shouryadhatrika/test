// report-common.js — shared by all report pages

const TOKEN = localStorage.getItem('jwt');
const API   = url => fetch(url, { headers: { 'Authorization': 'Bearer ' + TOKEN } });

let dt;

function fmtDt(dt) {
    if (!dt) return '-';
    return new Date(dt).toLocaleString('en-IN', {
        day: '2-digit', month: 'short', year: 'numeric',
        hour: '2-digit', minute: '2-digit', second: '2-digit'
    });
}

function showLoader(show) {
    const el = document.getElementById('reportLoader');
    if (el) el.style.display = show ? 'block' : 'none';
}

function initDT() {
    if (dt) { try { dt.destroy(); } catch(e){} }
    dt = $('#reportTable').DataTable({
        pageLength: 25,
        dom: 'Bfrtip',
        buttons: [
            { extend: 'excel', className: 'btn btn-success btn-sm',
              text: '<i class="ri-file-excel-line"></i> Excel' },
            { extend: 'pdf',   className: 'btn btn-danger btn-sm',
              text: '<i class="ri-file-pdf-line"></i> PDF' },
            { extend: 'print', className: 'btn btn-secondary btn-sm',
              text: '<i class="ri-printer-line"></i> Print' }
        ]
    });
}

// ── Filter init (zones, PS, vehicles) ───────────────────────
document.addEventListener('DOMContentLoaded', async function () {
    // Init flatpickr if inputs exist
    if (typeof flatpickr !== 'undefined') {
        const fromEl = document.getElementById('rfFrom');
        const toEl   = document.getElementById('rfTo');
        if (fromEl) flatpickr(fromEl, {
            enableTime: true, dateFormat: 'Y-m-d H:i',
            defaultDate: new Date(Date.now() - 3600000)
        });
        if (toEl) flatpickr(toEl, {
            enableTime: true, dateFormat: 'Y-m-d H:i',
            defaultDate: new Date()
        });
    }

    // Load zones
    const zoneEl = document.getElementById('rfZone');
    if (zoneEl && zoneEl.options.length <= 1) {
        const res  = await API('/api/zones');
        const json = await res.json();
        (json.data || []).forEach(z => {
            zoneEl.innerHTML += `<option value="${z.id}">${z.zone_name}</option>`;
        });
    }

    // Load all vehicles into vehicle select
    await rfPSChange();
});

async function rfZoneChange() {
    const zoneId = document.getElementById('rfZone')?.value;
    const psEl   = document.getElementById('rfPS');
    if (!psEl) return;
    psEl.innerHTML = '<option value="">All PS</option>';
    if (!zoneId) { await rfPSChange(); return; }

    const res  = await API(`/api/police-stations?zone_id=${zoneId}`);
    const json = await res.json();
    (json.data || []).forEach(ps => {
        psEl.innerHTML += `<option value="${ps.id}">${ps.ps_name}</option>`;
    });
    await rfPSChange();
}

async function rfPSChange() {
    const psId     = document.getElementById('rfPS')?.value;
    const vehicleEl = document.getElementById('rfVehicle');
    if (!vehicleEl) return;

    let url = '/api/vehicles?';
    if (psId) url += `ps_id=${psId}`;

    const res  = await API(url);
    const json = await res.json();
    vehicleEl.innerHTML = '<option value="">Select Vehicle</option>';
    (json.data || []).forEach(v => {
        vehicleEl.innerHTML += `<option value="${v.id}">${v.vehicle_no} — ${v.ps_name || ''}</option>`;
    });
}
