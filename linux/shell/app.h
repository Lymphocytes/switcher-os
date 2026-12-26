// The app itself: which window is in front, which screens are open, and how buttons reach them.
#pragma once
#include "boot.h"
#include "sys.h"
#include "kit.h"
typedef vector<Row> Rows;

struct Scr { string title; ListState ls; virtual ~Scr(){} virtual void draw(Gfx&,Kit&,bool panel)=0; virtual void nav(const string&b,bool rep)=0; virtual void opened(){} virtual int every(){return 0;} virtual void poll(){} virtual bool raw(){return false;} virtual bool closing(){return true;} virtual void stick(int,int){} };
typedef std::shared_ptr<Scr> SP;

struct Keyboard {
  int r=1,c=0; bool shift=false,caps=false,sym=false; std::function<void(string)> put; std::function<void(string,int)> key; std::function<void()> done; string doneText="Done";
  struct K{string a,b;float w=1;int icon=0;};
  vector<vector<K>> rows()const{ if(sym)return{{{"1","1"},{"2","2"},{"3","3"},{"4","4"},{"5","5"},{"6","6"},{"7","7"},{"8","8"},{"9","9"},{"0","0"},{"\b","",1.6f,I_bksp}},{{"!","!"},{"@","@"},{"#","#"},{"$","$"},{"%","%"},{"^","^"},{"&","&"},{"*","*"},{"(","("},{")",")"},{"\n","",1.6f,I_check}},{{"-","-"},{"_","_"},{"=","="},{"+","+"},{"[","["},{"]","]"},{"{","{"},{"}","}"},{"\\","\\"},{"|","|"},{"\x1b","Esc",1.6f}},{{";",";"},{":",":"},{"'","'"},{"\"","\""},{"/","/"},{"?","?"},{"<","<"},{">",">"},{"`","`"},{"~","~"},{"\t","Tab",1.6f}},{{"\x01","abc",1.6f},{",",","},{" ","",4.43f},{".","."},{"\x02","",1,I_left},{"\x03","",1,I_right},{"\x04","Del",1.6f}}};
    return{{{"1","1"},{"2","2"},{"3","3"},{"4","4"},{"5","5"},{"6","6"},{"7","7"},{"8","8"},{"9","9"},{"0","0"},{"\b","",1.6f,I_bksp}},{{"q","Q"},{"w","W"},{"e","E"},{"r","R"},{"t","T"},{"y","Y"},{"u","U"},{"i","I"},{"o","O"},{"p","P"},{"\n","",1.6f,I_check}},{{"a","A"},{"s","S"},{"d","D"},{"f","F"},{"g","G"},{"h","H"},{"j","J"},{"k","K"},{"l","L"},{"'","\""},{"\x05","",1.6f,I_shift}},{{"z","Z"},{"x","X"},{"c","C"},{"v","V"},{"b","B"},{"n","N"},{"m","M"},{",","<"},{".",">"},{"/","?"},{"\x1b","Esc",1.6f}},{{"\x01","&123",1.6f},{"@","@"},{" ","",4.43f},{"-","_"},{"\x02","",1,I_left},{"\x03","",1,I_right},{".com",".com",1.6f}}};}
  static constexpr float U=132,G=10,HH=84; static constexpr float H=5*(HH+G)+112;
  void draw(Gfx&g,Kit&k,float y){float w=10*(U+G)+1.6f*U+G;float x0=(1920-w)/2+G/2;g.fill({x0-40,y,w+70,H+60},28*L.corner,L.panel);auto R=rows();bool up=shift||caps;float yy=y+28;
    for(int i=0;i<(int)R.size();i++){float x=x0;for(int j=0;j<(int)R[i].size();j++){auto&q=R[i][j];float kw=q.w*U+(q.w>1?(q.w-1)*G*.9f:0);float f=g.m.to("key"+std::to_string(i)+"_"+std::to_string(j),i==r&&j==c?1:0,110);Rect b{x,yy,kw,HH};g.hit(b.grow(G/2),[this,i,j](float){r=i;c=j;gPress("A");});g.fill(b,12*L.corner,q.w>1&&q.a!=" "?L.tile:L.key);bool lit=(q.a=="\x05"&&up);if(lit)g.fill(b,12*L.corner,L.goDeep);if(f>0)k.plate(b.grow(3*f),L.hues[Blue].second,f,0,12);
        Col ink=mix(L.text,WHITE,f);if(q.a=="\n"&&!q.b.size()){k.tin(doneText,26,true,ink,b.grow(-6),0);}else if(q.icon)k.pic(q.icon,36,ink,b.cx(),b.cy());else if(q.a==" ")k.tin("Space",25,false,mix(L.mist,WHITE,f),b,0);else{string s=q.w>1?q.b:up?q.b:q.a;k.tin(s,q.w>1?26:34,true,ink,b,0);}x+=kw+G;}yy+=HH+G;}
    if(gIn==In::Keys){k.promptsAt(x0,y+H-34,38,25,30,{{"A",doneText},{"B","Close"}});return;}   // typing on a real keyboard
    k.promptsAt(x0,y+H-34,38,25,30,{{"A","Type"},{"X","Delete"},{"Y","Space"},{"LB","Capital letters"},{"RB","Symbols"},{"Menu",doneText},{"B","Hide"}});}
  float cx(int i,int j){auto R=rows();float x=0;for(int q=0;q<j;q++)x+=R[i][q].w;return x+R[i][j].w/2;}
  void press(const string&s){if(s=="\b")key("Backspace",0);else if(s=="\n"){if(done)done();}else if(s=="\x1b")key("Esc",0);else if(s=="\t")key("Tab",0);else if(s=="\x01")sym=!sym;else if(s=="\x02")key("Left",0);else if(s=="\x03")key("Right",0);else if(s=="\x04")key("Delete",0);else if(s=="\x05"){if(shift){shift=false;caps=true;}else if(caps)caps=false;else shift=true;}else{put(s);shift=false;}}
  bool nav(const string&b){auto R=rows();if(b=="Up"||b=="Down"){float x=cx(r,c);r=(r+(b=="Up"?4:1))%5;int best=0;for(int j=0;j<(int)R[r].size();j++)if(std::fabs(cx(r,j)-x)<std::fabs(cx(r,best)-x))best=j;c=best;}else if(b=="Left")c=(c+(int)R[r].size()-1)%R[r].size();else if(b=="Right")c=(c+1)%R[r].size();
    else if(b=="A"){auto&q=R[r][c];bool up=shift||caps;press(q.w==1&&up?q.b:q.a);}else if(b=="X")press("\b");else if(b=="Y")press(" ");else if(b=="LB")press("\x05");else if(b=="RB")press("\x01");else if(b=="LT")press("\x02");else if(b=="RT")press("\x03");else if(b=="Menu")press("\n");else return false;return true;}
};

enum class Ov{None,Menu,Modes,Keys};
struct Toast{string text;int icon;Hue hue;Uint64 at;};

struct App {
  Gfx gm,go; Boot boot; bool booting=true,single=false,running=true; vector<SP> main; vector<SP> panel; SP home; Ov ov=Ov::None; Window front=0; vector<Window> order; Keyboard kb; vector<Toast> toasts; vector<Note> notes; int unread=0;
  Steam steam; vector<AppE> apps; Uint64 lastNav=0; string launching; Uint64 launchAt=0; string launchKey; bool captured=false; bool textOn=false; Uint64 clickAt=0,textAt=0; Window returnTo=0; int modeSel=0; string curKey; bool dnd=false; pid_t rec=0; bool replay=false; string recFile; float press=0; bool dirty=true; string wantShot; bool steamUp=false; bool away=false; string awayKey;   // simple graphics: another window is on top
  static Win* win(Window w){for(auto&x:wins.list)if(x.w==w)return &x;return nullptr;}
  static bool isSteam(const Win&w){string c=lower(w.cls);return c=="steam"||c=="steamwebhelper";}
  // ---- which program a window is, so it can have its own controller settings
  static string gameId(uint32_t pid){if(!pid)return"";string e=slurp("/proc/"+std::to_string(pid)+"/environ");for(string k:{string("SteamAppId="),string("SteamGameId=")}){size_t p=0;while((p=e.find(k,p))!=string::npos){if(p==0||e[p-1]=='\0'){string v=e.c_str()+p+k.size();if(!v.empty()&&v!="0"&&v!="769")return v;}p++;}}return"";}
  static string winId(uint32_t pid){if(!pid)return"";string e=slurp("/proc/"+std::to_string(pid)+"/environ"),k="SWITCHER_APP=";size_t p=e.rfind(k,0)==0?0:e.find('\0'+k);return p==string::npos?"":e.c_str()+p+(p?1:0)+k.size();}
  static string keyOf(const Win&w){if(string i=winId(w.pid);!i.empty())return"app:"+i;if(isSteam(w))return has(w.title,"Big Picture")?"app:steambig":"app:steam";string g=gameId(w.pid);return g.empty()?"app:"+lower(w.cls):"steam:"+g;}
  string nameOf(const string&k){if(!k.rfind("steam:",0)){for(auto&g:steam.games)if("steam:"+g.id==k)return g.name;return"this game";}if(k=="app:steam"||k=="app:steambig")return"Steam";if(k=="app:brave-browser")return"Web browser";for(auto&a:apps)if("app:"+lower(a.id)==k)return a.name;for(auto&w:wins.list)if(keyOf(w)==k&&!w.title.empty())return w.title;return k.size()>4?k.substr(4):"";}
  string defMode(const string&k){if(k=="app:switcher-bc250")return"xbox";if(k.empty()||!k.rfind("steam:",0)||k=="app:steambig")return conf.get<string>("mode","xbox");for(auto&a:apps)if(a.game&&lower(a.id)==k.substr(4))return conf.get<string>("mode","xbox");return"kbm";}
  string modeFor(const string&k){auto m=conf.get<json>("modes",json::object());return m.contains(k)&&m[k].is_string()?m[k].get<string>():defMode(k);}
  static string modeName(const string&m){return m=="ps"?"PlayStation":m=="kbm"?"Keyboard & mouse":m=="off"?"Steam Input":"Xbox";}
  static int modeIcon(const string&m){return m=="ps"?I_ps:m=="kbm"?I_keyboard:m=="off"?I_steam:I_pad;}
  void setMode(const string&m){string k=front?curKey:"";if(k.empty())conf.set("mode",m);else{auto o=conf.get<json>("modes",json::object());o[k]=m;conf.set("modes",o);}svc.send("mode "+m);svc.mode=m;}
  json profile(const string&k){auto p=conf.get<json>("profiles",json::object());if(!k.empty()&&p.contains(k))return p[k];return p.contains("all")?p["all"]:json::object();}
  // a program that isn't a game: the controller is the mouse there, whatever keys were picked for games
  bool pointerFor(const string&k){if(k.rfind("app:",0)||k=="app:steambig"||k=="app:switcher-bc250")return false;for(auto&a:apps)if(a.game&&lower(a.id)==k.substr(4))return false;return true;}
  void sendProfile(){string k=front||away?curKey:"";json p=profile(k);if(pointerFor(k)){auto o=conf.get<json>("profiles",json::object());if(!o.contains(k))p.erase("keys");p["pointer"]=true;}for(auto k:{"guide","players","vib","swap"})if(auto a=profile("");a.contains(k)&&!p.contains(k))p[k]=a[k];svc.send("profile "+p.dump());}
  void applyFront(){Win*w=win(front);curKey=w?keyOf(*w):away?awayKey:"";svc.send("mode "+modeFor(curKey));sendProfile();}
  void setFront(Window w){if(w){order.erase(std::remove(order.begin(),order.end(),w),order.end());order.push_back(w);}front=w;if(wins.gs)wins.front(w?w:mainXid);applyFront();capture();dirty=true;}
  Window mainXid=0,overXid=0;
  bool interactive()const{return ov!=Ov::None;}
  void capture(){bool want=(front==0&&!away)||interactive();if(want!=captured){captured=want;svc.send(want?"capture 1":"capture 0");}overlayProps();}
  uint32_t lastOpacity=9,lastFocus=9;
  void overlayProps(){if(single||!overXid)return;bool vis=ov!=Ov::None||panelIn>0.001f||(!toasts.empty()&&front);uint32_t o=vis?0xffffffffu:0,f=ov==Ov::Keys?2:ov!=Ov::None?1:0;if(o!=lastOpacity){lastOpacity=o;wins.put("_NET_WM_WINDOW_OPACITY",o,overXid);}if(f!=lastFocus){lastFocus=f;wins.put("STEAM_INPUT_FOCUS",f,overXid);}}
  float panelIn=0;
  // ---- screens
  vector<SP>& stack(){return ov==Ov::Menu?panel:main;}
  void push(SP s){auto&v=stack();gm.m.forget("in");(ov==Ov::Menu?go2():gm).m.forget("in");v.push_back(s);s->ls.key="s"+std::to_string(++serial);s->opened();dirty=true;}
  int serial=0; Gfx& go2(){return single?gm:go;}
  void full(SP s){Window f=front;if(ov==Ov::Menu)closeOv();if(f){returnTo=f;setFront(0);main.resize(1);}push(s);}
  void back(){auto&v=stack();if(v.size()>1){v.pop_back();(ov==Ov::Menu?go2():gm).m.forget("in");if(!v.empty())v.back()->opened();if(ov!=Ov::Menu&&v.size()==1&&returnTo){Window r=returnTo;returnTo=0;if(win(r))setFront(r);}}else if(ov==Ov::Menu)closeOv();dirty=true;}
  void goHome(){closeOv();returnTo=0;launching.clear();if(main.size()>1)main.resize(1);if(front)setFront(0);home->opened();dirty=true;}
  void openMenu(){ov=Ov::Menu;panel.resize(1);panel[0]->opened();svc.send("click");sfx.tick("tab");capture();dirty=true;}
  void openModes();
  void closeOv(){if(ov!=Ov::None){ov=Ov::None;capture();dirty=true;}}
  void openKeys(){ov=Ov::Keys;kb.r=2;kb.c=4;kb.shift=kb.caps=kb.sym=false;kb.doneText="Enter";kb.put=[](string s){typeKeys(s);};kb.key=[](string k,int m){svc.send("key "+k+" "+std::to_string(m));};kb.done=[]{svc.send("key Enter 0");};capture();dirty=true;}
  static void typeKeys(const string&s){static const string a="!@#$%^&*()",b="1234567890";static const std::map<char,std::pair<string,int>> m{{' ',{"Space",0}},{'-',{"Minus",0}},{'_',{"Minus",1}},{'=',{"Equal",0}},{'+',{"Equal",1}},{'[',{"BracketLeft",0}},{']',{"BracketRight",0}},{'{',{"BracketLeft",1}},{'}',{"BracketRight",1}},{'\\',{"Backslash",0}},{'|',{"Backslash",1}},{';',{"Semicolon",0}},{':',{"Semicolon",1}},{'\'',{"Quote",0}},{'"',{"Quote",1}},{',',{"Comma",0}},{'<',{"Comma",1}},{'.',{"Dot",0}},{'>',{"Dot",1}},{'/',{"Slash",0}},{'?',{"Slash",1}},{'`',{"Grave",0}},{'~',{"Grave",1}}};
    for(char c:s){string k;int f=0;size_t p;if(isalpha((unsigned char)c)){k=string(1,(char)toupper(c));f=isupper((unsigned char)c)?1:0;}else if(isdigit((unsigned char)c))k=string(1,c);else if((p=a.find(c))!=string::npos){k=string(1,b[p]);f=1;}else if(auto i=m.find(c);i!=m.end()){k=i->second.first;f=i->second.second;}if(!k.empty())svc.send("key "+k+" "+std::to_string(f));}}
  void toast(const string&t,int icon=I_info,Hue h=Blue){if(!toasts.empty()&&toasts.back().text==t){toasts.back().at=SDL_GetTicks();return;}toasts.push_back({t,icon,h,SDL_GetTicks()});if(toasts.size()>1)toasts.erase(toasts.begin());overlayProps();dirty=true;}
  void note(Note n){notes.insert(notes.begin(),n);if(notes.size()>40)notes.pop_back();unread++;if(!dnd)toast(n.title.empty()?n.text:n.title,n.bad?I_warn:I_bell,Amber);dirty=true;}
  void start(string name,string cmd,string key="",string dir="");   // by value: the screen that asked is gone by the time these are used
  void refreshGames(){std::thread([]{auto s=std::make_shared<Steam>(Steam::scan());auto a=std::make_shared<vector<AppE>>(scanApps());post([s,a]{gotGames(*s,*a);});}).detach();}
  static void gotGames(const Steam&,const vector<AppE>&);
};
extern App app;
