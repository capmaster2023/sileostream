'use strict';
(() => {
const $ = id => document.getElementById(id);
const all = selector => Array.from(document.querySelectorAll(selector));
const nav = document.querySelector('nav');
const icons = {
  sliders:'M3 6h4m4 0h10M3 18h10m4 0h4M9 3v6m6 6v6',
  book:'M12 6Q8 3 2 5v14q6-2 10 1 4-3 10-1V5q-6-2-10 1v14',
  music:'M9 17V5l12-2v12M9 17a3.5 3 0 1 1-7 1 3.5 3 0 1 1 7-1M21 15a3.5 3 0 1 1-7 1 3.5 3 0 1 1 7-1',
  list:'M9 6h12M9 12h12M9 18h12M3 6h1m-1 6h1m-1 6h1',
  camera:'M3 6h12v12H3zM15 10l6-4v12l-6-4',
  prev:'M19 12H5m7-7-7 7 7 7', next:'M5 12h14m-7-7 7 7-7 7',
  clear:'M6 6l12 12M6 18 18 6', black:'M5 5h14v14H5zM9 9h6v6H9z',
  mic:'M9 5a3 3 0 0 1 6 0v6a3 3 0 0 1-6 0zM5 10v1a7 7 0 0 0 14 0v-1M12 18v4',
  search:'M18 10a8 8 0 1 1-16 0 8 8 0 0 1 16 0M16 16l6 6',
  refresh:'M20 10a8 8 0 1 0-1 7M20 4v6h-6'
};
for(const b of all('[data-icon]')) {
  const svg=document.createElementNS('http://www.w3.org/2000/svg','svg');
  svg.setAttribute('viewBox','0 0 24 24'); svg.setAttribute('aria-hidden','true');
  const path=document.createElementNS(svg.namespaceURI,'path');
  path.setAttribute('d',icons[b.dataset.icon]); svg.append(path); b.prepend(svg);
}
let timer;
function notify(text) {
  $('toast').textContent=text; $('toast').hidden=false;
  clearTimeout(timer); timer=setTimeout(()=>$('toast').hidden=true,3500);
}
function el(tag,text) {
  const n=document.createElement(tag);
  n.textContent=text||'';
  return n;
}
const allowed = {
  admin:['regie','bible','chants','programme','camera'], bible:['regie','bible'],
  chants:['regie','chants'], affichage:['regie','programme'], camera:['camera']
};
let sock, connected=false, granted=false, retry, blocked=false, role='', tab='regie', seq=0, state={};
let latest={}, revision, camera, frameTimer, imageURL, listening=false, recognizer, message;
const writes=new Set(['prev','next','clear','noir','default.set','bible.show','song.show','display.show','agenda.show','agenda.add']);
const canWrite=()=>connected&&granted;
const canProgram=()=>role==='admin'||role==='affichage';
function rights(enable) {
  granted=enable===true;
  const ok=canWrite();
  $('access').textContent=ok?'Autorisé':'Lecture seule';
  $('access').classList.toggle('allowed',ok);
  $('rights').textContent=ok?'Les commandes de votre rôle sont actives.':'Pour afficher, la régie doit autoriser cet appareil dans Téléphone.';
  for (const b of all('[data-write],[data-action]')) b.disabled=!ok;
  if (!ok) stopCam();
}
function row(parent,title,subtitle,click,write=false,style='') {
  const b=el('button',title);
  if(subtitle) b.append(el('small',subtitle));
  b.className=style;
  if(write) {b.dataset.write=''; b.disabled=!canWrite();}
  b.onclick=click; parent.append(b); return b;
}
function send(t,data={}) {
  if (!connected||sock.readyState!==1) { notify('En attente de la connexion au PC.'); return false; }
  if(writes.has(t)&&!canWrite()) { notify('Affichage désactivé sur le PC.'); return false; }
  const rid=String(++seq);
  if(t==='bible.search'||t==='bible.preview'||t==='bible.dictee') latest.bible=rid;
  if(t==='song.open'||t==='song.search') latest.chant=rid;
  sock.send(JSON.stringify({t,rid,...data}));
  return true;
}
function choose(page) {
  if(!allowed[role].includes(page)) return;
  tab=page;
  for(const b of all('nav button')) {
    const name=b.dataset.tab;
    b.hidden=!allowed[role].includes(name);
    $(name).hidden=name!==page;
    if(name===page) b.setAttribute('aria-current','page'); else b.removeAttribute('aria-current');
  }
  if(page==='chants'&&!$('songs').children.length) songs();
  if(page==='programme') refresh();
  if(page==='bible' && $('book').options.length===1) send('bible.livres');
  $('details').hidden=true; window.scrollTo(0,0);
}
for(const button of all('nav button')) button.onclick=()=>choose(button.dataset.tab);
for(const button of all('[data-action]')) button.onclick=()=>send(button.dataset.action);
$('access').onclick=()=>{ $('details').hidden=!$('details').hidden; window.scrollTo(0,0); };
$('default').onchange=()=>send('default.set',{id:$('default').value});
function renderState(m) {
  state=m;
  $('output').textContent=m.ecranOuvert?'Projection ouverte':'Aperçu seulement';
  $('live').textContent=m.noir?'ÉCRAN NOIR':m.ecranOuvert?'À L’ÉCRAN':'APERÇU';
  $('preview').classList.toggle('dark',!!m.noir);
  $('format').textContent=m.noir?'':m.sous||'';
  $('screen').textContent=m.noir?'Écran noir':(m.lignes||[]).join('\n')||m.titre||m.ref||'En attente de contenu';
  $('reference').textContent=m.noir?'':m.mode==='chant'?m.titre:m.ref;
  $('following').textContent=m.suivant||'Aucun élément suivant';
  $('black').lastChild.textContent=m.noir?'Rétablir':'Noir';
  if(!$('rest').hidden && document.activeElement!==$('default')) {
    $('default').replaceChildren(...(m.defauts||[]).map(d=>new Option(d.nom,d.id)));
    $('default').value=m.defaut?.id||'';
  }
  for(const b of all('[data-element]')) b.classList.toggle('marked',b.dataset.element===m.element);
  if(tab==='programme'&&revision!==m.agendaV) send('agenda.get');
  revision=m.agendaV;
}
function preview(ref) {
  $('ref').value=ref;
  send('bible.preview',{ref});
}
function search() {
  const q=$('ref').value.trim();
  if(!q) return;
  $('bibleResults').textContent='Recherche…';
  if(/\d/.test(q)&&/\d\s*$/.test(q)) preview(q);
  else if(q.length>=3) send('bible.search',{q});
  else $('bibleResults').textContent='Saisissez au moins trois lettres.';
}
$('find').onclick=search;
$('ref').onkeydown=e=>{if(e.key==='Enter'){e.target.blur();search();}};
$('book').onchange=()=>{
  const opt=$('book').selectedOptions[0], n=Number(opt.dataset.count||0);
  $('chapter').replaceChildren(new Option('Chapitre',''));
  for(let i=1;i<=n;i++) $('chapter').add(new Option(String(i),String(i)));
  $('chapter').disabled=!n;
  if(n===1){$('chapter').value='1';$('chapter').onchange();}
};
$('chapter').onchange=()=>{if($('chapter').value) preview($('book').value+' '+$('chapter').value);};
function renderBible(m) {
  if(m.rid!==latest.bible) return;
  const box=$('bibleResults');
  box.replaceChildren();
  if(m.t==='search') {
    for(const x of m.liste) row(box,x.ref,x.text,()=>preview(x.ref));
  } else if(m.t==='dictee') {
    if(m.refs.length===1) return preview(m.refs[0]);
    for(const ref of m.refs) row(box,ref,'Voir le passage',()=>preview(ref));
  } else {
    box.append(el('h2',m.ref));
    const root=m.livre+' '+m.c+':', vs=m.versets;
    if(!vs.length) return;
    const ref=root+vs[0].v+(vs.length>1?'-'+vs[vs.length-1].v:'');
    if(vs.length===1) box.append(el('p',vs[0].t));
    row(box,vs.length>1?'Afficher le premier verset':'Afficher le verset','',()=>send('bible.show',{ref:root+vs[0].v}),true,'primary');
    if(role==='admin') row(box,'Ajouter au programme','',()=>send('agenda.add',{type:'bible',ref}),true,'add');
    if(vs.length>1) for(const v of vs) row(box,'Verset '+v.v,v.t,()=>preview(root+v.v));
  }
  if(!box.children.length) box.textContent='Aucun passage trouvé.';
}
function songs(){send('song.search',{q:$('lyrics').value.trim()});}
let wait;
$('lyrics').oninput=()=>{clearTimeout(wait);wait=setTimeout(songs,220);};
function renderSongs(m) {
  if(m.rid!==latest.chant) return;
  const box=$('songs'); box.replaceChildren();
  if(m.t==='songs') {
    for(const s of m.liste) row(box,s.title,s.author,()=>send('song.open',{id:s.id}));
    if(!m.liste.length) box.textContent='Aucun chant trouvé.';
  } else {
    row(box,'‹ Retour aux chants','',songs);
    box.append(el('h2',m.title));
    if(role==='admin') row(box,'Ajouter au programme','',()=>send('agenda.add',{type:'chant',id:m.id}),true,'add');
    m.sections.forEach((s,i)=>row(box,s.label||'Strophe '+(i+1),s.text,()=>send('song.show',{id:m.id,i}),true));
  }
}
function refresh(){if(canProgram()){send('agenda.get');send('display.list');}}
$('refresh').onclick=refresh;
function programme(media){
  $('schedule').hidden=media; $('media').hidden=!media;
  $('mediaTab').classList.toggle('selected',media);
  $('order').classList.toggle('selected',!media);
}
$('order').onclick=()=>programme(false);
$('mediaTab').onclick=()=>programme(true);
function renderProgramme(m) {
  const ag=m.t==='agenda',box=$(ag?'agenda':'media');
  box.replaceChildren();
  if(ag) $('service').textContent=m.nom;
  for(const x of ag?m.elements:m.liste) {
    const b=row(box,(x.heure?x.heure+' · ':'')+x.titre,x.sous||x.description||x.type,
      ()=>send(ag?'agenda.show':'display.show',{id:x.id}),true);
    if(ag){ b.dataset.element=x.id; b.classList.toggle('marked',state.element===x.id); }
  }
  if(!box.children.length) box.textContent=ag?'Le programme est vide.':'Aucun média disponible.';
}

function parseText() {
  const texte=$('dictation').value.trim();
  if(texte) send('bible.dictee',{langue:$('lang').value,texte});
}
$('parse').onclick=parseText;
$('dictation').onkeydown=e=>{if(e.key==='Enter')parseText();};
const Speech=window.SpeechRecognition||window.webkitSpeechRecognition;
if(!Speech||!window.isSecureContext) {
  $('listen').hidden=true;
  $('voicehint').textContent='Sur ce réseau, dictez la référence avec le micro du clavier, puis touchez Lire.';
}
function stopListen() {
  listening=false;
  if(recognizer){recognizer.onend=null;recognizer.abort();recognizer=null;}
  $('listen').lastChild.textContent='Écouter';
  $('lang').disabled=false;
}
$('listen').onclick=()=>{
  if(listening) return stopListen();
  const r=new Speech();
  listening=true;recognizer=r;
  r.lang=$('lang').value==='rn'?'rn-BI':'fr-FR';
  r.continuous=true;
  r.onresult=e=>{
    for(let i=e.resultIndex;i<e.results.length;i++) if(e.results[i].isFinal){
      $('dictation').value=e.results[i][0].transcript; parseText();
    }
  };
  r.onerror=e=>{
    if(e.error==='no-speech') return;
    stopListen(); notify('Micro ou langue indisponible. Utilisez la dictée du clavier.');
  };
  r.onend=()=>{if(listening)setTimeout(()=>{if(recognizer===r)try{r.start();}catch{stopListen();}},500);};
  $('listen').lastChild.textContent='Arrêter';
  $('lang').disabled=true;
  try{r.start();}catch{stopListen();}
};
let facing='environment', camSeq=0;
const camOK=window.isSecureContext&&navigator.mediaDevices?.getUserMedia;
if(!camOK){
  $('camActions').hidden=true;
  $('camhint').textContent='La vidéo en direct nécessite une connexion sécurisée. Vous pouvez envoyer une photo à la source MyCam du PC.';
}
function stopCam(){
  const active=!!(camera||frameTimer);
  camSeq++; clearInterval(frameTimer);frameTimer=null;
  if(camera)camera.getTracks().forEach(t=>t.stop());
  camera=null;
  $('video').srcObject=null; $('video').hidden=$('photo').hidden=$('stopCam').hidden=true;
  if(imageURL) URL.revokeObjectURL(imageURL);
  imageURL=null; $('file').value='';
  if(active&&connected)send('cam.info',{diffuse:false});
}
const canvas=document.createElement('canvas');
function startFrames(source,w,h,fps) {
  const id=camSeq;
  const scale=Math.min(1,960/Math.max(w,h));
  canvas.width=Math.max(1,Math.round(w*scale));
  canvas.height=Math.max(1,Math.round(h*scale));
  const ctx=canvas.getContext('2d');
  send('cam.info',{nom:'MyCam · Web',diffuse:true,taille:canvas.width+' × '+canvas.height,fps,depuis:Date.now(),lien:'wifi'});
  source.hidden=false; $('stopCam').hidden=false;
  let busy=false;
  function frame(){
    if(id!==camSeq||busy||!canWrite()||sock.bufferedAmount>300000) return;
    ctx.drawImage(source,0,0,canvas.width,canvas.height);
    busy=true;
    canvas.toBlob(blob=>{
      busy=false;
      if(blob&&canWrite()&&id===camSeq&&sock.readyState===1)
        sock.send(new Blob([new Uint8Array([77,67,1,0]),blob]));
    },'image/jpeg',0.74);
  }
  frame();frameTimer=setInterval(frame,1000/fps);
}
async function startCamera(){
  stopCam(); if(!canWrite())return;
  const id=camSeq;
  try{
    const stream=await navigator.mediaDevices.getUserMedia({video:{facingMode:facing,width:{ideal:960}},audio:false});
    if(id!==camSeq||!canWrite()) {stream.getTracks().forEach(t=>t.stop());return;}
    camera=stream;const v=$('video');
    v.srcObject=stream;v.hidden=false;await v.play();
    if(id===camSeq)startFrames(v,v.videoWidth,v.videoHeight,12);
  }catch{if(id===camSeq){stopCam();notify('Accès à la caméra indisponible.');}}
}
$('startCam').onclick=startCamera;
$('stopCam').onclick=stopCam;
$('flip').onclick=()=>{facing=facing==='user'?'environment':'user';startCamera();};
$('file').onchange=async()=>{
  const file=$('file').files[0];if(!file||!canWrite()) return;
  stopCam();
  const id=camSeq,p=$('photo');
  imageURL=URL.createObjectURL(file);p.src=imageURL;
  try{await p.decode();if(canWrite()&&id===camSeq)startFrames(p,p.naturalWidth,p.naturalHeight,2);}
  catch{if(id===camSeq){stopCam();notify('Photo illisible.');}}
};
$('ack').onclick=()=>{if(message)send('cam.ack',{id:message.id});$('message').hidden=true;};
function receive(m) {
  switch(m.t) {
    case 'state': renderState(m);break;
    case 'permissions': rights(m.afficher); notify(granted?'Affichage autorisé par la régie.':'Affichage retiré par la régie.');break;
    case 'livres':
      $('book').replaceChildren(new Option('Livre',''));
      for(const x of m.liste){const o=new Option(x.nom,x.nom);o.dataset.count=x.n;$('book').add(o);}
      break;
    case 'preview': case 'search': case 'dictee': renderBible(m);break;
    case 'songs': case 'song': renderSongs(m);break;
    case 'agenda': case 'displays': renderProgramme(m);break;
    case 'cam.ping':send('cam.pong',{n:m.n});break;
    case 'cam.tally':$('tally').textContent=m.etat==='live'?'À l’écran':m.etat==='preview'?'Aperçu':'En attente';break;
    case 'cam.msg':message=m;$('message').hidden=false;$('message').querySelector('p').textContent=m.texte;notify(m.texte);break;
    case 'error':
      if(m.rid===latest.bible)$('bibleResults').textContent=m.message;
      else notify(m.message||'Commande indisponible.');
      break;
  }
}

// Même défi HMAC que le client Android. Seule la clé propre à cet appareil est conservée.
const decode=s=>Uint8Array.from(atob(s.replace(/-/g,'+').replace(/_/g,'/').padEnd(Math.ceil(s.length/4)*4,'=')),c=>c.charCodeAt(0));
const encode=a=>btoa(String.fromCharCode(...a)).replace(/\+/g,'-').replace(/\//g,'_').replace(/=+$/,'');
const mac=(key,message)=>encode(sha256.hmac.array(key,message));
const storage='siloe.remote.v1';
let session, pair=false, counter=0;
function readCode(){
  const args=new URLSearchParams(location.hash.slice(1));
  if(location.hash)history.replaceState(null,'',location.href.split('#')[0]);
  const deviceId=args.get('id'),pcId=args.get('pc'),secret=args.get('secret');
  if(deviceId&&pcId&&secret) {
    session={deviceId,pcId,key:mac(decode(secret),'siloe-pair|'+pcId+'|'+deviceId)};
    pair=true;
  } else session=JSON.parse(localStorage.getItem(storage)||'null');
}
function stop(text) {
  blocked=true;clearTimeout(retry);connected=false;
  sock?.close(); stopCam();stopListen();
  document.body.classList.remove('online');
  $('remote').hidden=nav.hidden=$('details').hidden=true;$('waiting').hidden=false;
  $('access').hidden=true;$('notice').textContent=text;
  $('status').textContent='Non connecté';
}
function connect(){
  clearTimeout(retry);
  if(!session){stop('Sur le PC, ouvrez Téléphone puis Sans appli. Scannez le code QR avec l’appareil photo du téléphone.');return;}
  blocked=false;
  const {pcId,deviceId,key}=session;
  const token=decode(key);
  const name=(/iPhone/.test(navigator.userAgent)?'iPhone':/iPad/.test(navigator.userAgent)?'iPad':/Android/.test(navigator.userAgent)?'Android':'Navigateur')+' · '+deviceId.slice(-4);
  const cnonce=encode(crypto.getRandomValues(new Uint8Array(24)));
  const ws=new WebSocket((location.protocol==='https:'?'wss://':'ws://')+location.host+'/telecommande/ws');
  sock=ws;
  let verified=false;
  ws.onopen=()=>ws.send(JSON.stringify({t:'hello',v:2,pcId,deviceId,cnonce,pair,deviceName:name}));
  ws.onmessage=e=>{
    if(ws!==sock||blocked)return;
    const m=JSON.parse(e.data);
    if(m.t==='auth.fail') {
      if(!pair)try{localStorage.removeItem(storage);}catch{}
      session=null;
      stop('Accès expiré ou retiré. Scannez le nouveau code dans Téléphone sur le PC.');return;
    }
    if(m.t==='challenge'&&!verified) {
      if(mac(token,'siloe-srv|'+cnonce+'|'+m.nonce)!==m.proof){stop('PC non reconnu. Vérifiez le réseau et scannez le code à nouveau.');return;}
      verified=true;ws.send(JSON.stringify({t:'auth',mac:mac(token,m.nonce+deviceId)}));return;
    }
    if(m.t==='welcome'&&verified) {
      try{localStorage.setItem(storage,JSON.stringify(session));}catch{}
      pair=false;connected=true;counter=0;
      role=Object.hasOwnProperty.call(allowed,m.role)?m.role:'';
      if(!role){stop('Rôle non reconnu.');return;}
      document.body.classList.add('online');
      $('machine').textContent=m.pcName;$('device').textContent='Cet appareil · '+name;
      $('status').textContent=m.pcName+' · Connecté';
      $('waiting').hidden=true;$('remote').hidden=nav.hidden=$('access').hidden=false;
      $('rest').hidden=!canProgram();
      rights(m.afficher);
      choose(allowed[role].includes(tab)?tab:allowed[role][0]);
      send('state.get');return;
    }
    if(connected&&verified)receive(m);
  };
  ws.onclose=()=>{
    if(ws!==sock||blocked)return;
    connected=false;stopListen();rights(false);
    document.body.classList.remove('online');
    $('status').textContent='Reconnexion…';
    $('notice').textContent='Vérifiez que le PC est ouvert et que le téléphone est sur le même Wi-Fi.';
    retry=setTimeout(connect,Math.min(8000,650*Math.pow(2,counter++)));
  };
}
$('logout').onclick=()=>{
  try{localStorage.removeItem(storage);}catch{}
  session=null;stop('Connexion oubliée. Scannez un nouveau code QR pour revenir.');
};
$('retry').onclick=()=>{sock?.close();connect();};
window.addEventListener('pagehide',()=>{stopListen();stopCam();sock?.close();});
window.addEventListener('pageshow',e=>{if(e.persisted&&!blocked)connect();});
document.addEventListener('visibilitychange',()=>{
  if(document.hidden){stopListen();stopCam();}
  else if(!blocked&&sock?.readyState===3)connect();
});
setInterval(()=>{if(connected&&sock.readyState===1)send('ping');},20000);
try{readCode();connect();}catch{stop('Connexion impossible. Scannez un nouveau code QR sur le PC.');}
})();
