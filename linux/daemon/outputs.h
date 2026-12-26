// Virtual devices: Xbox 360 pad and keyboard/mouse through uinput, DualSense through uhid (the kernel's own PlayStation driver binds to it).
#pragma once
#include "common.h"
#include "ds_desc.h"
#include <fcntl.h>
#include <functional>
#include <linux/uhid.h>
#include <linux/uinput.h>
#include <sys/ioctl.h>
#include <unistd.h>

inline void emit(int fd,int t,int c,int v){input_event e{};e.type=t;e.code=c;e.value=v;(void)!write(fd,&e,sizeof e);}

struct Output {
  int fd=-1; std::function<void(int,int)> rumble;     // low, high: 0..65535
  virtual ~Output(){ if(fd>=0)close(fd); }
  virtual void send(const Frame&,const State&)=0;
  virtual void onReadable()=0;
  bool ok()const{return fd>=0;}
};

struct XboxOut:Output{
  std::map<int,ff_effect> fx; Frame last; bool first=true;
  XboxOut(){
    fd=open("/dev/uinput",O_RDWR|O_NONBLOCK|O_CLOEXEC); if(fd<0)return;
    for(int t:{EV_KEY,EV_ABS,EV_FF,EV_SYN})ioctl(fd,UI_SET_EVBIT,t);
    for(int k:{BTN_A,BTN_B,BTN_X,BTN_Y,BTN_TL,BTN_TR,BTN_SELECT,BTN_START,BTN_MODE,BTN_THUMBL,BTN_THUMBR})ioctl(fd,UI_SET_KEYBIT,k);
    ioctl(fd,UI_SET_FFBIT,FF_RUMBLE); ioctl(fd,UI_SET_PHYS,"switcherd/xbox");
    auto ax=[&](int c,int lo,int hi,int fz,int fl){uinput_abs_setup a{};a.code=c;a.absinfo.minimum=lo;a.absinfo.maximum=hi;a.absinfo.fuzz=fz;a.absinfo.flat=fl;ioctl(fd,UI_ABS_SETUP,&a);};
    for(int c:{ABS_X,ABS_Y,ABS_RX,ABS_RY})ax(c,-32768,32767,16,128); for(int c:{ABS_Z,ABS_RZ})ax(c,0,255,0,0); for(int c:{ABS_HAT0X,ABS_HAT0Y})ax(c,-1,1,0,0);
    uinput_setup u{}; u.id={BUS_USB,0x045e,0x028e,0x0110}; strcpy(u.name,"Microsoft X-Box 360 pad"); u.ff_effects_max=16;
    if(ioctl(fd,UI_DEV_SETUP,&u)<0||ioctl(fd,UI_DEV_CREATE)<0){close(fd);fd=-1;}
  }
  ~XboxOut()override{if(fd>=0)ioctl(fd,UI_DEV_DESTROY);}
  void send(const Frame&f,const State&)override{
    static const int kb[][2]={{O_A,BTN_A},{O_B,BTN_B},{O_X,BTN_X},{O_Y,BTN_Y},{O_LB,BTN_TL},{O_RB,BTN_TR},{O_BACK,BTN_SELECT},{O_START,BTN_START},{O_GUIDE,BTN_MODE},{O_L3,BTN_THUMBL},{O_R3,BTN_THUMBR}};
    for(auto&k:kb)emit(fd,EV_KEY,k[1],f.b[k[0]]);                 // the kernel drops values that did not change
    auto s=[](float v){return (int)std::lround(std::clamp(v,-1.f,1.f)*32767);};
    emit(fd,EV_ABS,ABS_X,s(f.lx));emit(fd,EV_ABS,ABS_Y,-s(f.ly));emit(fd,EV_ABS,ABS_RX,s(f.rx));emit(fd,EV_ABS,ABS_RY,-s(f.ry));
    emit(fd,EV_ABS,ABS_Z,(int)(f.lt*255));emit(fd,EV_ABS,ABS_RZ,(int)(f.rt*255));
    emit(fd,EV_ABS,ABS_HAT0X,f.b[O_RIGHT]-f.b[O_LEFT]);emit(fd,EV_ABS,ABS_HAT0Y,f.b[O_DOWN]-f.b[O_UP]);emit(fd,EV_SYN,SYN_REPORT,0);
  }
  void onReadable()override{
    input_event e; while(read(fd,&e,sizeof e)==sizeof e){
      if(e.type==EV_UINPUT&&e.code==UI_FF_UPLOAD){uinput_ff_upload u{};u.request_id=e.value;ioctl(fd,UI_BEGIN_FF_UPLOAD,&u);fx[u.effect.id]=u.effect;u.retval=0;ioctl(fd,UI_END_FF_UPLOAD,&u);}
      else if(e.type==EV_UINPUT&&e.code==UI_FF_ERASE){uinput_ff_erase u{};u.request_id=e.value;ioctl(fd,UI_BEGIN_FF_ERASE,&u);fx.erase(u.effect_id);u.retval=0;ioctl(fd,UI_END_FF_ERASE,&u);if(rumble)rumble(0,0);}
      else if(e.type==EV_FF&&fx.count(e.code)&&rumble){auto&r=fx[e.code].u.rumble;e.value?rumble(r.strong_magnitude,r.weak_magnitude):rumble(0,0);}
    }
  }
};

struct DualSenseOut:Output{
  uint8_t seq=0; uint32_t ts=0;
  DualSenseOut(){
    fd=open("/dev/uhid",O_RDWR|O_NONBLOCK|O_CLOEXEC); if(fd<0)return;
    uhid_event e{}; e.type=UHID_CREATE2; auto&c=e.u.create2;
    strcpy((char*)c.name,"Sony Interactive Entertainment DualSense Wireless Controller"); strcpy((char*)c.phys,"switcherd/dualsense"); strcpy((char*)c.uniq,"02:53:57:4f:53:01");
    c.rd_size=sizeof DS_DESC; memcpy(c.rd_data,DS_DESC,sizeof DS_DESC); c.bus=BUS_USB;c.vendor=0x054c;c.product=0x0ce6;c.version=0x8111;
    if(write(fd,&e,sizeof e)<0){close(fd);fd=-1;}
  }
  ~DualSenseOut()override{if(fd>=0){uhid_event e{};e.type=UHID_DESTROY;(void)!write(fd,&e,sizeof e);}}
  static void le(uint8_t*p,int v){p[0]=v&255;p[1]=v>>8&255;}
  void send(const Frame&f,const State&s)override{
    uhid_event e{}; e.type=UHID_INPUT2; e.u.input2.size=64; uint8_t*r=e.u.input2.data; r[0]=1;
    auto st=[](float v){return (uint8_t)std::clamp((int)std::lround(127.5f+v*127.5f),0,255);};
    r[1]=st(f.lx);r[2]=st(-f.ly);r[3]=st(f.rx);r[4]=st(-f.ry);r[5]=(uint8_t)(f.lt*255);r[6]=(uint8_t)(f.rt*255);r[7]=seq++;
    int h=f.b[O_RIGHT]-f.b[O_LEFT],v=f.b[O_DOWN]-f.b[O_UP]; static const uint8_t hat[3][3]={{7,0,1},{6,8,2},{5,4,3}};
    r[8]=hat[v+1][h+1]|f.b[O_X]<<4|f.b[O_A]<<5|f.b[O_B]<<6|f.b[O_Y]<<7;
    r[9]=f.b[O_LB]|f.b[O_RB]<<1|(f.lt>.04f)<<2|(f.rt>.04f)<<3|f.b[O_BACK]<<4|f.b[O_START]<<5|f.b[O_L3]<<6|f.b[O_R3]<<7;
    r[10]=f.b[O_GUIDE]|f.b[O_TOUCH]<<1;
    // motion: the Steam Controller is +-2000 deg/s and +-2 g over the full range; the DualSense uses 1024 per deg/s after calibration and 8192 per g
    if(s.imu){le(r+16,s.gx);le(r+18,s.gz);le(r+20,-s.gy);le(r+22,s.ax/2);le(r+24,s.az/2);le(r+26,-s.ay/2);}
    ts+=12000; memcpy(r+28,&ts,4); r[33]=0x80; r[37]=0x80; r[53]=0x2a;       // no fingers; battery full, on USB
    (void)!write(fd,&e,sizeof(uint32_t)+sizeof(uint16_t)+64);
  }
  void onReadable()override{
    uhid_event e; while(read(fd,&e,sizeof e)>0){
      if(e.type==UHID_GET_REPORT){
        uhid_event a{}; a.type=UHID_GET_REPORT_REPLY; auto&g=a.u.get_report_reply; g.id=e.u.get_report.id; uint8_t*d=g.data; d[0]=e.u.get_report.rnum;
        if(d[0]==0x05){g.size=41; for(int i:{7,11,15}){le(d+i,2048);le(d+i+2,-2048);} le(d+19,125);le(d+21,125); for(int i:{23,27,31}){le(d+i,8192);le(d+i+2,-8192);}}
        else if(d[0]==0x09){g.size=20; const uint8_t m[6]={1,0x53,0x4f,0x57,0x53,2};memcpy(d+1,m,6);}
        else if(d[0]==0x20){g.size=64; memcpy(d+1,"Jun 19 202314:47:34",19); le(d+20,3);le(d+22,0x44);le(d+24,0x0716);le(d+26,0x0100);le(d+28,0x002a);le(d+30,0x0110);le(d+44,0x0458);}
        else g.err=EIO;
        (void)!write(fd,&a,sizeof a);
      } else if(e.type==UHID_SET_REPORT){uhid_event a{};a.type=UHID_SET_REPORT_REPLY;a.u.set_report_reply.id=e.u.set_report.id;(void)!write(fd,&a,sizeof a);}
      else if(e.type==UHID_OUTPUT&&e.u.output.size>=5&&e.u.output.data[0]==2&&rumble){ // valid flag 0 bits 0/1: motors; flag 2 (byte 39) bit 2: newer rumble
        auto*o=e.u.output.data; if((o[1]&3)||(e.u.output.size>39&&(o[39]&4)))rumble(o[4]*257,o[3]*257);}
    }
  }
};

struct KeyName{const char*n;int c;};
inline const KeyName KEYS[]={{"A",KEY_A},{"B",KEY_B},{"C",KEY_C},{"D",KEY_D},{"E",KEY_E},{"F",KEY_F},{"G",KEY_G},{"H",KEY_H},{"I",KEY_I},{"J",KEY_J},{"K",KEY_K},{"L",KEY_L},{"M",KEY_M},{"N",KEY_N},{"O",KEY_O},{"P",KEY_P},{"Q",KEY_Q},{"R",KEY_R},{"S",KEY_S},{"T",KEY_T},{"U",KEY_U},{"V",KEY_V},{"W",KEY_W},{"X",KEY_X},{"Y",KEY_Y},{"Z",KEY_Z},
{"1",KEY_1},{"2",KEY_2},{"3",KEY_3},{"4",KEY_4},{"5",KEY_5},{"6",KEY_6},{"7",KEY_7},{"8",KEY_8},{"9",KEY_9},{"0",KEY_0},{"Space",KEY_SPACE},{"Enter",KEY_ENTER},{"Esc",KEY_ESC},{"Tab",KEY_TAB},{"Backspace",KEY_BACKSPACE},{"Delete",KEY_DELETE},{"Shift",KEY_LEFTSHIFT},{"Ctrl",KEY_LEFTCTRL},{"Alt",KEY_LEFTALT},{"Super",KEY_LEFTMETA},{"CapsLock",KEY_CAPSLOCK},
{"Up",KEY_UP},{"Down",KEY_DOWN},{"Left",KEY_LEFT},{"Right",KEY_RIGHT},{"Home",KEY_HOME},{"End",KEY_END},{"PageUp",KEY_PAGEUP},{"PageDown",KEY_PAGEDOWN},
{"F1",KEY_F1},{"F2",KEY_F2},{"F3",KEY_F3},{"F4",KEY_F4},{"F5",KEY_F5},{"F6",KEY_F6},{"F7",KEY_F7},{"F8",KEY_F8},{"F9",KEY_F9},{"F10",KEY_F10},{"F11",KEY_F11},{"F12",KEY_F12},
{"Minus",KEY_MINUS},{"Equal",KEY_EQUAL},{"Comma",KEY_COMMA},{"Dot",KEY_DOT},{"Slash",KEY_SLASH},{"Semicolon",KEY_SEMICOLON},{"Quote",KEY_APOSTROPHE},{"BracketLeft",KEY_LEFTBRACE},{"BracketRight",KEY_RIGHTBRACE},{"Backslash",KEY_BACKSLASH},{"Grave",KEY_GRAVE},
{"MouseLeft",BTN_LEFT},{"MouseRight",BTN_RIGHT},{"MouseMiddle",BTN_MIDDLE},{"MouseBack",BTN_SIDE},{"MouseForward",BTN_EXTRA}};
inline int keyCode(const std::string&n){for(auto&k:KEYS)if(n==k.n)return k.c;return 0;}

struct KbMouse {                      // always present: typing for the on-screen keyboard, and keyboard & mouse mode
  int fd=-1; std::map<int,bool> down; double rx=0,ry=0;
  KbMouse(){
    fd=open("/dev/uinput",O_WRONLY|O_NONBLOCK|O_CLOEXEC); if(fd<0)return;
    for(int t:{EV_KEY,EV_REL,EV_SYN,EV_REP})ioctl(fd,UI_SET_EVBIT,t); for(auto&k:KEYS)ioctl(fd,UI_SET_KEYBIT,k.c);
    for(int r:{REL_X,REL_Y,REL_WHEEL,REL_WHEEL_HI_RES})ioctl(fd,UI_SET_RELBIT,r); ioctl(fd,UI_SET_PHYS,"switcherd/keyboard");
    uinput_setup u{};u.id={BUS_VIRTUAL,0x5357,0x0001,1};strcpy(u.name,"Switcher OS keyboard and mouse");
    if(ioctl(fd,UI_DEV_SETUP,&u)<0||ioctl(fd,UI_DEV_CREATE)<0){close(fd);fd=-1;}
  }
  ~KbMouse(){if(fd>=0){ioctl(fd,UI_DEV_DESTROY);close(fd);}}
  void sync(){emit(fd,EV_SYN,SYN_REPORT,0);}
  void key(int c,bool v){if(!c||fd<0||down[c]==v)return;down[c]=v;emit(fd,EV_KEY,c,v);sync();}
  void neutral(){for(auto&[c,v]:down)if(v){v=false;emit(fd,EV_KEY,c,0);}if(fd>=0)sync();}
  void move(int dx,int dy,int wheel){if(fd<0||!(dx||dy||wheel))return;if(dx)emit(fd,EV_REL,REL_X,dx);if(dy)emit(fd,EV_REL,REL_Y,dy);if(wheel){emit(fd,EV_REL,REL_WHEEL,wheel);emit(fd,EV_REL,REL_WHEEL_HI_RES,wheel*120);}sync();}
  void tap(int c,int mods){static const int M[]={KEY_LEFTSHIFT,KEY_LEFTCTRL,KEY_LEFTALT};for(int i=0;i<3;i++)if(mods>>i&1)key(M[i],1);key(c,1);key(c,0);for(int i=0;i<3;i++)if(mods>>i&1)key(M[i],0);}
};
