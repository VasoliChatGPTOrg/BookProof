import re
fix={}
for l in open('fix.txt',encoding='utf8'):
    n,t=l.rstrip('\n').split('\t',1); fix[n]=t
used=set();ch=0
for b in '07 08 09 10 11'.split():
    out=[]
    for l in open('before/%s.tsv'%b,encoding='utf8').read().split('\n'):
        if not l: out.append(l);continue
        n,t=l.split('\t',1);o=t
        t=t.replace("javni pe la'o gy. XPath .gy. po'u","javni be fi la'o gy. XPath .gy. be'o po'u")
        t=t.replace("javni be la'o gy.","javni po'u la'o gy.").replace("ve pruce be la'o gy.","ve pruce po'u la'o gy.")
        t=t.replace("se prina","se prigau").replace("se nilbra galfi","nilbra se galfi").replace("lerfu morna","lerfu tadji")
        if n in fix: t=fix[n];used.add(n)
        ch+=t!=o; out.append(n+'\t'+t)
    open('../jbo/%s.tsv'%b,'w',encoding='utf8').write('\n'.join(out))
print(ch,set(fix)-used)
