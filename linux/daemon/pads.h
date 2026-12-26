// Physical controllers: the 2026 Steam Controller over hidraw, everything else through the kernel's gamepad drivers.
#pragma once
#include "common.h"
#include <dirent.h>
#include <fcntl.h>
#include <linux/hidraw.h>
#include <linux/input.h>
#include <sys/ioctl.h>
#include <time.h>
#include <unistd.h>
#include <fstream>
#include <functional>
#include <memory>

inline int64_t nowMs(){timespec t;clock_gettime(CLOCK_MONOTONIC,&t);return t.tv_sec*1000ll+t.tv_nsec/1000000;}
inline std::string slurp(const std::string&p){std::ifstream f(p);std::string s((std::istreambuf_iterator<char>(f)),{});while(!s.empty()&&(s.back()=='\n'||s.back()==' '))s.pop_back();return s;}

struct Pad {
  int fd=-1; std::string node,sys,kind="generic",name,conn; int battery=-1; bool charging=false,present=true; State st; int64_t last=0;
  virtual ~Pad(){if(fd>=0)close(fd);}
  virtual bool read(std::function<void(Pad*)> cb)=0;     // false: the pad is gone
  virtual void rumble(int lo,int hi)=0;
  virtual void tick(){}                                   // called at least every 500 ms
  virtual void click(){}
  virtual bool powerOff(){return false;}
  virtual void handsOff(bool){}
};

struct Triton:Pad{
  bool lizardOff=true; int64_t lastOff=0; bool puck=false;
  static bool isId(int vid,int pid){return vid==0x28de&&pid>=0x1302&&pid<=0x1305;}
  static std::unique_ptr<Pad> tryOpen(const std::string&node,const std::string&sys){
    int fd=open(node.c_str(),O_RDWR|O_NONBLOCK|O_CLOEXEC); if(fd<0)return {};
    hidraw_devinfo i{}; ioctl(fd,HIDIOCGRAWINFO,&i); hidraw_report_descriptor d{}; int n=0; ioctl(fd,HIDIOCGRDESCSIZE,&n); d.size=n; ioctl(fd,HIDIOCGRDESC,&d);
    int pid=(uint16_t)i.product; bool vendor=n>3&&d.value[0]==0x06&&d.value[2]==0xff;      // the controller interface is the vendor-defined one
    for(int k=0;!vendor&&pid==0x1303&&k+2<n;k++)vendor=d.value[k]==0x06&&d.value[k+2]==0xff; // Bluetooth has a single combined interface
    if(!isId((uint16_t)i.vendor,pid)||!vendor){close(fd);return {};}
    auto p=std::make_unique<Triton>(); p->fd=fd;p->node=node;p->sys=sys;p->kind="steam";p->name="Steam Controller";
    p->puck=pid>=0x1304;p->conn=pid==0x1302?"USB":pid==0x1303?"Bluetooth":"Wireless puck";p->present=!p->puck; p->maintain(true); return p;
  }
  void feature(std::initializer_list<uint8_t> l){uint8_t b[64]{};int n=0;for(auto v:l)b[n++]=v;ioctl(fd,HIDIOCSFEATURE(64),b);}
  // Setting 9 = built-in mouse/keyboard (0 off), 48 = motion sensors (0x18 raw). The controller switches the first back on by itself, so repeat it.
  void maintain(bool force){if(!lizardOff)return;auto t=nowMs();if(!force&&t-lastOff<2000)return;lastOff=t;feature({1,0x87,6,9,0,0,48,0x18,0});}
  void tick()override{maintain(false);}
  void handsOff(bool off)override{if(off&&lizardOff){lizardOff=false;feature({1,0x87,6,9,1,0,48,0,0});}else if(!off&&!lizardOff){lizardOff=true;maintain(true);}}
  bool powerOff()override{feature({1,0x9f,4,'o','f','f','!'});return true;}
  void rumble(int l,int h)override{uint8_t b[10]={0x80,0,0,0,(uint8_t)l,(uint8_t)(l>>8),0,(uint8_t)h,(uint8_t)(h>>8),0};(void)!write(fd,b,10);}
  void click()override{uint8_t b[8]={0x81,1,0xdc,5,0,0,1,0};(void)!write(fd,b,8);}
  static int s16(const uint8_t*r){return (int16_t)(r[0]|r[1]<<8);}
  static bool parse(const uint8_t*r,int n,State&s){
    if(n<46||!(r[0]==0x42||r[0]==0x45||r[0]==0x47))return false;
    static const int bit[32]={A,B,X,Y,QAM,R3,MENU,R4,R5,RB,DOWN,RIGHT,LEFT,UP,VIEW,L3,STEAM,L4,L5,LB,-1,RPT,RPC,RT,-1,LPT,LPC,LT,-1,-1,-1,-1};
    s=State{}; uint32_t w; memcpy(&w,r+2,4); for(int i=0;i<32;i++)if(bit[i]>=0&&(w>>i&1))s.set(bit[i],true);
    s.lt=std::max(0,s16(r+6));s.rt=std::max(0,s16(r+8));s.lx=s16(r+10);s.ly=s16(r+12);s.rx=s16(r+14);s.ry=s16(r+16);
    int o=r[0]==0x47?20:18; s.lpx=s16(r+o);s.lpy=s16(r+o+2);s.rpx=s16(r+o+6);s.rpy=s16(r+o+8);
    int m=o+(r[0]==0x47?14:16); if(n>=m+12){s.ax=s16(r+m);s.ay=s16(r+m+2);s.az=s16(r+m+4);s.gx=s16(r+m+6);s.gy=s16(r+m+8);s.gz=s16(r+m+10);s.imu=true;} return true;
  }
  bool read(std::function<void(Pad*)> cb)override{
    uint8_t r[128]; int n;
    while((n=::read(fd,r,sizeof r))>0){
      if(parse(r,n,st)){present=true;last=nowMs();cb(this);}
      else if(r[0]==0x43&&n>=3){charging=r[1]==2||r[1]==4;battery=r[2];}
      else if((r[0]==0x46||r[0]==0x79)&&n>=2){if(r[1]==1)present=false;else if(r[1]==2){present=true;maintain(true);}}
    }
    maintain(false); return !(n==0||(n<0&&errno!=EAGAIN&&errno!=EINTR));
  }
};

struct EvPad:Pad{
  bool xboxNames=false,rightOnZ=false,hasTrig=false,nintendo=false; std::map<int,input_absinfo> abs; int ffId=-1; int hx=0,hy=0; std::string uniq; int64_t batAt=0;
  static bool bit(const unsigned long*b,int i){return b[i/(8*sizeof(long))]>>(i%(8*sizeof(long)))&1;}
  static std::string str(int fd,unsigned long req){char b[256]{};if(ioctl(fd,req,b)<0)return "";return b;}
  static std::unique_ptr<Pad> tryOpen(const std::string&node,const std::string&sys){
    int fd=open(node.c_str(),O_RDWR|O_NONBLOCK|O_CLOEXEC); if(fd<0)return {};
    auto no=[&]{close(fd);return std::unique_ptr<Pad>();};
    if(str(fd,EVIOCGPHYS(255)).rfind("switcherd",0)==0||str(fd,EVIOCGUNIQ(255))=="02:53:57:4f:53:01")return no();   // our own pretend controllers (the PlayStation driver only passes the serial on)
    input_id id{};ioctl(fd,EVIOCGID,&id); unsigned long k[KEY_MAX/64+1]{},a[ABS_MAX/64+1]{},f[FF_MAX/64+1]{};
    ioctl(fd,EVIOCGBIT(EV_KEY,sizeof k),k);ioctl(fd,EVIOCGBIT(EV_ABS,sizeof a),a);ioctl(fd,EVIOCGBIT(EV_FF,sizeof f),f);
    std::string nm=str(fd,EVIOCGNAME(255));
    if(Triton::isId(id.vendor,id.product)||!bit(k,BTN_SOUTH)||!bit(a,ABS_X)||!bit(k,BTN_START))return no();
    auto p=std::make_unique<EvPad>();p->fd=fd;p->node=node;p->sys=sys;p->name=nm;p->uniq=str(fd,EVIOCGUNIQ(255));p->conn=id.bustype==BUS_BLUETOOTH?"Bluetooth":"USB";
    for(int i=0;i<ABS_MAX;i++)if(bit(a,i)){input_absinfo ai{};ioctl(fd,EVIOCGABS(i),&ai);p->abs[i]=ai;}
    char drv[256]{};auto l=(sys+"/device/device/driver");ssize_t n=readlink(l.c_str(),drv,255);std::string d=n>0?drv:"";d=d.substr(d.rfind('/')+1);
    if(id.vendor==0x054c)p->kind="playstation";else if(id.vendor==0x057e){p->kind="nintendo";p->nintendo=true;}else if(id.vendor==0x045e||d=="xpad"||d=="xone"||nm.find("X-Box")!=std::string::npos||nm.find("Xbox")!=std::string::npos)p->kind="xbox";
    p->xboxNames=p->kind=="xbox"||p->kind=="generic";
    p->rightOnZ=!p->abs.count(ABS_RX)&&p->abs.count(ABS_Z)&&p->abs.count(ABS_RZ);
    p->hasTrig=p->rightOnZ?p->abs.count(ABS_GAS)||p->abs.count(ABS_BRAKE):p->abs.count(ABS_Z);
    ioctl(fd,EVIOCGRAB,1);
    if(bit(f,FF_RUMBLE)){ff_effect e{};e.type=FF_RUMBLE;e.id=-1;if(ioctl(fd,EVIOCSFF,&e)==0)p->ffId=e.id;}
    return p;
  }
  int norm(int c,int v){auto&i=abs[c];double r=i.maximum-i.minimum;return r<=0?0:(int)((v-i.minimum)/r*65535-32768);}
  int half(int c,int v){auto&i=abs[c];double r=i.maximum-i.minimum;return r<=0?0:std::clamp((int)((v-i.minimum)/r*32767),0,32767);}
  void rumble(int l,int h)override{if(ffId<0)return;ff_effect e{};e.type=FF_RUMBLE;e.id=ffId;e.u.rumble={(uint16_t)l,(uint16_t)h};e.replay.length=l||h?5000:0;ioctl(fd,EVIOCSFF,&e);emitTo(l||h);}
  void emitTo(bool on){input_event e{};e.type=EV_FF;e.code=ffId;e.value=on;(void)!write(fd,&e,sizeof e);}
  void tick()override{if(nowMs()-batAt<20000&&batAt)return;batAt=nowMs();battery=-1;std::string d=sys+"/device/device/power_supply";if(DIR*q=opendir(d.c_str())){while(auto*e=readdir(q))if(e->d_name[0]!='.'){auto b=d+"/"+e->d_name;auto c=slurp(b+"/capacity");if(!c.empty())battery=atoi(c.c_str());charging=slurp(b+"/status")=="Charging";}closedir(q);}}
  bool read(std::function<void(Pad*)> cb)override{
    input_event e; int n; bool ch=false;
    while((n=::read(fd,&e,sizeof e))==(int)sizeof e){
      if(e.type==EV_KEY&&e.value!=2){ch=true;bool v=e.value;
        switch(e.code){case BTN_SOUTH:st.set(nintendo?B:A,v);break;case BTN_EAST:st.set(nintendo?A:B,v);break;            // Nintendo pads: by the printed letter
          case 0x133:st.set(xboxNames||nintendo?X:Y,v);break;case 0x134:st.set(xboxNames||nintendo?Y:X,v);break;
          case BTN_TL:st.set(LB,v);break;case BTN_TR:st.set(RB,v);break;case BTN_TL2:if(!hasTrig)st.lt=v?32767:0;break;case BTN_TR2:if(!hasTrig)st.rt=v?32767:0;break;
          case BTN_SELECT:st.set(VIEW,v);break;case BTN_START:st.set(MENU,v);break;case BTN_MODE:st.set(STEAM,v);break;case BTN_THUMBL:st.set(L3,v);break;case BTN_THUMBR:st.set(R3,v);break;
          case BTN_Z:case KEY_RECORD:case KEY_F12:st.set(QAM,v);break;case BTN_DPAD_UP:st.set(UP,v);break;case BTN_DPAD_DOWN:st.set(DOWN,v);break;case BTN_DPAD_LEFT:st.set(LEFT,v);break;case BTN_DPAD_RIGHT:st.set(RIGHT,v);break;
          case BTN_TRIGGER_HAPPY5:st.set(R4,v);break;case BTN_TRIGGER_HAPPY6:st.set(R5,v);break;case BTN_TRIGGER_HAPPY7:st.set(L4,v);break;case BTN_TRIGGER_HAPPY8:st.set(L5,v);break;}
      } else if(e.type==EV_ABS){ch=true;int v=e.value;
        switch(e.code){case ABS_X:st.lx=norm(e.code,v);break;case ABS_Y:st.ly=-norm(e.code,v)-1;break;case ABS_RX:st.rx=norm(e.code,v);break;case ABS_RY:st.ry=-norm(e.code,v)-1;break;
          case ABS_Z:if(rightOnZ)st.rx=norm(e.code,v);else st.lt=half(e.code,v);break;case ABS_RZ:if(rightOnZ)st.ry=-norm(e.code,v)-1;else st.rt=half(e.code,v);break;
          case ABS_BRAKE:st.lt=half(e.code,v);break;case ABS_GAS:st.rt=half(e.code,v);break;
          case ABS_HAT0X:st.set(LEFT,v<0);st.set(RIGHT,v>0);break;case ABS_HAT0Y:st.set(UP,v<0);st.set(DOWN,v>0);break;}
      } else if(e.type==EV_SYN&&e.code==SYN_REPORT&&ch){ch=false;last=nowMs();cb(this);}
    }
    return !(n<0&&errno!=EAGAIN&&errno!=EINTR)&&n!=0;
  }
};
