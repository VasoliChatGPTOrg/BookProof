const fs=require('fs');const c=require('./package/libs/ilmentufa/camxes.js');
const en={};for(const b of ['07','08','09','10','11'])for(const l of fs.readFileSync('../source/'+b+'.txt','utf8').split('\n')){const a=l.split('\t');en[a[0]]=a[2]}
for(const b of ['07','08','09','10','11'])for(const l of fs.readFileSync('../jbo/'+b+'.tsv','utf8').split('\n')){if(!l)continue;let [n,t]=l.split('\t');
 t=t.replace(/(zoi|la'o) gy\. .*? \.gy\./g,(m,a)=>a+' gy. abc .gy.').replace(/\{\d+[^}]*\}/g,'pa').replace(/\b(PDF|EPUB|CSS|XPath|HTML|OPF|JPEG|Unicode)\b/g,'datni').replace(/ to .*? toi/g,'');
 const long=/[.!?]$/.test(en[n]||'');
 for(let s of t.split(/\s*\.i\s+(?:(?:ja|ba|ja'e|ki'u) bo |ja )?|\\n| · |…/)){s=s.trim();if(!s||/^pa$/.test(s))continue;
  try{const j=JSON.stringify(c.parse(s)); const bare=!/"sentence"/.test(j.slice(0,400)); if(bare&&(long||/\bcu\b|na'e|\bna\b/.test(s)))console.log(n,'FRAG',s,'|',(en[n]||'').slice(0,80));}catch(e){if(long)console.log(n,'ERR',s)}}}
