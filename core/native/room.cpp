// The surroundings of the camera in every direction, as light and distance in a cube map: what mirrors, metal and lacquer show of the things that are not on
// the screen, see araRoom.hlsli. An eighth of its rays run in each frame. The cube that is shown stays as it is until the next one is finished.
#include "ara.hpp"
#include "shaders/ShaderInterop_Postprocess.h"
using namespace wi::graphics;

namespace ara {
constexpr uint32_t side=128,shares=8;
static Shader tracer;
static std::atomic<int> tracer_state{0}; // 1 on its way, 2 ready
static wi::jobsystem::context tracer_job;
static_assert(offsetof(SurfaceGlobals,room)==624); // araRoom.hlsli reads it there

bool room_pending() {return tracer_state==1;}

static void prepare() {
    tracer_state=1;
    tracer_job.priority=wi::jobsystem::Priority::Low;
    wi::jobsystem::Execute(tracer_job,[](wi::jobsystem::JobArgs) {
        if (wi::renderer::LoadShader(ShaderStage::CS,tracer,GetDevice()->CheckCapability(GraphicsDeviceCapability::RAYTRACING)?"araRoomCS.cso":"araRoomTreeCS.cso",ShaderModel::SM_6_5)) tracer_state=2;
        else tracer_state=3;
    });
}

void Room::trace(const wi::scene::Scene& around,const XMFLOAT3& eye,CommandList cmd) {
    if (tracer_state==0) prepare();
    if (tracer_state!=2 || (!around.TLAS.IsValid() && !around.BVH.IsValid())) return;
    auto* gpu=GetDevice();
    if (!cube[0].IsValid()) for (auto& c:cube) {
        TextureDesc desc;
        desc.width=desc.height=side;desc.array_size=6;desc.mip_levels=GetMipCount(side,side);
        desc.format=Format::R16G16B16A16_FLOAT;
        desc.bind_flags=BindFlag::SHADER_RESOURCE|BindFlag::UNORDERED_ACCESS;
        desc.misc_flags=ResourceMiscFlag::TEXTURECUBE;
        desc.layout=ResourceState::SHADER_RESOURCE;
        gpu->CreateTextureZeroed(&desc,&c);
        gpu->SetName(&c,"ara_room");
        for (uint32_t i=0;i<desc.mip_levels;++i) {
            [[maybe_unused]] int view=gpu->CreateSubresource(&c,SubresourceType::SRV,0,6,i,1);
            view=gpu->CreateSubresource(&c,SubresourceType::UAV,0,6,i,1);
        }
    }
    auto& next=cube[1-shown];
    if (part==0 || again) {at[1-shown]=eye;part=0;}
    const uint32_t end=again ? shares : part+1;
    again=false;

    gpu->EventBegin("Room",cmd);
    auto range=wi::profiler::BeginRangeGPU("Room",cmd);
    wi::renderer::BindCommonResources(cmd);
    gpu->BindComputeShader(&tracer,cmd);
    gpu->BindUAV(&next,0,cmd,0);
    gpu->Barrier(GPUBarrier::Image(&next,ResourceState::SHADER_RESOURCE,ResourceState::UNORDERED_ACCESS,0),cmd);
    PostProcess push{};
    push.resolution={side,side};
    push.resolution_rcp={1.f/side,1.f/side};
    const uint32_t mask=wi::renderer::raytracing_inclusion_mask_reflection;
    std::memcpy(&push.params1.x,&mask,sizeof mask);
    for (;part<end;++part) {
        push.params0={at[1-shown].x,at[1-shown].y,at[1-shown].z,float(part)};
        gpu->PushConstants(&push,sizeof push,cmd);
        gpu->Dispatch(side/4/8,side/2/8,6,cmd);
    }
    gpu->Barrier(GPUBarrier::Image(&next,ResourceState::UNORDERED_ACCESS,ResourceState::SHADER_RESOURCE,0),cmd);
    if (part==shares) {
        wi::renderer::GenerateMipChain(next,wi::renderer::MIPGENFILTER_LINEAR,cmd);
        shown=1-shown;
        part=0;
        full=true;
    }
    wi::profiler::EndRange(range);
    gpu->EventEnd(cmd);
}

// For the shaders of the next frame: where the finished cube was taken, and its number.
void Room::tell() const {
    globals.room={};
    if (!full) return;
    const int number=GetDevice()->GetDescriptorIndex(&cube[shown],SubresourceType::SRV)+1;
    globals.room={at[shown].x,at[shown].y,at[shown].z,0};
    std::memcpy(&globals.room.w,&number,sizeof number);
}
}
