#!/usr/bin/env python3
"""Static conformance check for every Index/List view. Run from the repo root:
    python3 docs/IndexStandard/check-index-pages.py
Reports, per page, which parts of the Index standard it follows. Exit code 1 if a
hard rule is broken (delete without confirmation, native confirm())."""
import os, re, sys
root = os.path.join('APP', 'Views')
rows, hard = [], []
for d, _, fs in os.walk(root):
    for f in fs:
        if not (f == 'Index.cshtml' or re.match(r'^.*List\.cshtml$', f)) or d.endswith('Shared'):
            continue
        p = os.path.join(d, f)
        t = open(p, 'rb').read().decode('utf-8-sig', 'ignore')
        if '<table' not in t:
            continue
        dt = 'datatable' in t
        hdr = 'panel-heading' in t or '_IndexHeader' in t or 'ei-head' in t
        dele = bool(re.search(r'asp-action="Delete"|/Delete', t))
        swal = 'confirmSweetDelete' in t or 'js-swal-delete' in t or 'swal(' in t
        native = bool(re.search(r'(?<![A-Za-z.])confirm\([^)]*delet', t, re.I))   # native confirm used for a DELETE (other action confirms are fine)
        rows.append((p[len(root) + 1:], dt, hdr, dele, swal, native))
        if dele and not swal: hard.append(p + ': delete without SweetAlert confirmation')
        if native: hard.append(p + ': native confirm() used for delete')
print(f"{'page':48} datatable header delete confirm")
for r in sorted(rows):
    print(f"{r[0]:48} {'Y' if r[1] else '-':9} {'Y' if r[2] else '-':6} {'Y' if r[3] else '-':6} {'Y' if r[4] else ('-' if r[3] else 'n/a')}")
print(f"\n{len(rows)} list pages with a table; {sum(r[1] for r in rows)} use DataTables; {sum(r[2] for r in rows)} have the standard header")
print('\n'.join(hard) or 'No hard-rule violations.')
sys.exit(1 if hard else 0)
