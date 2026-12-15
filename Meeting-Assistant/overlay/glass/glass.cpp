#define NOMINMAX
#include <windows.h>
#include <d3d11.h>
#include <dxgi1_2.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Graphics.Capture.h>
#include <winrt/Windows.Graphics.DirectX.Direct3D11.h>
#include <windows.graphics.capture.interop.h>
#include <windows.graphics.directx.direct3d11.interop.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <memory>
#include "vertex.h"
#include "pixel.h"

using namespace winrt;
using namespace winrt::Windows::Graphics::Capture;
using namespace winrt::Windows::Graphics::DirectX;
using namespace winrt::Windows::Graphics::DirectX::Direct3D11;
using Access = ::Windows::Graphics::DirectX::Direct3D11::IDirect3DDxgiInterfaceAccess;

struct Layout {
  float width,height,x,y,crop[4],tabs[4],latest[4],dpi,pad[3];
};

struct Glass {
  HWND front{},back{};
  HMONITOR monitor{};
  RECT bounds{},placed{};
  DWORD previousAffinity{};
  bool excluded=false,shown=false;
  unsigned frames=0;
  ULONGLONG opened=0;
  Direct3D11CaptureFramePool pool{nullptr};
  GraphicsCaptureSession session{nullptr};
  GraphicsCaptureItem item{nullptr};
  std::shared_ptr<std::atomic_bool> closed=std::make_shared<std::atomic_bool>(false);
  Direct3D11CaptureFrame frame{nullptr};
  com_ptr<ID3D11Device> device;
  com_ptr<ID3D11DeviceContext> ctx;
  com_ptr<IDXGISwapChain> chain;
  com_ptr<ID3D11RenderTargetView> output;
  com_ptr<ID3D11Texture2D> cropped;
  com_ptr<ID3D11ShaderResourceView> view;
  com_ptr<ID3D11VertexShader> vs;
  com_ptr<ID3D11PixelShader> ps;
  com_ptr<ID3D11Buffer> constants;
  com_ptr<ID3D11SamplerState> sampler;
  int width=0,height=0,tw=0,th=0;
  Layout last{};
  RECT sampled{};

  ~Glass() {
    if(back) ShowWindow(back,SW_HIDE);
    if(session) session.Close();
    if(frame) frame.Close();
    if(pool) pool.Close();
    if(ctx) {ctx->ClearState();ctx->Flush();}
    chain=nullptr;
    if(back) DestroyWindow(back);
    if(excluded) SetWindowDisplayAffinity(front,previousAffinity);
  }
  static void exclude(HWND w) {
    check_bool(SetWindowDisplayAffinity(w,WDA_EXCLUDEFROMCAPTURE));
    DWORD value=0;
    check_bool(GetWindowDisplayAffinity(w,&value));
    if(value!=WDA_EXCLUDEFROMCAPTURE) throw hresult_access_denied();
  }
  void pipeline() {
    check_hresult(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,
      D3D11_CREATE_DEVICE_BGRA_SUPPORT,nullptr,0,D3D11_SDK_VERSION,device.put(),nullptr,ctx.put()));
    check_hresult(device->CreateVertexShader(vertexCode,sizeof(vertexCode),nullptr,vs.put()));
    check_hresult(device->CreatePixelShader(pixelCode,sizeof(pixelCode),nullptr,ps.put()));
    D3D11_BUFFER_DESC bd{};
    bd.ByteWidth=sizeof(Layout);bd.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
    check_hresult(device->CreateBuffer(&bd,nullptr,constants.put()));
    D3D11_SAMPLER_DESC sd{};
    sd.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
    sd.AddressU=sd.AddressV=sd.AddressW=D3D11_TEXTURE_ADDRESS_CLAMP;
    sd.MaxLOD=D3D11_FLOAT32_MAX;sd.ComparisonFunc=D3D11_COMPARISON_NEVER;
    check_hresult(device->CreateSamplerState(&sd,sampler.put()));
  }
  void start(HWND w) {
    front=w;
    if(!IsWindowVisible(w)||IsIconic(w)||!GraphicsCaptureSession::IsSupported())throw hresult_error(E_NOTIMPL);
    monitor=MonitorFromWindow(w,MONITOR_DEFAULTTONEAREST);
    MONITORINFO info{sizeof(info)};
    check_bool(GetMonitorInfoW(monitor,&info));
    bounds=info.rcMonitor;
    pipeline();
    back=CreateWindowExW(WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TOPMOST,L"STATIC",L"",
      WS_POPUP,0,0,1,1,nullptr,nullptr,GetModuleHandleW(nullptr),nullptr);
    check_bool(back);
    check_bool(GetWindowDisplayAffinity(front,&previousAffinity));
    excluded=true;
    exclude(front);exclude(back);
    auto dx=device.as<IDXGIDevice>();
    com_ptr<IDXGIAdapter> adapter;
    check_hresult(dx->GetAdapter(adapter.put()));
    com_ptr<IDXGIFactory> factory;
    check_hresult(adapter->GetParent(__uuidof(IDXGIFactory),factory.put_void()));
    DXGI_SWAP_CHAIN_DESC sc{};
    sc.BufferDesc.Width=sc.BufferDesc.Height=1;
    sc.BufferDesc.Format=DXGI_FORMAT_B8G8R8A8_UNORM;
    sc.SampleDesc.Count=1;sc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;
    sc.BufferCount=2;sc.OutputWindow=back;sc.Windowed=TRUE;
    sc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
    check_hresult(factory->CreateSwapChain(device.get(),&sc,chain.put()));
    factory->MakeWindowAssociation(back,DXGI_MWA_NO_ALT_ENTER);
    auto interop=get_activation_factory<GraphicsCaptureItem,IGraphicsCaptureItemInterop>();

    check_hresult(interop->CreateForMonitor(monitor,guid_of<GraphicsCaptureItem>(),put_abi(item)));
    IDirect3DDevice runtime{nullptr};
    check_hresult(CreateDirect3D11DeviceFromDXGIDevice(dx.get(),reinterpret_cast<IInspectable**>(put_abi(runtime))));
    pool=Direct3D11CaptureFramePool::CreateFreeThreaded(runtime,DirectXPixelFormat::B8G8R8A8UIntNormalized,3,item.Size());
    session=pool.CreateCaptureSession(item);
    item.Closed([flag=closed](auto const&,auto const&){flag->store(true);});
    session.IsCursorCaptureEnabled(false);
    if(auto rate=session.try_as<IGraphicsCaptureSession5>())
      rate.MinUpdateInterval(std::chrono::milliseconds(33));
    session.StartCapture();
    opened=GetTickCount64();
  }
  void texture(int w,int h) {
    if(tw==w&&th==h)return;
    view=nullptr;cropped=nullptr;
    D3D11_TEXTURE2D_DESC desc{};
    desc.Width=tw=w;desc.Height=th=h;desc.ArraySize=1;
    desc.Format=DXGI_FORMAT_B8G8R8A8_UNORM;desc.SampleDesc.Count=1;
    desc.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET;
    desc.MiscFlags=D3D11_RESOURCE_MISC_GENERATE_MIPS;
    check_hresult(device->CreateTexture2D(&desc,nullptr,cropped.put()));
    check_hresult(device->CreateShaderResourceView(cropped.get(),nullptr,view.put()));
  }
  void draw(ID3D11RenderTargetView* target,const Layout& data) {
    ctx->UpdateSubresource(constants.get(),0,nullptr,&data,0,0);
    auto cb=constants.get();auto sm=sampler.get();auto image=view.get();
    D3D11_VIEWPORT vp{0,0,data.width,data.height,0,1};
    ctx->RSSetViewports(1,&vp);
    ctx->OMSetRenderTargets(1,&target,nullptr);
    ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    ctx->VSSetShader(vs.get(),nullptr,0);
    ctx->PSSetShader(ps.get(),nullptr,0);
    ctx->PSSetConstantBuffers(0,1,&cb);
    ctx->PSSetSamplers(0,1,&sm);
    ctx->PSSetShaderResources(0,1,&image);
    ctx->Draw(3,0);
    image=nullptr;
    ctx->PSSetShaderResources(0,1,&image);
  }
  int render(float const* controls) {
    if(closed->load())throw hresult_error(RO_E_CLOSED);
    if(!IsWindowVisible(front)||IsIconic(front))return 0;
    if(MonitorFromWindow(front,MONITOR_DEFAULTTONEAREST)!=monitor)return 2;
    RECT r{};check_bool(GetWindowRect(front,&r));
    int w=r.right-r.left,h=r.bottom-r.top;
    float scale=GetDpiForWindow(front)/96.f;
    bool resize=w!=width||h!=height||last.dpi!=scale;
    if(resize) {
      ctx->OMSetRenderTargets(0,nullptr,nullptr);output=nullptr;
      check_hresult(chain->ResizeBuffers(0,w,h,DXGI_FORMAT_UNKNOWN,0));
      com_ptr<ID3D11Texture2D> buffer;
      check_hresult(chain->GetBuffer(0,__uuidof(ID3D11Texture2D),buffer.put_void()));
      check_hresult(device->CreateRenderTargetView(buffer.get(),nullptr,output.put()));
      width=w;height=h;
      int d=int(54*scale+.5f);
      auto region=CreateRoundRectRgn(0,0,w+1,h+1,d,d);
      if(!SetWindowRgn(back,region,FALSE))DeleteObject(region);
    }
    if(resize||!EqualRect(&placed,&r)||GetWindow(front,GW_HWNDNEXT)!=back) {
      check_bool(SetWindowPos(back,front,r.left,r.top,w,h,SWP_NOACTIVATE|SWP_NOOWNERZORDER));
      placed=r;
    }
    bool fresh=false;
    // Drop queued stale frames before sampling. No desktop texture is mapped to the CPU.
    for(int i=0;i<3;i++) {
      auto next=pool.TryGetNextFrame();
      if(!next)break;
      if(frame)frame.Close();
      frame=std::move(next);fresh=true;
    }
    if(!frame){
      if(GetTickCount64()-opened>2500)throw hresult_error(HRESULT_FROM_WIN32(ERROR_TIMEOUT));
      return 3;
    }
    auto sz=frame.ContentSize();
    if(sz.Width!=bounds.right-bounds.left||sz.Height!=bounds.bottom-bounds.top)return 2;
    const int margin=int(52*scale);
    int x=r.left-bounds.left,y=r.top-bounds.top;
    int l=std::max(0,x-margin),t=std::max(0,y-margin);
    int right=std::min(int(sz.Width),x+w+margin),bottom=std::min(int(sz.Height),y+h+margin);
    if(right<=l||bottom<=t)return 0;
    bool changed=fresh||resize||!EqualRect(&sampled,&r);
    if(changed){
      com_ptr<ID3D11Texture2D> src;
      check_hresult(frame.Surface().as<Access>()->GetInterface(__uuidof(ID3D11Texture2D),src.put_void()));
      texture(right-l,bottom-t);
      D3D11_BOX area{UINT(l),UINT(t),0,UINT(right),UINT(bottom),1};
      ctx->CopySubresourceRegion(cropped.get(),0,0,0,0,src.get(),0,&area);
      ctx->GenerateMips(view.get());sampled=r;
    }
    POINT p{};GetCursorPos(&p);
    Layout data{float(w),float(h),float(p.x-r.left),float(p.y-r.top),
      {float(x-l),float(y-t),1.f/tw,1.f/th}};
    data.dpi=scale;
    for(int i=0;i<4;i++){data.tabs[i]=controls[i]*scale;data.latest[i]=controls[i+4]*scale;}
    if(shown&&!changed&&!memcmp(&last,&data,sizeof(data)))return 1;
    draw(output.get(),data);
    auto hr=chain->Present(0,DXGI_PRESENT_DO_NOT_WAIT);
    if(hr==DXGI_ERROR_WAS_STILL_DRAWING){sampled={};return shown?1:3;}
    check_hresult(hr);
    last=data;frames++;
    if(!shown){
      check_bool(SetWindowPos(back,front,r.left,r.top,w,h,SWP_SHOWWINDOW|SWP_NOACTIVATE));
      shown=true;
    }
    return 1;
  }
};

// All calls run on the owning WPF dispatcher. Closing releases the capture pool first.
static std::unique_ptr<Glass> active;
extern "C" __declspec(dllexport) void StopGlass(){active.reset();}
extern "C" __declspec(dllexport) unsigned GlassFrames(){return active?active->frames:0;}
extern "C" __declspec(dllexport) int RenderGlass(HWND w,float const* controls) noexcept {
  try {
    if(!active){active=std::make_unique<Glass>();active->start(w);}
    int status=active->render(controls);
    if(status==0||status==2)active.reset();
    return status;
  }catch(...){auto hr=to_hresult();active.reset();return hr;}
}
