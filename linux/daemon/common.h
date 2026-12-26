// Shared types: the controls a pad can have, its state, and the per-game profile.
#pragma once
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <map>
#include <string>
#include <vector>

enum Ctl { A,B,X,Y,LB,RB,LT,RT,L3,R3,VIEW,MENU,STEAM,QAM,UP,DOWN,LEFT,RIGHT,L4,R4,L5,R5,LPC,RPC,LPT,RPT,LSU,LSD,LSL,LSR,CTL_N };
inline const char* const CTL_NAME[CTL_N]={"A","B","X","Y","LB","RB","LT","RT","L3","R3","View","Menu","Steam","QAM","Up","Down","Left","Right","L4","R4","L5","R5","LPadClick","RPadClick","LPadTouch","RPadTouch","LStickUp","LStickDown","LStickLeft","LStickRight"};
inline int ctlByName(const std::string&s){for(int i=0;i<CTL_N;i++)if(s==CTL_NAME[i])return i;return -1;}

struct State {                       // sticks and pads: +Y is up
  uint64_t b=0;                      // bit per Ctl
  int lt=0,rt=0;                     // 0..32767
  int lx=0,ly=0,rx=0,ry=0;
  int lpx=0,lpy=0,rpx=0,rpy=0;
  int ax=0,ay=0,az=0,gx=0,gy=0,gz=0; bool imu=false;
  bool has(int c)const{
    switch(c){case LSU:return ly>16000;case LSD:return ly<-16000;case LSL:return lx<-16000;case LSR:return lx>16000;
      case LT:return lt>8000||(b>>LT&1);case RT:return rt>8000||(b>>RT&1);}
    return b>>c&1;}
  void set(int c,bool v){if(v)b|=1ull<<c;else b&=~(1ull<<c);}
  bool idle()const{const uint64_t touch=1ull<<LPT|1ull<<RPT;return !(b&~touch)&&std::abs(lx)<8000&&std::abs(ly)<8000&&std::abs(rx)<8000&&std::abs(ry)<8000&&lt<4000&&rt<4000;}
};

// What a pad button outputs in the controller modes (Xbox names; the PlayStation pad maps them across).
enum Out { O_NONE,O_A,O_B,O_X,O_Y,O_LB,O_RB,O_LT,O_RT,O_L3,O_R3,O_BACK,O_START,O_GUIDE,O_UP,O_DOWN,O_LEFT,O_RIGHT,O_TOUCH,OUT_N };
inline const char* const OUT_NAME[OUT_N]={"None","A","B","X","Y","LB","RB","LT","RT","L3","R3","Back","Start","Guide","Up","Down","Left","Right","Touchpad"};
struct Stick { double in=8,out=2,anti=0,sens=100; int curve=0; bool ix=false,iy=false; };   // curve: 0 linear 1 smooth 2 aggressive 3 precise
struct Trig { double in=3,out=3; bool hair=false; };
struct Gyro { int target=0,act=1,btn=RPT; double sx=100,sy=100,dead=1.5; bool ix=false,iy=false,roll=false; }; // target 0 off 1 right 2 left 3 mouse; act 0 always 1 held 2 toggle
enum PadRole { P_NONE,P_MOUSE,P_SCROLL,P_RSTICK,P_LSTICK,P_DPAD };
struct Profile {
  Stick ls,rs; Trig lt,rt; Gyro gyro; int map[CTL_N]{}; std::string key[CTL_N]; bool swap=false,players=false;
  int lpad=P_SCROLL,rpad=P_MOUSE; double padSens=100,scrollSens=100,vib=100,mouse=100; int holdMs=500; bool guide=false,pointer=false;
  Profile(){
    int m[][2]={{A,O_A},{B,O_B},{X,O_X},{Y,O_Y},{LB,O_LB},{RB,O_RB},{L3,O_L3},{R3,O_R3},{VIEW,O_BACK},{MENU,O_START},{UP,O_UP},{DOWN,O_DOWN},{LEFT,O_LEFT},{RIGHT,O_RIGHT}};
    for(auto&p:m)map[p[0]]=p[1];
    std::map<int,const char*> k{{LSU,"W"},{LSD,"S"},{LSL,"A"},{LSR,"D"},{A,"Space"},{B,"Esc"},{X,"R"},{Y,"E"},{LB,"Q"},{RB,"F"},{LT,"MouseRight"},{RT,"MouseLeft"},{L3,"Shift"},{R3,"MouseMiddle"},{VIEW,"Tab"},{MENU,"Esc"},{UP,"Up"},{DOWN,"Down"},{LEFT,"Left"},{RIGHT,"Right"},{L4,"C"},{R4,"Ctrl"},{L5,"G"},{R5,"T"},{LPC,"Enter"},{RPC,"MouseLeft"}};
    for(auto&[c,n]:k)key[c]=n;
  }
  // For programs that aren't games: both sticks and the pad move the mouse, A and the right trigger click.
  void asPointer(){
    static const std::map<int,const char*> k{{LSU,""},{LSD,""},{LSL,""},{LSR,""},{A,"MouseLeft"},{B,"Esc"},{X,"MouseRight"},{Y,"Enter"},{LB,"PageUp"},{RB,"PageDown"},{L3,""},{R3,"MouseMiddle"},{VIEW,"Tab"},{MENU,"MouseRight"},{L4,""},{R4,""},{L5,""},{R5,""},{LPC,"MouseRight"}};
    for(auto&[c,n]:k)key[c]=n; pointer=true;
  }
};
struct Frame { bool b[OUT_N]{}; float lx=0,ly=0,rx=0,ry=0,lt=0,rt=0; };
enum Mode { M_XBOX,M_PS,M_KBM,M_OFF };
inline const char* const MODE_NAME[]={"xbox","ps","kbm","off"};
