import re,json,os,glob
R=os.path.expanduser('~/mnt/HRMS')
def rd(p):
    try: return open(p,encoding='utf-8-sig',errors='ignore').read()
    except: return ''
def clean(s):
    s=re.sub(r'<[^>]+>',' ',s); s=re.sub(r'@\(?[A-Za-z_.]+\)?','',s); s=re.sub(r'&nbsp;|&amp;','',s)
    return re.sub(r'\s+',' ',s).strip()
rows=[]
for line in open('menu.txt',encoding='utf-8'):
    line=line.strip()
    if not line: continue
    path,url=line.split('|'); parts=path.split('>')
    seg=url.strip('/').split('/'); ctl=seg[0]; act=seg[1] if len(seg)>1 else 'I'
    act='Index' if act=='I' else act
    view=rd(f'{R}/APP/Views/{ctl}/{act}.cshtml')
    if not view: view=rd(f'{R}/APP/Views/{ctl}/Index.cshtml')
    cs=rd(f'{R}/APP/Controllers/{ctl}Controller.cs')
    title=re.search(r'ViewData\["Title"\]\s*=\s*"([^"]+)"',view)
    ths=[clean(x) for x in re.findall(r'<th[^>]*>(.*?)</th>',view,re.S)]
    ths=[t for t in ths if t and len(t)<40][:20]
    labels=[clean(x) for x in re.findall(r'<label[^>]*>(.*?)</label>',view,re.S)]
    labels=[l for l in labels if l and len(l)<50]
    req=[l for l in labels if '*' in l]
    labels=list(dict.fromkeys(l.replace('*','').strip() for l in labels))[:40]
    btns=[clean(x) for x in re.findall(r'<(?:button|a)[^>]*class="[^"]*btn[^"]*"[^>]*>(.*?)</(?:button|a)>',view,re.S)]
    btns=list(dict.fromkeys(b for b in btns if b and len(b)<35))[:15]
    tabs=[clean(x) for x in re.findall(r'data-toggle="tab"[^>]*>(.*?)</a>',view,re.S)]
    tabs=list(dict.fromkeys(t for t in tabs if t))[:10]
    feats=list(dict.fromkeys(re.findall(r'PermissionAuthorize\(([^)]*)\)',cs)))[:10]
    acts=list(dict.fromkeys(re.findall(r'public\s+(?:async\s+)?Task<IActionResult>\s+(\w+)|public\s+IActionResult\s+(\w+)',cs)))
    acts=[a[0] or a[1] for a in acts][:30]
    rows.append(dict(module=parts[0],sub='>'.join(parts[1:-1]),screen=parts[-1],url=url.replace('/I','/Index') if url.endswith('/I') else url,
        controller=ctl+'Controller',view=f'Views/{ctl}/{act}.cshtml' if view else '(not found)',title=title.group(1) if title else '',
        columns=ths,fields=labels,required=[r.replace('*','').strip() for r in req],buttons=btns,tabs=tabs,permissions=feats,actions=acts))
json.dump(rows,open('meta.json','w',encoding='utf-8'),indent=1,ensure_ascii=False)
print(len(rows),sum(1 for r in rows if r['view']=='(not found)'),sum(1 for r in rows if r['columns']),sum(1 for r in rows if r['fields']))
