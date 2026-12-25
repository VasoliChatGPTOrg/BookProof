const fs=require('fs');const c=require('./package/libs/ilmentufa/camxes.js');
const t=process.argv[2];console.log(typeof c.parse, Object.keys(c));
for(const s of ["no te minde cu mapti","lo batke be la'o gy. Enter .gy. cu kargau lo se cuxna jalge","lo pa moi papri cu se","kargau fi lo stuzi .i pa mo'i"]) try{const r=c.parse(s);console.log('OK',JSON.stringify(r).slice(0,150))}catch(e){console.log('ERR',s,e.message.slice(0,200),e.location&&e.location.start.offset)}
