// Sends each file in pieces. If the connection drops, asking for the status resumes where it stopped.
(function () {
    const token = () => document.querySelector('input[name="__RequestVerificationToken"]').value;
    const headers = { 'RequestVerificationToken': token() };
    const purpose = (document.getElementById('up') || {dataset: {}}).dataset.purpose || 'Loop';

    async function sendOne(file, row, opts) {
        const start = await fetch('/uploads/start', {
            method: 'POST', headers: { ...headers, 'Content-Type': 'application/json' },
            body: JSON.stringify({ fileName: file.name, size: file.size, purpose: opts.purpose, title: opts.title || '', replaceId: opts.replaceId || null })
        });
        if (!start.ok) throw new Error((await start.json().catch(() => ({}))).message || 'Could not start.');
        const { id, chunk } = await start.json();
        let offset = 0;
        while (offset < file.size) {
            const part = file.slice(offset, Math.min(offset + chunk, file.size));
            let sent = false;
            for (let attempt = 0; attempt < 6 && !sent; attempt++) {
                let r;
                try {
                    r = await fetch(`/uploads/${id}?offset=${offset}`, { method: 'PUT', headers, body: part });
                } catch (e) {
                    // Network dropped: wait, ask the server how far it got, and carry on from there
                    await new Promise(res => setTimeout(res, 1000 * (attempt + 1)));
                    try {
                        const s = await fetch(`/uploads/${id}`);
                        if (s.ok) { offset = (await s.json()).received; sent = true; }
                    } catch (_) { }
                    continue;
                }
                if (r.ok || r.status === 409) { offset = (await r.json()).received; sent = true; }
                else throw new Error((await r.json().catch(() => ({}))).message || 'Upload failed.');
            }
            if (!sent) throw new Error('The connection kept dropping. Try again.');
            row.textContent = `${file.name}: ${Math.min(100, Math.round(offset * 100 / file.size))}%`;
        }
        const fin = await fetch(`/uploads/${id}/finish`, { method: 'POST', headers });
        if (!fin.ok) throw new Error((await fin.json().catch(() => ({}))).message || 'Could not finish.');
        row.textContent = `${file.name}: uploaded. Getting it ready.`;
        return (await fin.json()).id;
    }

    window.loopUpload = sendOne;
    const go = document.getElementById('go');
    if (!go) return;
    go.addEventListener('click', async () => {
        const files = Array.from(document.getElementById('files').files);
        const list = document.getElementById('list');
        go.disabled = true;
        for (const f of files) {
            const row = document.createElement('div');
            row.className = 'small mb-1';
            list.appendChild(row);
            try { await sendOne(f, row, { purpose }); }
            catch (e) { row.textContent = `${f.name}: ${e.message}`; row.classList.add('text-danger'); }
        }
        go.disabled = false;
    });
})();
