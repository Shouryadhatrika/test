async function runReport() {
    const v = document.getElementById('rfVehicle').value;
    const f = document.getElementById('rfFrom').value;
    const t = document.getElementById('rfTo').value;
    if (!v||!f||!t) { alert('Select vehicle and date range'); return; }
    showLoader(true);
    const res  = await API(`/api/reports/distance?vehicle_id=${v}&from=${encodeURIComponent(f)}&to=${encodeURIComponent(t)}`);
    const json = await res.json();
    showLoader(false);
    const d = json.data || {};
    document.getElementById('reportHead').innerHTML = '<tr><th>Total Distance (km)</th><th>Max Speed (km/h)</th><th>Avg Speed (km/h)</th><th>Start Time</th><th>End Time</th></tr>';
    document.getElementById('reportBody').innerHTML = `<tr>
        <td><strong>${d.totalDistanceKm||0}</strong></td>
        <td>${d.maxSpeed||0}</td><td>${d.avgSpeed||0}</td>
        <td>${fmtDt(d.startTime)}</td><td>${fmtDt(d.endTime)}</td>
    </tr>`;
}
