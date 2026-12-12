using System.Text.Json;
namespace WindBrowser;
/// <summary>Wbudowana strona startowa Breezy: wietrzne tło, zegar, wyszukiwarka na środku, pogoda i kalendarz niżej, skróty.</summary>
internal static class StartPage
{
    public static string Build(AppSettings settings, Theme theme, BookmarkStore bookmarks)
    {
        var links = JsonSerializer.Serialize(
            bookmarks.Items.Take(8).Select(b => new { t = string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title, u = b.Url }));
        var profile = Profiles.Current == Profiles.DefaultName ? "" : Profiles.Current;
        return Template
            .Replace("%%VARS%%", theme.Css)
            .Replace("%%ENGINE%%", System.Net.WebUtility.HtmlEncode(settings.SearchEngine))
            .Replace("%%H12%%", settings.Use24HourClock ? "false" : "true")
            .Replace("%%CITY%%", JsonSerializer.Serialize(settings.City))
            .Replace("%%PROFILE%%", JsonSerializer.Serialize(profile))
            .Replace("%%LINKS%%", links)
            .Replace("%%VERSION%%", MainForm.Version);
    }
    private const string Template = """
<!doctype html>
<html lang="pl">
<head>
<meta charset="utf-8">
<title>Nowa karta</title>
<meta name="viewport" content="width=device-width, initial-scale=1">
<style>
:root{--ring:rgba(56,152,255,.30);--glowA:rgba(56,189,248,.16);--glowB:rgba(99,102,241,.12);%%VARS%%}
*{box-sizing:border-box}
html{scroll-behavior:smooth}
html,body{margin:0}
body{font-family:"Segoe UI",system-ui,sans-serif;color:var(--text);overflow-x:hidden}
::-webkit-scrollbar{width:10px}
::-webkit-scrollbar-thumb{background:var(--cardb);border-radius:10px;border:2px solid transparent;background-clip:content-box}

/* Tło: osobna warstwa, nie przerysowuje się przy przewijaniu */
.sky{position:fixed;inset:0;overflow:hidden;z-index:0;pointer-events:none;background:var(--bg)}
.sky::before{content:"";position:absolute;inset:0;
  background:radial-gradient(60% 50% at 18% 12%,var(--glowA),transparent 70%),
             radial-gradient(55% 45% at 85% 88%,var(--glowB),transparent 70%)}
.sky i{position:absolute;left:-40%;height:2px;border-radius:2px;opacity:0;will-change:transform,opacity;
  background:linear-gradient(90deg,transparent,var(--streak),transparent);animation:drift linear infinite}
.sky i:nth-child(1){top:11%;width:34%;animation-duration:11s;animation-delay:0s}
.sky i:nth-child(2){top:19%;width:22%;animation-duration:8s;animation-delay:2s}
.sky i:nth-child(3){top:33%;width:40%;animation-duration:13s;animation-delay:5s}
.sky i:nth-child(4){top:47%;width:26%;animation-duration:9s;animation-delay:1s}
.sky i:nth-child(5){top:58%;width:36%;animation-duration:12s;animation-delay:7s}
.sky i:nth-child(6){top:69%;width:20%;animation-duration:7s;animation-delay:3s}
.sky i:nth-child(7){top:81%;width:32%;animation-duration:10s;animation-delay:6s}
.sky i:nth-child(8){top:90%;width:24%;animation-duration:9s;animation-delay:4s}
@keyframes drift{0%{transform:translateX(0);opacity:0}15%{opacity:.9}85%{opacity:.9}100%{transform:translateX(480%);opacity:0}}
body.paused .sky i{animation-play-state:paused}
@media (prefers-reduced-motion:reduce){.sky i{display:none}html{scroll-behavior:auto}}

main{position:relative;z-index:1}

/* HERO: cała szerokość i wysokość okna, wszystko na środku */
.hero{position:relative;min-height:100vh;display:flex;flex-direction:column;align-items:center;justify-content:center;
  text-align:center;padding:40px 24px 96px}
.logo{width:68px;height:68px;filter:drop-shadow(0 10px 22px rgba(6,182,212,.35))}
#greet{margin-top:12px;font-size:22px;font-weight:600;letter-spacing:.2px}
#time{font-size:84px;font-weight:300;line-height:1;margin-top:14px}
#date{color:var(--dim);margin:8px 0 28px}
#date::first-letter{text-transform:uppercase}

/* Pole wyszukiwania: pigułka, bez przycisku, Enter wysyła */
form{width:min(640px,100%);margin:0 auto}
.sb{display:flex;align-items:center;gap:12px;height:56px;padding:0 24px;background:var(--input);
  border:1px solid var(--cardb);border-radius:999px;transition:box-shadow .18s ease,border-color .18s ease}
.sb:hover{border-color:var(--accent)}
.sb:focus-within{border-color:var(--accent);box-shadow:0 0 0 4px var(--ring),0 10px 30px rgba(0,0,0,.18)}
.sb svg{flex:none;width:20px;height:20px;color:var(--dim)}
input{flex:1;min-width:0;height:100%;padding:0;background:transparent;border:0;outline:0;color:var(--text);font:inherit;font-size:17px}
input::placeholder{color:var(--dim)}

/* Skróty (z zakładek) */
.tiles{display:flex;flex-wrap:wrap;gap:10px;justify-content:center;max-width:640px;margin:24px auto 0}
.tile{display:flex;align-items:center;gap:8px;max-width:180px;border:1px solid var(--cardb);background:var(--card);
  color:var(--text);border-radius:999px;padding:6px 14px 6px 7px;font:inherit;font-size:13px;cursor:pointer;
  transition:transform .15s ease,border-color .15s ease}
.tile:hover{transform:translateY(-2px);border-color:var(--accent)}
.tile .ico{flex:none;width:22px;height:22px;border-radius:50%;background:var(--accent);color:var(--btnfg);
  display:grid;place-items:center;font-size:12px;font-weight:700}
.tile .lbl{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}
.hint{color:var(--dim);font-size:13px;margin:0;opacity:.8}

/* Przycisk przewijania do pogody i kalendarza */
.more{position:absolute;left:50%;bottom:26px;transform:translateX(-50%);width:40px;height:40px;border-radius:50%;
  border:1px solid var(--cardb);background:var(--card);color:var(--dim);cursor:pointer;display:grid;place-items:center;
  transition:transform .15s ease,color .15s ease,border-color .15s ease}
.more:hover{transform:translateX(-50%) translateY(3px);color:var(--text);border-color:var(--accent)}
.more svg{width:18px;height:18px}

/* Pogoda i kalendarz: obok siebie, na dole */
.widgets{max-width:900px;margin:0 auto;padding:8px 28px 28px;display:grid;grid-template-columns:1fr 1fr;gap:20px;align-items:stretch}
.card{background:var(--card);border:1px solid var(--cardb);border-radius:22px;padding:18px 20px}
.card h3{margin:0 0 10px;font-size:13px;font-weight:600;color:var(--dim);text-transform:uppercase;letter-spacing:.8px}
.wnow{display:flex;align-items:center;gap:14px}
.wico{font-size:44px;line-height:1}
.wtemp{font-size:36px;font-weight:300}
.wdesc{color:var(--dim);font-size:13px}
.wdays{display:grid;grid-template-columns:repeat(3,1fr);gap:8px;margin-top:14px;text-align:center;font-size:12px;color:var(--dim)}
.wdays b{display:block;color:var(--text);font-weight:600;font-size:13px;margin-top:2px}
.calhead{display:flex;align-items:center;justify-content:space-between;margin-bottom:8px}
.calhead span{font-weight:600}
.calhead span::first-letter{text-transform:uppercase}
.calhead button{border:0;background:transparent;color:var(--text);font-size:18px;cursor:pointer;border-radius:50%;width:28px;height:28px}
.calhead button:hover{background:var(--cardb)}
.grid{display:grid;grid-template-columns:repeat(7,1fr);gap:2px;text-align:center;font-size:13px}
.dow{color:var(--dim);font-size:11px;padding:4px 0}
.day{padding:6px 0;border-radius:50%}
.today{background:var(--accent);color:var(--btnfg);font-weight:700}
footer{position:relative;z-index:1;text-align:center;font-size:11px;color:var(--dim);opacity:.7;padding:8px 0 16px}
@media (max-width:760px){.widgets{grid-template-columns:1fr}#time{font-size:64px}}
</style>
</head>
<body>
<div class="sky"><i></i><i></i><i></i><i></i><i></i><i></i><i></i><i></i></div>
<main>
  <section class="hero">
    <svg class="logo" viewBox="0 0 256 256" xmlns="http://www.w3.org/2000/svg">
      <defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2563eb"/><stop offset="1" stop-color="#06b6d4"/></linearGradient></defs>
      <rect width="256" height="256" rx="58" fill="url(#g)"/>
      <g transform="translate(0,12)" fill="none" stroke="#fff" stroke-width="14" stroke-linecap="round">
        <path d="M52 84 H156 A24 24 0 1 0 132 60"/>
        <path d="M36 128 H190 A28 28 0 1 1 162 156"/>
        <path d="M60 196 H120 A18 18 0 1 0 102 178"/>
      </g>
    </svg>
    <div id="greet"></div>
    <div id="time">--:--</div>
    <div id="date"></div>
    <form id="f" autocomplete="off">
      <div class="sb">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="11" cy="11" r="7"/><path d="M20 20l-3.5-3.5"/></svg>
        <input id="q" type="text" placeholder="Szukaj w %%ENGINE%% lub wpisz adres" autofocus>
      </div>
    </form>
    <div class="tiles" id="tiles"></div>
    <button class="more" id="more" type="button" aria-label="Pokaż pogodę i kalendarz">
      <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><path d="M6 9l6 6 6-6"/></svg>
    </button>
  </section>
  <section class="widgets" id="widgets">
    <div class="card" id="weather"><h3>Pogoda</h3><div class="wdesc">Ładowanie…</div></div>
    <div class="card">
      <div class="calhead"><button id="prev" type="button">‹</button><span id="calTitle"></span><button id="next" type="button">›</button></div>
      <div class="grid" id="calGrid"></div>
    </div>
  </section>
</main>
<footer>Breezy Browser %%VERSION%%</footer>
<script>
(function(){
var CITY=%%CITY%%, LINKS=%%LINKS%%, PROFILE=%%PROFILE%%, H12=%%H12%%;
function $(id){return document.getElementById(id)}
function pad(n){return n<10?'0'+n:''+n}
function esc(s){return String(s).replace(/[<>&"]/g,'')}
function send(m){try{window.chrome.webview.postMessage(m)}catch(e){}}
function store(k,v){try{if(v===undefined)return localStorage.getItem(k);localStorage.setItem(k,v)}catch(e){}return null}

/* Zegar: odświeżany raz na minutę, równo ze zmianą minuty */
function tick(){
  var d=new Date(),h=d.getHours();
  var g=h<5?'Dobranoc':(h<18?'Dzień dobry':'Dobry wieczór');
  $('greet').textContent=g+(PROFILE?', '+PROFILE:'');
  $('time').textContent=H12?d.toLocaleTimeString('pl-PL',{hour:'numeric',minute:'2-digit',hour12:true}):pad(h)+':'+pad(d.getMinutes());
  $('date').textContent=d.toLocaleDateString('pl-PL',{weekday:'long',day:'numeric',month:'long',year:'numeric'});
}
function loop(){tick();setTimeout(loop,60000-Date.now()%60000+50)}
loop();

/* Pauza animacji, gdy karta jest ukryta */
document.addEventListener('visibilitychange',function(){document.body.classList.toggle('paused',document.hidden)});

$('f').addEventListener('submit',function(e){
  e.preventDefault();
  var v=$('q').value.trim();
  if(v)send('go:'+v);
});
$('more').onclick=function(){$('widgets').scrollIntoView({behavior:'smooth',block:'center'})};

/* Skróty z zakładek */
if(LINKS.length){
  LINKS.forEach(function(l){
    var b=document.createElement('button');b.type='button';b.className='tile';
    var i=document.createElement('span');i.className='ico';i.textContent=(l.t||'?').trim().charAt(0).toUpperCase();
    var t=document.createElement('span');t.className='lbl';t.textContent=l.t;
    b.appendChild(i);b.appendChild(t);
    b.addEventListener('click',function(){send('go:'+l.u)});
    $('tiles').appendChild(b);
  });
}else{
  $('tiles').innerHTML='<p class="hint">Zapisz stronę ikoną zakładki w pasku adresu – pojawi się tutaj.</p>';
}

/* Pogoda z cache na 20 minut */
function wx(c){
  if(c===0)return['☀️','Bezchmurnie'];
  if(c<=2)return['⛅','Częściowe zachmurzenie'];
  if(c===3)return['☁️','Pochmurno'];
  if(c===45||c===48)return['🌫️','Mgła'];
  if(c>=51&&c<=57)return['🌦️','Mżawka'];
  if(c>=61&&c<=67)return['🌧️','Deszcz'];
  if(c>=71&&c<=77)return['🌨️','Śnieg'];
  if(c>=80&&c<=82)return['🌦️','Przelotny deszcz'];
  if(c===85||c===86)return['🌨️','Przelotny śnieg'];
  if(c>=95)return['⛈️','Burza'];
  return['🌡️','—'];
}
function weather(){
  var box=$('weather'),key='breezy.wx.'+String(CITY).toLowerCase(),cached=null;
  try{cached=JSON.parse(store(key)||'null')}catch(e){}
  if(cached&&cached.h){
    box.innerHTML=cached.h;
    if(Date.now()-cached.t<20*60000)return;
  }
  fetch('https://geocoding-api.open-meteo.com/v1/search?count=1&language=pl&name='+encodeURIComponent(CITY))
  .then(function(r){return r.json()})
  .then(function(g){
    if(!g.results||!g.results.length)throw new Error('city');
    var p=g.results[0];
    var url='https://api.open-meteo.com/v1/forecast?latitude='+p.latitude+'&longitude='+p.longitude+
      '&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m'+
      '&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4';
    return fetch(url).then(function(r){return r.json()}).then(function(w){return{p:p,w:w}});
  })
  .then(function(x){
    var c=x.w.current,d=x.w.daily,cur=wx(c.weather_code);
    var h='<h3>Pogoda · '+esc(x.p.name)+'</h3><div class="wnow"><div class="wico">'+cur[0]+'</div><div><div class="wtemp">'+
      Math.round(c.temperature_2m)+'°</div><div class="wdesc">'+cur[1]+' · odczuwalna '+Math.round(c.apparent_temperature)+
      '° · wiatr '+Math.round(c.wind_speed_10m)+' km/h</div></div></div><div class="wdays">';
    for(var i=1;i<4&&i<d.time.length;i++){
      var day=new Date(d.time[i]+'T12:00:00').toLocaleDateString('pl-PL',{weekday:'short'});
      h+='<div>'+day+'<br>'+wx(d.weather_code[i])[0]+'<b>'+Math.round(d.temperature_2m_max[i])+'° / '+Math.round(d.temperature_2m_min[i])+'°</b></div>';
    }
    h+='</div>';
    box.innerHTML=h;
    store(key,JSON.stringify({t:Date.now(),h:h}));
  })
  .catch(function(){
    if(cached&&cached.h)return;
    box.innerHTML='<h3>Pogoda</h3><div class="wdesc">Nie udało się pobrać pogody dla „'+esc(CITY)+'”. Sprawdź połączenie lub zmień miasto w Ustawieniach.</div>';
  });
}
weather();

/* Kalendarz */
var cm=new Date();cm.setDate(1);
function cal(){
  var y=cm.getFullYear(),m=cm.getMonth(),now=new Date();
  $('calTitle').textContent=cm.toLocaleDateString('pl-PL',{month:'long',year:'numeric'});
  var first=(new Date(y,m,1).getDay()+6)%7,days=new Date(y,m+1,0).getDate(),h='';
  ['Pn','Wt','Śr','Cz','Pt','So','Nd'].forEach(function(n){h+='<span class="dow">'+n+'</span>'});
  for(var i=0;i<first;i++)h+='<span></span>';
  for(var d=1;d<=days;d++){
    var t=(d===now.getDate()&&m===now.getMonth()&&y===now.getFullYear());
    h+='<span class="day'+(t?' today':'')+'">'+d+'</span>';
  }
  $('calGrid').innerHTML=h;
}
$('prev').onclick=function(){cm.setMonth(cm.getMonth()-1);cal()};
$('next').onclick=function(){cm.setMonth(cm.getMonth()+1);cal()};
cal();
})();
</script>
</body>
</html>
""";
}
