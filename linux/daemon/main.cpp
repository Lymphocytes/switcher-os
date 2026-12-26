// switcherd: owns every controller while Switch Mode runs. Games see one clean virtual pad; Steam never sees the real one.
#include "outputs.h"
#include "pads.h"
#include "process.h"
#include <libudev.h>
#include <nlohmann/json.hpp>
#include <pwd.h>
#include <signal.h>
#include <sys/epoll.h>
#include <sys/socket.h>
#include <sys/stat.h>
#include <sys/un.h>
#include <sys/wait.h>
#include <sys/xattr.h>
using json=nlohmann::json; using std::string;

static const char*RUN="/run/switcherd",*SOCK="/run/switcherd/sock",*ACTIVE="/run/switcherd/active",*HELPER="/usr/lib/switcher-os/helper",*BC250="/usr/lib/switcher-bc250/helper";
static volatile sig_atomic_t quit=0;
static void lg(const string&s){fprintf(stderr,"%s\n",s.c_str());}

struct Job{int fd;pid_t pid;string id,buf;int client;};
struct Client{int fd;string buf;bool capture=false;string out{};};
struct Daemon{
  int ep=epoll_create1(EPOLL_CLOEXEC),srv=-1; udev*ud=udev_new(); udev_monitor*mon=nullptr;
  std::vector<std::unique_ptr<Pad>> pads; std::map<string,int> touch;           // PlayStation touchpad node -> fd, for its click
  std::vector<Client> clients; std::vector<Job> jobs; Mode mode=M_XBOX; Profile prof; KbMouse kb; std::unique_ptr<Output> out; Processor pr; Pad*act=nullptr;
  std::map<Pad*,std::unique_ptr<XboxOut>> extra; std::map<Pad*,Processor> extraPr; bool neutral=true; uint64_t swallow=0,prev=0; int64_t homeAt=-1,qamAt=-1,lastTick=0; bool homeUsed=false,guide=false; timespec tf{};
  int navKey=-1; int64_t navNext=0; std::map<int,bool> kbDown; string lastStatus; bool sticks=false;

  void watch(int fd){epoll_event e{};e.events=EPOLLIN;e.data.fd=fd;epoll_ctl(ep,EPOLL_CTL_ADD,fd,&e);}
  bool captured(){for(auto&c:clients)if(c.capture)return true;return false;}
  void tell(const string&s){string l=s+"\n";for(auto&c:clients)if(c.out.size()<4000000){c.out+=l;flush(c);}}
  // A shell that's busy gets its lines later, whole and in order.
  static void flush(Client&c){while(!c.out.empty()){ssize_t n=::send(c.fd,c.out.data(),c.out.size(),MSG_NOSIGNAL|MSG_DONTWAIT);if(n<=0)return;c.out.erase(0,n);}}

  // ---- output side
  void setMode(Mode m){
    if(m==mode&&(out||m==M_KBM||m==M_OFF)){status(true);return;}
    Mode was=mode; release(); out.reset(); extra.clear(); mode=m;
    if(m==M_XBOX)out=std::make_unique<XboxOut>(); else if(m==M_PS){out=std::make_unique<DualSenseOut>();if(!out->ok())lg("uhid is missing: PlayStation mode is off");}
    if(out&&!out->ok())out.reset();
    if(out){watch(out->fd);out->rumble=[this](int l,int h){if(act)act->rumble((int)(l*prof.vib/100),(int)(h*prof.vib/100));};}
    for(auto&p:pads)p->handsOff(m==M_OFF);
    if((m==M_OFF)!=(was==M_OFF))handSteam(m==M_OFF);
    if(act)swallow|=act->st.b; lg(string("mode ")+MODE_NAME[m]); status(true);
  }
  // Off: give the real controller's nodes to the person signed in, so Steam picks it up. On again: take them back and make Steam let go by re-plugging it in software.
  void handSteam(bool give){
    uid_t u=activeUid(); std::vector<string> usb;
    for(auto&p:pads){
      if(give){if(chown(p->node.c_str(),u,-1)==0)chmod(p->node.c_str(),0600);if(auto*e=dynamic_cast<EvPad*>(p.get()))ioctl(e->fd,EVIOCGRAB,0);}
      else{(void)!chown(p->node.c_str(),0,-1);chmod(p->node.c_str(),0600);auto i=usbInterface(p->sys);if(!i.empty())usb.push_back(i);if(auto*e=dynamic_cast<EvPad*>(p.get()))ioctl(e->fd,EVIOCGRAB,1);}
    }
    for(auto&i:usb){auto b=i.substr(i.rfind('/')+1);char d[512];ssize_t n=readlink((i+"/driver").c_str(),d,511);if(n<=0)continue;string drv="/sys/bus/usb/drivers/"+string(d,n).substr(string(d,n).rfind('/')+1);
      std::ofstream(drv+"/unbind")<<b;std::ofstream(drv+"/bind")<<b;}
  }
  static string usbInterface(string s){char r[PATH_MAX];if(!realpath(s.c_str(),r))return "";s=r;while(s.size()>5){if(access((s+"/bInterfaceNumber").c_str(),F_OK)==0)return s;s=s.substr(0,s.rfind('/'));}return "";}
  static uid_t activeUid(){std::ifstream f("/run/systemd/seats/seat0");string l;while(std::getline(f,l))if(l.rfind("ACTIVE_UID=",0)==0)return atoi(l.c_str()+11);return (uid_t)-1;}
  void release(){if(out&&!neutral)out->send(Frame{},State{});kb.neutral();for(auto&[k,v]:kbDown)v=false;for(auto&[p,o]:extra)o->send(Frame{},State{});neutral=true;}

  // ---- input side
  double dt(){timespec n;clock_gettime(CLOCK_MONOTONIC,&n);double d=(n.tv_sec-tf.tv_sec)+(n.tv_nsec-tf.tv_nsec)/1e9;tf=n;return std::clamp(d,.0005,.05);}
  void onState(Pad*p){
    if(prof.players&&mode==M_XBOX&&act&&p!=act&&!captured()){
      auto&o=extra[p]; if(!o){if(p->st.idle()||extra.size()>4){extra.erase(p);return;}o=std::make_unique<XboxOut>();if(!o->ok()){extra.erase(p);return;}watch(o->fd);o->rumble=[p](int l,int h){p->rumble(l,h);};lg("player "+std::to_string(extra.size()+1)+": "+p->name);}
      int a,b,c;o->send(extraPr[p].build(p->st,prof,.004,false,a,b,c),p->st);return;}
    if(act&&p!=act&&p->st.idle()&&nowMs()-act->last<1000)return;                  // a pad lying on the table doesn't fight the one in use
    if(p!=act){if(act)release();act=p;prev=p->st.b;status(true);}
    route();
  }
  void route(){
    State s=act->st; int64_t t=nowMs(); if(desk){if(s.has(STEAM)&&s.has(Y)&&!(prev>>Y&1))act->powerOff();deskHome(s,t);prev=act->st.b;desktop(s);return;} const uint64_t home=1ull<<STEAM,touchBits=1ull<<LPT|1ull<<RPT; uint64_t others=s.b&~(home|touchBits); bool h=s.has(STEAM);
    // Home: tap = menu; hold = Guide (if switched on, or when no menu is running); with Y = controller off
    if(h&&homeAt<0){homeAt=t;homeUsed=false;} if(h&&others)homeUsed=true;
    if(h&&s.has(Y)&&!(prev>>Y&1)){act->powerOff();}
    if(h&&!guide&&!homeUsed&&(clients.empty()||(prof.guide&&!captured()&&t-homeAt>=prof.holdMs)))guide=true;
    if(!h&&homeAt>=0){if(!guide&&!homeUsed&&t-homeAt<std::max(prof.holdMs,800))tell("home");homeAt=-1;guide=false;}
    bool q=s.has(QAM); if(q&&qamAt<0)qamAt=t; if(!q&&qamAt>=0){if(!h&&!prof.map[QAM]&&!captured())tell(t-qamAt<600?"qam":"qamhold");qamAt=-1;}
    prev=s.b;
    if(captured()){
      if(!neutral)release();
      nav(s,t); swallow=s.b; if(sticks){static int64_t ls=0;if(t-ls>=8){ls=t;tell("stick "+std::to_string(s.lx)+" "+std::to_string(s.ly)+" "+std::to_string(s.rx)+" "+std::to_string(s.ry));}}
      return;
    }
    navKey=-1; if(swallow){swallow&=s.b;s.b&=~swallow;if(swallow>>LT&1)s.lt=0;if(swallow>>RT&1)s.rt=0;} if(h){swallow|=others;s.b&=~others;if(others>>LT&1)s.lt=0;if(others>>RT&1)s.rt=0;}   // what was pressed together with Home never reaches the app, also when Home is let go first
    if(mode==M_OFF)return;
    int dx,dy,wh; double d=dt(); Frame f=pr.build(s,prof,d,guide,dx,dy,wh); neutral=false;
    if(mode==M_KBM){
      for(auto&[k,v]:kbDown)v=false; for(int c=0;c<CTL_N;c++)if(c!=STEAM&&!prof.key[c].empty())if(int k=keyCode(prof.key[c]))kbDown[k]|=s.has(c);
      for(auto&[k,v]:kbDown)kb.key(k,v);
      double sp=1500*prof.mouse/100*d; kb.rx+=f.rx*std::abs(f.rx)*sp;kb.ry-=f.ry*std::abs(f.ry)*sp; if(prof.pointer){kb.rx+=f.lx*std::abs(f.lx)*sp;kb.ry-=f.ly*std::abs(f.ly)*sp;} int ix=(int)kb.rx,iy=(int)kb.ry;kb.rx-=ix;kb.ry-=iy;dx+=ix;dy+=iy;
    }else{ if(out)out->send(f,s); if(prof.rpad==P_MOUSE&&!prof.map[RPC])kb.key(BTN_LEFT,s.has(RPC)); if(prof.lpad==P_MOUSE&&!prof.map[LPC])kb.key(BTN_RIGHT,s.has(LPC)); }
    kb.move(dx,dy,wh);
    bool lb=kb.down[BTN_LEFT]; if(wasLeft&&!lb)tell("clicked"); wasLeft=lb;   // so the keyboard can open when a text box is clicked
  }
  void desktop(State&s){
    if(swallow){swallow&=s.b;s.b&=~swallow;} int dx,dy,wh; double d=dt(); Frame f=pr.build(s,prof,d,false,dx,dy,wh); neutral=false;
    for(auto&[k,v]:kbDown)v=false; for(int c=0;c<CTL_N;c++)if(c!=STEAM&&!prof.key[c].empty())if(int k=keyCode(prof.key[c]))kbDown[k]|=s.has(c); for(auto&[k,v]:kbDown)kb.key(k,v);
    if(desk){auto it=kbDown.find(BTN_LEFT);bool l=it!=kbDown.end()&&it->second;if(wasLeft&&!l)(void)!system("/usr/lib/switcher-os/desktop-keys >/dev/null 2>&1 &");wasLeft=l;}   // a click in a text box opens the keyboard
    double sp=1500*prof.mouse/100*d; for(auto[x,y]:{std::pair{f.lx,f.ly},std::pair{f.rx,f.ry}}){kb.rx+=x*std::abs(x)*sp;kb.ry-=y*std::abs(y)*sp;}
    int ix=(int)kb.rx,iy=(int)kb.ry;kb.rx-=ix;kb.ry-=iy;kb.move(dx+ix,dy+iy,wh);
  }
  bool wasLeft=false;
  // On the desktop there's no menu to answer the buttons, so the controller is the mouse: sticks or pad move it, A and the right trigger click.
  bool desk=false,deskHeld=false; Mode deskMode=M_XBOX; Profile deskProf;
  void deskCheck(){
    bool now=access("/run/switcher-desktop",F_OK)==0; if(now==desk)return; desk=now; homeAt=-1;
    if(!now){prof=deskProf;kb.neutral();kbDown.clear();setMode(deskMode);return;}
    deskMode=mode;deskProf=prof; Profile p;p.rpad=P_MOUSE;p.lpad=P_SCROLL;p.mouse=deskProf.mouse;p.padSens=deskProf.padSens;p.scrollSens=deskProf.scrollSens;p.ls=deskProf.ls;p.rs=deskProf.rs;p.swap=deskProf.swap;
    p.asPointer(); kb.neutral();kbDown.clear();prof=p;setMode(M_KBM);
  }
  // Home on the desktop: tap = the desktop's own menu; hold for a second = back to Switch Mode.
  void deskHome(State&s,int64_t t){
    bool h=s.has(STEAM);
    if(h){if(homeAt<0){homeAt=t;deskHeld=false;}if(!deskHeld&&t-homeAt>=1000){deskHeld=true;lg("back to Switch Mode");(void)!system("systemctl --no-block start switch-mode.service");}swallow|=s.b&~(1ull<<STEAM);s.b&=1ull<<STEAM;}
    else if(homeAt>=0){if(!deskHeld)kb.tap(KEY_LEFTMETA,0);homeAt=-1;}
  }
  void nav(const State&s,int64_t t){
    static const int one[]={A,B,X,Y,LB,RB,LT,RT,MENU,VIEW,QAM,L3,R3}; static uint64_t was=0; uint64_t cur=0;
    for(int c:one)if(s.has(c))cur|=1ull<<c; for(int c:one)if((cur>>c&1)&&!(was>>c&1)&&!s.has(STEAM))tell(string("nav ")+CTL_NAME[c]); was=cur;
    int d=-1; if(s.has(UP))d=UP;else if(s.has(DOWN))d=DOWN;else if(s.has(LEFT))d=LEFT;else if(s.has(RIGHT))d=RIGHT;
    else if(!sticks){int ax=std::abs(s.lx),ay=std::abs(s.ly),th=navKey>=0?12000:18000;if(std::max(ax,ay)>th)d=ay>=ax?(s.ly>0?UP:DOWN):(s.lx>0?RIGHT:LEFT);}
    if(d!=navKey){navKey=d;if(d>=0){tell(string("nav ")+CTL_NAME[d]);navNext=t+380;}} else if(d>=0&&t>=navNext){tell(string("nav ")+CTL_NAME[d]+" repeat");navNext=t+95;}
  }
  void timer(){
    int64_t t=nowMs();
    if(act&&captured()&&navKey>=0&&t>=navNext)nav(act->st,t);
    if(act&&!captured()&&mode==M_KBM&&!dynamic_cast<Triton*>(act)&&!act->st.idle())route();   // these pads only report changes; a held stick keeps moving the mouse
    if(act&&act->st.has(STEAM)&&homeAt>=0&&(desk||(!guide&&prof.guide)))route();
    if(t-lastTick>=500){lastTick=t;deskCheck();for(auto&p:pads)p->tick();status(false);}
  }
  int wait(){if(navKey>=0&&captured())return (int)std::clamp<int64_t>(navNext-nowMs(),1,100);if(act&&mode==M_KBM&&!captured()&&!dynamic_cast<Triton*>(act)&&!act->st.idle())return 4;return 500;}

  void status(bool force){
    json j{{"mode",MODE_NAME[mode]},{"pads",json::array()}};
    for(auto&p:pads)if(p->present)j["pads"].push_back({{"kind",p->kind},{"name",p->name},{"conn",p->conn},{"battery",p->battery},{"charging",p->charging},{"active",p.get()==act}});
    auto s=j.dump(); if(force||s!=lastStatus)tell("status "+s); lastStatus=s;
  }

  // ---- devices
  void add(udev_device*d){
    const char*n=udev_device_get_devnode(d),*sub=udev_device_get_subsystem(d); if(!n||!sub)return; string node=n,sys=udev_device_get_syspath(d);
    for(auto&p:pads)if(p->node==node)return; std::unique_ptr<Pad> p;
    if(!strcmp(sub,"hidraw"))p=Triton::tryOpen(node,sys);
    else if(!strcmp(sub,"input")&&node.find("/event")!=string::npos){
      p=EvPad::tryOpen(node,sys);
      if(!p){ // the controller's own mouse/keyboard (or the kernel's pad for it) must not act on its own; and a PlayStation touchpad's click opens the mode picker
        int fd=open(n,O_RDONLY|O_NONBLOCK|O_CLOEXEC);if(fd<0)return;input_id id{};ioctl(fd,EVIOCGID,&id);string nm=EvPad::str(fd,EVIOCGNAME(255)),ph=EvPad::str(fd,EVIOCGPHYS(255));
        bool ours=ph.rfind("switcherd",0)==0;
        if(!ours&&(Triton::isId(id.vendor,id.product)||(id.vendor==0x054c&&nm.find("Touchpad")!=string::npos))){if(mode!=M_OFF)ioctl(fd,EVIOCGRAB,1);touch[node]=fd;if(id.vendor==0x054c)watch(fd);}else close(fd);
        return;}
    }
    if(!p)return; if(mode==M_OFF)p->handsOff(true); watch(p->fd); lg("controller: "+p->name+" ("+p->kind+", "+p->conn+") "+node); p->tick(); if(!act&&p->present)act=p.get(); pads.push_back(std::move(p)); status(true);
  }
  void drop(Pad*p){lg("gone: "+p->name);extra.erase(p);extraPr.erase(p);if(act==p){release();act=nullptr;navKey=-1;homeAt=qamAt=-1;}pads.erase(std::remove_if(pads.begin(),pads.end(),[&](auto&q){return q.get()==p;}),pads.end());status(true);}
  void retrigger(){(void)!system("udevadm trigger --action=change --subsystem-match=hidraw --subsystem-match=input");}

  // ---- requests from the app
  void command(Client&c,const string&l){
    auto sp=l.find(' ');deskCheck();string k=l.substr(0,sp),a=sp==string::npos?"":l.substr(sp+1);
    if(k=="capture"){bool v=a!="0";if(v!=c.capture){c.capture=v;navKey=-1;if(act){swallow|=act->st.b;}}}
    else if(k=="sticks")sticks=a!="0";
    else if(k=="mode"){for(int i=0;i<4;i++)if(a==MODE_NAME[i])setMode((Mode)i);}
    else if(k=="profile")profile(a);
    else if(k=="status")status(true);
    else if(k=="click"){if(act)act->click();}
    else if(k=="padoff"){if(act)act->powerOff();}
    else if(k=="rumble"){if(act){act->rumble(40000,40000);usleep(250000);act->rumble(0,0);}}
    else if(k=="key"){int m=0;auto s2=a.find(' ');if(s2!=string::npos)m=atoi(a.c_str()+s2);kb.tap(keyCode(a.substr(0,s2)),m);}
    else if(k=="refind"){while(!pads.empty())drop(pads[0].get());scan();}
    else if(k=="job"){auto s2=a.find(' ');job(c.fd,a.substr(0,s2),s2==string::npos?"":a.substr(s2+1));}
    else if(k=="jobcancel"){for(auto&j:jobs)if(j.id==a)kill(-j.pid,SIGTERM);}
  }
  void profile(const string&a){
    json j=json::parse(a,nullptr,false);if(!j.is_object())return;Profile p;auto num=[](const json&o,const char*k,auto&v){if(o.contains(k)&&(o[k].is_number()||o[k].is_boolean()))v=o[k].get<std::decay_t<decltype(v)>>();};
    auto st=[&](const char*k,Stick&s){if(j.contains(k)&&j[k].is_object()){auto&o=j[k];num(o,"in",s.in);num(o,"out",s.out);num(o,"anti",s.anti);num(o,"sens",s.sens);num(o,"curve",s.curve);num(o,"ix",s.ix);num(o,"iy",s.iy);}};
    auto tr=[&](const char*k,Trig&s){if(j.contains(k)&&j[k].is_object()){auto&o=j[k];num(o,"in",s.in);num(o,"out",s.out);num(o,"hair",s.hair);}};
    st("ls",p.ls);st("rs",p.rs);tr("lt",p.lt);tr("rt",p.rt);
    if(j.contains("gyro")&&j["gyro"].is_object()){auto&o=j["gyro"];auto&g=p.gyro;num(o,"target",g.target);num(o,"act",g.act);num(o,"sx",g.sx);num(o,"sy",g.sy);num(o,"dead",g.dead);num(o,"ix",g.ix);num(o,"iy",g.iy);num(o,"roll",g.roll);if(o.contains("btn")&&o["btn"].is_string()){int b=ctlByName(o["btn"]);if(b>=0)g.btn=b;}}
    if(j.contains("map")&&j["map"].is_object())for(auto&[k,v]:j["map"].items()){int c=ctlByName(k);if(c>=0&&v.is_string())for(int i=0;i<OUT_N;i++)if(v==OUT_NAME[i])p.map[c]=i;}
    if(j.contains("pointer")&&j["pointer"]==true)p.asPointer();
    if(j.contains("keys")&&j["keys"].is_object())for(auto&[k,v]:j["keys"].items()){int c=ctlByName(k);if(c>=0&&v.is_string())p.key[c]=v;}
    num(j,"swap",p.swap);num(j,"players",p.players);num(j,"lpad",p.lpad);num(j,"rpad",p.rpad);num(j,"padSens",p.padSens);num(j,"scrollSens",p.scrollSens);num(j,"vib",p.vib);num(j,"mouse",p.mouse);num(j,"guide",p.guide);
    kb.neutral();kbDown.clear();prof=p;if(!p.players)extra.clear();
  }
  // Admin work goes through one helper script with a fixed list of jobs; arguments are passed as separate words, never through a shell.
  void job(int client,const string&id,const string&args){
    std::vector<string> w;json j=json::parse(args,nullptr,false);if(!j.is_array())return;for(auto&x:j)if(x.is_string())w.push_back(x);if(w.empty())return;const char*prog=HELPER;if(w[0]=="bc250"&&w.size()>1&&!access(BC250,X_OK)){prog=BC250;w.erase(w.begin());}
    int pfd[2];if(pipe2(pfd,O_CLOEXEC))return;pid_t p=fork();
    if(!p){setpgid(0,0);dup2(pfd[1],1);dup2(pfd[1],2);int nul=open("/dev/null",O_RDONLY);dup2(nul,0);std::vector<char*> v{(char*)prog};for(auto&x:w)v.push_back(x.data());v.push_back(nullptr);execv(prog,v.data());_exit(127);}
    close(pfd[1]);fcntl(pfd[0],F_SETFL,O_NONBLOCK);jobs.push_back({pfd[0],p,id,"",client});watch(pfd[0]);lg("job "+w[0]);
  }
  void jobRead(size_t i){
    char b[4096];ssize_t n;auto&j=jobs[i];while((n=::read(j.fd,b,sizeof b))>0)j.buf.append(b,n);size_t e;
    while((e=j.buf.find_first_of("\n\r"))!=string::npos){auto l=j.buf.substr(0,e);j.buf.erase(0,e+1);if(!l.empty())tell("job "+j.id+" "+l);}
    if(n==0){int st=0;waitpid(j.pid,&st,0);tell("jobend "+j.id+" "+std::to_string(WIFEXITED(st)?WEXITSTATUS(st):1));close(j.fd);jobs.erase(jobs.begin()+i);}
  }
  void accept(){
    int fd=accept4(srv,nullptr,nullptr,SOCK_CLOEXEC|SOCK_NONBLOCK);if(fd<0)return;ucred u{};socklen_t l=sizeof u;getsockopt(fd,SOL_SOCKET,SO_PEERCRED,&u,&l);
    if(u.uid!=0&&u.uid!=activeUid()){lg("refused uid "+std::to_string(u.uid));close(fd);return;}
    clients.push_back({fd});watch(fd);status(true);
  }
  void scan(){for(auto sub:{"hidraw","input"}){auto*en=udev_enumerate_new(ud);udev_enumerate_add_match_subsystem(en,sub);udev_enumerate_scan_devices(en);udev_list_entry*e;udev_list_entry_foreach(e,udev_enumerate_get_list_entry(en)){auto*d=udev_device_new_from_syspath(ud,udev_list_entry_get_name(e));if(d){add(d);udev_device_unref(d);}}udev_enumerate_unref(en);}}

  int run(){
    mkdir(RUN,0755);std::ofstream(ACTIVE)<<1;unlink(SOCK);srv=socket(AF_UNIX,SOCK_STREAM|SOCK_CLOEXEC|SOCK_NONBLOCK,0);sockaddr_un a{};a.sun_family=AF_UNIX;strcpy(a.sun_path,SOCK);
    if(bind(srv,(sockaddr*)&a,sizeof a)||listen(srv,4)){perror("socket");return 1;}chmod(SOCK,0666);watch(srv);   // who connects is checked in accept()
    mon=udev_monitor_new_from_netlink(ud,"udev");for(auto s:{"hidraw","input"})udev_monitor_filter_add_match_subsystem_devtype(mon,s,nullptr);udev_monitor_enable_receiving(mon);watch(udev_monitor_get_fd(mon));
    retrigger();setMode(M_XBOX);scan();lg("switcherd is running");
    while(!quit){
      epoll_event ev[32];int w=wait();for(auto&c:clients)if(!c.out.empty()){flush(c);if(!c.out.empty()&&(w<0||w>20))w=20;}int n=epoll_wait(ep,ev,32,w);
      for(int i=0;i<n;i++){int fd=ev[i].data.fd;
        if(fd==srv){accept();continue;}
        if(fd==udev_monitor_get_fd(mon)){if(auto*d=udev_monitor_receive_device(mon)){auto*ac=udev_device_get_action(d),*nd=udev_device_get_devnode(d);if(ac&&nd){string node=nd;
          if(!strcmp(ac,"add")||!strcmp(ac,"change"))add(d);else if(!strcmp(ac,"remove")){for(auto&p:pads)if(p->node==node){drop(p.get());break;}if(touch.count(node)){close(touch[node]);touch.erase(node);}}}udev_device_unref(d);}continue;}
        if(out&&fd==out->fd){out->onReadable();continue;} bool done=false;
        for(auto&[p,o]:extra)if(o->fd==fd){o->onReadable();done=true;break;} if(done)continue;
        for(auto&p:pads)if(p->fd==fd){Pad*q=p.get();if(!q->read([this](Pad*x){onState(x);}))drop(q);done=true;break;} if(done)continue;
        for(auto&[nd,t]:touch)if(t==fd){input_event e;ssize_t r;while((r=::read(fd,&e,sizeof e))==(ssize_t)sizeof e)if(e.type==EV_KEY&&e.code==BTN_LEFT&&act){act->st.set(QAM,e.value);route();}if(r<0&&errno==ENODEV){close(fd);touch.erase(nd);}done=true;break;} if(done)continue;
        for(size_t k=0;k<jobs.size();k++)if(jobs[k].fd==fd){jobRead(k);done=true;break;} if(done)continue;
        for(size_t k=0;k<clients.size();k++)if(clients[k].fd==fd){char b[8192];ssize_t r=::read(fd,b,sizeof b);
          if(r<=0){close(fd);clients.erase(clients.begin()+k);if(act)swallow|=act->st.b;break;}
          clients[k].buf.append(b,r);size_t e;while(k<clients.size()&&(e=clients[k].buf.find('\n'))!=string::npos){auto l=clients[k].buf.substr(0,e);clients[k].buf.erase(0,e+1);command(clients[k],l);}break;}
      }
      timer();
    }
    setMode(M_OFF);out.reset();unlink(ACTIVE);unlink(SOCK);retrigger();return 0;
  }
};
int main(){setvbuf(stderr,nullptr,_IOLBF,0);signal(SIGTERM,[](int){quit=1;});signal(SIGINT,[](int){quit=1;});signal(SIGPIPE,SIG_IGN);Daemon d;return d.run();}
