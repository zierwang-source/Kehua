// This executable never opens a capture session. Only a generated grid is read back.
#include "glass.cpp"
#include <vector>
#include <cstdio>
#include <cmath>

int main() {
  Glass g;
  g.pipeline();
  constexpr int w=640,h=360,pad=64;
  g.texture(w+2*pad,h+2*pad);
  std::vector<unsigned> grid(g.tw*g.th);
  for(int y=0;y<g.th;y++)for(int x=0;x<g.tw;x++){
    int v=(x+y/2)%64<5?32:205;
    grid[y*g.tw+x]=0xff000000u|(v*0x010101u);
  }
  g.ctx->UpdateSubresource(g.cropped.get(),0,nullptr,grid.data(),g.tw*4,0);
  g.ctx->GenerateMips(g.view.get());
  D3D11_TEXTURE2D_DESC d{};
  d.Width=w;d.Height=h;d.ArraySize=d.MipLevels=d.SampleDesc.Count=1;
  d.Format=DXGI_FORMAT_B8G8R8A8_UNORM;d.BindFlags=D3D11_BIND_RENDER_TARGET;
  com_ptr<ID3D11Texture2D> target,read;
  check_hresult(g.device->CreateTexture2D(&d,nullptr,target.put()));
  check_hresult(g.device->CreateRenderTargetView(target.get(),nullptr,g.output.put()));
  d.BindFlags=0;d.Usage=D3D11_USAGE_STAGING;d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
  check_hresult(g.device->CreateTexture2D(&d,nullptr,read.put()));
  Layout l{w,h,10,90,{pad,pad,1.f/g.tw,1.f/g.th},{136,48,104,19},{145,302,68,19},1};
  auto render=[&](){
    g.draw(g.output.get(),l);
    g.ctx->CopyResource(read.get(),target.get());
    D3D11_MAPPED_SUBRESOURCE map{};
    check_hresult(g.ctx->Map(read.get(),0,D3D11_MAP_READ,0,&map));
    std::vector<unsigned> out(w*h);
    for(int y=0;y<h;y++)memcpy(&out[y*w],(char*)map.pData+y*map.RowPitch,w*4);
    g.ctx->Unmap(read.get(),0);
    return out;
  };
  auto a=render();
  l.x=320;l.y=1;
  auto b=render();
  l.tabs[3]=l.latest[3]=0;
  auto flat=render();
  int shift=0,glints=0,tabs=0,latest=0,centre=0,dispersion=0;
  for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    int i=y*w+x;
    if(a[i]!=b[i])glints++;
    if(b[i]!=flat[i]){if(y<100)tabs++;else if(y>240)latest++;}
    if(x>260&&x<400&&y>100&&y<240&&a[i]!=flat[i])centre++;
    if(x>=w-9&&x<w-1&&y>90&&y<260){
      if(abs(int(a[i]&255)-int((a[i]>>16)&255))>25)dispersion++;
      if(((a[i]>>8)&255)<115){
        int phase=(x+pad+(y+pad)/2+32)%64-32;
        shift=std::max(shift,abs(phase-2));
      }
    }
  }
  printf("edge shift (px)=%d dispersion=%d moving highlights=%d tabs=%d latest=%d centre changes=%d\n",shift,dispersion,glints,tabs,latest,centre);
  return shift>=6 && dispersion>0 && glints>0 && tabs>0 && latest>0 && centre==0 ? 0:1;
}
