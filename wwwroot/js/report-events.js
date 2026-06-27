const EVENT_NAMES = {
    11:'Ignition ON', 12:'Ignition OFF', 239:'Ignition', 240:'Movement',
    21:'GSM Signal', 66:'Battery', 250:'Trip', 251:'Immobilizer',
    1:'Green Driving', 253:'Over Speeding'
};
async function runReport() {
    const v = document.getElementById('rfVehicle').value;
    const f = document.getElementById('rfFrom').value;
    const t = document.getElementById('rfTo').value;
    if (!v||!f||!t) { alert('Select vehicle and date range'); return; }
    showLoader(true);
    const res  = await API(`/api/reports/events?vehicle_id=${v}&from=${encodeURIComponent(f)}&to=${encodeURIComponent(t)}`);
    const json = await res.json();
    showLoader(false);
    const rows = json.data || [];
    document.getElementById('reportHead').innerHTML = '<tr><th>S.No</th><th>Date &amp; Time</th><th>Event ID</th><th>Event Name</th><th>Speed</th><th>Ignition</th><th>Location</th></tr>';
    document.getElementById('reportBody').innerHTML = rows.length
        ? rows.map((r,i) => `<tr><td>${i+1}</td><td>${fmtDt(r.time)}</td><td>${r.eventId}</td><td>${EVENT_NAMES[r.eventId]||'Unknown'}</td><td>${r.speed||0} km/h</td><td><span class="badge bg-${r.ignition?'success':'danger'}">${r.ignition?'ON':'OFF'}</span></td><td style="font-size:11px;">${r.latitude.toFixed(5)}, ${r.longitude.toFixed(5)}</td></tr>`).join('')
        : '<tr><td colspan="7" class="text-muted">No events found</td></tr>';
    initDT();
}
