// What the shell knows about the PC: settings file, games, apps, windows, sound, network, controller service.
#pragma once
#include "gfx.h"
#include <X11/Xlib.h>
#include <X11/Xatom.h>
#include <X11/Xutil.h>
#undef None
#undef Success
#undef Bool
#undef Status
#undef Always
#undef KeyPress
#include <atomic>
#include <chrono>
#include <dirent.h>
#include <fcntl.h>
#include <filesystem>
#include <fstream>
#include <nlohmann/json.hpp>
#include <poll.h>
#include <signal.h>
#include <spawn.h>
#include <regex>
#include <sstream>
#include <sys/socket.h>
#include <sys/stat.h>
#include <sys/un.h>
#include <sys/wait.h>
#include <systemd/sd-bus.h>
#include <unistd.h>
using json=nlohmann::json; namespace fs=std::filesystem;
extern char**environ;
inline string env(const char*k,const string&d=""){const char*v=getenv(k);return v&&*v?v:d;}
inline string HOME=env("HOME","/root");
inline string slurp(const string&p){std::ifstream f(p,std::ios::binary);std::stringstream s;s<<f.rdbuf();return s.str();}
inline string trim(string s){while(!s.empty()&&isspace((unsigned char)s.back()))s.pop_back();size_t i=0;while(i<s.size()&&isspace((unsigned char)s[i]))i++;return s.substr(i);}
inline vector<string> lines(const string&s){vector<string> v;std::stringstream ss(s);string l;while(std::getline(ss,l))v.push_back(l);return v;}
inline vector<string> split(const string&s,char c){vector<string> v;string x;for(char q:s)if(q==c){v.push_back(x);x.clear();}else x+=q;v.push_back(x);return v;}
inline string lower(string s){for(auto&c:s)c=(char)tolower((unsigned char)c);return s;}
inline bool has(const string&s,const string&q){return s.find(q)!=string::npos;}
inline string fmt(const char*f,...){char b[512];va_list a;va_start(a,f);vsnprintf(b,sizeof b,f,a);va_end(a);return b;}

// ---- running things
typedef std::function<void(string,int)> Done;
inline void run(vector<string> argv,Done cb=nullptr){std::thread([argv=std::move(argv),cb]{int p[2];if(pipe2(p,O_CLOEXEC))return;posix_spawn_file_actions_t fa;posix_spawn_file_actions_init(&fa);posix_spawn_file_actions_addopen(&fa,0,"/dev/null",O_RDONLY,0);posix_spawn_file_actions_adddup2(&fa,p[1],1);posix_spawn_file_actions_adddup2(&fa,p[1],2);
  vector<char*> av;for(auto&a:argv)av.push_back((char*)a.c_str());av.push_back(nullptr);vector<char*> ev;for(char**e=environ;*e;e++)if(strncmp(*e,"LC_ALL=",7))ev.push_back(*e);ev.push_back((char*)"LC_ALL=C.UTF-8");ev.push_back(nullptr);
  pid_t pid;int rc=posix_spawnp(&pid,av[0],&fa,nullptr,av.data(),ev.data());posix_spawn_file_actions_destroy(&fa);close(p[1]);string out;if(rc==0){char b[8192];ssize_t n;while((n=read(p[0],b,sizeof b))>0)out.append(b,n);int st=0;while(waitpid(pid,&st,0)<0&&errno==EINTR){}rc=WIFEXITED(st)?WEXITSTATUS(st):128;}else rc=127;close(p[0]);if(cb)post([cb,out,rc]{cb(out,rc);});}).detach();}
// The same, but line by line while it runs. Gives the process number, so it can be stopped.
inline pid_t stream(vector<string> argv,std::function<void(string)> ln,std::function<void(int)> end){int p[2];if(pipe2(p,O_CLOEXEC))return 0;vector<char*> av;for(auto&a:argv)av.push_back((char*)a.c_str());av.push_back(nullptr);pid_t pid=fork();if(pid==0){setpgid(0,0);int n=open("/dev/null",O_RDONLY);dup2(n,0);dup2(p[1],1);dup2(p[1],2);signal(SIGCHLD,SIG_DFL);execvp(av[0],av.data());_exit(127);}close(p[1]);if(pid<0){close(p[0]);return 0;}
  std::thread([=]{string b;char c[4096];ssize_t n;while((n=read(p[0],c,sizeof c))>0){b.append(c,n);size_t e;while((e=b.find('\n'))!=string::npos){string l=b.substr(0,e);b.erase(0,e+1);post([ln,l]{ln(l);});}}close(p[0]);int st=0;while(waitpid(pid,&st,0)<0&&errno==EINTR){}int rc=WIFEXITED(st)?WEXITSTATUS(st):128;post([end,rc]{end(rc);});}).detach();return pid;}
// Starts an app that lives on its own.
inline pid_t launch(const string&cmd,const string&dir=""){pid_t p=fork();if(p==0){setsid();if(fork()>0)_exit(0);if(!dir.empty())(void)!chdir(dir.c_str());else (void)!chdir(HOME.c_str());int n=open("/dev/null",O_RDWR);dup2(n,0);string log=env("XDG_RUNTIME_DIR","/tmp")+"/switcher-app.log";int l=open(log.c_str(),O_WRONLY|O_CREAT|O_TRUNC,0600);dup2(l,1);dup2(l,2);for(int i=3;i<256;i++)close(i);signal(SIGCHLD,SIG_DFL);execl("/bin/sh","sh","-c",cmd.c_str(),nullptr);_exit(127);}if(p>0)waitpid(p,nullptr,0);return p;}
inline string quote(const string&s){string o="'";for(char c:s)if(c=='\'')o+="'\\''";else o+=c;return o+"'";}
inline bool have(const string&prog){for(auto&d:split(env("PATH","/usr/bin"),':'))if(access((d+"/"+prog).c_str(),X_OK)==0)return true;return false;}

// ---- settings file
struct Conf { json j=json::object(); string path=env("XDG_CONFIG_HOME",HOME+"/.config")+"/switcher-os/config.json"; bool first=false;
  void load(){first=!fs::exists(path);j=json::parse(slurp(path),nullptr,false);if(!j.is_object())j=json::object();}
  void save(){std::error_code e;fs::create_directories(fs::path(path).parent_path(),e);string t=path+".new";{std::ofstream f(t);f<<j.dump(1);if(!f.good())return;}fs::rename(t,path,e);}
  template<class T> T get(const string&k,T d){if(j.contains(k))try{return j[k].get<T>();}catch(...){}return d;}
  template<class T> void set(const string&k,T v){j[k]=v;save();} };
inline Conf conf;

// ---- Valve's text files
struct Vdf { std::map<string,Vdf> kids; string v; const Vdf&at(const string&k)const{static Vdf none;auto i=kids.find(lower(k));return i==kids.end()?none:i->second;}
  static Vdf parse(const string&s){size_t i=0;Vdf r;body(s,i,r,0);return r;}
  static bool tok(const string&s,size_t&i,string&o){for(;;){while(i<s.size()&&isspace((unsigned char)s[i]))i++;if(i+1<s.size()&&s[i]=='/'&&s[i+1]=='/'){while(i<s.size()&&s[i]!='\n')i++;continue;}break;}if(i>=s.size())return false;o.clear();if(s[i]=='"'){i++;while(i<s.size()&&s[i]!='"'){if(s[i]=='\\'&&i+1<s.size())i++;o+=s[i++];}i++;return true;}if(s[i]=='{'||s[i]=='}'){o=string("\1")+s[i++];return true;}while(i<s.size()&&!isspace((unsigned char)s[i])&&s[i]!='{'&&s[i]!='}')o+=s[i++];return true;}
  static void body(const string&s,size_t&i,Vdf&r,int d){string k,v;while(d<64&&tok(s,i,k)){if(k=="\1}")return;if(!tok(s,i,v))return;auto&q=r.kids[lower(k)];if(v=="\1{")body(s,i,q,d+1);else q.v=v;}} };

struct Game { string id,name,cover,hero,logo,dir; int64_t last=0; int mins=0; double size=0; bool updating=false; };
struct AppE { string id,name,comment,exec,icon,dir; bool term=false; bool game=false; };
struct Win { Window w=0; uint32_t appid=0,pid=0; string title,cls; };

struct Steam { vector<Game> games; string user="Player 1"; string root;
  static string find(const string&dir,const string&n,int depth=2){std::error_code e;if(fs::exists(dir+"/"+n,e))return dir+"/"+n;if(depth>0)for(auto&d:fs::directory_iterator(dir,e))if(d.is_directory(e)){auto r=find(d.path(),n,depth-1);if(!r.empty())return r;}return "";}
  static Steam scan(){Steam s;for(auto r:{HOME+"/.local/share/Steam",HOME+"/.steam/steam",HOME+"/.steam/root"})if(fs::exists(r+"/steamapps")||fs::exists(r+"/config")){s.root=r;break;}if(s.root.empty())return s;
    auto lu=Vdf::parse(slurp(s.root+"/config/loginusers.vdf")).at("users");string recent;for(auto&[id,u]:lu.kids)if(u.at("mostrecent").v=="1"||s.user=="Player 1"){if(!u.at("personaname").v.empty())s.user=u.at("personaname").v;recent=id;}
    vector<string> libs{s.root};auto lf=Vdf::parse(slurp(s.root+"/steamapps/libraryfolders.vdf")).at("libraryfolders");for(auto&[k,l]:lf.kids)if(!l.at("path").v.empty()&&l.at("path").v!=s.root)libs.push_back(l.at("path").v);
    std::map<string,std::pair<int64_t,int>> play;std::error_code e;for(auto&u:fs::directory_iterator(s.root+"/userdata",e)){auto apps=Vdf::parse(slurp(u.path().string()+"/config/localconfig.vdf")).at("userlocalconfigstore").at("software").at("valve").at("steam").at("apps");for(auto&[id,a]:apps.kids){auto&p=play[id];p.first=std::max(p.first,(int64_t)atoll(a.at("lastplayed").v.c_str()));p.second=std::max(p.second,atoi(a.at("playtime").v.c_str()));}}
    std::set<string> seen;for(auto&l:libs)for(auto&f:fs::directory_iterator(l+"/steamapps",e)){string n=f.path().filename();if(n.rfind("appmanifest_",0)||f.path().extension()!=".acf")continue;auto a=Vdf::parse(slurp(f.path())).at("appstate");Game g;g.id=a.at("appid").v;g.name=a.at("name").v;
      if(g.id.empty()||g.name.empty()||!seen.insert(g.id).second)continue;if(!g.name.rfind("Proton",0)||!g.name.rfind("Steam Linux Runtime",0)||!g.name.rfind("Steamworks Common",0)||g.name=="Steam Controller Configs"||g.name=="SteamVR")continue;
      int fl=atoi(a.at("stateflags").v.c_str());g.updating=!(fl&4)||(fl&(2|256|512|1024));if(!(fl&4)&&a.at("bytesdownloaded").v.empty()&&fl!=1026&&fl!=1030)continue;g.size=atof(a.at("sizeondisk").v.c_str());g.dir=l+"/steamapps/common/"+a.at("installdir").v;if(play.count(g.id)){g.last=play[g.id].first;g.mins=play[g.id].second;}g.last=std::max(g.last,(int64_t)atoll(a.at("lastplayed").v.c_str()));
      string lc=s.root+"/appcache/librarycache";auto art=[&](const char*x){string r=find(lc+"/"+g.id,x);if(r.empty()&&fs::exists(lc+"/"+g.id+"_"+x))r=lc+"/"+g.id+"_"+x;return r;};g.cover=art("library_600x900.jpg");if(g.cover.empty())g.cover=art("library_capsule.jpg");g.hero=art("library_hero.jpg");g.logo=art("logo.png");s.games.push_back(g);}
    std::sort(s.games.begin(),s.games.end(),[](auto&a,auto&b){return a.last!=b.last?a.last>b.last:lower(a.name)<lower(b.name);});return s;} };

inline string iconFile(const string&n){if(n.empty())return"";if(n[0]=='/')return fs::exists(n)&&!has(n,".svgz")?n:"";for(string b:{HOME+"/.local/share/icons/hicolor",string("/usr/share/icons/hicolor"),HOME+"/.local/share/flatpak/exports/share/icons/hicolor",string("/var/lib/flatpak/exports/share/icons/hicolor")}){for(auto s:{"256x256","512x512","128x128","192x192","96x96","64x64","48x48"})if(string p=b+"/"+s+"/apps/"+n+".png";fs::exists(p))return p;if(string p=b+"/scalable/apps/"+n+".svg";fs::exists(p))return p;}for(auto x:{".png",".svg"})if(string p="/usr/share/pixmaps/"+n+x;fs::exists(p))return p;return"";}
inline vector<AppE> scanApps(){std::map<string,AppE> m;for(string d:{HOME+"/.local/share/applications",HOME+"/.local/share/flatpak/exports/share/applications",string("/var/lib/flatpak/exports/share/applications"),string("/usr/local/share/applications"),string("/usr/share/applications")}){std::error_code e;for(auto&f:fs::directory_iterator(d,e)){if(f.path().extension()!=".desktop")continue;AppE a;a.id=f.path().stem();if(m.count(a.id))continue;bool in=false,hide=false;string type;for(auto&l:lines(slurp(f.path()))){if(l[0]=='['){in=l.rfind("[Desktop Entry]",0)==0;continue;}if(!in)continue;auto q=l.find('=');if(q==string::npos)continue;string k=l.substr(0,q),v=trim(l.substr(q+1));if(k=="Name")a.name=v;else if(k=="Comment")a.comment=v;else if(k=="Exec")a.exec=v;else if(k=="Icon")a.icon=v;else if(k=="Path")a.dir=v;else if(k=="Terminal")a.term=v=="true";else if(k=="Type")type=v;else if((k=="NoDisplay"||k=="Hidden")&&v=="true")hide=true;else if(k=="Categories")a.game=has(v,"Game");}
      if(hide||type!="Application"||a.name.empty()||a.exec.empty()||a.term){m[a.id].name="";continue;}string x;for(size_t i=0;i<a.exec.size();i++)if(a.exec[i]=='%'&&i+1<a.exec.size()){i++;if(a.exec[i]=='%')x+='%';}else x+=a.exec[i];a.exec=x;a.icon=iconFile(a.icon);m[a.id]=a;}}
  vector<AppE> v;static const std::set<string> no{"steam","brave-browser","mpv","switcher-os","switcher-bc250","switch-mode","switch-mode-return","switch-mode-setup","switcher-win","switcher-desktop-first","wine","wine-notepad","wine-winecfg","wine-regedit","winetricks","umu-launcher","umu","avahi-discover","bssh","bvnc","xdvi","cmake-gui","qv4l2","qvidcap","lstopo","org.kde.kdeconnect.app"};for(auto&[k,a]:m)if(!a.name.empty()&&!no.count(k))v.push_back(a);std::sort(v.begin(),v.end(),[](auto&a,auto&b){return lower(a.name)<lower(b.name);});return v;}

// ---- the controller service
struct Pad{string kind,name,conn;int battery=-1;bool charging=false,active=false;};
struct Service { int fd=-1; std::mutex m; string mode="xbox"; vector<Pad> pads; bool up=false; std::function<void(string)> onLine; std::map<string,std::pair<std::function<void(string)>,std::function<void(int)>>> jobs; int jobN=0; string hello,pre="j";
  void send(const string&s){std::lock_guard l(m);if(fd>=0){string q=s+"\n";if(::send(fd,q.data(),q.size(),MSG_NOSIGNAL)<0){}}}
  void start(){std::thread([this]{string path=env("SWITCHERD_SOCK","/run/switcherd/sock");for(;;){int s=socket(AF_UNIX,SOCK_STREAM|SOCK_CLOEXEC,0);sockaddr_un a{};a.sun_family=AF_UNIX;strncpy(a.sun_path,path.c_str(),sizeof a.sun_path-1);if(connect(s,(sockaddr*)&a,sizeof a)){close(s);sleep(1);continue;}
      {std::lock_guard l(m);fd=s;}post([this]{up=true;onLine("connected");});string buf;char b[4096];ssize_t n;while((n=read(s,b,sizeof b))>0||(n<0&&errno==EINTR)){if(n<0)continue;buf.append(b,n);size_t e;while((e=buf.find('\n'))!=string::npos){string l=buf.substr(0,e);buf.erase(0,e+1);post([this,l]{line(l);});}}
      {std::lock_guard l(m);fd=-1;}close(s);post([this]{up=false;pads.clear();onLine("lost");});sleep(1);}}).detach();}
  void line(const string&l){if(!l.rfind("status ",0)){json j=json::parse(l.substr(7),nullptr,false);if(j.is_object()){mode=j.value("mode",mode);pads.clear();for(auto&p:j["pads"])pads.push_back({p.value("kind",""),p.value("name",""),p.value("conn",""),p.value("battery",-1),p.value("charging",false),p.value("active",false)});}onLine("status");return;}
    if(!l.rfind("job ",0)||!l.rfind("jobend ",0)){auto v=split(l,' ');bool end=v[0]=="jobend";if(v.size()<3)return;auto i=jobs.find(v[1]);if(i==jobs.end())return;if(end){auto f=i->second.second;jobs.erase(i);if(f)f(atoi(v[2].c_str()));}else if(i->second.first)i->second.first(l.substr(5+v[1].size()));return;}
    onLine(l);}
  string job(const vector<string>&a,std::function<void(string)> ln,std::function<void(int)> end){string id=pre+std::to_string(++jobN);if(!up){if(end)post([end]{end(126);});return id;}jobs[id]={ln,end};send("job "+id+" "+json(a).dump());return id;}
  const Pad* active()const{for(auto&p:pads)if(p.active)return &p;return pads.empty()?nullptr:&pads[0];} };
inline Service svc;

// ---- windows (gamescope puts the list and the controls on the root window)
struct Wins { Display*d=nullptr; Window root=0; bool gs=false; vector<Win> list; std::function<void()> changed; std::map<Window,bool> known;
  Atom A(const char*n){return XInternAtom(d,n,False);}
  void put(const char*a,uint32_t v,Window w=0){if(!d)return;unsigned long x=v;XChangeProperty(d,w?w:root,A(a),XA_CARDINAL,32,PropModeReplace,(unsigned char*)&x,1);XFlush(d);}
  void putv(const char*a,const vector<uint32_t>&v){if(!d)return;vector<unsigned long> x(v.begin(),v.end());XChangeProperty(d,root,A(a),XA_CARDINAL,32,PropModeReplace,(unsigned char*)x.data(),(int)x.size());XFlush(d);}
  void del(const char*a){if(d){XDeleteProperty(d,root,A(a));XFlush(d);}}
  static vector<uint32_t> getv(Display*d,Window w,const char*a){Atom t;int f;unsigned long n=0,l;unsigned char*p=nullptr;vector<uint32_t> v;if(XGetWindowProperty(d,w,XInternAtom(d,a,False),0,4096,False,AnyPropertyType,&t,&f,&n,&l,&p)==0&&p){if(f==32)for(unsigned long i=0;i<n;i++)v.push_back((uint32_t)((unsigned long*)p)[i]);XFree(p);}return v;}
  uint32_t get(const char*a,uint32_t def=0){if(!d)return def;auto v=getv(d,root,a);return v.empty()?def:v[0];}
  static string title(Display*d,Window w){Atom t;int f;unsigned long n,l;unsigned char*p=nullptr;string s;if(XGetWindowProperty(d,w,XInternAtom(d,"_NET_WM_NAME",False),0,512,False,AnyPropertyType,&t,&f,&n,&l,&p)==0&&p){s=(char*)p;XFree(p);}if(s.empty()){char*c=nullptr;if(XFetchName(d,w,&c)&&c){s=c;XFree(c);}}return s;}
  void front(Window w){put("GAMESCOPECTRL_BASELAYER_WINDOW",(uint32_t)w);}
  void close(const Win&w){if(!d)return;XEvent e{};e.xclient.type=ClientMessage;e.xclient.window=w.w;e.xclient.message_type=A("WM_PROTOCOLS");e.xclient.format=32;e.xclient.data.l[0]=(long)A("WM_DELETE_WINDOW");e.xclient.data.l[1]=CurrentTime;XSendEvent(d,w.w,False,NoEventMask,&e);XFlush(d);}
  void start(){d=XOpenDisplay(nullptr);if(!d)return;root=DefaultRootWindow(d);gs=!getv(d,root,"GAMESCOPE_XWAYLAND_SERVER_ID").empty()||!env("GAMESCOPE_WAYLAND_DISPLAY").empty();
    std::thread([this]{Display*q=XOpenDisplay(nullptr);if(!q)return;Window r=DefaultRootWindow(q);Atom fw=XInternAtom(q,"GAMESCOPE_FOCUSABLE_WINDOWS",False);XSelectInput(q,r,PropertyChangeMask);pid_t me=getpid();bool go=true;
      for(;;){if(go){go=false;auto v=getv(q,r,"GAMESCOPE_FOCUSABLE_WINDOWS");vector<Win> n;for(size_t i=0;i+2<v.size();i+=3){Win w;w.w=v[i];w.appid=v[i+1];w.pid=v[i+2];if((pid_t)w.pid==me)continue;w.title=title(q,w.w);XClassHint c{};if(XGetClassHint(q,w.w,&c)){if(c.res_class)w.cls=c.res_class;XFree(c.res_name);XFree(c.res_class);}n.push_back(w);}post([this,n]{list=n;if(changed)changed();});}
        XEvent e;XNextEvent(q,&e);if(e.type==PropertyNotify&&e.xproperty.atom==fw)go=true;while(XPending(q)){XNextEvent(q,&e);if(e.type==PropertyNotify&&e.xproperty.atom==fw)go=true;}}}).detach();}
};
inline Wins wins;

// ---- sound, network, Bluetooth, media: read in the background
struct Net{string ssid;int sig=0;bool lock=false,on=false;}; struct BtDev{string mac,name;bool on=false,paired=false;}; struct Snd{string id,name;bool def=false;};
struct State { float vol=0;bool muted=false,micMuted=false;vector<Snd> outs,ins; bool wifiHw=false,wifi=false,wired=false,online=false;string net,inet;/* what is wrong when there is a connection but no internet */vector<Net> nets;bool scanning=false; bool btHw=false,bt=false,btScan=false;vector<BtDev> bts; string song,artist;bool playing=false,player=false; bool live=fs::exists("/run/archiso"); bool bc=getenv("SWITCHER_TEST")?getenv("SWITCHER_BC")!=nullptr:system("/usr/lib/switcher-os/is-bc250")==0; static bool bcApp(){return access("/usr/lib/switcher-bc250/switcher-bc250",X_OK)==0||getenv("SWITCHER_BC");} float cpu=0,mem=0,memT=1,gpu=-1;int temp=-1,watts=-1;float disk=0,diskT=1; vector<std::pair<int,int>> modes;vector<int> hz; int batt=-1;bool battCharge=false;string host;
  void sound(){run({"wpctl","get-volume","@DEFAULT_AUDIO_SINK@"},[this](string o,int rc){if(rc==0&&o.size()>8){vol=(float)atof(o.c_str()+8);muted=has(o,"MUTED");}});run({"wpctl","get-volume","@DEFAULT_AUDIO_SOURCE@"},[this](string o,int rc){if(rc==0)micMuted=has(o,"MUTED");});}
  static vector<Snd> parse(const string&o,const string&def,bool in){vector<Snd> v;json j=json::parse(o,nullptr,false);if(j.is_array())for(auto&s:j){Snd q{s.value("name",""),s.value("description",""),false};if(in&&has(q.id,".monitor"))continue;q.def=q.id==def;v.push_back(q);}return v;}
  void soundDevs(){run({"sh","-c","pactl get-default-sink;pactl get-default-source;pactl -f json list sinks 2>/dev/null|tr -d '\\n';echo;pactl -f json list sources 2>/dev/null|tr -d '\\n'"},[this](string o,int){auto l=lines(o);if(l.size()>=3)outs=parse(l[2],trim(l[0]),false);if(l.size()>=4)ins=parse(l[3],trim(l[1]),true);});}
  void network(bool scan=false){run({"nmcli","-t","-f","TYPE,STATE,CONNECTION","dev"},[this](string o,int rc){if(rc)return;wifiHw=wired=online=false;net.clear();for(auto&l:lines(o)){auto v=split(l,':');if(v.size()<3)continue;if(v[0]=="wifi")wifiHw=true;if(!v[1].rfind("connected",0)&&(v[0]=="wifi"||v[0]=="ethernet")){online=true;if(v[0]=="ethernet")wired=true;if(net.empty()||v[0]=="ethernet")net=v[0]=="ethernet"?"Cable":v[2];}}});
    run({"nmcli","-t","-g","CONNECTIVITY","general"},[this](string o,int rc){inet=rc?"":has(o,"limited")||has(o,"none")?"Connected, but no internet":has(o,"portal")?"This network wants you to sign in":"";});
    run({"nmcli","radio","wifi"},[this](string o,int){wifi=has(o,"enabled");});if(scan)scanning=true;run({"nmcli","-t","-f","IN-USE,SIGNAL,SECURITY,SSID","dev","wifi","list","--rescan",scan?"yes":"no"},[this,scan](string o,int rc){if(scan)scanning=false;if(rc)return;std::map<string,Net> m;for(auto&l:lines(o)){string s=l;auto a=s.find(':');auto b=s.find(':',a+1);auto c=s.find(':',b+1);if(c==string::npos)continue;Net n;n.on=s[0]=='*';n.sig=atoi(s.substr(a+1).c_str());n.lock=c>b+1&&s.substr(b+1,c-b-1)!="--";for(size_t i=c+1;i<s.size();i++)if(s[i]!='\\'||(i+1<s.size()&&s[i+1]=='\\'&&++i))n.ssid+=s[i];if(n.ssid.empty())continue;auto&q=m[n.ssid];if(q.ssid.empty()||n.on||(!q.on&&n.sig>q.sig))q=n;}nets.clear();for(auto&[k,n]:m)nets.push_back(n);std::sort(nets.begin(),nets.end(),[](auto&a,auto&b){return a.on!=b.on?a.on:a.sig>b.sig;});});}
  void blue(){run({"sh","-c","timeout 3 bluetoothctl show;echo ---;timeout 3 bluetoothctl devices;echo ---;timeout 3 bluetoothctl devices Paired;echo ---;timeout 3 bluetoothctl devices Connected"},[this](string o,int){btHw=has(o,"Controller ");bt=has(o,"Powered: yes");int s=0;std::map<string,BtDev> m;for(auto&l:lines(o)){if(l=="---"){s++;continue;}if(l.rfind("Device ",0)||l.size()<25)continue;string mac=l.substr(7,17),n=l.substr(25);if(s==1){string t=n;std::replace(t.begin(),t.end(),'-',':');if(t==mac)continue;m[mac]={mac,n};}else if(s==2&&m.count(mac))m[mac].paired=true;else if(s==3&&m.count(mac))m[mac].on=true;}bts.clear();for(auto&[k,b]:m)bts.push_back(b);std::sort(bts.begin(),bts.end(),[](auto&a,auto&b){return a.on!=b.on?a.on:a.paired!=b.paired?a.paired:a.name<b.name;});});}
  void media(){run({"playerctl","metadata","--format","{{status}}\t{{title}}\t{{artist}}"},[this](string o,int rc){player=rc==0;auto v=split(trim(o),'\t');if(player&&v.size()>=2){playing=v[0]=="Playing";song=v[1];artist=v.size()>2?v[2]:"";}});}
  void stats(){static uint64_t pt=0,pi=0;uint64_t v[8]={};sscanf(slurp("/proc/stat").c_str(),"cpu %lu %lu %lu %lu %lu %lu %lu %lu",&v[0],&v[1],&v[2],&v[3],&v[4],&v[5],&v[6],&v[7]);uint64_t t=0;for(auto x:v)t+=x;uint64_t i=v[3]+v[4];if(t>pt&&pt)cpu=1-(float)(i-pi)/(t-pt);pt=t;pi=i;auto mi=slurp("/proc/meminfo");auto kb=[&](const char*k){auto p=mi.find(k);return p==string::npos?0.f:(float)atof(mi.c_str()+p+strlen(k))/1048576;};memT=kb("MemTotal:");mem=memT-kb("MemAvailable:");
    gpu=-1;temp=watts=-1;std::error_code e;for(auto&c:fs::directory_iterator("/sys/class/drm",e)){string p=c.path().string()+"/device";if(has(c.path().filename().string(),"-")||!fs::exists(p+"/gpu_busy_percent"))continue;gpu=(float)atof(slurp(p+"/gpu_busy_percent").c_str())/100;for(auto&h:fs::directory_iterator(p+"/hwmon",e)){string q=h.path();string x=slurp(q+"/temp1_input");if(!x.empty())temp=atoi(x.c_str())/1000;x=slurp(q+"/power1_average");if(x.empty())x=slurp(q+"/power1_input");if(!x.empty())watts=atoi(x.c_str())/1000000;}break;}
    auto s=fs::space(HOME,e);diskT=(float)(s.capacity/1e9);disk=diskT-(float)(s.available/1e9);}
  void battery(){batt=-1;std::error_code e;for(auto&d:fs::directory_iterator("/sys/class/power_supply",e)){string p=d.path();if(trim(slurp(p+"/type"))=="Battery"&&trim(slurp(p+"/scope"))!="Device"){batt=atoi(slurp(p+"/capacity").c_str());battCharge=trim(slurp(p+"/status"))!="Discharging";}}}
  void screen(){modes.clear();std::error_code e;for(auto&c:fs::directory_iterator("/sys/class/drm",e)){string p=c.path();if(trim(slurp(p+"/status"))!="connected")continue;for(auto&l:lines(slurp(p+"/modes"))){int w=0,h=0;if(sscanf(l.c_str(),"%dx%d",&w,&h)==2&&h>=600&&std::find(modes.begin(),modes.end(),std::pair{w,h})==modes.end())modes.push_back({w,h});}if(!modes.empty())break;}}
};
inline State st;

// ---- sounds, made here (no files). The sound device is let go when nothing plays, so it can sleep.
struct Sfx { SDL_AudioStream*s=nullptr; Uint64 end=0; bool on=true; static constexpr int R=32000;
  void play(const vector<float>&v){if(!on||v.empty())return;if(!s){SDL_AudioSpec a{SDL_AUDIO_F32,1,R};s=SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK,&a,nullptr,nullptr);if(!s){on=false;return;}SDL_ResumeAudioStreamDevice(s);}SDL_PutAudioStreamData(s,v.data(),(int)(v.size()*4));end=std::max(end,SDL_GetTicks())+v.size()*1000/R;}
  void idle(){if(s&&SDL_GetTicks()>end+3000){SDL_DestroyAudioStream(s);s=nullptr;}}
  static vector<float> tone(float f1,float f2,float len,float vol,float noise=0){vector<float> v((size_t)(len*R));double ph=0;for(size_t i=0;i<v.size();i++){float t=(float)i/R,k=t/len;ph+=2*M_PI*lerp(f1,f2,k)/R;v[i]=(float)(std::sin(ph)*(1-noise)+((rand()%2000)/1000.0-1)*noise)*std::exp(-t*7/len)*std::min(1.f,t*900)*vol;}return v;}
  void tick(const string&k){if(k=="move")play(tone(1300,1100,.035f,.10f));else if(k=="ok")play(tone(620,940,.09f,.16f));else if(k=="back")play(tone(700,430,.09f,.13f));else if(k=="tab")play(tone(900,1000,.05f,.11f));else if(k=="lever")play(tone(240,120,.09f,.3f,.35f));else if(k=="bad")play(tone(200,170,.14f,.2f));}
  void boot(){size_t n=(size_t)(R*2.6);vector<float> d(n);for(size_t i=0;i<n;i++){double t=(double)i/R,v=0;for(int k=0;k<4;k++){double c=t-k*.15-.05;if(c<0)continue;v+=(std::sin(2*M_PI*(1500+130*k)*c)*.5+((rand()%2000)/1000.0-1)*.6)*std::exp(-c*190)*.5+std::sin(2*M_PI*190*c)*std::exp(-c*60)*.35;}double h=t-.85;if(h>0){double e=std::min(1.0,h/.7)*std::exp(-std::max(0.0,h-.7)*2.6);v+=(std::sin(2*M_PI*110*h)+.6*std::sin(2*M_PI*165*h)+.35*std::sin(2*M_PI*220*h+std::sin(h*5)))*e*.2;}d[i]=(float)std::clamp(v*.6,-1.0,1.0);}play(d);}
};
inline Sfx sfx;

// ---- notifications from other programs, and "a text box was picked" from the input module
struct Note{string app,title,text;time_t at;bool bad=false;};
struct Bus { std::function<void(Note)> got; uint32_t n=0;
  static int notify(sd_bus_message*m,void*u,sd_bus_error*){auto*b=(Bus*)u;const char*app,*icon,*sum,*body;uint32_t rep;int r=sd_bus_message_read(m,"susss",&app,&rep,&icon,&sum,&body);if(r<0)return r;Note q{app,sum,body,time(nullptr)};string t;bool in=false;for(char c:q.text)if(c=='<')in=true;else if(c=='>')in=false;else if(!in)t+=c;q.text=t;post([b,q]{b->got(q);});return sd_bus_reply_method_return(m,"u",rep?rep:++b->n);}
  static int caps(sd_bus_message*m,void*,sd_bus_error*){return sd_bus_reply_method_return(m,"as",1,"body");}
  static int info(sd_bus_message*m,void*,sd_bus_error*){return sd_bus_reply_method_return(m,"ssss","Switcher OS","Switcher OS","1.0","1.2");}
  static int close(sd_bus_message*m,void*,sd_bus_error*){return sd_bus_reply_method_return(m,"");}
  void start(){std::thread([this]{static const sd_bus_vtable vt[]={SD_BUS_VTABLE_START(0),SD_BUS_METHOD("Notify","susssasa{sv}i","u",notify,SD_BUS_VTABLE_UNPRIVILEGED),SD_BUS_METHOD("GetCapabilities","","as",caps,SD_BUS_VTABLE_UNPRIVILEGED),SD_BUS_METHOD("GetServerInformation","","ssss",info,SD_BUS_VTABLE_UNPRIVILEGED),SD_BUS_METHOD("CloseNotification","u","",close,SD_BUS_VTABLE_UNPRIVILEGED),SD_BUS_VTABLE_END};
      sd_bus*b=nullptr;if(sd_bus_open_user(&b)<0)return;sd_bus_add_object_vtable(b,nullptr,"/org/freedesktop/Notifications","org.freedesktop.Notifications",vt,this);if(sd_bus_request_name(b,"org.freedesktop.Notifications",0)<0)return;for(;;){int r=sd_bus_process(b,nullptr);if(r<0)return;if(!r)sd_bus_wait(b,UINT64_MAX);}}).detach();} };
inline Bus bus;
struct TextWatch { std::function<void(bool)> got; void start(){std::thread([this]{string p=env("XDG_RUNTIME_DIR","/tmp")+"/switcher-text.sock";unlink(p.c_str());int s=socket(AF_UNIX,SOCK_DGRAM|SOCK_CLOEXEC,0);sockaddr_un a{};a.sun_family=AF_UNIX;strncpy(a.sun_path,p.c_str(),sizeof a.sun_path-1);mode_t o=umask(077);int r=bind(s,(sockaddr*)&a,sizeof a);umask(o);if(r)return;char b[64];ssize_t n;while((n=recv(s,b,sizeof b,0))>=0){if(n)post([this,on=b[0]=='1']{got(on);});}}).detach();} };
inline TextWatch textWatch;
