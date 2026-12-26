(function () {
    'use strict';
    var BASE_W = 1123;
    var doc = document.getElementById('certDoc');
    if (!doc) return;
    var stage = document.getElementById('certStage');

    function fitText(el, maxW, startPx, minPx) {
        if (!el) return;
        var size = startPx; el.style.fontSize = size + 'px';
        while (el.scrollWidth > maxW && size > minPx) { size -= 1; el.style.fontSize = size + 'px'; }
    }
    function layoutText() {
        fitText(document.getElementById('certName'), 900, 52, 28);
        fitText(document.getElementById('certInst'), 560, 40, 24);
        var p = document.getElementById('certProgram');
        if (p) { p.style.maxWidth = 'none'; fitText(p, 800, 36, 18); }
    }
    function fit() {
        var host = stage.parentElement;
        var avail = host.clientWidth - 24;
        var s = Math.min(1, avail / BASE_W);
        doc.style.transform = s < 1 ? 'scale(' + s + ')' : '';
        stage.style.width = Math.round(BASE_W * s) + 'px';
        stage.style.height = Math.round(794 * s) + 'px';
    }
    window.certFit = fit;
    layoutText(); fit();
    window.addEventListener('resize', fit);
    window.addEventListener('load', function () { layoutText(); fit(); });
    if (document.fonts && document.fonts.ready) document.fonts.ready.then(function () { layoutText(); fit(); });

    function name() { return doc.getAttribute('data-file-name') || 'Certificate'; }
    function withExport(btn, work) {
        if (!window.html2pdf) { alert('The PDF component could not be loaded. Please refresh the page and try again.'); return; }
        var old = btn.textContent; btn.disabled = true; btn.textContent = 'Preparing...';
        window.scrollTo(0, 0); doc.style.transform = ''; doc.classList.add('cert-exporting');
        var done = function () { doc.classList.remove('cert-exporting'); fit(); btn.disabled = false; btn.textContent = old; };
        Promise.resolve().then(work).catch(function () { alert('The file could not be generated. Please try again.'); }).then(done, done);
    }
    function on(id, fn) { var b = document.getElementById(id); if (b) b.addEventListener('click', function () { fn(b); }); }

    on('btnCertPrint', function () { window.print(); });
    on('btnCertPdf', function (b) {
        withExport(b, function () {
            return window.html2pdf().set({
                margin: 0, filename: name() + '.pdf', image: { type: 'jpeg', quality: 0.98 },
                html2canvas: { scale: 2, useCORS: true, backgroundColor: '#ffffff', scrollX: 0, scrollY: 0, width: BASE_W, height: 794, windowWidth: BASE_W },
                jsPDF: { unit: 'mm', format: 'a4', orientation: 'landscape' }, pagebreak: { mode: [] }
            }).from(doc).toPdf().get('pdf').then(function (pdf) { var n = pdf.internal.getNumberOfPages(); while (n > 1) { pdf.deletePage(n); n--; } }).save();
        });
    });
    on('btnCertImage', function (b) {
        withExport(b, function () {
            return window.html2pdf().set({ html2canvas: { scale: 2, useCORS: true, backgroundColor: '#ffffff', scrollX: 0, scrollY: 0, width: BASE_W, height: 794, windowWidth: BASE_W } })
                .from(doc).toCanvas().get('canvas').then(function (canvas) {
                    var a = document.createElement('a'); a.href = canvas.toDataURL('image/png'); a.download = name() + '.png'; document.body.appendChild(a); a.click(); a.remove();
                });
        });
    });
})();
