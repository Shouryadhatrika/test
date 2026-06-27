async function runReport() {
    const v = document.getElementById('rfVehicle').value;
    const f = document.getElementById('rfFrom').value;
    const t = document.getElementById('rfTo').value;
    if (!v||!f||!t) { alert('Select vehicle and date range'); return; }
    showLoader(true);
    const res  = await API(`/api/reports/movement-detail?vehicle_id=${v}&from=${encodeURIComponent(f)}&to=${encodeURIComponent(t)}`);
    const json = await res.json();
    showLoader(false);
    const rows = json.data || [];
    document.getElementById('reportHead').innerHTML = '<tr><th>S.No</th><th>Date &amp; Time</th><th>Speed</th><th>Heading</th><th>Ignition</th><th>Satellites</th><th>Location</th></tr>';
    document.getElementById('reportBody').innerHTML = rows.length
        ? rows.map((r,i) => `<tr><td>${i+1}</td><td>${fmtDt(r.time)}</td><td>${r.speed||0} km/h</td><td>${r.heading||0}°</td><td><span class="badge bg-${r.ignition?'success':'danger'}">${r.ignition?'ON':'OFF'}</span></td><td>${r.satellites||0}</td><td style="font-size:11px;">${r.latitude.toFixed(5)}, ${r.longitude.toFixed(5)}</td></tr>`).join('')
        : '<tr><td colspan="7" class="text-muted">No movement data found</td></tr>';
    initDT();
}
