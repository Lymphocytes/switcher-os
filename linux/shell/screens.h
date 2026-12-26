// The screens. Most are lists made of rows; Home, the mode levers, recent apps and pictures draw themselves.
#pragma once
#include "app.h"
#include <ctime>
inline string timeZone(){char tz[256]={};ssize_t n=readlink("/etc/localtime",tz,255);string z=n>0?tz:"";size_t p=z.find("zoneinfo/");return p==string::npos?"UTC":z.substr(p+9);}
inline string clockText(const char*f="%-I:%M %p"){time_t t=time(nullptr);char b[64];if(conf.get("clock24",false)&&!strcmp(f,"%-I:%M %p"))f="%H:%M";strftime(b,64,f,localtime(&t));return b;}
inline string ago(int64_t t){if(!t)return"Never";int64_t d=(time(nullptr)-t)/86400;return d<=0?"Today":d==1?"Yesterday":d<30?fmt("%d days ago",(int)d):d<365?fmt("%d months ago",(int)(d/30)):"Over a year ago";}
inline string sizeText(double b){return b>=1e9?fmt("%.1f GB",b/1e9):b>=1e6?fmt("%.0f MB",b/1e6):fmt("%.0f KB",b/1e3);}
inline string hours(int m){return m<60?fmt("%d minutes played",m):fmt("%.1f hours played",m/60.0);}
inline int padPct(){auto*p=svc.active();return p?p->battery:-1;}

// ---- backgrounds: soft lights on the look's own ink
struct Wall{const char*name;int ink;struct{float x,y,rx,ry;int c;float a;}l[3];};
inline const Wall WALLS[]={{"Midnight",0x05081c,{{1700,950,900,700,0x2a3fb0,.75f},{960,1000,1100,500,0x16236e,.6f},{200,0,900,600,0x101b58,.8f}}},{"Ocean",0x031424,{{1500,900,1000,700,0x0b7fa8,.7f},{300,200,900,700,0x0a3f7a,.7f},{960,1100,1300,400,0x12c0b0,.35f}}},{"Aurora",0x04121a,{{500,250,900,450,0x1fd08a,.55f},{1400,350,900,450,0x3a7bff,.5f},{1100,900,1200,500,0x5b2fc4,.5f}}},{"Dusk",0x140a24,{{1500,950,1100,650,0xd0566a,.6f},{700,1000,1000,500,0x8a3aa8,.6f},{300,100,900,600,0x2b2a80,.7f}}},{"Ember",0x180806,{{1500,950,1000,650,0xd85a1c,.6f},{600,1050,1000,500,0x9a1f1f,.6f},{300,100,800,500,0x4a1230,.6f}}},{"Nebula",0x0b0620,{{1300,350,900,600,0x8b3dff,.55f},{500,850,1000,600,0x2448d8,.6f},{1700,950,700,500,0xff4fa0,.4f}}},{"Rose",0x1a0a18,{{1400,300,1000,600,0xd23a78,.55f},{500,900,1000,600,0x6a2a9a,.6f},{1700,1000,700,400,0xff9a8a,.35f}}},{"Green",0x0b0c0d,{{1600,950,1000,700,0x107c10,.45f},{300,100,900,600,0x2d2f32,.8f},{960,1100,1300,400,0x0d3f10,.6f}}},{"Deep blue",0x04060e,{{1500,850,1100,700,0x0b4fa8,.6f},{400,200,900,600,0x142a5c,.8f},{960,1100,1200,300,0x3d9bff,.25f}}},{"Slate",0x0d131a,{{1500,300,1100,700,0x2a475e,.8f},{500,950,1100,600,0x1b2f44,.8f},{1700,1000,700,400,0x1a9fff,.25f}}},{"Red",0x19191b,{{1600,900,1000,700,0xc00012,.45f},{300,100,900,600,0x3a3a3e,.8f},{700,1100,1100,350,0x00a3c0,.3f}}}};
inline void drawWall(Gfx&g,string n){if(n.empty())n=L.wall;const Wall*w=&WALLS[0];for(auto&q:WALLS)if(n==q.name)w=&q;g.fill({-500,-500,2920,2080},0,C(w->ink));for(auto&l:w->l)g.light(l.x,l.y,l.rx,l.ry,C(l.c,l.a));}
inline void backdrop(Gfx&g,float dark){string w=conf.get<string>("wall","");if(!w.empty()&&w[0]=='/'){g.fill({-500,-500,2920,2080},0,L.ink);g.picture(w,{-g.ox/g.u,-g.oy/g.u,g.W/g.u,g.H/g.u},0);}else drawWall(g,w);if(dark>0)g.fill({-500,-500,2920,2080},0,fade(L.ink,dark));}
inline float header(Gfx&g,Kit&k,const string&title,const string&note=""){string c=clockText();float x=1920-96-k.hw(c,48);k.h(c,48,L.text,x,95);auto*p=svc.active();x-=60;k.battery(x+20,95,40,padPct(),p&&p->charging,p);if(st.batt>=0){string b=fmt("%d%%",st.batt);x-=k.tw(b,27,true)+18;k.t(b,27,true,st.batt<=15&&!st.battCharge?BAD:L.mist,x,95);x-=42;k.pic(st.battCharge?I_charge:I_monitor,32,L.mist,x+16,95);}
  if(!title.empty()){float r=x-40,w=std::min(k.hw(title,72)+4,r-96);k.hin(title,72,L.text,{96,54,w,92});if(!note.empty())k.tin(note,28,false,L.mist,{96+w+28,68,std::max(0.f,r-96-w-28),78});}return x;}

struct Page:Scr{ std::function<Rows()> build; Rows rows; string note,intro,ax="Select",xx,yx; std::function<void()> onPoll; int ev=0; float w=1180; std::function<void(Gfx&,Kit&)> side; std::function<void()> onOpen;
  Page(string t,std::function<Rows()> b,string n=""){title=t;build=b;note=n;}
  int every()override{return ev;} void poll()override{if(onPoll)onPoll();} void opened()override{if(onOpen)onOpen();if(onPoll)onPoll();}
  void fix(int d){int n=(int)rows.size();if(!n)return;ls.sel=std::clamp(ls.sel,0,n-1);int s=ls.sel;while(s>=0&&s<n&&!rows[s].header.empty())s+=d;if(s<0||s>=n){s=ls.sel;while(s>=0&&s<n&&!rows[s].header.empty())s-=d;}if(s>=0&&s<n)ls.sel=s;}
  void draw(Gfx&g,Kit&k,bool panel)override{rows=build();fix(1);float y=panel?226:190,x=panel?28:74,W=panel?648:w;if(panel){k.hin(title,44,L.text,{36,128,620,72});}else header(g,k,title,note);
    if(!intro.empty()){float e=k.para(intro,panel?26:30,L.mist,{x+22,y,W-44,400});y=e+24;}
    float h=(panel?978:950)-y;if(rows.empty())k.t("Nothing here yet",34,false,L.mist,x+22,y+60);else k.list(ls,rows,{x,y,W,h},panel?52:22,true,g.m.to(ls.key+"press",0,220));
    if(side&&!panel)side(g,k);
    Kit::Keys p;if(!rows.empty()){auto&r=rows[ls.sel];if(r.a)p.push_back({"A",ax});if(r.x&&!xx.empty())p.push_back({"X",xx});if(r.y&&!yx.empty())p.push_back({"Y",yx});if(r.level>=0&&r.lr)p.push_back({"Left Right",""});}p.push_back({"B","Back"});k.prompts(p,panel?36:96);}
  void nav(const string&b,bool rep)override{if(rows.empty())rows=build();int n=(int)rows.size();
    if(b=="Up"||b=="Down"){if(!n)return;int d=b=="Up"?-1:1,s=ls.sel;do s+=d;while(s>=0&&s<n&&!rows[s].header.empty());if(s<0||s>=n){if(rep)return;s=d>0?0:n-1;while(s>=0&&s<n&&!rows[s].header.empty())s+=d;}if(s>=0&&s<n&&s!=ls.sel){ls.sel=s;sfx.tick("move");svc.send("click");}return;}
    if(b=="LB"||b=="RB"){for(int i=0;i<7;i++)nav(b=="LB"?"Up":"Down",true);return;}
    if(b=="B"){sfx.tick("back");app.back();return;}if(!n)return;auto r=rows[ls.sel];if(r.dim){if(b=="A")sfx.tick("bad");return;}
    if(b=="Left"||b=="Right"){if(r.lr){r.lr(b=="Left"?-1:1);sfx.tick("move");}return;}
    if(b=="A"&&r.a){(app.ov==Ov::Menu?app.go2():app.gm).m.set(ls.key+"press",1);sfx.tick(r.on>=0?"lever":"ok");r.a();}else if(b=="X"&&r.x){sfx.tick("ok");r.x();}else if(b=="Y"&&r.y){sfx.tick("ok");r.y();}}
};
typedef std::shared_ptr<Page> PP;
inline PP page(string t,std::function<Rows()> b,string note=""){return std::make_shared<Page>(t,b,note);}
inline Row R(int ic,Hue h,string t,string s="",std::function<void()> a=nullptr){Row r;r.icon=ic;r.hue=h;r.title=t;r.sub=s;r.a=a;return r;}
inline Row RV(int ic,Hue h,string t,string s,string v,std::function<void()> a=nullptr){Row r=R(ic,h,t,s,a);r.value=v;return r;}
inline Row RT(int ic,Hue h,string t,string s,bool on,std::function<void(bool)> f){Row r=R(ic,h,t,s,[on,f]{f(!on);});r.on=on;return r;}
inline Row RL(int ic,Hue h,string t,string s,float v,string val,std::function<void(int)> f){Row r=R(ic,h,t,s);r.level=v;r.value=val;r.lr=f;return r;}
inline Row RH(string t){Row r;r.header=t;return r;}
inline void choose(string t,vector<string> o,int cur,std::function<void(int)> f,string intro=""){auto p=page(t,[=]{Rows v;for(int i=0;i<(int)o.size();i++){auto r=R(i==cur?I_check:0,Green,o[i],"",[i,f]{app.back();f(i);});if(i!=cur)r.icon=0;v.push_back(r);}return v;});p->intro=intro;p->ls.sel=std::max(0,cur);app.push(p);}
inline void ask(string t,string text,string yes,int ic,Hue h,std::function<void()> f,string no="Cancel",string apart=""){   // apart: a line above the yes, so that it isn't where the question before had its own
  auto p=page(t,[=]{Rows v{R(I_undo,Grey,no,"",[]{app.back();})};if(!apart.empty())v.push_back(RH(apart));v.push_back(R(ic,h,yes,"",[f]{app.back();f();}));return v;});p->intro=text;app.push(p);}

// ---- typing inside the shell: a box, the keyboard, and (for Search) what it finds
struct Type:Scr{ string text,hint;bool secret=false,kbOn=true;Keyboard kb;std::function<void(string)> done;std::function<Rows(const string&)> find;Rows rows;string was="\1";
  Type(string t,string init,std::function<void(string)> d){title=t;text=init;done=d;kb.put=[this](string s){text+=s;};kb.key=[this](string k,int){if(k=="Backspace"&&!text.empty()){while(!text.empty()&&((unsigned char)text.back()&0xC0)==0x80)text.pop_back();if(!text.empty())text.pop_back();}if(k=="Delete")text.clear();if(k=="Esc")app.back();};kb.done=[this]{if(find){if(!rows.empty())kbOn=false;}else{string s=text;auto f=done;app.back();f(s);}};}
  void draw(Gfx&g,Kit&k,bool)override{header(g,k,title);string s=secret?"":text;if(secret)for(size_t i=0;i<text.size();i++)s+="•";k.field({96,190,1728,88},s,hint,1,true,secret?I_lock:find?I_search:I_text);
    if(find){if(was!=text){was=text;rows=find(text);ls.sel=0;}float h=(kbOn?1080-Keyboard::H-60:950)-310;k.list(ls,rows,{74,304,1750,h},22,!kbOn);}
    float y=g.m.to("kby",kbOn?1080-Keyboard::H-20:1100,240);if(y<1090)kb.draw(g,k,y);if(!kbOn)k.prompts({{"A","Open"},{"Y","Keyboard"},{"B","Back"}});}
  void nav(const string&b,bool rep)override{if(kbOn){if(kb.nav(b)){svc.send("click");sfx.tick("move");return;}if(b=="B"){if(find&&!rows.empty())kbOn=false;else{sfx.tick("back");app.back();}}return;}
    if(b=="Down"&&ls.sel<(int)rows.size()-1)ls.sel++;else if(b=="Up"){if(ls.sel)ls.sel--;else kbOn=true;}else if(b=="Y")kbOn=true;else if(b=="B")app.back();else if(b=="A"&&ls.sel<(int)rows.size()&&rows[ls.sel].a){sfx.tick("ok");auto f=rows[ls.sel].a;f();}(void)rep;}
};
inline void type(string t,string init,std::function<void(string)> f,bool secret=false,string hint=""){auto p=std::make_shared<Type>(t,init,f);p->secret=secret;p->hint=hint;if(app.ov==Ov::Menu)app.full(p);else app.push(p);}

// ---- long jobs done by the system service: updates, extra apps, installing to a disk
struct Job:Scr{ vector<string> args,log;float pct=-1;int rc=-1;bool over=false;string step,id,good,bad;std::function<void()> then;string thenText;bool canCancel=true,local=false;pid_t pid=0;
  Job(string t,vector<string> a,string ok,string no){title=t;args=a;good=ok;bad=no;step="Getting ready";}
  void opened()override{if(!id.empty())return;auto ln=[this,me=std::weak_ptr<int>(alive)](string l){if(me.expired())return;if(!l.rfind("% ",0)){auto s=l.find(' ',2);pct=(float)atof(l.c_str()+2)/100;if(s!=string::npos)step=l.substr(s+1);}else if(!l.empty()){log.push_back(l);if(log.size()>200)log.erase(log.begin());}app.dirty=true;};auto en=[this,me=std::weak_ptr<int>(alive)](int r){if(me.expired())return;over=true;rc=r;pct=r?pct:1;sfx.tick(r?"bad":"ok");if(!r)app.refreshGames();app.dirty=true;};if(local){id="local";pid=stream(args,ln,en);}else id=svc.job(args,ln,en);}
  std::shared_ptr<int> alive=std::make_shared<int>(1);
  void draw(Gfx&g,Kit&k,bool)override{header(g,k,title);if(!over){k.loading(960,330,2.2f);k.tin(step,38,true,L.text,{200,520,1520,60},0);if(pct>=0){k.slider({460,620,1000,16},g.m.to("jobp",pct,400),0,false);k.tin(fmt("%d%%",(int)(pct*100)),30,true,L.mist,{460,650,1000,50},0);}}
    else{k.knob({900,330,120,120},rc?I_warn:I_check,rc?Red:Green,0);k.para(rc?(rc==126?"The system service isn't running, so this can't be done right now.":bad):good,36,L.text,{300,500,1320,180},0,true);}
    float y=940;int n=0;for(int i=(int)log.size()-1;i>=0&&n<(over&&rc?7:4);i--,n++){k.tin(log[i],23,false,fade(L.mist,1-n*.13f),{300,y-30,1320,32},0);y-=34;}
    Kit::Keys p;if(over&&!rc&&then)p.push_back({"A",thenText});if(over)p.push_back({"B","Back"});else if(canCancel)p.push_back({"B","Cancel"});k.prompts(p);}
  void nav(const string&b,bool rep)override{if(rep)return;if(b=="A"&&over&&!rc&&then)then();if(b=="B"){if(over)app.back();else if(canCancel){if(local){if(pid>0)kill(-pid,SIGTERM);}else svc.send("jobcancel "+id);app.back();}}}
};
inline void job(string t,vector<string> a,string ok,string bad,bool cancel=true,std::function<void()> then=nullptr,string tt=""){auto j=std::make_shared<Job>(t,a,ok,bad);j->canCancel=cancel;j->then=then;j->thenText=tt;if(app.ov==Ov::Menu)app.full(j);else app.push(j);}

// The same for work that needs no system rights.
inline void ownJob(string t,vector<string> a,string ok,string bad){auto j=std::make_shared<Job>(t,a,ok,bad);j->local=true;if(app.ov==Ov::Menu)app.full(j);else app.push(j);}

// ---- starting games and apps
inline void steamDo(const string&url,const string&name="Steam"){if(!have("steam")){ask("Get Steam?","Steam isn't on this PC yet. It is a small download, and Steam then downloads the rest itself.","Get Steam",I_download,Green,[]{job("Getting Steam",{"extra","install","steam"},"Steam is ready.","Steam couldn't be downloaded. Check the internet connection and try again.");});return;}app.start(name,"steam -silent "+quote(url),name=="Steam"?"app:steam":"");}
inline void playGame(const Game&g){app.start(g.name,"steam -silent steam://rungameid/"+g.id,"steam:"+g.id);}
inline void startApp(const AppE&a){app.start(a.name,a.exec,"app:"+lower(a.id),a.dir);}
inline void web(const string&url=""){if(!have("brave")){ask("Get the web browser?","Brave is the web browser that goes with Switcher OS. It blocks ads, and it is a 165 MB download.","Get it",I_download,Green,[]{job("Getting the web browser",{"extra","install","brave-bin"},"The web browser is ready.","It couldn't be downloaded. Check the internet connection and try again.");});return;}
  app.start("Web browser","brave --start-maximized --gtk-version=3 --no-first-run --no-default-browser-check --password-store=basic "+(url.empty()?"":quote(url)),"app:brave-browser");}
// Opens plugged-in drives, so Files can show them. The stick Switcher OS started from stays out.
inline void mountUsb(){run({"sh","-c","lsblk -rpno NAME,FSTYPE,MOUNTPOINT | while read -r n f m; do case $(readlink -f /sys/class/block/${n##*/}) in */usb[0-9]*) ;; *) continue;; esac; [ -n \"$f\" ] && [ \"$f\" != iso9660 ] && [ -z \"$m\" ] || continue; lsblk -nro FSTYPE \"$(lsblk -dnpro PKNAME \"$n\" | grep . || echo \"$n\")\" | grep -q iso9660 || udisksctl mount --no-user-interaction -b \"$n\"; done; true"},[](string,int){app.dirty=true;});}
void openZones();void openSettings(int cat=0);void openSearch();void openFiles(string p="");void openWinFile(string p);void openWinApp(string id);void openWindows();void openBc250();void openRecent();void openWall();void openCaptures();void openPadSettings();void openPower();void openInstall();void openLibrary();void openAllApps();void openGame(const Game&);void openLooks();void openFix();void openReport();PP quickPage();void openPerf();string perfWords();PP powerPage();void toggleRec();void saveReplay();void setWall(string);

// ---- Home
struct HomeS:Scr{ struct It{int icon;Hue hue;string title,sub;std::function<void()> a,x;string img,hero,logo,extra;bool game=false;int mode=0;}; vector<vector<It>> sh=vector<vector<It>>(4);int row=0;int sel[4]={};
  static const char* nm(int i){static const char*n[]={"Games","Apps","Steam","System"};return n[i];}
  void opened()override{build();}
  void build(){for(auto&s:sh)s.clear();
    int n=0;for(auto&g:app.steam.games){if(n++>=12)break;string m=app.modeFor("steam:"+g.id);sh[0].push_back({I_pad,Blue,g.name,g.updating?"Downloading":g.mins?hours(g.mins):"Not played yet",[g]{openGame(g);},[g]{playGame(g);},g.cover,g.hero,g.logo,App::modeName(m)+" controls",true,App::modeIcon(m)});}
    for(auto&a:app.apps)if(a.game&&pinned(a.id,true))sh[0].push_back({I_cube,Violet,a.name,a.comment,[a]{startApp(a);},[a]{startApp(a);},"",a.icon,"","",false});
    if(sh[0].empty())sh[0].push_back({I_steam,Blue,have("steam")?"Sign in to Steam":"Get Steam","Your games show up here once they're installed",[]{steamDo("steam://open/main");},nullptr});
    if(!app.steam.games.empty())sh[0].push_back({I_books,Blue,"All games",fmt("%d installed",(int)app.steam.games.size()),[]{openLibrary();},nullptr});
    if(st.live)sh[1].push_back({I_download,Green,"Install Switcher OS","You're trying it from the USB stick. Nothing on this PC has changed",[]{openInstall();},nullptr});
    if(timeZone()=="UTC")sh[1].push_back({I_clock,Teal,"Set the time zone","So the clock shows the right time where you are",[]{openZones();},nullptr});
    sh[1].push_back({I_globe,Amber,"Web browser","Brave, with your controller as the mouse",[]{web();},nullptr});sh[1].push_back({I_search,Blue,"Search","Apps, games, settings, files and the web",[]{openSearch();},nullptr});
    for(auto&a:app.apps)if(!a.game&&pinned(a.id,false))sh[1].push_back({I_window,Violet,a.name,a.comment,[a]{startApp(a);},nullptr,"",a.icon});
    sh[1].push_back({I_apps,Teal,"All apps","Open, add or remove apps",[]{openAllApps();},nullptr});
    auto big=[](const char*u){return [u]{steamDo(u);};};
    sh[2]={{I_books,Blue,"Library",fmt("%d games installed",(int)app.steam.games.size()),big("steam://open/games"),nullptr},{I_download,Green,"Downloads","What Steam is downloading",big("steam://open/downloads"),nullptr},{I_store,Teal,"Store","Browse and buy games",big("steam://store"),nullptr},{I_people,Violet,"Friends","See who's playing",big("steam://open/friends"),nullptr},{I_steam,Grey,"Big Picture","Steam's own full-screen look",big("steam://open/bigpicture"),nullptr}};
    sh[3]={{I_stack,Blue,"Recent apps","Switch to what's open, or close it",[]{openRecent();},nullptr},{I_folder,Amber,"Files","Browse, copy, move and rename",[]{openFiles();},nullptr},{I_gear,Violet,"Settings","Look, sound, screen, network and power",[]{openSettings();},nullptr},{I_picture,Pink,"Wallpaper","Pick what Home looks like",[]{openWall();},nullptr},{I_video,Red,"Captures","Clips, recordings and screenshots",[]{openCaptures();},nullptr},{I_pad,Green,"Controller settings","Buttons, sticks, gyro and per-game set-ups",[]{openPadSettings();},nullptr},{I_wrench,Teal,"Fix controller","When a controller isn't picked up or feels wrong",[]{openFix();},nullptr},{I_bubble,Amber,"Report a problem","Save what happened so it can be looked at",[]{openReport();},nullptr},{I_power,Red,"Power",st.bc?"Restart, shut down":"Sleep, restart, shut down",[]{openPower();},nullptr}};if(State::bcApp())sh[3].insert(sh[3].begin()+3,{I_gauge,Green,"BC-250","Speed, fans, cores and memory of this board",[]{openBc250();},nullptr});
    for(int i=0;i<4;i++)sel[i]=std::clamp(sel[i],0,(int)sh[i].size()-1);}
  static bool pinned(const string&id,bool def){auto p=conf.get<json>("pins",json::object());return p.contains(id)?p[id].get<bool>():def;}
  void draw(Gfx&g,Kit&k,bool)override{ if(sh[3].empty())build();
    It&cur=sh[row][sel[row]];string hero=cur.game?cur.hero:"";backdrop(g,0);
    static string shown,prev;if(shown!=hero){prev=shown;shown=hero;g.m.set("hero",0);}float hf=g.m.to("hero",1,420);Rect all{-g.ox/g.u,-g.oy/g.u,g.W/g.u,g.H/g.u};
    if(!prev.empty()&&hf<1)g.picture(prev,all,0,.85f,1-hf);if(!shown.empty())g.picture(shown,all,0,.85f,hf);
    float dk=g.m.to("herodark",hero.empty()?0:1,300);if(dk>0){g.shade({all.x,all.y,1300,all.h},fade(L.ink,.86f*dk),fade(L.ink,0),false);g.shade({all.x,430,all.w,all.h-430+all.y},fade(L.ink,0),fade(L.ink,.93f*dk),true);}
    g.fill({96,64,68,68},L.square?14:34,C(0x3ddc6c));string p1="P1";k.t(p1,30,true,C(0x0a1030),130-k.tw(p1,30,true)/2,98);k.t(app.steam.user,30,true,L.text,182,84);k.t(!st.online?"Not connected to the internet":!st.inet.empty()?st.inet:st.net.empty()?"Online":st.net=="Cable"?"Online by cable":"Online on "+st.net,24,false,L.mist,182,116);
    float x=header(g,k,"");string d=clockText("%A, %B %-d");float dx=x-24-k.tw(d,30,true);for(int i=1;i<4;i++)k.t(d,30,true,fade(BLACK,.35f),dx+i,95+i);k.t(d,30,true,L.text,dx,95);   /* readable over bright game art too */
    // what's picked
    string id=std::to_string(row)+"-"+std::to_string(sel[row])+cur.title;static string last;if(last!=id){last=id;g.m.set("title",0);}float f=g.m.to("title",1,260);g.ga=f;g.tx=(1-f)*-40;
    if(cur.game){if(cur.logo.empty()||!g.picture(cur.logo,{96,196,720,160},0,1,1,false,900,0))k.hin(cur.title,96,L.text,{96,196,1100,160});k.t(cur.sub,29,true,L.text,96,392);float w=k.tw(cur.sub,29,true);if(cur.mode){k.pic(cur.mode,30,L.mist,96+w+52,392);k.t(cur.extra,29,true,L.mist,96+w+80,392);}}
    else{k.hin(cur.title,112,L.text,{96,230,1500,130});k.tin(cur.sub,33,false,L.mist,{96,366,1500,50});}g.ga=1;g.tx=0;
    for(int i=0;i<4;i++){g.hit({80,600+i*78.f,300,74},[this,i](float){row=i;app.dirty=true;});float s=g.m.to("sn"+std::to_string(i),i==row?1:0,250);k.h(nm(i),52*(1+.22f*s),mix(fade(L.mist,.8f),WHITE,s),96,636+i*78);}
    float sv=g.m.to("shelf",(float)row,300);
    for(int s=0;s<4;s++){float on=1-std::min(1.f,std::fabs(sv-s));if(on<.02f)continue;g.ga=on;float X0=400,xx=0,gap=s==0?22:24;int n=(int)sh[s].size();vector<Rect> q(n);vector<float> ff(n);
      for(int i=0;i<n;i++){float z=g.m.to("it"+std::to_string(s)+"_"+std::to_string(i),s==row&&i==sel[s]?1:0,200),w=s==0?lerp(204,300,z):lerp(186,262,z),h=s==0?lerp(306,450,z):w;q[i]={xx,930-h-(s?50:0),w,h};ff[i]=z;xx+=w+gap;}
      float view=1920-X0-40,to=0;{float a=0;for(int i=0;i<sel[s];i++)a+=(s==0?204:186)+gap;float e=a+(s==0?300+226:262+210);if(e>view)to=e-view;}float sc=g.m.to("sc"+std::to_string(s),to,260);
      for(int pass=0;pass<2;pass++)for(int i=0;i<n;i++){if((ff[i]>.5f)!=(pass==1))continue;auto&it=sh[s][i];Rect r=q[i];r.x+=X0-sc;r.y+=(s-sv)*170;if(r.x>1940||r.r()<X0-240)continue;if(s==row)g.hit(r,[this,s,i](float){row=s;sel[s]=i;gPress("A");});float ga=g.ga;if(r.x<X0-8)g.ga*=cl(1-(X0-8-r.x)/160);
          if(s==0){Rect sd=r.grow(6);sd.y+=14;if(ff[i]>0)g.fill(sd,16,{0,0,0,.35f*ff[i]});if(it.img.empty()||!g.picture(it.img,r,10*L.corner,.78f+.22f*ff[i],1,true,600)){g.fill(r,10*L.corner,mix(L.tile,L.hues[it.hue].second,ff[i]*.8f));if(!it.game&&!it.hero.empty())g.picture(it.hero,{r.cx()-r.w*.3f,r.cy()-r.w*.42f,r.w*.6f,r.w*.6f},0,1,1,false,512);else k.pic(it.icon,r.w*.36f,WHITE,r.cx(),r.cy()-r.h*.1f);k.para(it.title,24+6*ff[i],L.text,{r.x+14,r.b()-r.h*.3f,r.w-28,r.h*.28f},0,true);}k.coverEdge(r,ff[i]);}
          else{if(!it.hero.empty()){g.fill(r,16*L.corner,L.tile);if(ff[i]>0)k.plate(r,L.hues[it.hue].second,ff[i]);g.picture(it.hero,{r.cx()-r.w*.27f,r.cy()-r.w*.27f,r.w*.54f,r.w*.54f},0,1,1,false,512);}else k.tile(r,ff[i],it.hue,it.icon);k.tin(it.title,25,true,mix(L.mist,WHITE,ff[i]),{r.x-12,900+(s-sv)*170,r.w+24,36},0);}
          g.ga=ga;}g.ga=1;}
    Kit::Keys p{{"A","Open"}};if(cur.x)p.push_back({"X","Play"});p.push_back({"Y","Search"});p.push_back({"Menu","Menu"});k.prompts(p);}
  void nav(const string&b,bool rep)override{int&s=sel[row];int n=(int)sh[row].size();int os=s,orw=row;if(b=="Left"){if(s)s--;else if(!rep)s=n-1;}else if(b=="Right"){if(s<n-1)s++;else if(!rep)s=0;}else if(b=="Up")row=row?row-1:rep?0:3;else if(b=="Down")row=row<3?row+1:rep?3:0;else if(b=="LB")row=(row+3)%4;else if(b=="RB")row=(row+1)%4;
    if(sel[orw]!=os||row!=orw){sfx.tick("move");svc.send("click");return;}auto it=sh[row][sel[row]];if(b=="A"){sfx.tick("ok");it.a();}else if(b=="X"&&it.x){sfx.tick("ok");it.x();}else if(b=="Y"){sfx.tick("ok");openSearch();}else if(b=="Menu"||b=="View"){app.openMenu();}}
};

// Is any part of Steam running, its own set-up included?
inline bool steamOn(){std::error_code e;for(auto&d:fs::directory_iterator("/proc",e)){string n=d.path().filename();if(!isdigit((unsigned char)n[0]))continue;string c=slurp("/proc/"+n+"/cmdline");if(has(c,"/share/Steam/")||!c.rfind("steam",0))return true;}return false;}
// Has Steam got past its own set-up (its sign-in page has been up at least once)?
inline bool steamReady(){for(auto f:{"config/loginusers.vdf","config/config.vdf","logs/webhelper.txt","logs/cef_log.txt"})if(fs::exists(HOME+"/.local/share/Steam/"+f))return true;return false;}

// ---- a game's own page, and "Starting ..."
struct GameS:Page { Game gm; GameS(Game g):Page(g.name,nullptr),gm(g){w=640;string id=g.id,key="steam:"+id;build=[this,id,key]{string m=app.modeFor(key);auto u=[id,this](string a){return [a,id,this]{steamDo("steam://"+a+"/"+id,gm.name);};};
      return Rows{R(I_play,Green,"Play","Starts with "+App::modeName(m)+" controls",[this]{playGame(gm);}),RV(App::modeIcon(m),Amber,"Controller mode","",App::modeName(m),[key,m]{static const vector<string> id{"xbox","ps","kbm","off"};choose("Controller mode for this game",{"Xbox","PlayStation","Keyboard & mouse","Steam Input"},(int)(std::find(id.begin(),id.end(),m)-id.begin()),[key](int i){auto o=conf.get<json>("modes",json::object());o[key]=id[i];conf.set("modes",o);});}),R(I_folder,Blue,"Game files","",[this]{openFiles(gm.dir);}),R(I_store,Teal,"Store page","",u("store")),R(I_shield,Violet,"Check game files","",u("validate")),R(I_gear,Grey,"Properties in Steam","Proton version, launch options",u("gameproperties")),R(I_trash,Red,"Uninstall","",u("uninstall"))};};}
  void draw(Gfx&g,Kit&k,bool)override{rows=build();backdrop(g,.5f);Rect all{-g.ox/g.u,-g.oy/g.u,g.W/g.u,g.H/g.u};if(g.picture(gm.hero,all,0,.8f)){g.shade({all.x,all.y,1300,all.h},fade(L.ink,.9f),fade(L.ink,0),false);g.shade({all.x,430,all.w,all.h},fade(L.ink,0),fade(L.ink,.95f),true);}
    header(g,k,"");if(gm.logo.empty()||!g.picture(gm.logo,{96,120,720,160},0,1,1,false,900,0))k.hin(gm.name,84,L.text,{96,120,1000,160});k.list(ls,rows,{74,330,w,610});
    float x=1824;for(auto&[a,b]:vector<std::pair<string,string>>{{sizeText(gm.size),"On this PC"},{ago(gm.last),"Last played"},{gm.mins<60?fmt("%d min",gm.mins):fmt("%.1f hours",gm.mins/60.0),"Time played"}}){float wd=std::max(k.hw(a,54),k.tw(b,27));x-=wd;k.h(a,54,L.text,x,890);k.t(b,27,false,L.mist,x,936);x-=72;}
    k.prompts({{"A","Select"},{"B","Back"}});} bool raw()override{return true;}};
struct LoadS:Scr{ string name,hero,logo; bool setup=false;   // Steam between two windows of its first start
  void draw(Gfx&g,Kit&k,bool)override{backdrop(g,.55f);Rect all{-g.ox/g.u,-g.oy/g.u,g.W/g.u,g.H/g.u};if(g.picture(hero,all,0,.6f))g.fill(all,0,fade(L.ink,.45f));if(logo.empty()||!g.picture(logo,{560,330,800,140},0,1,1,false,900))k.hin(name,96,L.text,{200,330,1520,140},0);k.loading(960,600,3);bool slow=SDL_GetTicks()-app.launchAt>45000;k.tin(setup?"Steam is setting itself up. The first start can take a few minutes.":slow?"Still starting "+name+". The first start can take a few minutes.":"Starting "+name,36,true,L.text,{200,830,1520,60},0);k.prompts({{"B","Back to Home"}});}
  void nav(const string&b,bool)override{if(b=="B"){sfx.tick("back");app.launching.clear();app.back();}} bool raw()override{return true;}};
// a program that ends without ever showing a window says so here. Each start has its own file, so an older program can't answer for a newer one
inline string endedFile(){return env("XDG_RUNTIME_DIR","/tmp")+"/switcher-ended-"+std::to_string(app.launchAt);}
inline void App::start(string name,string cmd,string key,string dir){closeOv();if(front)setFront(0);for(auto&w:wins.list)if(!key.empty()&&key.rfind("app:steam",0)&&keyOf(w)==key){if(key=="app:brave-browser")launch(cmd,dir);setFront(w.w);return;}
  main.resize(1);auto s=std::make_shared<LoadS>();s->name=name;s->setup=(!key.rfind("steam:",0)||!key.rfind("app:steam",0))&&!steamReady();for(auto&g:steam.games)if("steam:"+g.id==key){s->hero=g.hero;s->logo=g.logo;}launching=name;launchKey=key;launchAt=SDL_GetTicks();push(s);string f=quote(endedFile());fclose(fopen(endedFile().c_str(),"w"));launch("( "+cmd+"\n); r=$?; [ -e "+f+" ] && echo $r > "+f,dir);}

// ---- covers and pictures in a grid
struct GridS:Scr{ struct It{string title,img;std::function<void()> a,x,y;int icon=0;Hue hue=Blue;string wall;bool on=false;};std::function<vector<It>()> build;vector<It> v;int cols=8;float cw=196,ch=294,gap=22,label=0;string ax="Open",xx,xon,yx,note;
  void opened()override{v=build();}
  void draw(Gfx&g,Kit&k,bool)override{header(g,k,title,note);int n=(int)v.size();if(!n){k.t("Nothing here yet",34,false,L.mist,96,260);k.prompts({{"B","Back"}});return;}ls.sel=std::clamp(ls.sel,0,n-1);float x0=96,y0=190,vh=750,rh=ch+gap+label,top=ls.sel/cols*rh,tot=((n+cols-1)/cols)*rh;if(top+rh>ls.scroll+vh)ls.scroll=top+rh-vh+(top+rh<tot?30:0);if(top<ls.scroll)ls.scroll=std::max(0.f,top-(top>0?20:0));float sc=g.m.to(ls.key+"sc",ls.scroll,220);g.clip({40,160,1860,800});
    for(int p=0;p<2;p++)for(int i=0;i<n;i++){if((i==ls.sel)!=(p==1))continue;float f=g.m.to(ls.key+"g"+std::to_string(i),i==ls.sel?1:0,170);Rect r{x0+i%cols*(cw+gap),y0+i/cols*rh-sc,cw,ch};if(r.b()<100||r.y>980)continue;auto&it=v[i];g.hit(r,[this,i](float){ls.sel=i;gPress("A");});r=r.grow(8*f);
        if(!it.wall.empty()){float ou=g.u,ox=g.ox,oy=g.oy;Rect c=r;g.clip(c);g.ox=g.X(c.x);g.oy=g.Y(c.y);g.u*=c.w/1920;drawWall(g,it.wall);g.u=ou;g.ox=ox;g.oy=oy;g.unclip();}
        else if(it.img.empty()||!g.picture(it.img,r,10*L.corner,.8f+.2f*f,1,!it.icon,600)){g.fill(r,12*L.corner,mix(L.tile,L.hues[it.hue].second,f*.8f));if(it.icon)k.pic(it.icon,std::min(r.w,r.h)*.38f,WHITE,r.cx(),r.cy()-(label?0:20));if(!label)k.para(it.title,24,L.text,{r.x+12,r.b()-90,r.w-24,86},0,true);}
        k.coverEdge(r,f);if(it.on)k.knob({r.r()-54,r.y+10,44,44},I_check,Green,0);if(label)k.tin(it.title,25,true,mix(L.mist,WHITE,f),{r.x-6,r.b()+8,r.w+12,34},0);}g.unclip();
    auto&s=v[ls.sel];if(!label)k.tin(s.title,34,true,L.text,{700,980,1124,68},1);Kit::Keys q{{"A",ax}};if(s.x)q.push_back({"X",s.on&&!xon.empty()?xon:xx});if(s.y)q.push_back({"Y",yx});q.push_back({"B","Back"});k.prompts(q);}
  void nav(const string&b,bool rep)override{int n=(int)v.size(),o=ls.sel;if(b=="B"){sfx.tick("back");app.back();return;}if(!n)return;if(b=="Left"&&ls.sel)ls.sel--;else if(b=="Right"&&ls.sel<n-1)ls.sel++;else if(b=="Up"&&ls.sel>=cols)ls.sel-=cols;else if(b=="Down"){if(ls.sel+cols<n)ls.sel+=cols;else if(ls.sel/cols<(n-1)/cols)ls.sel=n-1;}
    if(o!=ls.sel){sfx.tick("move");svc.send("click");return;}auto it=v[ls.sel];if(rep)return;if(b=="A"&&it.a){sfx.tick("ok");it.a();}else if(b=="X"&&it.x){sfx.tick("ok");it.x();}else if(b=="Y"&&it.y){sfx.tick("ok");it.y();}}
};

// ---- what's open
struct RecentS:Scr{ vector<Window> ids; int s=0; int every()override{return 2000;} void poll()override{st.stats();} void opened()override{st.stats();refresh();}
  void refresh(){ids.clear();for(auto i=app.order.rbegin();i!=app.order.rend();++i)if(App::win(*i))ids.push_back(*i);for(auto&w:wins.list)if(std::find(ids.begin(),ids.end(),w.w)==ids.end())ids.push_back(w.w);s=std::clamp(s,0,std::max(0,(int)ids.size()-1));}
  void draw(Gfx&g,Kit&k,bool)override{refresh();header(g,k,"Recent apps");vector<std::tuple<string,string,float>> m{{"Processor",fmt("%d%%",(int)(st.cpu*100)),st.cpu},{"Memory",fmt("%.1f of %.1f GB",st.mem,st.memT),st.memT?st.mem/st.memT:0}};if(st.gpu>=0)m.push_back({"Graphics",st.temp>=0?fmt("%d°C",st.temp)+(st.watts>=0?fmt(", %d watts",st.watts):""):fmt("%d%%",(int)(st.gpu*100)),st.gpu});
    float x=96;for(auto&[a,b,v]:m){k.t(a,26,true,L.mist,x,190);k.tin(b,26,true,L.text,{x+130,170,190,40},1);k.slider({x,216,320,12},g.m.to("m"+a,v,500),0,false);x+=380;}
    if(ids.empty()){k.t("Nothing is open",36,false,L.mist,96,500);k.prompts({{"B","Back"}});return;}
    float v=g.m.to("rec",(float)s,320);for(int p=0;p<2;p++)for(int i=0;i<(int)ids.size();i++){if((i==s)!=(p==1))continue;Win*w=App::win(ids[i]);if(!w)continue;float d=i-v,f=cl(1-std::fabs(d));if(std::fabs(d)>1.7f)continue;float sc=.82f+.18f*f,W=960*sc,H=540*sc;Rect r{960+d*900-W/2,320+(540-H)/2,W,H};g.hit(r,[this,i](float){if(s==i)gPress("A");else{s=i;app.dirty=true;}});g.ga=.55f+.45f*f;string key=App::keyOf(*w),art;for(auto&q:app.steam.games)if("steam:"+q.id==key)art=q.hero;
        if(art.empty()||!g.picture(art,r,16*L.corner)){g.fill(r,16*L.corner,L.tile);string ic;for(auto&a:app.apps)if("app:"+lower(a.id)==key)ic=a.icon;if(ic.empty()||!g.picture(ic,{r.cx()-110,r.cy()-110,220,220},0,1,1,false,512))k.pic(App::isSteam(*w)?I_steam:has(key,"brave")?I_globe:I_window,200,L.hues[Blue].first,r.cx(),r.cy());}
        k.coverEdge(r,f,16);k.tin(app.nameOf(key),38,true,L.text,{r.x+4,r.b()+18,r.w,50});g.ga=1;}
    k.prompts({{"A","Switch to it"},{"X","Close"},{"Y","Force quit"},{"B","Back"}});}
  void nav(const string&b,bool rep)override{if(b=="Left"&&s)s--,sfx.tick("move");else if(b=="Right"&&s<(int)ids.size()-1)s++,sfx.tick("move");else if(b=="B"){sfx.tick("back");app.back();}else if(!rep&&!ids.empty()){Win*w=App::win(ids[s]);if(!w)return;if(b=="A"){sfx.tick("ok");app.main.resize(1);app.returnTo=0;app.setFront(w->w);}else if(b=="X"){sfx.tick("ok");wins.close(*w);}else if(b=="Y"&&w->pid>1){sfx.tick("ok");kill((pid_t)w->pid,SIGKILL);}}}
};

// ---- Settings: groups on the left, their rows on the right
struct SettingsS:Scr{ struct Cat{int icon;Hue hue;string name;std::function<Rows()> rows;std::function<void()> poll;int ev=0;};vector<Cat> c;int cat=0;bool in=false;ListState rl;Rows rows;
  int every()override{return c[cat].ev;} void poll()override{if(c[cat].poll)c[cat].poll();} void opened()override{poll();}
  void pick(int i){if(i==cat)return;cat=i;ls.sel=i;rl=ListState{};rl.key="set"+std::to_string(++app.serial);app.gm.m.set("setin",0);poll();sfx.tick("move");svc.send("click");}
  void fix(){int n=(int)rows.size();rl.sel=std::clamp(rl.sel,0,std::max(0,n-1));while(rl.sel<n-1&&!rows[rl.sel].header.empty())rl.sel++;}
  void draw(Gfx&g,Kit&k,bool)override{header(g,k,"Settings");Rows l;for(auto&q:c)l.push_back(R(q.icon,q.hue,q.name));ls.sel=cat;k.list(ls,l,{74,180,486,770},22,!in,0,[this](int i){pick(i);in=true;app.dirty=true;});rows=c[cat].rows();fix();float f=g.m.to("setin",1,240);g.ga=f;g.tx=(1-f)*50;k.h(c[cat].name,44,L.text,662,204);{size_t h0=g.hits.size();k.list(rl,rows,{640,240,1180,710},22,in,g.m.to("setpress",0,220));for(size_t i=h0;i<g.hits.size();i++)g.hits[i].f=[this,f=g.hits[i].f](float x){in=true;f(x);};}g.ga=1;g.tx=0;
    if(in){Kit::Keys p;auto&r=rows[rl.sel];if(r.a)p.push_back({"A",r.on>=0?"Change":"Select"});p.push_back({"LB RB","Category"});p.push_back({"B","Back"});k.prompts(p);}else k.prompts({{"A","Open"},{"B","Back"}});}
  void nav(const string&b,bool rep)override{int n=(int)c.size();if(b=="LB"||b=="RB"){pick((cat+(b=="LB"?n-1:1))%n);return;}
    if(!in){if(b=="Up")pick(cat?cat-1:rep?0:n-1);else if(b=="Down")pick(cat<n-1?cat+1:rep?n-1:0);else if(b=="A"||b=="Right"){in=true;sfx.tick("ok");}else if(b=="B"){sfx.tick("back");app.back();}return;}
    int m=(int)rows.size();if(b=="Up"||b=="Down"){if(!m)return;int d=b=="Up"?-1:1,s=rl.sel;do s+=d;while(s>=0&&s<m&&!rows[s].header.empty());if((s<0||s>=m)&&!rep){s=d>0?0:m-1;while(s>=0&&s<m&&!rows[s].header.empty())s+=d;}if(s>=0&&s<m&&s!=rl.sel){rl.sel=s;sfx.tick("move");svc.send("click");}return;}
    if(b=="B"){in=false;sfx.tick("back");return;}if(!m)return;auto r=rows[rl.sel];if(r.dim)return;if(b=="Left"||b=="Right"){if(r.lr){r.lr(b=="Left"?-1:1);sfx.tick("move");}else if(b=="Left")in=false;return;}if(b=="A"&&r.a){app.gm.m.set("setpress",1);sfx.tick(r.on>=0?"lever":"ok");r.a();}}
};

// ---- the menu over a game
struct MenuS:Page { int tab=0;string tk="mt";MenuS():Page("",nullptr){build=[this]{return tab==0?mainRows():tab==1?noteRows():tab==2?mediaRows():devRows();};ls.key="menu0";}
  int every()override{return tab==2||tab==3?3000:0;} void poll()override{if(tab==2){st.sound();st.soundDevs();st.media();}if(tab==3){st.blue();st.network();}} void opened()override{tab=0;ls=ListState{};ls.key="menu0";poll();st.sound();}
  static Rows mainRows(){Rows v;Win*w=App::win(app.front);if(w){string n=app.nameOf(app.curKey);v.push_back(R(I_play,Green,"Back to "+n,"",[]{app.closeOv();}));}
    v.push_back(R(I_stack,Blue,"Recent apps","Switch to what's open, or close it",[]{app.full(std::make_shared<RecentS>());}));v.push_back(R(I_sliders,Teal,"Quick settings",st.muted?"Sound is off":fmt("Volume %d%%",(int)std::lround(st.vol*100)),[]{app.push(quickPage());}));v.push_back(R(I_search,Blue,"Search","Apps, settings, files and the web",[]{openSearch();}));
    if(w)v.push_back(R(I_home,Green,"Home","Your games and apps",[]{app.goHome();}));v.push_back(R(I_globe,Amber,"Web browser","Opens full screen",[]{web();}));if(w)v.push_back(R(I_keyboard,Pink,"Keyboard","Type into what's on the screen",[]{app.closeOv();app.openKeys();}));if(w&&have("mangohud"))v.push_back(R(I_gauge,Green,"Performance display",perfWords(),openPerf));
    v.push_back(R(App::modeIcon(svc.mode),Amber,"Controller mode","Now on "+App::modeName(svc.mode),[]{app.openModes();}));v.push_back(R(I_gear,Violet,"Controller settings","Buttons, sticks, gyro and per-game set-ups",[]{openPadSettings();}));if(w)v.push_back(R(I_x,Red,"Close "+app.nameOf(app.curKey),"",[w=*w]{wins.close(w);app.closeOv();}));v.push_back(R(I_power,Red,"Power","Sleep, restart, shut down",[]{app.push(powerPage());}));return v;}
  static Rows noteRows(){app.unread=0;Rows v;for(size_t i=0;i<app.notes.size();i++){auto&n=app.notes[i];auto r=R(n.bad?I_warn:I_bell,n.bad?Red:Amber,n.title.empty()?n.app:n.title,n.text);r.x=[i]{if(i<app.notes.size())app.notes.erase(app.notes.begin()+i);};v.push_back(r);}if(v.empty())v.push_back(R(I_bell,Grey,"No notifications","They show up here"));else v.push_back(R(I_trash,Red,"Clear all","",[]{app.notes.clear();}));return v;}
  static void vol(int d){st.vol=cl(st.vol+d*.05f);st.muted=false;run({"wpctl","set-mute","@DEFAULT_AUDIO_SINK@","0"});run({"wpctl","set-volume","@DEFAULT_AUDIO_SINK@",fmt("%.2f",st.vol)});}
  static Row volRow(){return RL(st.muted?I_mute:I_sound,Teal,"Volume","",st.vol,fmt("%d%%",(int)std::lround(st.vol*100)),vol);}
  static void devPick(bool in){auto&d=in?st.ins:st.outs;vector<string> n;int c=0;for(size_t i=0;i<d.size();i++){n.push_back(d[i].name);if(d[i].def)c=(int)i;}auto ids=d;choose(in?"Microphone":"Sound comes out of",n,c,[ids,in](int i){run({"pactl",in?"set-default-source":"set-default-sink",ids[i].id},[](string,int){st.soundDevs();st.sound();});});}
  static string devName(bool in){for(auto&d:in?st.ins:st.outs)if(d.def)return d.name;return in?"None found":"None found";}
  static Rows mediaRows(){Rows v;if(st.player){auto r=R(I_music,Pink,st.song.empty()?"Playing":st.song,st.artist,[]{st.playing=!st.playing;run({"playerctl","play-pause"});});r.end=st.playing?I_pause:I_play;r.lr=[](int d){run({"playerctl",d<0?"previous":"next"},[](string,int){st.media();});};v.push_back(r);}
    v.push_back(RH("Capture"));bool gsr=have("gpu-screen-recorder");v.push_back(RT(I_video,Red,"Record the screen",gsr?"Saved in Captures":"Not on this PC",app.rec>0&&!app.replay,[](bool){toggleRec();}));v.push_back(R(I_history,Violet,"Save the last 30 seconds",app.replay?"":"Turn on Instant replay in Settings, Captures",[]{saveReplay();}));v.push_back(RH("Sound"));v.push_back(volRow());v.push_back(RT(I_mute,Red,"Mute","",st.muted,[](bool m){st.muted=m;run({"wpctl","set-mute","@DEFAULT_AUDIO_SINK@",m?"1":"0"});}));v.push_back(R(I_speaker,Teal,"Output",devName(false),[]{if(!st.outs.empty())devPick(false);}));v.push_back(R(I_mic,Violet,"Microphone",devName(true),[]{if(!st.ins.empty())devPick(true);}));v.push_back(RT(I_micoff,Red,"Mute microphone","",st.micMuted,[](bool m){st.micMuted=m;run({"wpctl","set-mute","@DEFAULT_AUDIO_SOURCE@",m?"1":"0"});}));return v;}
  static Rows devRows(){Rows v;v.push_back(RH("Controllers"));if(svc.pads.empty())v.push_back(R(I_pad,Grey,svc.up?"No controller found":"The controller service isn't running","Plug one in, or pair it over Bluetooth"));for(auto&p:svc.pads){string s=p.conn;if(p.battery>=0)s+=fmt(", battery %d%%",p.battery)+string(p.charging?", charging":"");auto r=R(I_pad,p.active?Green:Blue,p.name,s,[]{openPadSettings();});v.push_back(r);}v.push_back(RH("Bluetooth"));if(!st.btHw)v.push_back(R(I_bt,Grey,"No Bluetooth on this PC",""));else{v.push_back(RT(I_bt,Blue,"Bluetooth","",st.bt,btSet));for(auto&b:st.bts)if(b.on)v.push_back(R(I_bt,Blue,b.name,"Connected",[]{openSettings(4);}));v.push_back(R(I_plus,Green,"Add a device","Headphones, controllers and more",[]{openSettings(4);}));}
    v.push_back(RH("Network"));v.push_back(R(I_wifi,Teal,st.online?(st.net=="Cable"?"Connected by cable":st.net):"Not connected",!st.online?"Pick a network":st.inet.empty()?"Connected":st.inet.c_str(),[]{openSettings(3);}));return v;}
  static void btSet(bool on){st.bt=on;run({"sh","-c",on?"rfkill unblock bluetooth;sleep .4;bluetoothctl power on":"bluetoothctl power off"},[](string,int){st.blue();});}
  void draw(Gfx&g,Kit&k,bool)override{g.fill({36,36,68,68},L.square?14:34,C(0x3ddc6c));k.t("P1",30,true,C(0x0a1030),70-k.tw("P1",30,true)/2,70);k.tin(app.steam.user,30,true,L.text,{122,38,320,36});k.t(st.online&&st.inet.empty()?"Online":st.online?st.inet:"Offline",24,false,L.mist,122,88);string c=clockText();k.h(c,46,L.text,668-k.hw(c,46),56);auto*p=svc.active();string b=p&&p->battery>=0?fmt("%d%%",p->battery):"";k.t(b,24,false,L.mist,668-k.tw(b,24),96);k.battery(668-k.tw(b,24)-24,96,28,padPct(),p&&p->charging,p);
    k.tabs(36,132,{{I_home,"Menu"},{I_bell,"Notifications"},{I_music,"Media"},{I_bt,"Devices"}},tab,tk,true,[this](int i){while(tab!=i)nav("RB",false);});rows=build();fix(1);float f=g.m.to("mtab",1,200);g.ga*=f;g.tx+=(1-f)*-60;k.list(ls,rows,{28,226,648,752},52,true,g.m.to(ls.key+"press",0,220));g.tx-=(1-f)*-60;g.ga=1;Kit::Keys q;auto&r=rows[ls.sel];if(r.a)q.push_back({"A","Select"});if(r.x)q.push_back({"X","Clear"});q.push_back({"B","Close"});k.prompts(q,36);}
  void nav(const string&b,bool rep)override{if(b=="LB"||b=="RB"){tab=(tab+(b=="LB"?3:1))%4;ls=ListState{};ls.key="menu"+std::to_string(tab)+"_"+std::to_string(++app.serial);app.go2().m.set("mtab",0);poll();sfx.tick("tab");return;}Page::nav(b,rep);}
  bool raw()override{return true;}
};

// ---- the four levers
inline const char* MODES[4]={"xbox","ps","kbm","off"};
inline void drawModes(Gfx&g,Kit&k,float in){g.ty=(1-in)*90;g.ga=cl(in);Rect p{180,270,1560,740};g.fill(p.grow(10),40*L.corner,{0,0,0,.25f});g.fill(p,28*L.corner,L.panel);string n=app.front?app.nameOf(app.curKey):"";k.h("Controller mode",52,L.text,240,342);if(!n.empty())k.tin("For "+n,27,false,L.mist,{240+k.hw("Controller mode",52)+24,320,420,48});
  Kit::Keys q{{"A","Pull"}};if(app.replay)q.push_back({"Y","Save replay"});q.push_back({"B","Close"});k.promptsAt(1680-k.promptsW(44,28,30,q),342,44,28,30,q);
  static const struct{const char*t;const char*s;Hue h;}M[4]={{"Xbox","Works with almost every PC game",Green},{"PlayStation","Shows PlayStation button prompts",Blue},{"Keyboard & mouse","For games with no controller support",Amber},{"Steam Input","Hands it straight back to Steam",Violet}};
  for(int i=0;i<4;i++){float x=240+i*360;bool on=svc.mode==MODES[i];float v=g.m.to("bl"+std::to_string(i),on?1:0,320,true),f=g.m.to("bf"+std::to_string(i),i==app.modeSel?1:0,180);auto&[kn,pl]=L.hues[M[i].h];Rect s{x+150,390+70,60,290};g.fill(s,30,mix(L.ink,BLACK,.35f));g.fill(s,30,fade(L.id=="Switcher"?pl:L.goDeep,cl(v)));float y=390+lerp(96,322,v),cx=x+180;g.line({{cx,390+215},{cx,y}},C(0xdfe5ff),20);g.line({{cx-6,390+215},{cx-6,y}},C(0x8d9ad6),6);float r=46*lerp(1,1.22f,cl(v));Col kc=mix(kn,L.id=="Switcher"?kn:L.go,cl(v));if(f>0)g.dot(cx,y,r+7*f,L.edge);g.dot(cx,y,r,kc);g.dot(cx-14,y-16,12,{1,1,1,.75f});
    g.hit({x,380,360,590},[i](float){app.modeSel=i;gPress("A");});Rect c{x+12,836-8*f,336,126};g.fill(c,14*L.corner,L.well);if(f>0)k.plate(c,L.hues[M[i].h].second,f,0,14);k.hin(M[i].t,34,mix(L.text,WHITE,f),{c.x+10,c.y+10,c.w-20,46},0);k.para(M[i].s,23,mix(L.mist,WHITE,f),{c.x+14,c.y+56,c.w-28,62},0);}
  g.ty=0;g.ga=1;}
inline void App::openModes(){ov=Ov::Modes;for(int i=0;i<4;i++)if(svc.mode==MODES[i])modeSel=i;sfx.tick("tab");capture();dirty=true;}
inline void navModes(const string&b,bool rep){if(b=="Left"&&app.modeSel)app.modeSel--,sfx.tick("move");else if(b=="Right"&&app.modeSel<3)app.modeSel++,sfx.tick("move");else if(rep)return;else if(b=="QAM"){app.modeSel=(app.modeSel+1)%4;sfx.tick("move");}else if(b=="A"){app.setMode(MODES[app.modeSel]);svc.send("rumble");sfx.tick("lever");}else if(b=="Y"&&app.replay)saveReplay();else if(b=="B"||b=="Menu"){sfx.tick("back");app.closeOv();}}
