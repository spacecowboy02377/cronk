#include "DragWarp.h"
#include <math.h>

typedef struct { float x,y,u,v; } Vertex;

static inline float clamp(float x,float hi) { return fminf(hi,fmaxf(0,x)); }
static inline float limit(float x,float bound) { return fminf(bound,fmaxf(-bound,x)); }

static float sample(const uint8_t *mat,float x,float y,int channel,int stride) {
    float mx=clamp(x*CrocoMask-.5f,CrocoMask-1),my=clamp(y*CrocoMask-.5f,CrocoMask-1);
    int ix=(int)mx,iy=(int)my,jx=fminf(ix+1,CrocoMask-1),jy=fminf(iy+1,CrocoMask-1);
    float fx=mx-ix,fy=my-iy;
    float a=mat[stride*(iy*CrocoMask+ix)+channel],b=mat[stride*(iy*CrocoMask+jx)+channel];
    float c=mat[stride*(jy*CrocoMask+ix)+channel],d=mat[stride*(jy*CrocoMask+jx)+channel];
    return ((a+(b-a)*fx)*(1-fy)+(c+(d-c)*fx)*fy)/255.f;
}
static float material_at(const uint8_t *mat,float x,float y,int ch) { return sample(mat,x,y,ch,4); }
// First and second order terms of a small turn. The muzzle leads because it sits forward of the neck.
static CrocoOffset head_at(const uint8_t *head,float u,float v,CrocoOffset look) {
    if(!head)return (CrocoOffset){0,0};
    float x=sample(head,u,v,0,3)-128.f/255.f,y=sample(head,u,v,1,3)-128.f/255.f;
    float nose=sample(head,u,v,2,3)-128.f/255.f;
    return (CrocoOffset){look.x*(nose-.5f*look.x*x+.20f*y),
                         look.y*(nose-.5f*look.y*y)-.20f*look.x*x};
}

static CrocoOffset correspondence(float u,float v,const uint8_t *picks,const uint16_t *tris,const int16_t *verts) {
    int x=clamp(u*CrocoMask,CrocoMask-1),y=clamp(v*CrocoMask,CrocoMask-1);
    const uint8_t *pick=picks+4*(y*CrocoMask+x);
    const uint16_t *t=tris+3*(pick[0]+256*pick[1]);
    const int16_t *a=verts+2*t[0],*b=verts+2*t[1],*c=verts+2*t[2];
    float wb=pick[2]/255.f,wc=pick[3]/255.f,wa=1-wb-wc;
    return (CrocoOffset){(wa*a[0]+wb*b[0]+wc*c[0])/16384.f,(wa*a[1]+wb*b[1]+wc*c[1])/16384.f};
}

// Rasterise the forward deformation. Each fragment samples the original, premultiplied sprite.
static void triangle(Vertex a,Vertex b,Vertex c,const uint8_t *src,uint8_t *dest,int side,int width) {
    float bx=b.x-a.x,by=b.y-a.y,cx=c.x-a.x,cy=c.y-a.y,det=bx*cy-by*cx;
    if(det<.0001f) return;
    int x0=clamp(ceilf(fminf(a.x,fminf(b.x,c.x))-.5f),width-1);
    int x1=clamp(floorf(fmaxf(a.x,fmaxf(b.x,c.x))-.5f),width-1);
    int y0=clamp(ceilf(fminf(a.y,fminf(b.y,c.y))-.5f),width-1);
    int y1=clamp(floorf(fmaxf(a.y,fmaxf(b.y,c.y))-.5f),width-1);
    float inv=1.f/det;
    for(int y=y0;y<=y1;y++){
        float dx=x0+.5f-a.x,dy=y+.5f-a.y,u=(dx*cy-dy*cx)*inv,v=(bx*dy-by*dx)*inv;
        for(int x=x0;x<=x1;x++,u+=cy*inv,v-=by*inv){
            if(u<-.0001f||v<-.0001f||u+v>1.0001f) continue;
            float sx=clamp(a.u+u*(b.u-a.u)+v*(c.u-a.u)-.5f,side-1.001f);
            float sy=clamp(a.v+u*(b.v-a.v)+v*(c.v-a.v)-.5f,side-1.001f);
            int ix=sx,iy=sy,wx=(sx-ix)*256,wy=(sy-iy)*256;
            const uint8_t *top=src+4*(iy*side+ix),*bot=top+4*side;
            uint8_t *out=dest+4*(y*width+x);
            for(int k=0;k<4;k++){
                int upper=top[k]*(256-wx)+top[k+4]*wx,lower=bot[k]*(256-wx)+bot[k+4]*wx;
                out[k]=(upper*(256-wy)+lower*wy+32768)>>16;
            }
        }
    }
}

enum { cells=32 };
// Splitting the cell at the actual pinch gives the mesh an exact, stationary vertex there.
static float knot(int k,int split,float pin) {
    if(k==split) return pin;
    return (float)(k-(k>split))/cells;
}
void croco_warp(const uint8_t *src,uint8_t *dest,int side,const uint8_t *mat,
                CrocoDeform pose,const uint8_t *head,const uint8_t *picks,const uint16_t *tris,
                const int16_t *verts,CrocoOffset matchedPin) {
    Vertex grid[cells+2][cells+2];
    int left=side,right=0,top=side,bottom=0;
    for(int y=0;y<side;y++)for(int x=0;x<side;x++)if(src[4*(y*side+x)+3]){
        if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bottom)bottom=y;
    }
    float soft=material_at(mat,pose.pin.x,pose.pin.y,3);
    float distal=material_at(mat,pose.pin.x,pose.pin.y,0)+material_at(mat,pose.pin.x,pose.pin.y,2);
    float spread=.153f+.055f*soft+.025f*distal;
    CrocoOffset heldHead=head_at(head,pose.pin.x,pose.pin.y,pose.look);
    int splitX=(int)(pose.pin.x*cells)+1,splitY=(int)(pose.pin.y*cells)+1;
    for(int y=0;y<cells+2;y++) for(int x=0;x<cells+2;x++){
        float u=knot(x,splitX,pose.pin.x),v=knot(y,splitY,pose.pin.y);
        float dx=u-pose.pin.x,dy=v-pose.pin.y;
        float free=1-expf(-(dx*dx+dy*dy)/(spread*spread));
        float arm=material_at(mat,u,v,0),leg=material_at(mat,u,v,1),tail=material_at(mat,u,v,2),belly=material_at(mat,u,v,3);
        float sag=free*(.62f+.34f*soft+.23f*distal+.29f*arm+.38f*leg+.48f*tail+.10f*belly);
        float lag=free*(.21f+.70f*arm+.47f*leg+.23f*belly);
        float trail=free*(.97f*tail+.19f*leg);
        CrocoOffset gaze=head_at(head,u,v,pose.look);
        float ox=pose.weight.x*sag+pose.lag.x*lag+pose.tailLag.x*trail+gaze.x-heldHead.x;
        float oy=pose.weight.y*sag+pose.lag.y*lag+pose.tailLag.y*trail+gaze.y-heldHead.y;
        ox+=dx*belly*pose.breath*free;oy+=dy*belly*pose.breath*free;
        ox*=pose.amount;oy*=pose.amount;
        if(picks && tris && verts && pose.match>0){
            CrocoOffset m=correspondence(u,v,picks,tris,verts);
            ox+=limit(m.x-matchedPin.x-dx,.27f)*pose.match*free;
            oy+=limit(m.y-matchedPin.y-dy,.27f)*pose.match*free;
        }
        grid[y][x]=(Vertex){(u+ox)*side+CrocoPad,(v+oy)*side+CrocoPad,u*side,v*side};
    }
    int width=side+2*CrocoPad;
    for(int y=0;y<=cells;y++)for(int x=0;x<=cells;x++){
        Vertex a=grid[y][x],b=grid[y][x+1],c=grid[y+1][x],d=grid[y+1][x+1];
        if(d.u<left-1 || a.u>right+2 || d.v<top-1 || a.v>bottom+2)continue;
        triangle(a,b,c,src,dest,side,width);triangle(b,d,c,src,dest,side,width);
    }
}
