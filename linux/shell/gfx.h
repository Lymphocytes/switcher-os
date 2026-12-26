// Drawing: smooth-edged shapes, text and pictures on an SDL renderer, in units of a 1920 by 1080 screen.
#pragma once
#include <SDL3/SDL.h>
#include <SDL3_ttf/SDL_ttf.h>
#include <SDL3_image/SDL_image.h>
#include <algorithm>
#include <cmath>
#include <condition_variable>
#include <deque>
#include <functional>
#include <map>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <thread>
#include <unordered_map>
#include <vector>
using std::string; using std::vector;

struct Col { float r=0,g=0,b=0,a=1; };
inline Col C(int h,float a=1){return {(h>>16&255)/255.f,(h>>8&255)/255.f,(h&255)/255.f,a};}
inline float cl(float x,float a=0,float b=1){return std::min(b,std::max(a,x));}
inline float lerp(float a,float b,float k){return a+(b-a)*k;}
inline float ease(float x){return x*x*(3-2*x);}
inline Col mix(Col a,Col b,float t){t=cl(t);return {lerp(a.r,b.r,t),lerp(a.g,b.g,t),lerp(a.b,b.b,t),lerp(a.a,b.a,t)};}
inline Col fade(Col c,float a){c.a*=cl(a);return c;}
const Col WHITE{1,1,1,1},BLACK{0,0,0,1};
struct Rect { float x=0,y=0,w=0,h=0; float r()const{return x+w;} float b()const{return y+h;} float cx()const{return x+w/2;} float cy()const{return y+h/2;} Rect grow(float d)const{return{x-d,y-d,w+2*d,h+2*d};} };
struct Pt { float x,y; };

// Runs a function on the interface thread (defined in main.cpp).
void post(std::function<void()>);
inline bool gStill=false;          // "Fewer animations"
inline bool gSlow=false;           // the processor is drawing: endless pictures stand still

// Moving numbers. Everything on screen that slides, fades or swings goes through here.
struct Motion {
  struct V{float from,to;Uint64 at;float ms;bool spring;};
  std::unordered_map<string,V> v; bool busy=false;
  static float out(float x){return 1-(1-x)*(1-x)*(1-x);}
  static float back(float x){const float c=1.2f;x-=1;return 1+(c+1)*x*x*x+c*x*x;}
  float now(const V&q){if(gStill)return q.to;float k=(SDL_GetTicks()-q.at)/q.ms;if(k>=1)return q.to;busy=true;return lerp(q.from,q.to,q.spring?back(k):out(k));}
  float to(const string&k,float t,float ms=180,bool spring=false){
    auto i=v.find(k); if(i==v.end()){v[k]={t,t,0,1,false};return t;}
    float n=now(i->second); if(i->second.to!=t){i->second={n,t,SDL_GetTicks(),ms,spring};busy=!gStill;if(gStill)return t;} return n;}
  float from(const string&k,float f,float t,float ms=250){if(!v.count(k)){v[k]={f,t,SDL_GetTicks(),ms,false};busy=true;return gStill?t:f;}return to(k,t,ms);}
  void set(const string&k,float x){v[k]={x,x,0,1,false};}
  void forget(const string&p){for(auto i=v.begin();i!=v.end();)if(i->first.rfind(p,0)==0)i=v.erase(i);else ++i;}
};

// Fonts are shared by both windows.
struct Fonts {
  string dir; std::map<std::pair<string,int>,TTF_Font*> f; std::map<int,TTF_Font*> fb;
  TTF_Font* get(const string&n,float px){int s=std::max(6,(int)std::lround(px*4));auto&q=f[{n,s}];if(q)return q;
    q=TTF_OpenFont((dir+"/"+n+".ttf").c_str(),s/4.f);if(!q){SDL_Log("font %s: %s",n.c_str(),SDL_GetError());return nullptr;}
    TTF_SetFontHinting(q,TTF_HINTING_LIGHT_SUBPIXEL);
    if(n.rfind("icons",0)){auto&b=fb[s];if(!b)for(auto p:{"/usr/share/fonts/TTF/DejaVuSans.ttf","/usr/share/fonts/dejavu/DejaVuSans.ttf"})if((b=TTF_OpenFont(p,s/4.f)))break;if(b)TTF_AddFallbackFont(q,b);}
    return q;}
};
inline Fonts gFonts;

// Pictures are read and decoded away from the interface thread.
struct Pictures {
  std::map<string,std::shared_ptr<SDL_Surface>> done; std::set<string> asked; std::deque<std::pair<string,int>> q; std::mutex m; std::condition_variable cv; std::thread th; bool started=false;
  void work(){for(;;){std::pair<string,int> p;{std::unique_lock l(m);cv.wait(l,[&]{return !q.empty();});p=q.front();q.pop_front();}
      SDL_Surface*s=IMG_Load(p.first.c_str()); if(s){if(s->w>p.second){SDL_Surface*t=SDL_ScaleSurface(s,p.second,std::max(1,s->h*p.second/s->w),SDL_SCALEMODE_LINEAR);if(t){SDL_DestroySurface(s);s=t;}}
        SDL_Surface*c=SDL_ConvertSurface(s,SDL_PIXELFORMAT_RGBA32);SDL_DestroySurface(s);s=c;}
      std::shared_ptr<SDL_Surface> sp(s,[](SDL_Surface*x){if(x)SDL_DestroySurface(x);}); post([this,k=p.first,sp]{if(done.size()>160)done.clear(),asked.clear();done[k]=sp;asked.insert(k);});}}
  std::shared_ptr<SDL_Surface> get(const string&f,int maxw){auto i=done.find(f);if(i!=done.end())return i->second;
    if(asked.insert(f).second){std::lock_guard l(m);if(!started){started=true;std::thread([this]{work();}).detach();}q.push_back({f,maxw});cv.notify_one();}return nullptr;}
};
inline Pictures gPics;

// What was used last, so the button guide can show the right thing: the controller, a keyboard or a mouse.
enum class In{Pad,Keys,Mouse}; inline In gIn=In::Pad; inline std::function<void(const string&)> gPress;   // presses a controller button from a click

struct Gfx {
  struct Hit{SDL_FRect r;std::function<void(float)> f;}; vector<Hit> hits;   // what can be clicked, in screen dots. The last one is on top
  void hit(Rect q,std::function<void(float)> f){if(ga<.5f)return;SDL_FRect a{X(q.x),Y(q.y),S(q.w),S(q.h)};if(!clips.empty()){SDL_FRect c,o;SDL_RectToFRect(&clips.back(),&c);if(!SDL_GetRectIntersectionFloat(&a,&c,&o))return;a=o;}hits.push_back({a,f});}
  SDL_Window* win=nullptr; SDL_Renderer* r=nullptr; float u=1,ox=0,oy=0; int W=0,H=0;
  float tx=0,ty=0,ts=1,ga=1;       // extra move, zoom and see-through for what's drawn next
  Motion m;
  struct Tex{SDL_Texture*t;float w,h;Uint64 used;};
  std::unordered_map<string,Tex> txt; std::unordered_map<string,Tex> pic; std::unordered_map<string,std::pair<float,float>> wid;
  vector<SDL_Vertex> vx; vector<int> ix;
  void begin(){SDL_GetRenderOutputSize(r,&W,&H);u=std::min(W/1920.f,H/1080.f);ox=(W-1920*u)/2;oy=(H-1080*u)/2;tx=ty=0;ts=1;ga=1;m.busy=false;clips.clear();hits.clear();SDL_SetRenderClipRect(r,nullptr);
    if(txt.size()>700){Uint64 n=SDL_GetTicks();for(auto i=txt.begin();i!=txt.end();)if(n-i->second.used>4000){SDL_DestroyTexture(i->second.t);i=txt.erase(i);}else ++i;}
    if(pic.size()>90){Uint64 n=SDL_GetTicks();for(auto i=pic.begin();i!=pic.end();)if(n-i->second.used>4000){SDL_DestroyTexture(i->second.t);i=pic.erase(i);}else ++i;}}
  float X(float x)const{return ox+(x*ts+tx)*u;} float Y(float y)const{return oy+(y*ts+ty)*u;} float S(float s)const{return s*ts*u;}
  void flush(SDL_Texture*t=nullptr){if(!ix.empty())SDL_RenderGeometry(r,t,vx.data(),(int)vx.size(),ix.data(),(int)ix.size());vx.clear();ix.clear();}
  void clear(Col c){SDL_SetRenderDrawColorFloat(r,c.r,c.g,c.b,c.a);SDL_RenderClear(r);}
  int V(float x,float y,Col c,float s=0,float t=0){vx.push_back({{x,y},{c.r,c.g,c.b,c.a*ga},{s,t}});return (int)vx.size()-1;}
  void T3(int a,int b,int c){ix.push_back(a);ix.push_back(b);ix.push_back(c);}
  // The outline of a rounded box, in screen dots.
  static void outline(vector<Pt>&o,float x,float y,float w,float h,float rad){
    rad=std::min({rad,w/2,h/2}); if(rad<0.5f){o={{x,y},{x+w,y},{x+w,y+h},{x,y+h}};return;}
    int n=std::clamp((int)(std::sqrt(rad)*2.2f),3,24); o.clear();
    const float cx[4]={x+w-rad,x+w-rad,x+rad,x+rad},cy[4]={y+rad,y+h-rad,y+h-rad,y+rad};
    for(int q=0;q<4;q++)for(int i=0;i<=n;i++){float a=(-90+q*90+90.f*i/n)*(float)M_PI/180;o.push_back({cx[q]+std::cos(a)*rad,cy[q]+std::sin(a)*rad});}}
  static Pt normal(const vector<Pt>&p,size_t i,bool closed=true){size_t n=p.size();Pt a=p[i?i-1:(closed?n-1:0)],b=p[i],c=p[i+1<n?i+1:(closed?0:n-1)];
    float x1=b.x-a.x,y1=b.y-a.y,x2=c.x-b.x,y2=c.y-b.y,l1=std::hypot(x1,y1),l2=std::hypot(x2,y2);
    if(l1<1e-4f){x1=x2;y1=y2;l1=l2;}if(l2<1e-4f){x2=x1;y2=y1;l2=l1;}if(l1<1e-4f)return{0,0};
    float nx=y1/l1+y2/l2,ny=-x1/l1-x2/l2,l=std::hypot(nx,ny);if(l<1e-4f)return{y1/l1,-x1/l1};nx/=l;ny/=l;
    float d=nx*y1/l1-ny*x1/l1;d=std::max(d,0.35f);return{nx/d,ny/d};}
  template<class F> void poly(const vector<Pt>&p,F col,SDL_Texture*t=nullptr,Rect uv={}){ // clockwise, no dents
    size_t n=p.size();if(n<3)return;int b=(int)vx.size();
    auto uvs=[&](float x,float y){return Pt{t?(x-uv.x)/uv.w:0,t?(y-uv.y)/uv.h:0};};
    for(size_t i=0;i<n;i++){Pt k=normal(p,i);float xi=p[i].x-k.x*.5f,yi=p[i].y-k.y*.5f,xo=p[i].x+k.x*.5f,yo=p[i].y+k.y*.5f;Col c=col(xi,yi);Pt a=uvs(xi,yi),e=uvs(xo,yo);V(xi,yi,c,a.x,a.y);c.a=0;V(xo,yo,c,e.x,e.y);}
    for(size_t i=1;i+1<n;i++)T3(b,b+2*(int)i,b+2*(int)i+2);
    for(size_t i=0;i<n;i++){int a=b+2*(int)i,c=b+2*(int)((i+1)%n);T3(a,a+1,c+1);T3(a,c+1,c);}
    flush(t);}
  void fill(Rect q,float rad,Col c){if(c.a*ga<.004f||q.w<=0||q.h<=0)return;vector<Pt> p;outline(p,X(q.x),Y(q.y),S(q.w),S(q.h),S(rad));poly(p,[&](float,float){return c;});}
  void grad(Rect q,float rad,Col a,Col b,bool down=false){vector<Pt> p;outline(p,X(q.x),Y(q.y),S(q.w),S(q.h),S(rad));float x0=X(q.x),w=S(q.w),y0=Y(q.y),h=S(q.h);poly(p,[&](float x,float y){return mix(a,b,down?(y-y0)/h:(x-x0)/w);});}
  void shade(Rect q,Col a,Col b,bool down){float x=X(q.x),y=Y(q.y),x2=x+S(q.w),y2=y+S(q.h);int i=V(x,y,a);V(x2,y,down?a:b);V(x2,y2,b);V(x,y2,down?b:a);T3(i,i+1,i+2);T3(i,i+2,i+3);flush();}
  void lineOn(const vector<Pt>&p,bool closed,float w,Col c){ // screen dots
    size_t n=p.size();if(n<2||c.a*ga<.004f)return;if(w<1){c.a*=w;w=1;}float h=w/2;int b=(int)vx.size();Col z=c;z.a=0;
    for(size_t i=0;i<n;i++){Pt k=normal(p,i,closed);float in=std::max(0.f,h-.5f),o=h+.5f;V(p[i].x+k.x*o,p[i].y+k.y*o,z);V(p[i].x+k.x*in,p[i].y+k.y*in,c);V(p[i].x-k.x*in,p[i].y-k.y*in,c);V(p[i].x-k.x*o,p[i].y-k.y*o,z);}
    size_t e=closed?n:n-1;for(size_t i=0;i<e;i++){int a=b+4*(int)i,d=b+4*(int)((i+1)%n);for(int j=0;j<3;j++){T3(a+j,a+j+1,d+j+1);T3(a+j,d+j+1,d+j);}}flush();}
  void ring(Rect q,float rad,Col c,float w){vector<Pt> p;outline(p,X(q.x),Y(q.y),S(q.w),S(q.h),S(rad));lineOn(p,true,S(w),c);}
  void line(vector<Pt> p,Col c,float w,bool caps=true,bool closed=false){Pt a=p.front(),b=p.back();for(auto&q:p)q={X(q.x),Y(q.y)};lineOn(p,closed,S(w),c);if(caps&&!closed&&c.a>.98f){dot(a.x,a.y,w/2,c);dot(b.x,b.y,w/2,c);}}
  void dot(float x,float y,float rad,Col c){fill({x-rad,y-rad,2*rad,2*rad},rad,c);}
  void circle(float x,float y,float rad,Col c,float w){ring({x-rad,y-rad,2*rad,2*rad},rad,c,w);}
  void shape(vector<Pt> p,Col c){for(auto&q:p)q={X(q.x),Y(q.y)};poly(p,[&](float,float){return c;});}
  void light(float x,float y,float rx,float ry,Col c){ // a soft glow: brightest in the middle
    if(c.a*ga<.004f)return;const int R=6,N=40;float X0=X(x),Y0=Y(y);int m0=V(X0,Y0,c);
    for(int k=1;k<=R;k++){float f=(float)k/R;Col d=c;d.a*=(1-f)*(1-f)*(1+2*f);for(int i=0;i<N;i++){float a=i*2*(float)M_PI/N;V(X0+std::cos(a)*S(rx)*f,Y0+std::sin(a)*S(ry)*f,d);}}
    for(int i=0;i<N;i++)T3(m0,m0+1+i,m0+1+(i+1)%N);
    for(int k=0;k<R-1;k++)for(int i=0;i<N;i++){int a=m0+1+k*N+i,b=m0+1+k*N+(i+1)%N;T3(a,a+N,b+N);T3(a,b+N,b);}flush();}
  void clip(Rect q){SDL_Rect c{(int)std::floor(X(q.x)),(int)std::floor(Y(q.y)),(int)std::ceil(S(q.w)),(int)std::ceil(S(q.h))};if(!clips.empty()){SDL_Rect o;if(!SDL_GetRectIntersection(&c,&clips.back(),&o))o={0,0,0,0};c=o;}clips.push_back(c);SDL_SetRenderClipRect(r,&c);} vector<SDL_Rect> clips; void unclip(){if(!clips.empty())clips.pop_back();SDL_SetRenderClipRect(r,clips.empty()?nullptr:&clips.back());}
  // text
  float width(const string&s,const string&font,float px){if(s.empty())return 0;auto&w=wid[font+std::to_string((int)(px*8*u))+"|"+s];if(w.first==0){int a=0,h=0;if(auto f=gFonts.get(font,px*u))TTF_GetStringSize(f,s.c_str(),0,&a,&h);w={a/u,1};if(wid.size()>4000){float x=a/u;wid.clear();return x;}}return w.first;}
  void text(const string&s,const string&font,float px,Col c,float x,float my){ // left edge, middle line
    if(s.empty()||c.a*ga<.01f)return;float z=px*u*ts;string k=font+std::to_string((int)std::lround(z*4))+"|"+s;auto i=txt.find(k);
    if(i==txt.end()){auto f=gFonts.get(font,z);if(!f)return;SDL_Surface*q=TTF_RenderText_Blended(f,s.c_str(),0,{255,255,255,255});if(!q)return;SDL_Texture*t=SDL_CreateTextureFromSurface(r,q);i=txt.emplace(k,Tex{t,(float)q->w,(float)q->h,0}).first;SDL_DestroySurface(q);}
    auto&t=i->second;t.used=SDL_GetTicks();SDL_SetTextureColorModFloat(t.t,c.r,c.g,c.b);SDL_SetTextureAlphaModFloat(t.t,c.a*ga);
    SDL_FRect d{std::round(X(x)),std::round(Y(my)-t.h/2),t.w,t.h};SDL_RenderTexture(r,t.t,nullptr,&d);}
  string fit(const string&s,const string&font,float px,float w){if(width(s,font,px)<=w+.5f)return s;size_t lo=0,hi=s.size();while(lo<hi){size_t mid=(lo+hi+1)/2;if(width(s.substr(0,mid)+"…",font,px)<=w)lo=mid;else hi=mid-1;}while(lo&&((unsigned char)s[lo]&0xC0)==0x80)lo--;string t=s.substr(0,lo);while(!t.empty()&&t.back()==' ')t.pop_back();return t+"…";}
  vector<string> wrap(const string&s,const string&font,float px,float w){vector<string> o;string cur;size_t i=0;while(i<=s.size()){size_t e=s.find_first_of(" \n",i);if(e==string::npos)e=s.size();string word=s.substr(i,e-i);string t=cur.empty()?word:cur+" "+word;if(!cur.empty()&&width(t,font,px)>w){o.push_back(cur);cur=word;}else cur=t;if(e<s.size()&&s[e]=='\n'){o.push_back(cur);cur.clear();}i=e+1;}if(!cur.empty())o.push_back(cur);return o;}
  // pictures: kept in shape, filling the box, with smooth round corners. false while it's still loading.
  Tex* image(const string&f,int maxw){auto i=pic.find(f);if(i==pic.end()){auto s=gPics.get(f,maxw);if(!s)return nullptr;SDL_Texture*t=SDL_CreateTextureFromSurface(r,s.get());if(!t)return nullptr;i=pic.emplace(f,Tex{t,(float)s->w,(float)s->h,0}).first;}i->second.used=SDL_GetTicks();return &i->second;}
  bool picture(const string&f,Rect q,float rad,float light=1,float a=1,bool cover=true,int maxw=1920,float al=.5f){if(f.empty())return false;Tex*t=image(f,maxw);if(!t)return false;
    float w=S(q.w),h=S(q.h),x=X(q.x),y=Y(q.y),k=cover?std::max(w/t->w,h/t->h):std::min(w/t->w,h/t->h),tw=t->w*k,th=t->h*k;Rect uv{x+(w-tw)*(cover?.5f:al),y+(h-th)/2,tw,th};
    if(!cover){x=uv.x;y=uv.y;w=tw;h=th;}vector<Pt> p;outline(p,x,y,w,h,S(rad));Col c{light,light,light,a};SDL_SetTextureColorModFloat(t->t,1,1,1);SDL_SetTextureAlphaModFloat(t->t,1);poly(p,[&](float,float){return c;},t->t,uv);return true;}
  void drop(){for(auto&[k,t]:txt)SDL_DestroyTexture(t.t);txt.clear();for(auto&[k,t]:pic)SDL_DestroyTexture(t.t);pic.clear();wid.clear();}
};
