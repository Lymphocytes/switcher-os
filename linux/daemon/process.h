// Turns a pad's state into a gamepad frame plus mouse movement: deadzones, curves, gyro, trackpads.
#pragma once
#include "common.h"
struct Processor {
  double mx=0,my=0,sc=0; bool gTog=false,gPrev=false,tp[2]{}; int px[2]{},py[2]{};
  static void stick(int rx,int ry,const Stick&s,float&ox,float&oy){
    double x=rx/32767.0,y=ry/32767.0,m=std::sqrt(x*x+y*y),in=s.in/100,out=1-s.out/100; ox=oy=0; if(m<1e-6||m<=in)return;
    double n=std::clamp((m-in)/std::max(out-in,.01),0.,1.);
    if(s.curve==1)n=n*n*(3-2*n)*.5+n*.5; else if(s.curve==2)n=std::sqrt(n); else if(s.curve==3)n*=n;
    n=std::clamp(n*s.sens/100,0.,1.); if(s.anti>0)n=s.anti/100+(1-s.anti/100)*n;
    ox=(float)std::clamp(x/m*n*(s.ix?-1:1),-1.,1.); oy=(float)std::clamp(y/m*n*(s.iy?-1:1),-1.,1.);
  }
  static float trig(int r,const Trig&t){double v=r/32767.0,in=t.in/100,out=1-t.out/100;if(v<=in)return 0;if(t.hair)return 1;return (float)std::clamp((v-in)/std::max(out-in,.01),0.,1.);}
  Frame build(const State&s,const Profile&p,double dt,bool guide,int&dx,int&dy,int&wheel){
    Frame f;
    for(int c=0;c<LPT;c++){ if(c==STEAM||c==LT||c==RT||!s.has(c))continue; int o=p.map[c];
      if(p.swap)o=o==O_A?O_B:o==O_B?O_A:o==O_X?O_Y:o==O_Y?O_X:o; if(o)f.b[o]=true; }
    if(guide)f.b[O_GUIDE]=true;
    stick(s.lx,s.ly,p.ls,f.lx,f.ly); stick(s.rx,s.ry,p.rs,f.rx,f.ry); f.lt=trig(s.lt,p.lt); f.rt=trig(s.rt,p.rt);
    if((s.b>>LT&1)&&f.lt<.5f)f.lt=1; if((s.b>>RT&1)&&f.rt<.5f)f.rt=1;
    if(f.b[O_LT])f.lt=1; if(f.b[O_RT])f.rt=1;
    pad(0,s,p,f); pad(1,s,p,f); gyro(s,p,dt,f);
    dx=(int)mx;dy=(int)my;mx-=dx;my-=dy; wheel=(int)(sc/120);sc-=wheel*120; return f;
  }
  void pad(int i,const State&s,const Profile&p,Frame&f){
    int role=i?p.rpad:p.lpad; bool t=s.has(i?RPT:LPT); int x=i?s.rpx:s.lpx,y=i?s.rpy:s.lpy;
    int dx=t&&tp[i]?x-px[i]:0,dy=t&&tp[i]?y-py[i]:0; tp[i]=t;px[i]=x;py[i]=y;
    if(role==P_MOUSE){double k=p.padSens/100/40;mx+=dx*k;my-=dy*k;}
    else if(role==P_SCROLL)sc+=dy*p.scrollSens/100/12;
    else if((role==P_RSTICK||role==P_LSTICK)&&t){float a=std::clamp(x/26000.f,-1.f,1.f),b=std::clamp(y/26000.f,-1.f,1.f);
      if(role==P_RSTICK){f.rx=add(f.rx,a);f.ry=add(f.ry,b);}else{f.lx=add(f.lx,a);f.ly=add(f.ly,b);}}
    else if(role==P_DPAD&&s.has(i?RPC:LPC)){if(std::abs(x)>std::abs(y))f.b[x>0?O_RIGHT:O_LEFT]=true;else f.b[y>0?O_UP:O_DOWN]=true;}
  }
  void gyro(const State&s,const Profile&p,double dt,Frame&f){
    auto&g=p.gyro; if(!g.target||!s.imu)return; bool b=s.has(g.btn); if(b&&!gPrev)gTog=!gTog; gPrev=b;
    if(!(g.act==0||(g.act==1&&b)||(g.act==2&&gTog)))return;
    const double k=2000.0/32768; double yaw=(g.roll?s.gy:-s.gz)*k,pit=s.gx*k;
    if(std::abs(yaw)<g.dead)yaw=0; if(std::abs(pit)<g.dead)pit=0; if(g.ix)yaw=-yaw; if(g.iy)pit=-pit;
    if(g.target==3){mx+=yaw*dt*12*g.sx/100;my-=pit*dt*12*g.sy/100;return;}
    double x=yaw/120*g.sx/100,y=pit/120*g.sy/100,m=std::sqrt(x*x+y*y); if(m>1e-4){double n=std::min(1.,.12+m*.88);x=x/m*n;y=y/m*n;}
    if(g.target==1){f.rx=add(f.rx,(float)x);f.ry=add(f.ry,(float)y);}else{f.lx=add(f.lx,(float)x);f.ly=add(f.ly,(float)y);}
  }
  static float add(float a,float b){return std::clamp(a+b,-1.f,1.f);}
};
