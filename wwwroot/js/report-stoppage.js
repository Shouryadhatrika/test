async function runReport() {
    const v = document.getElementById('rfVehicle').value;
    const f = document.getElementById('rfFrom').value;
    const t = document.getElementById('rfTo').value;
    if (!v||!f||!t) { alert('Select vehicle and date range'); return; }
    showLoader(true);
    const res  = await API(`/api/reports/stoppage?vehicle_id=${v}&from=${encodeURIComponent(f)}&to=${encodeURIComponent(t)}`);
    const json = await res.json();
    showLoader(false);
    const rows = json.data || [];
    document.getElementById('reportHead').innerHTML = '<tr><th>S.No</th><th>Start Time</th><th>End Time</th><th>Duration (min)</th><th>Location</th></tr>';
    document.getElementById('reportBody').innerHTML = rows.length
        ? rows.map((r,i) => `<tr><td>${i+1}</td><td>${fmtDt(r.startTime)}</td><td>${fmtDt(r.endTime)}</td><td><span class="badge bg-warning text-dark">${parseFloat(r.durationMin).toFixed(1)}</span></td><td style="font-size:11px;">${r.latitude.toFixed(5)}, ${r.longitude.toFixed(5)}</td></tr>`).join('')
        : '<tr><td colspan="5" class="text-muted">No stoppage events found</td></tr>';
    initDT();
}
