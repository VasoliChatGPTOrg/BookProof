import json,re,collections
d=json.load(open('package/dist/assets/dumps/en.json'))['dictionary']['direction'][0]['valsi']
D={x['word']:x for x in d}
W=collections.Counter()
for b in '07 08 09 10 11'.split():
    for l in open('../jbo/%s.tsv'%b,encoding='utf8'):
        t=re.sub(r"(zoi|la'o) gy\. .*? \.gy\.",' ',l.split('\t',1)[1]);t=re.sub(r'\{[^}]*\}|\\n',' ',t)
        W.update(re.findall(r"[a-z']+",t))
json.dump(D,open('D.json','w'))
print('NOTINDICT',{w:c for w,c in W.items() if w not in D})
for w,c in sorted(W.items()):
    if w in D and D[w]['type']!='cmavo': 
        s=re.sub(r'\$x_\{?(\d)\}?\$',r'x\1',D[w]['definition']); print(w,c,D[w]['type'][:3],D[w].get('rafsi',''),'|',s[:170])
