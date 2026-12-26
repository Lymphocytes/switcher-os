// Test only: makes a Direct3D device of the given version, clears a window, and says which card answered.
#define COBJMACROS
#define INITGUID
#include <windows.h>
#include <d3d9.h>
#include <d3d11.h>
#include <d3d12.h>
#include <stdio.h>
int main(int c,char**v){int k=c>1?atoi(v[1]):11;FILE*f=fopen(c>2?v[2]:"out.txt","w");WNDCLASSA w={0};w.lpfnWndProc=DefWindowProcA;w.lpszClassName="t";RegisterClassA(&w);HWND h=CreateWindowA("t","t",WS_OVERLAPPEDWINDOW|WS_VISIBLE,0,0,320,240,0,0,0,0);HRESULT r=-1;
 if(k==9){IDirect3D9*d=Direct3DCreate9(D3D_SDK_VERSION);D3DPRESENT_PARAMETERS p={0};p.Windowed=1;p.SwapEffect=D3DSWAPEFFECT_DISCARD;IDirect3DDevice9*q;r=d?IDirect3D9_CreateDevice(d,0,D3DDEVTYPE_HAL,h,D3DCREATE_HARDWARE_VERTEXPROCESSING,&p,&q):-2;D3DADAPTER_IDENTIFIER9 a;if(d){IDirect3D9_GetAdapterIdentifier(d,0,0,&a);fprintf(f,"%s ",a.Description);}if(r==0){IDirect3DDevice9_Clear(q,0,0,D3DCLEAR_TARGET,0xff00ff00,1,0);r=IDirect3DDevice9_Present(q,0,0,0,0);}}
 else if(k==11){DXGI_SWAP_CHAIN_DESC s={0};s.BufferCount=1;s.BufferDesc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;s.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;s.OutputWindow=h;s.SampleDesc.Count=1;s.Windowed=1;IDXGISwapChain*sc;ID3D11Device*d;ID3D11DeviceContext*x;D3D_FEATURE_LEVEL l=0;r=D3D11CreateDeviceAndSwapChain(0,D3D_DRIVER_TYPE_HARDWARE,0,0,0,0,D3D11_SDK_VERSION,&s,&sc,&d,&l,&x);fprintf(f,"level %x ",l);if(r==0)r=IDXGISwapChain_Present(sc,0,0);}
 else{ID3D12Device*d;HMODULE m=LoadLibraryA("d3d12.dll");PFN_D3D12_CREATE_DEVICE g=(void*)GetProcAddress(m,"D3D12CreateDevice");r=g?g(0,D3D_FEATURE_LEVEL_11_0,&IID_ID3D12Device,(void**)&d):-3;}
 fprintf(f,"d3d%d %s-bit result %lx\n",k,sizeof(void*)==8?"64":"32",(long)r);fclose(f);return r!=0;}
