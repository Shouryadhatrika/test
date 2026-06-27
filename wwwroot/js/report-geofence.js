async function runReport() {
    const v = document.getElementById('rfVehicle').value;
    const f = document.getElementById('rfFrom').value;
    const t = document.getElementById('rfTo').value;
    if (!v||!f||!t) { alert('Select vehicle and date range'); return; }
    showLoader(true);
    const res  = await API(`/api/reports/geofence?vehicle_id=${v}&from=${encodeURIComponent(f)}&to=${encodeURIComponent(t)}`);
    const json = await res.json();
    showLoader(false);
    const rows = json.data || [];
    document.getElementById('reportHead').innerHTML = '<tr><th>S.No</th><th>Time</th><th>Alert Type</th><th>Message</th><th>Location</th></tr>';
    document.getElementById('reportBody').innerHTML = rows.length
        ? rows.map((r,i) => `<tr><td>${i+1}</td><td>${fmtDt(r.createdAt)}</td><td><span class="badge bg-danger">${r.alertType}</span></td><td>${r.message}</td><td style="font-size:11px;">${r.latitude?.toFixed(5)||'-'}, ${r.longitude?.toFixed(5)||'-'}</td></tr>`).join('')
        : '<tr><td colspan="5" class="text-muted">No geofence violations found</td></tr>';
    initDT();
}
