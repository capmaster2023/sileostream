// Le serveur et le protocole réels sont testés par MyVerse.Tests.
// Ici Edge exerce la page embarquée sur petit écran, avec une régie simulée et sans accès réseau.
const fs = require('node:fs');
const path = require('node:path');
const {pathToFileURL} = require('node:url');
const {spawnSync} = require('node:child_process');
const {createHmac, randomBytes} = require('node:crypto');
const edge = path.join(process.env['ProgramFiles(x86)'], 'Microsoft/Edge/Application/msedge.exe');
const tmp = fs.mkdtempSync(path.join(require('node:os').tmpdir(), 'siloe-test-'));
const source = path.resolve(__dirname, '../MyVerse.Core/Telecommande');
const read = file => fs.readFileSync(path.join(source, file),'utf8');
const secret = randomBytes(32);
const key = createHmac('sha256',secret).update('siloe-pair|PC|web-test').digest();
const answer = createHmac('sha256',key).update('challengeweb-test').digest('base64url');
const mock = `
const proofKey = [${Array.from(key)}];
const steps = [];
window.WebSocket=class {
  readyState=1;
  constructor(){window.testSocket=this;setTimeout(()=>this.onopen(),0)}
  reply(m){this.onmessage({data:JSON.stringify(m)})}
  close(){}
  send(json){
    const m=JSON.parse(json),rid=m.rid;
    if(m.t==='hello'&&m.pair)this.reply({t:'challenge',nonce:'challenge',proof:
      btoa(String.fromCharCode(...sha256.hmac.array(proofKey,'siloe-srv|'+m.cnonce+'|challenge'))).replace(/\\+/g,'-').replace(/\\//g,'_').replace(/=+$/,'')});
    if(m.t==='auth'&&m.mac==='${answer}')this.reply({t:'welcome',pcName:'PC',role:'admin',afficher:false});
    if(m.t==='state.get')this.reply({t:'state',lignes:['Une ligne de test'],ref:'Jean 3:16',suivant:'Jean 3:17',ecranOuvert:true});
    if(m.t==='bible.preview')this.reply({t:'preview',rid,livre:'Jean',c:3,ref:'Jean 3:16',versets:[{v:16,t:'Verset de test'}]});
    if(m.t==='song.search')this.reply({t:'songs',rid,liste:[{id:'1',title:'<b>Chant</b>'}]});
    if(m.t==='song.open')this.reply({t:'song',rid,id:'1',title:'Chant',sections:[{label:'Refrain',text:'Un refrain'}]});
    if(m.t==='agenda.get')this.reply({t:'agenda',nom:'Vendredi',elements:[{id:'a',titre:'Accueil'}]});
    if(m.t==='display.list')this.reply({t:'displays',liste:[{id:'m',titre:'Caméra'}]});
    if(['next','bible.show','song.show','agenda.show','display.show'].includes(m.t))steps.push(m.t);
  }
};
`;
const checks = `
setTimeout(()=>{
 const q=s=>document.querySelector(s),click=s=>q(s).click();
 function check(v,id){if(!v){document.body.dataset.reason=id;throw Error(id);}}
 check(!q('#remote').hidden&&!location.hash,'auth');
 check(q('#screen').textContent==='Une ligne de test'&&q('[data-action=next]').disabled,'read-only');
 window.testSocket.reply({t:'permissions',afficher:true});
 click('[data-action=next]');click('[data-tab=bible]');q('#ref').value='Jean 3:16';click('#find');click('#bibleResults .primary');
 click('[data-tab=chants]');check(!q('#songs b'),'texte');click('#songs button');click('#songs button[data-write]:not(.add)');
 click('[data-tab=programme]');click('#agenda button');click('#mediaTab');click('#media button');
 window.testSocket.reply({t:'permissions',afficher:false});
 check(q('#media button').disabled&&q('[data-action=next]').disabled,'permissions');
 check(steps.join(',')==='next,bible.show,song.show,agenda.show,display.show','actions');
 for(const b of document.querySelectorAll('nav button')){
   b.click();check(document.documentElement.scrollWidth<=innerWidth+1,'largeur-'+b.dataset.tab);
 }
 document.body.dataset.result='ok';
},200);
`;
try{
  const page = read('index.html')
    .replace('<link rel="stylesheet" href="/telecommande/style.css">',()=>'<style>'+read('style.css')+'</style>')
    .replace(/<script defer.*<\/script>/g,'')
    .replace('</body>',()=>[read('sha256.min.js'),mock,read('app.js'),checks].map(s=>'<script>'+s+'</script>').join('\n')+'</body>');
  const file=path.join(tmp,'index.html'); fs.writeFileSync(file,page);
  const url=pathToFileURL(file).href+'#pc=PC&id=web-test&secret='+secret.toString('base64url');
  const r=spawnSync(edge,['--headless','--disable-gpu','--no-first-run','--no-default-browser-check','--user-data-dir='+path.join(tmp,'edge'),
    '--window-size=390,844','--virtual-time-budget=3000','--dump-dom',url],{timeout:35000,encoding:'utf8'});
  if(r.status!==0||!r.stdout?.match(/<body[^>]*data-result="ok"/)) {
    console.error('Télécommande mobile',r.error?.message || r.stdout?.match(/<body[^>]*>/)?.[0] || r.status);
    process.exitCode=1;
  } else console.log('Télécommande mobile vérifiée dans Edge');
} finally {
  try {fs.rmSync(tmp,{recursive:true,force:true,maxRetries:3});} catch {}
}
