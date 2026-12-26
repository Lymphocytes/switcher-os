// The looks, and the parts every screen is built from. Same numbers as the Windows version.
#pragma once
#include "gfx.h"
enum Hue{Green,Blue,Violet,Pink,Teal,Amber,Red,Grey};
enum class Plate{Fill,FillEdge,GlowEdge,Gradient,DoubleEdge}; enum class Btn{Bright,DarkColour,DarkSymbols,Light,White}; enum class Fam{Letters,PlayStation,Nintendo};
struct Look { string id,name,about; Col ink,panel,well,tile,key,text,mist,go,goDeep,edge,knobInk,dot; std::pair<Col,Col> hues[8]; string font="main",head="head",icons="icons-fill"; float ts=1,hs=1,corner=1; bool square=false; Plate plate=Plate::Fill; Btn btn=Btn::Bright; string wall="Midnight"; };
inline Look brand(string id,string name,string about,std::initializer_list<int> c,int k,int p,int rk,int rp,string font,string icons,float ts,float hs,float corner,bool sq,Plate pl,Btn b,string wall){
  const int*v=c.begin();Look l{id,name,about,C(v[0]),C(v[1]),C(v[2]),C(v[3]),C(v[4]),C(v[5]),C(v[6]),C(v[7]),C(v[8]),C(v[9]),C(v[10]),C(v[11]),{},font,font,icons,ts,hs,corner,sq,pl,b,wall};
  for(int i=0;i<8;i++)l.hues[i]=i==Red?std::pair{C(rk),C(rp)}:std::pair{C(k),C(p)};return l;}
inline vector<Look> makeLooks(){ vector<Look> v;
  auto o=brand("Switcher","Switcher OS","The original deep blue look",{0x070d2b,0x0a1238,0x18235c,0x1a2766,0x25337c,0xf4f6ff,0xb3bfec,0x23d366,0x0b8f42,0xf4f6ff,0x0a1030,0x5aa2ff},0,0,0,0,"main","icons-fill",.92f,.83f,1,false,Plate::Fill,Btn::Bright,"Midnight");o.head="head";
  const int h[8][2]={{0x2ddc70,0x0b8f42},{0x5aa2ff,0x1c5ce0},{0xab84ff,0x6b38e6},{0xff72b0,0xd02a78},{0x2ad4c4,0x07857f},{0xffb83d,0xb56400},{0xff6a5a,0xcf3026},{0xaab6e6,0x47549a}};for(int i=0;i<8;i++)o.hues[i]={C(h[i][0]),C(h[i][1])};v.push_back(o);
  v.push_back(brand("Green","Green","Charcoal and green, outlined pictures",{0x0e0f10,0x17181a,0x2a2c2e,0x2d2f32,0x3a3d40,0xffffff,0xbdc1c6,0x54b948,0x107c10,0xffffff,0xffffff,0x107c10},0x3b3e42,0x107c10,0x7a2b26,0xb3261e,"green","icons-regular",.94f,.84f,.5f,false,Plate::FillEdge,Btn::DarkColour,"Green"));
  v.push_back(brand("Midnight","Midnight","Midnight blue, light lines and a soft glow",{0x05070f,0x0b101d,0x1a2236,0x19233a,0x25304b,0xffffff,0xaebbd4,0x3d9bff,0x0070d1,0xffffff,0xffffff,0x0070d1},0x233252,0x0062b8,0x5a2333,0xb8274a,"midnight","icons-light",.92f,.84f,1.1f,false,Plate::GlowEdge,Btn::DarkSymbols,"Deep blue"));
  v.push_back(brand("Slate","Slate","Slate blue with bright blue highlights",{0x0e141b,0x171d25,0x283340,0x23303e,0x33424f,0xffffff,0xa9b8c6,0x59bf40,0x3c8f2a,0xffffff,0x0e141b,0x1a9fff},0x66c0f4,0x1a77d4,0xf08a7c,0xc0392b,"slate","icons-fill",.95f,.84f,.35f,true,Plate::Gradient,Btn::Light,"Slate"));
  v.push_back(brand("Red","Red","Charcoal and red with a neon blue edge",{0x1b1b1d,0x28282b,0x3c3c40,0x3a3a3e,0x4b4b50,0xffffff,0xc4c4ca,0x00c3e3,0x008ba3,0x2fe3ff,0x28282b,0xe60012},0xf2f2f4,0xd3000f,0xffb3b3,0x8c0a12,"red","icons-bold",.84f,.78f,1.35f,false,Plate::DoubleEdge,Btn::White,"Red"));
  return v;}
inline vector<Look> LOOKS=makeLooks(); inline Look L=LOOKS[0]; inline Fam gPad=Fam::Letters;
inline const Look& findLook(const string&id){for(auto&l:LOOKS)if(l.id==id)return l;return LOOKS[0];}
const Col BAD=C(0xff7a6c),WARN=C(0xffb83d);

inline string u8(int c){string s;if(c<0x80)s+=(char)c;else if(c<0x800){s+=(char)(0xC0|c>>6);s+=(char)(0x80|(c&63));}else{s+=(char)(0xE0|c>>12);s+=(char)(0x80|(c>>6&63));s+=(char)(0x80|(c&63));}return s;}
#define IC(n,c) constexpr int I_##n=c;
IC(wifi,0xE701)IC(bt,0xE702)IC(shield,0xE705)IC(sun,0xE706)IC(moon,0xE708)IC(plane,0xE709)IC(plus,0xE710)IC(x,0xE711)IC(gear,0xE713)IC(video,0xE714)IC(people,0xE716)IC(pin,0xE718)IC(store,0xE719)IC(apps,0xE71D)IC(mic,0xE720)IC(search,0xE721)IC(right,0xE72A)IC(left,0xE72B)IC(refresh,0xE72C)IC(lock,0xE72E)IC(star,0xE734)IC(window,0xE737)IC(check,0xE73E)IC(full,0xE740)IC(exit,0xE748)IC(trash,0xE74D)IC(mute,0xE74F)IC(keyboard,0xE765)IC(sound,0xE767)IC(play,0xE768)IC(pause,0xE769)IC(pc,0xE770)IC(brush,0xE771)IC(globe,0xE774)IC(unpin,0xE77A)IC(undo,0xE7A7)IC(eye,0xE7B3)IC(warn,0xE7BA)IC(move,0xE7C2)IC(file,0xE7C3)IC(stack,0xE7C4)IC(power,0xE7E8)IC(monitor,0xE7F4)IC(speaker,0xE7F5)IC(phones,0xE7F6)IC(pad,0xE7FC)IC(home,0xE80F)IC(history,0xE81C)IC(clock,0xE823)IC(bulb,0xE82F)IC(plug,0xE839)IC(batt,0xE83F)IC(wifi1,0xE872)IC(wifi2,0xE873)IC(vib,0xE877)IC(usb,0xE88E)IC(prev,0xE892)IC(next,0xE893)IC(download,0xE896)IC(text,0xE8A5)IC(open,0xE8A7)IC(swap,0xE8AB)IC(film,0xE8B2)IC(folder,0xE8B7)IC(bubble,0xE8BD)IC(disk,0xE8CE)IC(music,0xE8D6)IC(books,0xE8F1)IC(wrench,0xE90F)IC(picture,0xE91B)IC(minus,0xE921)IC(windows,0xE923)IC(info,0xE946)IC(mouse,0xE962)IC(fit,0xE9A6)IC(sliders,0xE9E9)IC(bell,0xEA8F)IC(charge,0xEA93)IC(steam,0xF000)IC(list,0xF001)IC(bksp,0xF002)IC(shift,0xF003)IC(copy,0xF004)IC(dots,0xF005)IC(batt0,0xF006)IC(batt1,0xF007)IC(palette,0xF009)IC(gauge,0xF00D)IC(batt3,0xF00E)IC(cube,0xF00F)IC(wand,0xF010)IC(micoff,0xF781)IC(ps,0xF100)
#undef IC

struct Row {
  int icon=0; Hue hue=Blue; string title,sub,value; int on=-1; float level=-1; int end=0; string header; bool dim=false; string image; bool longSub=false;
  std::function<void()> a,x,y; std::function<void(int)> lr; float h=0;
};
struct ListState { int sel=0; float scroll=0; string key="l"; };

struct Kit {
  Gfx&g; Kit(Gfx&g):g(g){}
  string F(bool b)const{return L.font+(b?"-b":"-r");}
  float tw(const string&s,float px,bool b=false){return g.width(s,F(b),px*L.ts);}
  void t(const string&s,float px,bool b,Col c,float x,float my){g.text(s,F(b),px*L.ts,c,x,my);}
  void tin(const string&s,float px,bool b,Col c,Rect r,int al=-1){string q=g.fit(s,F(b),px*L.ts,r.w);float w=al>-1?tw(q,px,b):0;t(q,px,b,c,al==0?r.cx()-w/2:al==1?r.r()-w:r.x,r.cy());}
  float hw(const string&s,float px){return g.width(s,L.head+"-b",px*L.hs);}
  void h(const string&s,float px,Col c,float x,float my){g.text(s,L.head+"-b",px*L.hs,c,x,my);}
  void hin(const string&s,float px,Col c,Rect r,int al=-1){string q=g.fit(s,L.head+"-b",px*L.hs,r.w);float w=al>-1?hw(q,px):0;h(q,px,c,al==0?r.cx()-w/2:al==1?r.r()-w:r.x,r.cy());}
  float para(const string&s,float px,Col c,Rect r,int al=-1,bool b=false){float lh=px*1.28f,y=r.y;for(auto&l:g.wrap(s,F(b),px*L.ts,r.w)){if(y+lh>r.b()+2)break;tin(l,px,b,c,{r.x,y,r.w+4,lh},al);y+=lh;}return y;}
  void pic(int i,float px,Col c,float cx,float cy){
    if(i==I_ps){float q=px*.2f,w=px*.085f;g.line({{cx-px*.25f,cy-px*.42f},{cx-px*.07f,cy-px*.1f},{cx-px*.43f,cy-px*.1f}},c,w,false,true);g.circle(cx+px*.25f,cy-px*.25f,px*.16f,c,w);float x=cx-px*.25f,y=cy+px*.27f;q=px*.14f;g.line({{x-q,y-q},{x+q,y+q}},c,w);g.line({{x-q,y+q},{x+q,y-q}},c,w);g.ring({cx+px*.1f,cy+px*.12f,px*.3f,px*.3f},px*.02f,c,w);return;}
    string s=u8(i);g.text(s,L.icons,px,c,cx-g.width(s,L.icons,px)/2,cy);}
  // ---- controller buttons
  static Fam fam(){return gPad;}   // the pictures follow the controller, not the theme
  static bool capd(const string&b){return gIn!=In::Pad&&!(gIn==In::Mouse&&(b=="A"||b=="B"));}   // drawn as a key on the keyboard
  static std::pair<string,int> nameOf(string b){Fam f=fam();
    if(gIn!=In::Pad){static const std::map<string,string> K{{"A","Enter"},{"B","Esc"},{"X","Del"},{"Y","Ins"},{"LB","PgUp"},{"RB","PgDn"},{"Menu","F1"},{"View","F2"},{"Dots","F3"},{"Home","Home"}};if(auto i=K.find(b);i!=K.end())return{i->second,0};return{b,0};}
    if(f==Fam::PlayStation){if(b=="LB")return{"L1",0};if(b=="RB")return{"R1",0};if(b=="LT")return{"L2",0};if(b=="RT")return{"R2",0};if(b=="Menu")return{"",I_list};if(b=="View")return{"",I_copy};if(b=="Dots")return{"•••",0};if(b=="Home")return{"PS",0};return{b,0};}
    bool n=f==Fam::Nintendo;if(n){if(b=="A")b="B";else if(b=="B")b="A";else if(b=="X")b="Y";else if(b=="Y")b="X";}
    if(n){if(b=="LB")return{"L",0};if(b=="RB")return{"R",0};if(b=="LT")return{"ZL",0};if(b=="RT")return{"ZR",0};if(b=="Menu")return{"",I_plus};if(b=="View")return{"",I_minus};}
    if(b=="Menu")return{"",I_list};if(b=="View")return{"",I_copy};if(b=="Dots")return{"•••",0};if(b=="Home")return{"",I_home};return{b,0};}
  static string say(const string&b){Fam f=fam();if(gIn==In::Pad&&f==Fam::PlayStation){if(b=="A")return"✕";if(b=="B")return"○";if(b=="X")return"□";if(b=="Y")return"△";}return nameOf(b).first.empty()?b:nameOf(b).first;}
  float bw(const string&b,float d){if(gIn==In::Mouse&&!capd(b))return d*.72f;auto[t,i]=nameOf(b);if(i||t.size()<=1)return d;return std::max(d,tw(t,d*.5f,true)+d*.55f);}
  float button(const string&b,float x,float y,float d){
    if(gIn==In::Mouse&&!capd(b)){Rect r{x+d*.03f,y+d*.02f,d*.66f,d*.96f};float rad=r.w/2,hh=r.h*.42f;g.fill(r,rad,L.text);g.fill(r.grow(-d*.06f),rad-d*.06f,L.knobInk);bool l=b=="A";float in=d*.1f;Rect q{l?r.x+in:r.cx()+d*.025f,r.y+in,r.w/2-in-d*.025f,hh};g.fill(q,q.w*.7f,L.go);g.fill({r.x+in,r.y+hh+in*.6f,r.w-2*in,d*.05f},0,L.text);return d*.72f;}
    if(capd(b)){float w=bw(b,d);Rect r{x,y+d*.06f,w,d*.88f};auto t=nameOf(b).first;g.fill(r,d*.2f,mix(L.key,BLACK,.45f));r.h-=d*.1f;g.fill(r,d*.2f,mix(L.key,WHITE,.14f));this->t(t,d*.46f,true,L.text,r.cx()-tw(t,d*.46f,true)/2,r.cy());return w;}
    bool face=b=="A"||b=="B"||b=="X"||b=="Y";auto[t,i]=nameOf(b);float w=bw(b,d);Rect r{x,y,w,d};bool round=w<=d+.5f;float rad=round?d/2:d*.27f;if(!round){r.y+=d*.06f;r.h-=d*.12f;}
    Col let=b=="A"?C(0x3ddc6c):b=="B"?C(0xff5f52):b=="X"?C(0x4f9dff):b=="Y"?C(0xffc53a):L.text;bool dark=L.btn==Btn::DarkColour||L.btn==Btn::DarkSymbols;
    if(face&&fam()==Fam::PlayStation){Col c=b=="A"?C(0x7cb2e8):b=="B"?C(0xff6666):b=="X"?C(0xff69b4):C(0x40e2a0);bool br=L.btn==Btn::Bright;g.fill(r,rad,br?c:dark?C(0x141b2a):WHITE);if(dark)g.ring(r.grow(-d*.02f),rad,{1,1,1,.47f},d*.035f);
      Col k=br||!dark?C(0x0a1030):c;float cx=r.cx(),cy=r.cy(),q=d*.21f,pw=std::max(1.5f,d*.075f);
      if(b=="A"){g.line({{cx-q,cy-q},{cx+q,cy+q}},k,pw);g.line({{cx-q,cy+q},{cx+q,cy-q}},k,pw);}else if(b=="B")g.circle(cx,cy,q*1.12f,k,pw);else if(b=="X")g.ring({cx-q,cy-q,q*2,q*2},1,k,pw);else g.line({{cx,cy-q*1.25f},{cx+q*1.2f,cy+q*.8f},{cx-q*1.2f,cy+q*.8f}},k,pw,false,true);return w;}
    Col f,k;switch(L.btn){case Btn::DarkColour:f=C(0x0c0d0e);k=face?let:L.text;break;case Btn::DarkSymbols:f=C(0x141b2a);k=L.text;break;case Btn::Light:f=C(0xd6dee6);k=C(0x0e141b);break;case Btn::White:f=WHITE;k=C(0x28282b);break;default:f=face?let:C(0xcdd6f7);k=L.knobInk;}
    g.fill(r,rad,f);if(dark)g.ring(r.grow(-d*.02f),rad,{1,1,1,.47f},std::max(1.f,d*.035f));
    if(i)pic(i,d*.58f,k,r.cx(),r.cy());else{float px=d*(t.size()>1?.5f:.6f);this->t(t,px,true,k,r.cx()-tw(t,px,true)/2,r.cy());}return w;}
  typedef vector<std::pair<string,string>> Keys;   // "LB RB" shows two buttons
  float promptsAt(float x,float my,float d,float px,float gap,const Keys&v){for(auto&[b,l]:v){if(l.empty())continue;float x0=x;size_t i=0;while(i<b.size()){size_t e=b.find(' ',i);if(e==string::npos)e=b.size();x+=button(b.substr(i,e-i),x,my-d/2,d)+8;i=e+1;}x+=4;t(l,px,true,L.text,x,my);x+=tw(l,px,true);if(b.find(' ')==string::npos)g.hit({x0-8,my-d*.75f,x-x0+16,d*1.5f},[b=b](float){gPress(b);});x+=gap;}return x;}
  float promptsW(float d,float px,float gap,const Keys&v){float x=0;for(auto&[b,l]:v){if(l.empty())continue;size_t i=0;while(i<b.size()){size_t e=b.find(' ',i);if(e==string::npos)e=b.size();x+=bw(b.substr(i,e-i),d)+8;i=e+1;}x+=4+tw(l,px,true)+gap;}return x-gap;}
  void prompts(const Keys&v,float x=96){promptsAt(x,1014,44,28,40,v);}
  // ---- parts
  void knob(Rect r,int icon,Hue h,float f=0){auto&[k,p]=L.hues[h];g.fill(r,L.square?r.w*.2f:r.w/2,mix(k,WHITE,f));pic(icon,r.w*.58f,f>.5f?p:L.knobInk,r.cx(),r.cy());}
  void plate(Rect r,Col c,float s=1,float press=0,float corner=16){if(s<=.01f)return;float rad=corner*L.corner;if(press>0)c=mix(c,WHITE,press*.3f);
    for(int i=3;i>=1;i--){Rect q=r.grow(i*3-2);q.y+=7;g.fill(q,rad+i*3,{0,0,0,.08f*s});}
    Col f=fade(c,s),e=fade(L.edge,s);
    switch(L.plate){case Plate::Gradient:g.grad(r,rad,fade(mix(c,WHITE,.12f),s),fade(mix(c,BLACK,.18f),s));break;
      case Plate::FillEdge:g.fill(r,rad,f);g.ring(r.grow(3.5f),rad+3,e,3);break;
      case Plate::GlowEdge:for(int i=3;i>=1;i--)g.ring(r.grow(i*3),rad+i*3,C(0x78beff,.1f*s),5);g.fill(r,rad,f);g.ring(r,rad,fade(e,.9f),2);break;
      case Plate::DoubleEdge:g.fill(r,rad,f);g.ring(r.grow(5),rad+5,e,4);break; default:g.fill(r,rad,f);}}
  void coverEdge(Rect r,float f,float corner=10){if(f<=.01f)return;float w=7*f,rad=corner*L.corner;if(L.plate==Plate::GlowEdge){for(int i=3;i>=1;i--)g.ring(r.grow(i*4),rad+i*4,C(0x78beff,.13f*f),7);w=4*f;}g.ring(r.grow(w/2+1),rad+w/2,fade(L.edge,f),w);}
  void lever(float x,float y,float k,float v){Rect s{x+10*k,y+42*k,68*k,16*k};g.fill(s,8*k,mix(L.well,WHITE,.18f));if(v>0)g.fill(s,8*k,fade(L.go,v));double a=(-40+80*v)*M_PI/180;float px=x+44*k,py=y+50*k,sa=(float)std::sin(a),ca=(float)std::cos(a);
    g.line({{px+sa*2*k,py-ca*2*k},{px+sa*34*k,py-ca*34*k}},C(0xe8ecff),8*k);float bx=px+sa*36*k,by=py-ca*36*k;g.dot(bx,by,14*k,mix(mix(L.mist,L.well,.15f),mix(L.go,WHITE,.15f),v));g.dot(bx-4*k,by-5*k,3.4f*k,{1,1,1,.59f});}
  void slider(Rect r,float v,float f,bool grip=true){v=cl(v);g.fill(r,r.h/2,{0,0,0,.47f});if(v>0)g.fill({r.x,r.y,std::max(r.h,r.w*v),r.h},r.h/2,mix(L.go,WHITE,f));if(grip)g.dot(r.x+r.w*v,r.cy(),r.h*1.33f,L.text);}
  void row(Rect r,const Row&it,float f,const string&key){const float kn=56;float x=r.x+22+10*f,cy=r.cy(),a=it.dim?.5f:1;
    if(!it.image.empty()&&g.picture(it.image,{x,cy-kn/2,kn,kn},8,1,a,false,256))x+=kn+20;else if(it.icon){g.ga*=a;knob({x,cy-kn/2,kn,kn},it.icon,it.hue,f);g.ga/=a;x+=kn+20;}
    Col mist=fade(mix(L.mist,WHITE,f),a),chalk=fade(mix(L.text,WHITE,f),a);float right=r.r()-24;
    if(it.end){pic(it.end,28,mist,right-14,cy);right-=42;}
    if(it.on>=0){float v=g.m.to("lever "+key+it.title,it.on?1:0,260,true);lever(right-88,cy-34,1,v);right-=104;}
    if(!it.value.empty()){float w=std::min(tw(it.value,27,true)+2,r.w*(it.level>=0?.24f:.5f));tin(it.value,27,true,mist,{right-w,r.y,w+2,r.h},1);right-=(it.level>=0?std::max(w,78.f):w)+18;}
    if(it.level>=0){float sw=std::min(250.f,r.w*.34f);slider({right-sw,cy-6,sw,12},g.m.to("level "+key+it.title,it.level,90),f);right-=sw+28;}
    float w=right-x;if(it.sub.empty())tin(it.title,31,true,chalk,{x,r.y,w,r.h});
    else if(it.longSub){tin(it.title,31,true,chalk,{x,r.y+6,w,38});para(it.sub,24,mist,{x,r.y+46,w,r.h-48});}
    else{tin(it.title,31,true,chalk,{x,cy-36,w,38});tin(it.sub,24,false,mist,{x,cy+2,w,30});}}
  static float rowH(const Row&r,bool first){return !r.header.empty()?(first?46:60):r.h>0?r.h:84;}
  void list(ListState&s,const vector<Row>&rows,Rect v,float pull=22,bool focus=true,float press=0,std::function<void(int)> click=nullptr){if(rows.empty())return;
    vector<float> ys{0};for(size_t i=0;i<rows.size();i++)ys.push_back(ys.back()+rowH(rows[i],i==0));s.sel=std::clamp(s.sel,0,(int)rows.size()-1);
    float top=ys[s.sel],h=ys[s.sel+1]-top;if(s.sel>0&&!rows[s.sel-1].header.empty()){h+=top-ys[s.sel-1];top=ys[s.sel-1];}
    float peek=s.sel<(int)rows.size()-1&&top>0?24:0;if(top+h+peek>s.scroll+v.h)s.scroll=top+h+peek-v.h;if(top-peek<s.scroll)s.scroll=top-peek;s.scroll=std::clamp(s.scroll,0.f,std::max(0.f,ys.back()-v.h));
    float sc=g.m.to(s.key+" scroll",s.scroll,220);bool lit=focus&&rows[s.sel].header.empty();Rect p{};
    g.clip({v.x-16,v.y-8,v.w+pull+32,v.h+16});
    if(lit){float py=g.m.to(s.key+" y",ys[s.sel],190,true),ph=g.m.to(s.key+" h",ys[s.sel+1]-ys[s.sel],160);Col c=L.hues[rows[s.sel].hue].second;c={g.m.to(s.key+" r",c.r,160),g.m.to(s.key+" g",c.g,160),g.m.to(s.key+" b",c.b,160),1};p={v.x,v.y+py-sc,v.w+pull-10*press,ph};plate(p,c,1,press);}
    else if(rows[s.sel].header.empty())g.fill({v.x,v.y+ys[s.sel]-sc,v.w,ys[s.sel+1]-ys[s.sel]},16*L.corner,fade(L.key,.9f));
    for(size_t i=0;i<rows.size();i++){Rect r{v.x,v.y+ys[i]-sc,v.w,ys[i+1]-ys[i]};if(r.b()<v.y-16||r.y>v.b()+16)continue;if(!rows[i].header.empty()){t(rows[i].header,25,true,L.mist,r.x+22,r.b()-20);continue;}
      if(!rows[i].dim||click)g.hit(r,[&s,i,click,lr=rows[i].lr&&!rows[i].a,mid=g.X(r.r()-24-96-std::min(250.f,r.w*.34f)/2)](float x){if(click){click((int)i);return;}s.sel=(int)i;gPress(lr?x<mid?"Left":"Right":"A");});
      float f=0;if(lit){float o=std::min(p.b(),r.b())-std::max(p.y,r.y);f=cl(o/r.h*1.6f-.6f);}r.w+=(pull-4)*f;row(r,rows[i],f,s.key);}
    g.unclip();}
  void tile(Rect r,float f,Hue h,int icon,float k=.46f){r=r.grow(r.w*.045f*f);g.fill(r,16*L.corner,L.tile);if(f>0)plate(r,L.hues[h].second,f);Col c=L.hues[h].first;float br=(std::max({c.r,c.g,c.b})+std::min({c.r,c.g,c.b}))/2;pic(icon,r.h*k,mix(br<.4f?L.text:c,WHITE,f),r.cx(),r.cy());}
  void field(Rect r,const string&s,const string&hint,float f,bool caret,int icon=I_search){float rad=18*std::min(1.f,L.corner*1.2f);g.fill(r,rad,mix(L.well,WHITE,f));if(f<.5f)g.ring(r,rad,fade(L.mist,.35f),2);Col mist=mix(L.mist,C(0x525c82),f),ink=mix(L.text,C(0x0a1030),f);pic(icon,40,mist,r.x+50,r.cy());
    float x=r.x+94,w=r.r()-x-28,w2=s.empty()?0:tw(s,36,true),tx=x-(caret?std::max(0.f,w2-w+10):0);g.clip({x,r.y,w,r.h});if(s.empty())t(hint,36,false,mist,x+(caret?14:0),r.cy());else t(s,36,true,ink,tx,r.cy());if(caret)g.fill({tx+w2+4,r.cy()-23,4,46},1,L.hues[Blue].second);g.unclip();}
  void battery(float cx,float cy,float d,int pct,bool charging,bool have){if(!have){pic(I_pad,d,fade(L.mist,.55f),cx,cy);g.line({{cx-d*.4f,cy+d*.38f},{cx+d*.4f,cy-d*.38f}},BAD,d*.08f);return;}if(pct<0){pic(I_pad,d,L.mist,cx,cy);return;}pic(charging?I_charge:pct>85?I_batt3:pct>55?I_batt:pct>25?I_batt1:I_batt0,d,pct<=20&&!charging?BAD:L.mist,cx,cy);}
  vector<Rect> tabs(float x,float y,const vector<std::pair<int,string>>&v,int sel,const string&key,bool brief,std::function<void(int)> click=nullptr){float h=64,cy=y+32,d=38,pad=brief?15:24;vector<Rect> q;x+=button("LB",x,cy-d/2,d)+12;
    for(size_t i=0;i<v.size();i++){float s=g.m.to(key+" s"+std::to_string(i),(int)i==sel?1:0,200),lw=tw(v[i].second,29,true)+2,w=pad*2+(v[i].first?32:0)+(lw+(v[i].first?12:0))*(brief?s:1);q.push_back({x,y,w,h});x+=w+(brief?6:12);}
    Rect to=q[sel];g.fill({g.m.to(key+" x",to.x,200),y,g.m.to(key+" w",to.w,200),h},32*std::min(1.f,L.corner*1.2f),L.text);
    for(size_t i=0;i<v.size();i++){if(click)g.hit(q[i],[click,i](float){click((int)i);});float s=g.m.to(key+" s"+std::to_string(i),(int)i==sel?1:0,200),tx=q[i].x+pad;Col c=mix(L.mist,L.ink,s);if(v[i].first){pic(v[i].first,32,c,tx+16,cy);tx+=44;}if(!brief||s>.35f)t(v[i].second,29,true,fade(c,brief?(s-.35f)/.65f:1),tx,cy);}
    button("RB",x,cy-d/2,d);return q;}
  void loading(float cx,float y,float k){double q=SDL_GetTicks()/900.0;int s=(int)q%2;float p=(float)(q-std::floor(q)),e=p<.55f?0:1-std::pow(1-(p-.55f)/.45f,3.f);bool still=gStill||gSlow;lever(cx-44*k,y,k,still?1:s?1-e:e);if(!still)g.m.busy=true;}
};
