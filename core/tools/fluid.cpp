// Bakes the effect sheets in core/effects: a small gas simulation, drawn with light from six sides.
// Each sheet is two pictures of 8 x 8 frames. The first holds light from the right, above and the front, with opacity.
// The second holds light from the left, below and behind, with heat. The particle shader turns those into any lighting.
// Build and run through core/tools/effects.py.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <functional>
#include <string>
#include <vector>

using Field=std::vector<float>;
static int N=160,FRAME=256;
static inline size_t at(int x,int y,int z) {return size_t(z)*N*N+size_t(y)*N+x;}
struct V3 {float x,y,z;};

static float hash(int x,int y,int z,int s) {
    uint32_t h=uint32_t(x)*374761393u+uint32_t(y)*668265263u+uint32_t(z)*2147483647u+uint32_t(s)*1274126177u;
    h=(h^(h>>13))*1274126177u;h^=h>>16;
    return float(h&0xffffff)/float(0xffffff);
}
static float noise(float x,float y,float z,int s) {
    int i=int(std::floor(x)),j=int(std::floor(y)),k=int(std::floor(z));
    float a=x-i,b=y-j,c=z-k;a=a*a*(3-2*a);b=b*b*(3-2*b);c=c*c*(3-2*c);
    auto l=[](float p,float q,float t) {return p+(q-p)*t;};
    return l(l(l(hash(i,j,k,s),hash(i+1,j,k,s),a),l(hash(i,j+1,k,s),hash(i+1,j+1,k,s),a),b),
             l(l(hash(i,j,k+1,s),hash(i+1,j,k+1,s),a),l(hash(i,j+1,k+1,s),hash(i+1,j+1,k+1,s),a),b),c)*2-1;
}
static float fbm(float x,float y,float z,int s,int octaves=4) {
    float r=0,a=.5f;
    for (int i=0;i<octaves;++i) {r+=a*noise(x,y,z,s+i*17);x*=2.03f;y*=2.03f;z*=2.03f;a*=.5f;}
    return r;
}

static float sample(const Field& f,float x,float y,float z) {
    x=std::clamp(x,0.f,N-1.001f);y=std::clamp(y,0.f,N-1.001f);z=std::clamp(z,0.f,N-1.001f);
    int i=int(x),j=int(y),k=int(z);
    float a=x-i,b=y-j,c=z-k;
    const float* p=&f[at(i,j,k)];
    const int Y=N,Z=N*N;
    float x00=p[0]+(p[1]-p[0])*a,x10=p[Y]+(p[Y+1]-p[Y])*a,x01=p[Z]+(p[Z+1]-p[Z])*a,x11=p[Z+Y]+(p[Z+Y+1]-p[Z+Y])*a;
    float y0=x00+(x10-x00)*b,y1=x01+(x11-x01)*b;
    return y0+(y1-y0)*c;
}

struct Gas {
    Field u,v,w,heat,smoke,fuel,p,div,tmp,back;
    Gas() {for (auto* f:{&u,&v,&w,&heat,&smoke,&fuel,&p,&div,&tmp,&back}) f->assign(size_t(N)*N*N,0);}

    template<class F> static void each(F f) {
        #pragma omp parallel for schedule(static)
        for (int z=1;z<N-1;++z) for (int y=1;y<N-1;++y) for (int x=1;x<N-1;++x) f(x,y,z,at(x,y,z));
    }

    // MacCormack: advect forward, back again, and take half the difference as the error. Clamped so it never overshoots.
    void advect(Field& f,float dt,const Field& u,const Field& v,const Field& w,Field& out) {
        each([&](int x,int y,int z,size_t i) {tmp[i]=sample(f,x-dt*u[i],y-dt*v[i],z-dt*w[i]);});
        each([&](int x,int y,int z,size_t i) {
            float px=x-dt*u[i],py=y-dt*v[i],pz=z-dt*w[i];
            float r=tmp[i]+.5f*(f[i]-sample(tmp,x+dt*u[i],y+dt*v[i],z+dt*w[i]));
            int a=std::clamp(int(px),0,N-2),b=std::clamp(int(py),0,N-2),c=std::clamp(int(pz),0,N-2);
            const float* q=&f[at(a,b,c)];
            const int Y=N,Z=N*N;
            float lo=std::min({q[0],q[1],q[Y],q[Y+1],q[Z],q[Z+1],q[Z+Y],q[Z+Y+1]}),hi=std::max({q[0],q[1],q[Y],q[Y+1],q[Z],q[Z+1],q[Z+Y],q[Z+Y+1]});
            out[i]=std::clamp(r,lo,hi);
        });
    }

    // Pressure with multigrid V-cycles. The border is open air at pressure zero.
    struct Level {
        int n;Field x,b,r;float ghost;
        // Coarse cells are larger, so the cell outside the border has to stand in for a pressure of zero at the same place.
        void walls() {
            size_t Z=size_t(n)*n;int m=n-1;
            for (int a=0;a<n;++a) for (int b=0;b<n;++b) {
                size_t i=a*Z+size_t(b)*n;x[i]=x[i+1]*ghost;x[i+m]=x[i+m-1]*ghost;
                i=a*Z+b;x[i]=x[i+n]*ghost;x[i+size_t(m)*n]=x[i+size_t(m-1)*n]*ghost;
                i=size_t(a)*n+b;x[i]=x[i+Z]*ghost;x[i+m*Z]=x[i+(m-1)*Z]*ghost;
            }
        }
    };
    std::vector<Level> levels;
    static void smooth(Level& l,int times) {
        int n=l.n;
        for (int k=0;k<times*2;++k) {
            if (l.ghost!=0) l.walls();
            #pragma omp parallel for schedule(static)
            for (int z=1;z<n-1;++z) for (int y=1;y<n-1;++y) {
                size_t row=size_t(z)*n*n+size_t(y)*n;
                for (int x=1+((z+y+k)&1);x<n-1;x+=2) {
                    size_t i=row+x;
                    l.x[i]=(l.x[i-1]+l.x[i+1]+l.x[i-n]+l.x[i+n]+l.x[i-size_t(n)*n]+l.x[i+size_t(n)*n]-l.b[i])/6;
                }
            }
        }
    }
    void cycle(size_t k) {
        auto& l=levels[k];
        if (k+1==levels.size()) {smooth(l,30);return;}
        smooth(l,2);
        if (l.ghost!=0) l.walls();
        int n=l.n;size_t Z=size_t(n)*n;
        #pragma omp parallel for schedule(static)
        for (int z=1;z<n-1;++z) for (int y=1;y<n-1;++y) for (int x=1;x<n-1;++x) {
            size_t i=z*Z+size_t(y)*n+x;
            l.r[i]=l.b[i]-(l.x[i-1]+l.x[i+1]+l.x[i-n]+l.x[i+n]+l.x[i-Z]+l.x[i+Z]-6*l.x[i]);
        }
        auto& c=levels[k+1];int m=c.n;
        #pragma omp parallel for schedule(static)
        for (int z=1;z<m-1;++z) for (int y=1;y<m-1;++y) for (int x=1;x<m-1;++x) {
            float s=0;
            for (int d=0;d<8;++d) s+=l.r[(size_t(z*2)-(d>>2&1))*Z+(size_t(y*2)-(d>>1&1))*n+x*2-(d&1)];
            c.b[size_t(z)*m*m+size_t(y)*m+x]=s*.5f; // the mean of eight, times the square of the coarser cell
        }
        std::fill(c.x.begin(),c.x.end(),0.f);
        cycle(k+1);
        c.walls();
        #pragma omp parallel for schedule(static)
        for (int z=1;z<n-1;++z) for (int y=1;y<n-1;++y) for (int x=1;x<n-1;++x) {
            // Fine cell centre in coarse cells
            float fx=x*.5f+.25f,fy=y*.5f+.25f,fz=z*.5f+.25f;
            fx=std::min(fx,m-1.001f);fy=std::min(fy,m-1.001f);fz=std::min(fz,m-1.001f);
            int i=int(fx),j=int(fy),q=int(fz);float a=fx-i,b=fy-j,e=fz-q;
            const float* p=&c.x[size_t(q)*m*m+size_t(j)*m+i];size_t Y=m,W=size_t(m)*m;
            float s=((p[0]*(1-a)+p[1]*a)*(1-b)+(p[Y]*(1-a)+p[Y+1]*a)*b)*(1-e)+((p[W]*(1-a)+p[W+1]*a)*(1-b)+(p[W+Y]*(1-a)+p[W+Y+1]*a)*b)*e;
            l.x[size_t(z)*Z+size_t(y)*n+x]+=s;
        }
        smooth(l,2);
    }
    void project(const Field* expand) {
        float d=.5f;
        if (levels.empty()) for (int n=N;;n=(n-2)/2+2) {
            levels.push_back({n,Field(size_t(n)*n*n),Field(size_t(n)*n*n),Field(size_t(n)*n*n),-(.5f-d)/(.5f+d)});d*=.5f;
            if (n<=12 || (n-2)%2) break;
        }
        const int Y=N;const size_t Z=size_t(N)*N;
        auto& l=levels[0];
        each([&](int,int,int,size_t i) {l.b[i]=.5f*(u[i+1]-u[i-1]+v[i+Y]-v[i-Y]+w[i+Z]-w[i-Z])-(expand?(*expand)[i]:0);});
        for (int k=0;k<3;++k) cycle(0);
        each([&](int,int,int,size_t i) {u[i]-=.5f*(l.x[i+1]-l.x[i-1]);v[i]-=.5f*(l.x[i+Y]-l.x[i-Y]);w[i]-=.5f*(l.x[i+Z]-l.x[i-Z]);});
    }

    // Puts back the small swirls that the grid loses.
    void swirl(float amount) {
        const int Y=N;const size_t Z=size_t(N)*N;
        each([&](int,int,int,size_t i) {
            float a=.5f*(w[i+Y]-w[i-Y]-v[i+Z]+v[i-Z]),b=.5f*(u[i+Z]-u[i-Z]-w[i+1]+w[i-1]),c=.5f*(v[i+1]-v[i-1]-u[i+Y]+u[i-Y]);
            tmp[i]=std::sqrt(a*a+b*b+c*c);
        });
        static Field du,dv,dw;du.resize(u.size());dv.resize(u.size());dw.resize(u.size());
        each([&](int x,int y,int z,size_t i) {
            du[i]=dv[i]=dw[i]=0;
            if (x<2 || y<2 || z<2 || x>N-3 || y>N-3 || z>N-3) return;
            float gx=tmp[i+1]-tmp[i-1],gy=tmp[i+Y]-tmp[i-Y],gz=tmp[i+Z]-tmp[i-Z],l=std::sqrt(gx*gx+gy*gy+gz*gz)+1e-6f;
            gx/=l;gy/=l;gz/=l;
            float a=.5f*(w[i+Y]-w[i-Y]-v[i+Z]+v[i-Z]),b=.5f*(u[i+Z]-u[i-Z]-w[i+1]+w[i-1]),c=.5f*(v[i+1]-v[i-1]-u[i+Y]+u[i-Y]);
            du[i]=amount*(gy*c-gz*b);dv[i]=amount*(gz*a-gx*c);dw[i]=amount*(gx*b-gy*a);
        });
        each([&](int,int,int,size_t i) {u[i]+=du[i];v[i]+=dv[i];w[i]+=dw[i];});
    }

    // How much gas surrounds each cell: 1 deep inside, a half on a flat surface, less on a bulge and more in a crease.
    void depth(Field& out,int reach) {
        const size_t Y=N,Z=size_t(N)*N;
        #pragma omp parallel for schedule(static)
        for (size_t i=0;i<out.size();++i) out[i]=std::min(1.f,smoke[i]*2);
        for (int pass=0;pass<2;++pass) for (size_t step:{size_t(1),Y,Z}) {
            size_t a=step==1?Y:1,b=step==Z?Y:Z;
            #pragma omp parallel for schedule(static) collapse(2)
            for (int j=0;j<N;++j) for (int k=0;k<N;++k) {
                size_t o=j*a+k*b;float line[1024],sum=0;
                for (int x=0;x<N;++x) line[x]=out[o+x*step];
                for (int x=0;x<reach && x<N;++x) sum+=line[x];
                for (int x=0;x<N;++x) {if (x+reach<N) sum+=line[x+reach];if (x-reach-1>=0) sum-=line[x-reach-1];out[o+x*step]=sum/(2*reach+1);}
            }
        }
    }
    void move(float dt) {
        static Field a,b,c;a.assign(u.size(),0);b=a;c=a;
        advect(u,dt,u,v,w,a);advect(v,dt,u,v,w,b);advect(w,dt,u,v,w,c);
        // Scalars use the velocity they were given, so they move with it.
        for (Field* f:{&heat,&smoke,&fuel}) {back.assign(u.size(),0);advect(*f,dt,u,v,w,back);f->swap(back);}
        u.swap(a);v.swap(b);w.swap(c);
    }
};

struct Look {float density,flame,glow,foot=0;}; // how much smoke hides, how much flame shines, how bright the hottest gas is, and the share of the picture in which a flame takes shape above its fuel

// One picture of the gas, seen along Z with parallel rays.
static void draw(const Gas& g,const Look& look,int frame,std::vector<float>& sheet_a,std::vector<float>& sheet_b) {
    const size_t total=size_t(N)*N*N;
    static Field sigma,light[6];
    sigma.resize(total);
    #pragma omp parallel for schedule(static)
    for (size_t i=0;i<total;++i) sigma[i]=std::max(0.f,g.smoke[i])*look.density/N;
    // Optical depth from each side by sweeping through the grid: +x, +y, front, -x, -y, back.
    for (int d=0;d<6;++d) {
        auto& l=light[d];l.assign(total,0);
        int axis=d%3;bool from_low=d>=3;
        if (axis==2) from_low=!from_low; // the camera stands at low z
        #pragma omp parallel for schedule(static) collapse(2)
        for (int a=0;a<N;++a) for (int b=0;b<N;++b) {
            float depth=0;
            for (int k=0;k<N;++k) {
                int s=from_low?k:N-1-k;
                size_t i=axis==0?at(s,a,b):axis==1?at(a,s,b):at(a,b,s);
                depth+=sigma[i]*.5f;l[i]=depth;depth+=sigma[i]*.5f;
            }
        }
        // Light that bounced a few times reaches deeper and forgets where it came from.
        #pragma omp parallel for schedule(static)
        for (size_t i=0;i<total;++i) {float t=l[i];l[i]=.52f*std::exp(-t)+.29f*std::exp(-t*.35f)+.19f*std::exp(-t*.1f);}
    }
    int S=FRAME*8,ox=frame%8*FRAME,oy=frame/8*FRAME;
    const int R=2; // rays per pixel along each side
    #pragma omp parallel for schedule(dynamic,4)
    for (int py=0;py<FRAME;++py) for (int px=0;px<FRAME;++px) {
        float sum[6]={},alpha=0,glow=0;
        for (int r=0;r<R*R;++r) {
            float x=(px+(r%R+.5f)/R)/FRAME*(N-1),y=(1-(py+(r/R+.5f)/R)/FRAME)*(N-1),through=1,clear=1;
            for (int z=0;z<N;++z) {
                float s=sample(sigma,x,y,float(z)),h=sample(g.heat,x,y,float(z));
                if (s<1e-6f && h<.02f) continue;
                float keep=std::exp(-s),a=through*(1-keep);
                float shine=1-std::exp(-s-h*look.flame/N);
                glow+=clear*shine*h*h*h*h*look.glow;clear*=1-shine;
                if (a>1e-5f) for (int d=0;d<6;++d) sum[d]+=a*sample(light[d],x,y,float(z));
                alpha+=a;through*=keep;
                if (through<.003f || clear<.003f && s>0) break;
            }
        }
        float* A=&sheet_a[(size_t(oy+py)*S+ox+px)*4];float* B=&sheet_b[(size_t(oy+py)*S+ox+px)*4];
        // Nothing may touch the border of its frame.
        float ex=std::min(px,FRAME-1-px)/float(FRAME),ey=std::min(py,FRAME-1-py)/float(FRAME),edge=std::clamp(std::min(ex,ey)/.05f,0.f,1.f);
        float n=std::max(alpha,1e-4f);
        for (int d=0;d<3;++d) {A[d]=sum[d]/n;B[d]=sum[d+3]/n;}
        if (look.foot>0) {float k=std::clamp((1-(py+.5f)/FRAME-.05f)/look.foot,0.f,1.f);edge*=k*k*(3-2*k);}
        A[3]=alpha/(R*R)*edge;
        B[3]=std::pow(glow/(R*R)*edge,.25f);
    }
}

static void save(const std::string& path,std::vector<float>& sheet) {
    int S=FRAME*8;
    std::vector<uint8_t> bytes(sheet.size());
    for (size_t i=0;i<sheet.size();++i) bytes[i]=uint8_t(std::clamp(sheet[i],0.f,1.f)*255+.5f);
    FILE* f=std::fopen(path.c_str(),"wb");
    std::fprintf(f,"P7\nWIDTH %d\nHEIGHT %d\nDEPTH 4\nMAXVAL 255\nTUPLTYPE RGB_ALPHA\nENDHDR\n",S,S);
    std::fwrite(bytes.data(),1,bytes.size(),f);std::fclose(f);
}

struct Scene {
    float seconds;      // simulated for the 64 frames
    float settle;       // before the first frame
    bool loop;
    Look look;
    float lift,weight,swirl,cool,thin,drag,crust; // crust: how fast gas cools where it meets the air. Bulges turn to soot and creases keep glowing
    std::function<void(Gas&,Field& expand,float time,float dt)> source;
};

int main(int argc,char** argv) {
    if (argc<3) return 1;
    std::string name=argv[1],out=argv[2];
    if (argc>3) N=std::atoi(argv[3])*8*4+2;    // sizes that halve cleanly
    if (argc>4) FRAME=std::atoi(argv[4]);
    int count=argc>5?std::atoi(argv[5]):64;
    const float c=N*.5f;
    auto ball=[=](Gas& g,auto f,float cx,float cy,float cz,float radius,float lumps,int seed) {
        Gas::each([&](int x,int y,int z,size_t i) {
            float dx=(x/float(N)-cx)/radius,dy=(y/float(N)-cy)/radius,dz=(z/float(N)-cz)/radius,d=std::sqrt(dx*dx+dy*dy+dz*dz);
            if (d>2) return;
            d+=lumps*fbm(dx*1.7f,dy*1.7f,dz*1.7f,seed);
            float k=std::clamp((1-d)*6,0.f,1.f);
            if (k>0) f(i,k,dx,dy,dz);
        });
    };
    Scene s;
    // Pushes gas around in swirls of a given size.
    auto stir=[=](Gas& g,float strength,float size,float time,int seed) {
        float k=1/(size*N);
        Gas::each([&](int x,int y,int z,size_t i) {
            float m=std::min(1.f,g.smoke[i]*2+g.heat[i]);
            if (m<.02f) return;
            g.u[i]+=strength*N*m*fbm(x*k,y*k,z*k+time,seed,3);g.v[i]+=strength*N*m*fbm(x*k,y*k,z*k+time,seed+100,3);g.w[i]+=strength*N*m*fbm(x*k,y*k,z*k+time,seed+200,3);
        });
    };
    if (name=="explosion") {
        // Lumpy pockets of fuel burn within a tenth of a second. Their gas needs far more room and shoots out in jets, then hot air rises and rolls.
        s={2.0f,0,false,{130,40,1.15f},1.05f,.0f,6,.8f,.45f,2.0f,7.5f,[=](Gas& g,Field& expand,float t,float dt) {
            if (t==0) {
                auto fill=[&](size_t i,float k,float,float,float) {g.fuel[i]=std::max(g.fuel[i],k);g.heat[i]=std::max(g.heat[i],k);};
                ball(g,fill,.5f,.33f,.5f,.085f,1.5f,3);
                for (int j=0;j<7;++j) {float a=j*2.4f+.4f,h=.02f+.045f*((j*3)%7),l=.075f+.012f*(j%3);ball(g,fill,.5f+std::cos(a)*l,.31f+h*.55f,.5f+std::sin(a)*l,.034f+.009f*((j*2)%3),1.4f,60+j);}
            }
            if (t<.09f) Gas::each([&](int x,int y,int z,size_t i) {
                float m=std::min(1.f,g.heat[i]);if (m<.05f) return;
                float dx=x/float(N)-.5f,dy=y/float(N)-.30f,dz=z/float(N)-.5f,l=std::sqrt(dx*dx+dy*dy+dz*dz)+1e-4f;
                float jet=std::max(0.f,fbm(dx/l*3.4f+5,dy/l*3.4f,dz/l*3.4f,77,2)*2.4f)*dt*N*30*m;
                g.u[i]+=jet*dx/l;g.v[i]+=jet*std::max(0.f,dy/l+.2f);g.w[i]+=jet*dz/l;
            });
            Gas::each([&](int x,int y,int z,size_t i) {
                float burn=std::min(g.fuel[i],dt*(16*g.fuel[i]+1.2f));
                if (burn<=0) return;
                g.fuel[i]-=burn;g.heat[i]=std::min(1.2f,g.heat[i]+burn*2.4f);g.smoke[i]+=burn*1.5f;
                expand[i]+=burn/dt*std::max(0.f,3.1f+6.f*fbm(x*11.f/N,y*11.f/N,z*11.f/N,11,3));
            });
            if (t<.6f) stir(g,dt*9*(1-t/.6f),.15f,t*2,300);
            stir(g,dt*1.3f,.08f,t*2,500);
        }};
    } else if (name=="smoke") {
        // One thick puff that keeps rolling while it thins out.
        s={3.0f,0,false,{48,0,0},.42f,0,7,.6f,.55f,1.3f,0,[=](Gas& g,Field& expand,float t,float dt) {
            if (t<.2f) ball(g,[&](size_t i,float k,float,float,float) {
                g.smoke[i]=std::max(g.smoke[i],k*.9f);g.heat[i]=std::max(g.heat[i],k*.8f);expand[i]+=k*11*(1-t/.2f);
            },.5f,.40f,.5f,.15f,1.3f,21);
            stir(g,dt*(t<.4f?6:1.8f),.07f,t*1.5f,300);
        }};
    } else if (name=="dust") {
        // Dry earth thrown up by an impact: fast at first, then it hangs and sinks.
        s={2.4f,0,false,{52,0,0},.0f,.018f,7,1,.7f,2.6f,0,[=](Gas& g,Field& expand,float t,float dt) {
            if (t<.10f) ball(g,[&](size_t i,float k,float dx,float dy,float dz) {
                float a=std::atan2(dz,dx),l=std::sqrt(dx*dx+dz*dz)/(std::abs(dy)+.6f);
                float spike=std::max(0.f,.2f+2.6f*fbm(std::cos(a)*3.4f,l*2.2f,std::sin(a)*3.4f,31,3));
                g.smoke[i]=std::max(g.smoke[i],k);expand[i]+=k*14*(1-t/.10f);
                g.v[i]+=dt*N*60*k*spike;g.u[i]+=dt*N*34*k*dx*spike;g.w[i]+=dt*N*34*k*dz*spike;
            },.5f,.16f,.5f,.15f,1.0f,41);
            stir(g,dt*3.0f,.06f,t*1.5f,300);
        }};
    } else if (name=="fire") {
        // A steady flame that loops.
        s={2.0f,1.0f,true,{2,16,1.1f,.16f},3.6f,0,6,3.4f,4.6f,1.6f,0,[=](Gas& g,Field& expand,float t,float dt) {
            ball(g,[&](size_t i,float k,float dx,float,float dz) {
                float r=std::sqrt(dx*dx+dz*dz),n=std::clamp((1.05f-r)*1.6f+5.2f*fbm(dx*3.1f,t*2.4f,dz*3.1f,51,3)-.75f,0.f,1.f); // tongues that come and go
                g.fuel[i]=std::max(g.fuel[i],k*n);
            },.5f,.085f,.5f,.2f,.9f,51);
            Gas::each([&](int,int,int,size_t i) {
                float burn=std::min(g.fuel[i],dt*(4.2f*g.fuel[i]+.5f));
                if (burn<=0) return;
                g.fuel[i]-=burn;g.heat[i]=std::min(1.1f,g.heat[i]+burn*2.6f);g.smoke[i]+=burn*.4f;expand[i]-=burn/dt*.05f; // draws air in from the sides, which pulls the flame to a point
            });
            stir(g,dt*5,.10f,t*2.5f,300);
        }};
    } else return 1;

    Gas g;
    Field expand(g.u.size()),inside(s.crust>0?g.u.size():0);
    const int S=FRAME*8,steps=3;
    std::vector<float> A(size_t(S)*S*4),B(A.size()),A2,B2;
    int extra=s.loop?16:0;
    if (extra) {A2.assign(A.size(),0);B2=A2;}
    float frame_time=s.seconds/64,dt=frame_time/steps,time=0;
    int before=int(s.settle/dt);
    for (int step=-before;step<(count+extra)*steps;++step) {
        std::fill(expand.begin(),expand.end(),0.f);
        s.source(g,expand,time,dt);
        if (s.crust>0) g.depth(inside,std::max(2,int(N*.022f)));
        Gas::each([&](int x,int y,int z,size_t i) {
            g.v[i]+=dt*N*(s.lift*g.heat[i]-s.weight*g.smoke[i]*20);
            float h=g.heat[i];
            float air=s.crust>0?std::clamp((.78f-inside[i])/.4f,0.f,1.f)*std::min(1.f,time/.12f):0;
            g.heat[i]=std::max(0.f,h-dt*s.cool*(.25f*h+h*h*h*h*1.1f)-dt*.02f-dt*s.crust*air*h);
            g.smoke[i]*=std::exp(-dt*s.thin);
            float k=std::exp(-dt*s.drag);
            // Still air at the walls
            float e=std::min({x,y,z,N-1-x,N-1-y,N-1-z})/(N*.06f);
            if (e<1) {k*=e;g.smoke[i]*=1-(1-e)*.2f;g.heat[i]*=1-(1-e)*.2f;}
            g.u[i]*=k;g.v[i]*=k;g.w[i]*=k;
        });
        g.swirl(s.swirl*dt);
        g.project(&expand);
        g.move(dt);
        time+=dt;
        if (step>=0 && step%steps==0) {
            int f=step/steps;
            if (f<count) draw(g,s.look,f,A,B);
            else draw(g,s.look,f-count,A2,B2);
        }
    }
    // A loop fades its last frames into the ones that lead up to the first.
    if (extra) for (int f=0;f<extra;++f) {
        float k=1-(f+.5f)/extra;
        for (int y=0;y<FRAME;++y) for (int x=0;x<FRAME;++x) for (int q=0;q<4;++q) {
            size_t i=(size_t(f/8*FRAME+y)*S+f%8*FRAME+x)*4+q;
            A[i]+=(A2[i]-A[i])*k;B[i]+=(B2[i]-B[i])*k;
        }
    }
    save(out+"/"+name+"A.pam",A);save(out+"/"+name+"B.pam",B);
}
