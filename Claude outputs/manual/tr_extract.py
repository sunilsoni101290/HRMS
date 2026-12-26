import re,json,glob,os
out=[]
dirs=sorted(glob.glob('Views/TraineePortal*'))+['Views/TraineeAccess','Views/TraineeAttendanceCorrections','Views/TraineeEnrollmentRequests','Views/TrainingAssignment','Views/TrainingExam']
def tx(s): return re.sub(r'\s+',' ',re.sub(r'<[^>]+>','',s)).strip()
for d in dirs:
    for f in sorted(glob.glob(d+'/*.cshtml')):
        s=open(f,encoding='utf-8-sig').read()
        h=re.findall(r'<h[1-4][^>]*>(.*?)</h[1-4]>',s,re.S)
        th=[tx(x) for x in re.findall(r'<th[^>]*>(.*?)</th>',s,re.S)]
        lb=[tx(x) for x in re.findall(r'<label[^>]*>(.*?)</label>',s,re.S)]
        bt=[tx(x) for x in re.findall(r'<(?:button|a)[^>]*class="[^"]*btn[^"]*"[^>]*>(.*?)</(?:button|a)>',s,re.S)]
        ph=re.findall(r'placeholder="([^"]+)"',s)
        txt=[tx(x) for x in re.findall(r'<(?:p|span|div)[^>]*class="[^"]*(?:text-muted|small|hint|empty)[^"]*"[^>]*>(.*?)</(?:p|span|div)>',s,re.S)]
        def clean(l): 
            o=[]
            for x in l:
                if x and len(x)<70 and not re.search(r'[@{}()=;]',x) and x not in o: o.append(x)
            return o
        out.append(dict(view=f,headings=clean([tx(x) for x in h])[:8],columns=clean(th),labels=clean(lb),buttons=clean(bt)[:12],placeholders=clean(ph),hints=[x for x in txt if 10<len(x)<160 and not re.search(r'[@{}]',x)][:4]))
json.dump(out,open('../Claude outputs/manual/tr_meta.json','w'),indent=1)
print(len(out))
