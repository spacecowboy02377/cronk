// Authoring-only triangle probes in Croco's camera and torso coordinate spaces.
#include <math.h>
#include <stdint.h>
#include <string.h>
#define SIZE 48
void paint(const double *p,const int32_t *tri,int nt,const double *weights,uint8_t *out,uint8_t *pick) {
    float depth[SIZE*SIZE];
    for(int i=0;i<SIZE*SIZE;i++) depth[i]=1e9;
    for(int i=0;i<nt;i++) {
        const int32_t *t=tri+3*i; const double *a=p+3*t[0],*b=p+3*t[1],*c=p+3*t[2];
        double x1=b[0]-a[0],y1=b[1]-a[1],x2=c[0]-a[0],y2=c[1]-a[1];
        double det=x1*y2-y1*x2;
        if(fabs(det)<1e-7)continue;
        int loX=fmax(0,floor(fmin(a[0],fmin(b[0],c[0])))), hiX=fmin(SIZE-1,ceil(fmax(a[0],fmax(b[0],c[0]))));
        int loY=fmax(0,floor(fmin(a[1],fmin(b[1],c[1])))), hiY=fmin(SIZE-1,ceil(fmax(a[1],fmax(b[1],c[1]))));
        for(int y=loY;y<=hiY;y++)for(int x=loX;x<=hiX;x++){
            double dx=x+.5-a[0],dy=y+.5-a[1],u=(dx*y2-dy*x2)/det,v=(dy*x1-dx*y1)/det,w=1-u-v;
            if(u<0||v<0||w<0)continue;
            int k=y*SIZE+x; double z=w*a[2]+u*b[2]+v*c[2];
            if(z>=depth[k])continue;
            depth[k]=z;
            int bu=lround(255*u),bv=fmin(255-bu,lround(255*v));
            pick[k*4]=i&255;pick[k*4+1]=i>>8;pick[k*4+2]=bu;pick[k*4+3]=bv;
            for(int j=0;j<4;j++) out[k*4+j]=round(255*(w*weights[4*t[0]+j]+u*weights[4*t[1]+j]+v*weights[4*t[2]+j]));
        }
    }
    // Extend the nearest material across the silhouette for inverse sampling.
    int queue[SIZE*SIZE],head=0,tail=0;
    for(int i=0;i<SIZE*SIZE;i++)if(depth[i]<1e9)queue[tail++]=i;
    while(head<tail){
        int i=queue[head++],x=i%SIZE,y=i/SIZE;
        const int n[]={x?i-1:-1,x<SIZE-1?i+1:-1,y?i-SIZE:-1,y<SIZE-1?i+SIZE:-1};
        for(int k=0;k<4;k++)if(n[k]>=0&&depth[n[k]]==1e9){
            depth[n[k]]=0;memcpy(out+4*n[k],out+4*i,4);memcpy(pick+4*n[k],pick+4*i,4);queue[tail++]=n[k];
        }
    }
}
double palm_clearance(const double *v,const int32_t *tris,int nt,const int32_t *pad,int count,int sign) {
    double gap=1.;
    for(int k=0;k<count;k++){const double *p=v+3*pad[k];
        for(int i=0;i<nt;i++){const int32_t *tri=tris+3*i;const double *a=v+3*tri[0], *b=v+3*tri[1], *c=v+3*tri[2];
            if(sign*a[0]<.04 || p[1]<fmin(a[1],fmin(b[1],c[1]))||p[1]>fmax(a[1],fmax(b[1],c[1]))||
               p[2]<fmin(a[2],fmin(b[2],c[2]))||p[2]>fmax(a[2],fmax(b[2],c[2])))continue;
            double by=b[1]-a[1],bz=b[2]-a[2],cy=c[1]-a[1],cz=c[2]-a[2],den=by*cz-bz*cy;
            if(fabs(den)<1e-12)continue;
            double dy=p[1]-a[1],dz=p[2]-a[2],u=(dy*cz-dz*cy)/den,w=(by*dz-bz*dy)/den;
            if(u>=0&&w>=0&&u+w<=1)gap=fmin(gap,sign*(p[0]-(a[0]+u*(b[0]-a[0])+w*(c[0]-a[0]))));
        }
    }
    return gap;
}

// Find the minimum signed separation along local X of two posed skin patches.
// Overlapping projected triangles are clipped in YZ. The depth difference is
// affine, so its minimum is at a corner of the overlap, even in edge-only hits.
typedef struct { double y,z; } Point2;
typedef struct {
    Point2 p[3];
    double loY,hiY,loZ,hiZ,loX,hiX,originX,slopeY,slopeZ,area;
} Face;
static double cross2(Point2 a,Point2 b,Point2 p) {
    return (b.y-a.y)*(p.z-a.z)-(b.z-a.z)*(p.y-a.y);
}
static Face projection(const double *v,const int32_t *tri,int sign) {
    Face f;
    const double *a=v+3*tri[0],*b=v+3*tri[1],*c=v+3*tri[2];
    f.p[0]=(Point2){a[1],a[2]}; f.p[1]=(Point2){b[1],b[2]}; f.p[2]=(Point2){c[1],c[2]};
    f.loY=fmin(a[1],fmin(b[1],c[1])); f.hiY=fmax(a[1],fmax(b[1],c[1]));
    f.loZ=fmin(a[2],fmin(b[2],c[2])); f.hiZ=fmax(a[2],fmax(b[2],c[2]));
    f.loX=fmin(sign*a[0],fmin(sign*b[0],sign*c[0])); f.hiX=fmax(sign*a[0],fmax(sign*b[0],sign*c[0]));
    f.area=cross2(f.p[0],f.p[1],f.p[2]); f.originX=sign*a[0];
    if(fabs(f.area)>1e-12) {
        f.slopeY=sign*((b[0]-a[0])*(c[2]-a[2])-(c[0]-a[0])*(b[2]-a[2]))/f.area;
        f.slopeZ=sign*((b[1]-a[1])*(c[0]-a[0])-(c[1]-a[1])*(b[0]-a[0]))/f.area;
    } else { f.slopeY=0; f.slopeZ=0; }
    return f;
}
static double depth_at(const Face *f,Point2 p) {
    return f->originX+f->slopeY*(p.y-f->p[0].y)+f->slopeZ*(p.z-f->p[0].z);
}
double patch_clearance(const double *v,const int32_t *target,int nt,const int32_t *moving,int nm,int sign) {
    if(nm<=0 || nt<=0)return 1.;
    Face paw[nm];
    double loY=1e6,hiY=-1e6,loZ=1e6,hiZ=-1e6,loX=1e6,gap=1.;
    for(int k=0;k<nm;k++){
        paw[k]=projection(v,moving+3*k,sign);
        loY=fmin(loY,paw[k].loY);hiY=fmax(hiY,paw[k].hiY);
        loZ=fmin(loZ,paw[k].loZ);hiZ=fmax(hiZ,paw[k].hiZ);loX=fmin(loX,paw[k].loX);
    }
    for(int i=0;i<nt;i++){
        Face b=projection(v,target+3*i,sign);
        if(b.hiY<loY||b.loY>hiY||b.hiZ<loZ||b.loZ>hiZ||loX-b.hiX>=gap||fabs(b.area)<1e-12)continue;
        double orient=b.area>0?1:-1;
        for(int k=0;k<nm;k++){
            const Face *a=paw+k;
            if(a->hiY<b.loY||a->loY>b.hiY||a->hiZ<b.loZ||a->loZ>b.hiZ||a->loX-b.hiX>=gap||fabs(a->area)<1e-12)continue;
            Point2 poly[8],dst[8];
            memcpy(poly,a->p,sizeof(a->p)); int n=3;
            for(int edge=0;edge<3 && n;edge++){
                Point2 from=b.p[edge],to=b.p[(edge+1)%3],last=poly[n-1];
                double old=orient*cross2(from,to,last);int m=0;
                for(int j=0;j<n;j++){
                    Point2 point=poly[j];double d=orient*cross2(from,to,point);
                    if((old<0)!=(d<0)){
                        double u=old/(old-d);
                        dst[m++]=(Point2){last.y+u*(point.y-last.y),last.z+u*(point.z-last.z)};
                    }
                    if(d>=0)dst[m++]=point;
                    last=point;old=d;
                }
                memcpy(poly,dst,m*sizeof(Point2));n=m;
            }
            for(int j=0;j<n;j++)gap=fmin(gap,depth_at(a,poly[j])-depth_at(&b,poly[j]));
        }
    }
    return gap;
}
