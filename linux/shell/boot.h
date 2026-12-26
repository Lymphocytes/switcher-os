// The start-up scene: four switches flip, light runs out along circuit traces to every kind of PC.
#pragma once
#include "kit.h"
#include <random>
struct Boot {
  static constexpr float LoaderMin=.9f,FlipGap=.15f,FlipTime=.13f,RunAt=.85f,RunTime=.95f,TitleAt=1.55f,MinEnd=3.1f,FadeTime=.5f;
  struct Trace{vector<Pt> p;float len=0,delay=0;int dev=0;Pt at{};}; vector<Trace> tr; Uint64 t0=0; float sceneAt=-1,from[4]={}; bool ready=false,over=false,clicked=false; std::mt19937 rnd{std::random_device{}()};
  std::function<void()> sound; vector<vector<Pt>> bus; vector<Pt> holes;
  const Pt mid{960,500}; const Rect blk{724,348,472,304};
  static constexpr float Half[9]={74,102,102,72,98,88,60,82,56};
  static float dist(Pt a,Pt b){return std::hypot(a.x-b.x,a.y-b.y);}
  void start(){t0=SDL_GetTicks();std::mt19937 q(23);auto R=[&](int a,int b){return (float)(a+(int)(q()%(unsigned)(b-a)));};
    for(int i=0;i<22;i++){int n=(int)R(2,7);bool ac=q()%2;float turn=q()%2?1:-1,x=R(-1,13)*160,y=R(-1,8)*150,a=R(1,5)*90,b=R(1,4)*60,c=R(1,6)*100;for(int k=0;k<n;k++){float o=k*14,o2=o*.4142f*turn;vector<Pt> p=ac?vector<Pt>{{x,y+o},{x+a-o2,y+o},{x+a+b-o2,y+o+b*turn},{x+a+b+c,y+o+b*turn}}:vector<Pt>{{x+o,y},{x+o,y+a-o2},{x+o+b*turn,y+a+b-o2},{x+o+b*turn,y+a+b+c}};bus.push_back(p);if(k%2==0){holes.push_back(p[0]);holes.push_back(p[3]);}}}
    for(int i=0;i<26;i++)holes.push_back({R(0,1920),R(0,1080)});
    vector<int> rest{3,4,5,6,7,8};std::shuffle(rest.begin(),rest.end(),rnd);vector<int> kinds{0,1,2};kinds.insert(kinds.end(),rest.begin(),rest.begin()+5);std::shuffle(kinds.begin(),kinds.end(),rnd);
    auto J=[&](int by){return (float)((int)(rnd()%(2*by+1))-by);};
    for(int i=0;i<8;i++){bool left=i%4<2,top=i<4,outer=i%4==0||i%4==3;float sx=left?-1:1,sy=top?-1:1,px=blk.x+68+(i%4)*112,py=top?blk.y:blk.b();Pt at=outer?Pt{960+sx*(690+J(45)),500+sy*(225+J(40))}:Pt{960+sx*(400+J(45)),500+sy*(350+J(20))};float half=Half[kinds[i]]+14;Trace t;t.p={{px,py}};
      if(outer){float y1=py+sy*79,d=std::fabs(at.y-y1),end=at.x-sx*half;t.p.push_back({px,y1-sy*45});t.p.push_back({px+sx*45,y1});t.p.push_back({end-sx*(d+24),y1});t.p.push_back({end-sx*24,at.y});t.p.push_back({end,at.y});}
      else{float run=std::fabs(at.y-py)-60,end=at.x-sx*half;t.p.push_back({px,py+sy*run});t.p.push_back({px+sx*60,at.y});t.p.push_back({end,at.y});}
      for(size_t k=1;k<t.p.size();k++)t.len+=dist(t.p[k-1],t.p[k]);t.delay=(rnd()%1000)/1000.f*.22f;t.dev=kinds[i];t.at=at;tr.push_back(t);}}
  static float fiddle(int i,float t){const float beat=.62f;float at=t-i*.155f;if(at<0)return 0;int n=(int)(at/beat);float k=ease(cl(std::fmod(at,beat)/FlipTime));return n%2==0?k:1-k;}
  static vector<Pt> part(const Trace&t,float len){vector<Pt> o{t.p[0]};for(size_t k=1;k<t.p.size();k++){float d=dist(t.p[k-1],t.p[k]);if(len<=d){float f=d<=0?1:len/d;o.push_back({lerp(t.p[k-1].x,t.p[k].x,f),lerp(t.p[k-1].y,t.p[k].y,f)});break;}o.push_back(t.p[k]);len-=d;}return o;}
  static void device(Gfx&g,int k,Col p,Col b,Col s){const float w=5;auto box=[&](Col f,float x,float y,float bw,float h,float r){g.fill({x,y,bw,h},r,f);g.ring({x,y,bw,h},r,p,w);};auto ln=[&](vector<Pt> v,bool c=false){g.line(v,p,w,!c,c);};auto dt=[&](float x,float y,float r){g.circle(x,y,r,p,w);};
    switch(k){case 0:box(b,-72,-66,144,98,10);box(s,-58,-52,116,70,4);g.shape({{-78,32},{78,32},{98,62},{-98,62}},b);ln({{-78,32},{78,32},{98,62},{-98,62}},true);ln({{-22,50},{22,50}});break;
      case 1:box(b,-100,-62,128,84,8);box(s,-88,-50,104,60,3);ln({{-36,22},{-36,52}});ln({{-66,54},{-6,54}});box(b,42,-72,58,128,8);dt(71,-44,13);dt(71,-10,13);ln({{60,34},{82,34}});break;
      case 2:box(b,-100,-44,200,88,30);box(s,-54,-34,108,68,4);dt(-78,-16,10);dt(78,-16,10);box(s,-88,6,20,20,4);box(s,68,6,20,20,4);break;
      case 3:box(b,-70,-22,140,62,14);ln({{-70,4},{70,4}});box(s,-52,14,18,12,3);box(s,-24,14,18,12,3);dt(48,21,7);ln({{-46,48},{-30,48}});ln({{30,48},{46,48}});break;
      case 4:box(b,-96,-72,192,108,6);box(s,-84,-60,168,84,2);ln({{-56,36},{-62,48}});ln({{56,36},{62,48}});box(b,-44,46,88,20,5);ln({{20,56},{32,56}});break;
      case 5:box(b,-86,-72,172,112,10);box(s,-74,-60,148,78,3);ln({{-8,29},{8,29}});ln({{-20,40},{-28,64},{28,64},{20,40}});break;
      case 6:box(b,-58,-62,116,116,14);dt(0,-10,36);dt(0,-10,10);for(int i=0;i<6;i++){float a=i*(float)M_PI/3;ln({{std::cos(a)*13,-10+std::sin(a)*13},{std::cos(a+.5f)*32,-10+std::sin(a+.5f)*32}});}ln({{-34,41},{34,41}});break;
      case 7:box(b,-80,-66,160,104,10);box(s,-68,-54,136,80,4);ln({{-88,48},{88,48}});box(b,-92,48,184,16,6);break;
      default:box(b,-54,-76,108,146,10);box(s,-40,-62,62,118,5);dt(-9,-34,17);dt(-9,6,17);ln({{36,-58},{36,-30}});dt(37,48,5);ln({{-28,38},{10,38}});}}
  // how much of the scene still covers Home: 1 all of it, 0 it's gone
  float draw(Gfx&g){float now=(SDL_GetTicks()-t0)/1000.f;if(sceneAt<0&&now>=LoaderMin&&(ready||now>8)){for(int i=0;i<4;i++)from[i]=fiddle(i,now);sceneAt=now;if(sound)sound();}
    float t=sceneAt<0?-1:now-sceneAt,a=1;if(t>=MinEnd&&ready){float f=(t-MinEnd)/FadeTime;if(f>=1||gStill){over=true;return 0;}a=1-f*f;}
    if(gStill&&ready&&now>1.2f){over=true;return 0;}
    g.m.busy=true;g.ga=a;Kit k(g);g.fill({-400,-400,2720,1880},0,L.ink);g.light(mid.x,mid.y,1060,760,mix(L.ink,L.tile,.75f));
    for(auto&p:bus)g.line(p,fade(L.mist,.13f),3,false);for(auto&h:holes)g.circle(h.x,h.y,5,fade(L.mist,.18f),4);
    g.shade({-400,-400,2720,700},L.ink,fade(L.ink,0),true);g.shade({-400,780,2720,700},fade(L.ink,0),L.ink,true);
    float run=t-RunAt,aura=ease(cl(run/.7f));if(aura>0)g.light(mid.x,mid.y,300+420*aura,220+260*aura,fade(L.go,.41f*aura*(.88f+.12f*std::sin(now*2.6f))));
    for(auto&q:tr){float z=cl((run-q.delay)/RunTime);z=1-(1-z)*(1-z);g.line(q.p,fade(L.mist,.27f),6,false);
      if(z>0){auto p=part(q,q.len*z);Pt hd=p.back();if(p.size()>1){g.line(p,fade(L.go,.1f),26,false);g.line(p,fade(L.go,.2f),15,false);g.line(p,mix(L.go,WHITE,.25f),6);}
        if(z<1){g.light(hd.x,hd.y,46,46,fade(mix(L.go,WHITE,.5f),.86f));g.dot(hd.x,hd.y,8,WHITE);}else{float w=std::fmod(now*.42f+q.delay*9,1.f);Pt at=part(q,q.len*w).back();g.dot(at.x,at.y,7,{1,1,1,.92f*cl((run-q.delay-RunTime)/.4f)});}}
      float lit=cl((run-q.delay-RunTime*.86f)/.28f);if(lit>0)g.light(q.at.x,q.at.y,190,150,fade(L.go,.27f*lit));float s=1+.09f*std::sin((float)M_PI*std::min(1.f,lit));g.tx=q.at.x;g.ty=q.at.y;g.ts=s;
      device(g,q.dev,mix(mix(L.mist,L.ink,.55f),WHITE,lit),mix(L.ink,L.panel,.6f),mix(mix(L.ink,L.well,.6f),L.go,lit*.85f));g.tx=g.ty=0;g.ts=1;}
    Col leg=mix(L.mist,L.ink,.25f);for(int i=0;i<4;i++){float x=blk.x+68+i*112;g.fill({x-11,blk.y-20,22,24},0,leg);g.fill({x-11,blk.b()-4,22,24},0,leg);}
    for(int i=3;i>0;i--){Rect s=blk.grow(i*6);s.y+=10;g.fill(s,40+i*6,{0,0,0,.13f});}g.fill(blk,38,mix(L.panel,WHITE,.05f));g.ring(blk,38,fade(L.mist,.27f),2);
    for(int i=0;i<4;i++){float v;if(t<0)v=fiddle(i,now);else{float f=cl((t-i*FlipGap)/FlipTime);v=from[i]+(1-from[i])*(1-(1-f)*(1-f));}Rect sl{blk.x+32+i*112,blk.y+36,72,blk.h-72};g.fill(sl,16,L.well);if(v>.02f)g.fill(sl,16,fade(L.go,v));float kh=sl.h*.5f;Rect kr{sl.x+8,sl.b()-8-kh-(sl.h-kh-16)*v,sl.w-16,kh};g.fill(kr,11,WHITE);for(int r=-1;r<=1;r++)g.line({{kr.x+14,kr.cy()+r*13},{kr.r()-14,kr.cy()+r*13}},fade(L.panel,.27f),4,false);}
    float ta=ease(cl((t-TitleAt)/.5f));if(ta>0)k.hin("Switcher OS",84,fade(L.text,ta),{560,880+(1-ta)*14,800,110},0);
    g.ga=1;return a;}
};
