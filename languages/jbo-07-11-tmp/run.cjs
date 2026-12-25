const fs=require('fs');const c=require('./package/libs/ilmentufa/camxes.js');
const dir=process.argv[2]||'..';let bad=0,n=0;
for(const b of (process.argv[3]||'07 08 09 10 11').split(' ')){
 for(const l of fs.readFileSync(dir+'/jbo/'+b+'.tsv','utf8').split('\n')){ if(!l)continue;
  const i=l.indexOf('\t');let t=l.slice(i+1).trim();
  // protect quotes
  t=t.replace(/(zoi|la'o) gy\. .*? \.gy\./g,m=>m.replace(/^(zoi|la'o) gy\. .*$/,(_, a)=>a+' gy. abc .gy.'));
  const parts=t.split(/\\n|\\t| [·→—+×] |^[·→—★/] |…/).map(s=>s.trim()).filter(Boolean);
  for(let p of parts){
   p=p.replace(/\{\d+[^}]*\}/g,'pa').replace(/\bPDF\/|\/PDF/g,'').replace(/\b(PDF|EPUB|CSS|XPath|HTML|OPF|JPEG|Unicode|ISO|JIS|ISBN)\b/g,'datni');
   if(/^[\W\d]*(pa[\W]*)*$/.test(p)) continue;
   n++; try{c.parse(p)}catch(e){bad++;console.log(b,l.slice(0,i),'|',p,'|',e.offset??'',(p.slice(0,e.offset??0)).slice(-25))}
  }}}
console.log(n,bad);
