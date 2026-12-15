// Coordinates are physical pixels. Only the background is sampled.
cbuffer Layout : register(b0) {
  float2 size;
  float2 pointer;
  float4 crop; // origin in the cropped texture, inverse texture dimensions
  float4 tabs;
  float4 latest;
  float dpi;
  float3 padding;
};
Texture2D scene : register(t0);
SamplerState linearClamp : register(s0);

float4 vertex(uint id : SV_VertexID) : SV_POSITION {
  return float4(id == 1 ? 3 : -1, id == 2 ? -3 : 1, 0, 1);
}

float distanceToEdge(float2 p, float2 halfSize, float radius) {
  float2 q = abs(p) - halfSize + radius;
  return length(max(q, 0)) + min(max(q.x, q.y), 0) - radius;
}

// Refract through a rounded shoulder into glass, then intersect the backdrop.
// Keep the centre flat so the moving image never competes with the text.
void lens(float2 p, float4 rect, float radius, float width, float depth,
          inout float2 offset, inout float2 dispersion, inout float clarity,
          inout float light) {
  float2 local = p - rect.xy;
  float d = -distanceToEdge(local, rect.zw, radius);
  if (d < 0 || d >= width) return;
  float2 q = abs(local) - rect.zw + radius;
  float2 n = sign(local) * (max(q, 0) + (q.x > q.y ? float2(.001,0) : float2(0,.001)));
  n = normalize(n);
  float u = saturate(d / width);
  float slope = pow(1-u, 2.1) * .975;
  float3 normal = float3(n*slope, sqrt(1-slope*slope));
  float3 ray = refract(float3(0,0,-1), normal, 1.0/1.48);
  float thickness = depth * (.20 + .80*sqrt(u*(2-u)));
  float2 bend = ray.xy * thickness / max(.1,-ray.z);
  offset += bend;
  dispersion += bend * .029;
  clarity = max(clarity, 1-smoothstep(.04,.86,u));
  float2 direction = normalize(pointer - rect.xy + float2(.01,.01));
  float glint = pow(abs(dot(n,direction)),7);
  float fixedLight = pow(abs(dot(n,float2(-.55,-.835))),6);
  light += (.14 + .46*glint + .29*fixedLight)*exp(-d/(1.35*dpi))
         + (.035 + .09*glint)*exp(-pow(abs(d/dpi-2.1),2))
         - .053*exp(-pow(abs(u-.30)*5,2));
}

float3 soft(float2 uv, float lod) {
  float2 delta = exp2(lod)*crop.zw*.52;
  return .25*(scene.SampleLevel(linearClamp,uv+delta,lod).rgb+
              scene.SampleLevel(linearClamp,uv-delta,lod).rgb+
              scene.SampleLevel(linearClamp,uv+float2(delta.x,-delta.y),lod).rgb+
              scene.SampleLevel(linearClamp,uv+float2(-delta.x,delta.y),lod).rgb);
}
float4 pixel(float4 pos : SV_POSITION) : SV_TARGET {
  float2 p=pos.xy, shift=0, chroma=0;
  float clearEdge=0, light=0;
  lens(p,float4(size*.5,size*.5),27*dpi,18*dpi,55*dpi,shift,chroma,clearEdge,light);
  if(tabs.w>0) lens(p,tabs,tabs.w,8*dpi,22*dpi,shift,chroma,clearEdge,light);
  if(latest.w>0) lens(p,latest,latest.w,8*dpi,22*dpi,shift,chroma,clearEdge,light);
  float2 uv=(p+crop.xy+shift)*crop.zw;
  float lod=max(0,log2(14*dpi));
  float3 rgb=soft(uv,lod);
  if(clearEdge>0) {
    float2 split=chroma*crop.zw;
    float3 sharp=float3(scene.SampleLevel(linearClamp,uv+split,0).r,
                        scene.SampleLevel(linearClamp,uv,0).g,
                        scene.SampleLevel(linearClamp,uv-split,0).b);
    rgb=lerp(rgb,sharp,clearEdge);
  }
  float tint=lerp(.57,.17,clearEdge);
  return float4(saturate(lerp(rgb,float3(.965,.985,1),tint)+light),1);
}
