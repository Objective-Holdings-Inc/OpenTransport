// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
/// <summary>The hands-off page a browser opens once: it walks every run of the window and reports PASS or FAIL.</summary>
internal static class SafariPage
{
    internal const string HTML = """
        <!doctype html>
        <html lang="en">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>WebTransport capture window</title>
        <style>
          body { font: 16px -apple-system, system-ui, sans-serif; margin: 2rem auto; max-width: 46rem; padding: 0 1rem; }
          h1 { font-size: 1.4rem; }
          #status { font-size: 1.6rem; font-weight: 600; margin: 1rem 0; }
          table { border-collapse: collapse; width: 100%; }
          td, th { border-bottom: 1px solid #8884; padding: .4rem .5rem; text-align: left; }
          .pass { color: #0a7a2f; } .fail { color: #b3261e; } .wait { color: #888; }
          code { font-size: .9rem; }
        </style>
        </head>
        <body>
        <h1>WebTransport capture window</h1>
        <p>Leave this page open and in front. It connects once per test profile and records the result. Nothing needs clicking.</p>
        <div id="status">Starting...</div>
        <table><thead><tr><th>Run</th><th>Result</th></tr></thead><tbody id="rows"></tbody></table>
        <script>
        const status = document.getElementById('status');
        const rows = document.getElementById('rows');
        const wanted = new URLSearchParams(location.search).get('client') || 'safari';
        const shown = new Map();
        function show(label, text, css) {
          let row = shown.get(label);
          if (!row) {
            row = document.createElement('tr');
            row.innerHTML = '<td><code></code></td><td></td>';
            row.children[0].firstChild.textContent = label;
            rows.appendChild(row);
            shown.set(label, row);
          }
          row.children[1].textContent = text;
          row.children[1].className = css;
        }
        const sleep = ms => new Promise(r => setTimeout(r, ms));
        const results = new Map();
        function describe(e) {
          if (!e) return 'unknown error';
          const parts = [e.name || 'Error'];
          if (e.message) parts.push(e.message);
          if (e.source !== undefined && e.source !== null) parts.push('source=' + e.source);
          if (e.streamErrorCode !== undefined && e.streamErrorCode !== null) parts.push('streamErrorCode=' + e.streamErrorCode);
          return parts.join(' | ');
        }
        async function runOne(current) {
          show(current.label, 'connecting...', 'wait');
          let result;
          try {
            const transport = new WebTransport(current.url);
            const closed = transport.closed.then(info => 'closed ' + JSON.stringify(info), e => 'closed with error: ' + describe(e));
            const timeout = sleep(20000).then(() => { throw new Error('no session after 20 s'); });
            await Promise.race([transport.ready, timeout]);
            const stream = await transport.createBidirectionalStream();
            const writer = stream.writable.getWriter();
            await writer.write(new Uint8Array([1, 2, 3]));
            await writer.close();
            transport.close();
            await Promise.race([closed, sleep(5000)]);
            result = 'PASS: session established';
          } catch (e) {
            result = 'FAIL: ' + describe(e);
          }
          results.set(current.label, result);
          show(current.label, result, result.startsWith('PASS') ? 'pass' : 'fail');
          await fetch('/done/' + encodeURIComponent(current.label), { method: 'POST', body: result });
        }
        async function main() {
          if (typeof WebTransport === 'undefined') {
            status.textContent = 'FAIL: this browser has no WebTransport (need Safari 26.4 or newer)';
            status.className = 'fail';
            return;
          }
          const handled = new Set();
          for (;;) {
            const window_ = await (await fetch('/window')).json();
            const mine = window_.runs.filter(r => r.client === wanted);
            const unfinished = mine.filter(r => !results.has(r.label));
            const serverFailed = unfinished.filter(r => ['FAILED', 'TIMEDOUT'].includes(r.state));
            for (const r of mine) {
              if (!shown.has(r.label)) show(r.label, 'waiting', 'wait');
            }
            for (const r of serverFailed) {
              show(r.label, 'SERVER ERROR: the Linux server could not run this profile (state ' + r.state + ')', 'fail');
            }
            if (mine.length > 0 && unfinished.length === 0) {
              const bad = [...results.values()].filter(v => !v.startsWith('PASS')).length;
              status.textContent = 'DONE: ' + (mine.length - bad) + ' passed, ' + bad + ' failed. You can close this page.';
              status.className = bad ? 'fail' : 'pass';
              return;
            }
            if (serverFailed.length > 0 && unfinished.every(r => ['FAILED', 'TIMEDOUT'].includes(r.state))) {
              status.textContent = 'STOPPED: the Linux server could not run ' + serverFailed.length + ' profile(s). Tell the Orchestrator; do not trust the counts.';
              status.className = 'fail';
              return;
            }
            const current = await (await fetch('/current')).json();
            if (current.state === 'ready' && current.client === wanted && !handled.has(current.label)) {
              handled.add(current.label);
              status.textContent = 'Running ' + current.label + '...';
              await runOne(current);
            } else {
              await sleep(500);
            }
          }
        }
        main().catch(e => { status.textContent = 'FAIL: ' + (e && e.message || e); status.className = 'fail'; });
        </script>
        </body>
        </html>
        """;
}
