// Copyright (c) 2026 Objective Holdings Inc.
// SPDX-License-Identifier: LicenseRef-Objective-Holdings-SAL-1.0
// Source-available, not open source. Use is subject to LICENSE.md in the repository root.
namespace DraftCapture;

/// <summary>The page a browser loads to drive one WebTransport session and report what it saw.</summary>
internal static class CapturePage
{
    public const string HTML = """
        <!doctype html>
        <html lang="en">
        <head><meta charset="utf-8"><title>Draft capture</title></head>
        <body>
        <pre id="log">starting</pre>
        <script>
        const params = new URLSearchParams(location.search);
        const url = params.get('wt');
        const useHash = params.get('hash');
        const protocols = params.get('protocols');
        const report = { userAgent: navigator.userAgent, steps: [] };
        const step = (name, detail) => {
          report.steps.push(detail === undefined ? name : name + ': ' + detail);
          document.getElementById('log').textContent = report.steps.join('\n');
        };
        const fromBase64 = (text) => Uint8Array.from(atob(text), (c) => c.charCodeAt(0));

        (async () => {
          try {
            const options = {};
            if (useHash) {
              options.serverCertificateHashes = [{ algorithm: 'sha-256', value: fromBase64(useHash) }];
            }
            if (protocols) {
              options.protocols = protocols.split(',');
            }
            step('constructing', url);
            const transport = new WebTransport(url, options);
            transport.closed.then(
              (info) => { report.closed = { closeCode: info.closeCode, reason: info.reason }; step('closed', JSON.stringify(report.closed)); },
              (error) => { report.closedError = error.name + ': ' + error.message; step('closed with error', report.closedError); }
            );
            await transport.ready;
            report.ready = true;
            report.negotiatedProtocol = transport.protocol ?? null;
            report.reliability = transport.reliability ?? null;
            step('ready');
            const bidi = await transport.createBidirectionalStream();
            const writer = bidi.writable.getWriter();
            await writer.write(new TextEncoder().encode('bidi-hello'));
            await writer.close();
            step('bidi stream written');
            const uni = await transport.createUnidirectionalStream();
            const uniWriter = uni.getWriter();
            await uniWriter.write(new TextEncoder().encode('uni-hello'));
            await uniWriter.close();
            step('uni stream written');
            try {
              const datagramWriter = transport.datagrams.writable.getWriter();
              await datagramWriter.write(new Uint8Array([1, 2, 3, 4]));
              datagramWriter.releaseLock();
              report.datagramWrite = 'resolved';
            } catch (error) {
              report.datagramWrite = error.name + ': ' + error.message;
            }
            step('datagram write', report.datagramWrite);
            report.maxDatagramSize = transport.datagrams.maxDatagramSize;
            await new Promise((resolve) => setTimeout(resolve, 500));
            transport.close({ closeCode: 7, reason: 'capture complete' });
            step('close requested');
          } catch (error) {
            report.error = error.name + ': ' + error.message;
            step('failed', report.error);
          }
          await new Promise((resolve) => setTimeout(resolve, 300));
          await fetch('/report', { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(report) });
        })();
        </script>
        </body>
        </html>
        """;
}
