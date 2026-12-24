#pragma once
// See once.cpp
#include "WickedEngine.h"
#include <memory>
#include <vector>

namespace ara {
struct Once {
    struct Frame {const wi::graphics::Texture *drawn,*depth,*velocity,*light,*normal;}; // the depth as it was drawn, a copy of it in five sizes, and what the steps fill
    struct Step {const wi::graphics::Shader* shader;std::shared_ptr<wi::graphics::Shader> keep;uint32_t material=0,list=0;};
    wi::graphics::Texture colour,shine,under,chosen,total,smooth[2];
    wi::graphics::GPUBuffer groups,squares,counts,table;
    XMUINT2 tiles{};
    std::vector<uint32_t> list_of;   // for each material of the scene
    bool coats=false;
    std::vector<Step> steps;         // one for each material
    uint32_t lists=0;
    void prepare(const wi::scene::Scene& around,const wi::graphics::Texture& light);
    void sort(const Frame& f,float front,wi::graphics::CommandList cmd);
    void matter(const Frame& f,wi::graphics::CommandList cmd);
    void light(const Frame& f,wi::graphics::CommandList cmd);
private:
    void look(const wi::scene::Scene& around);
    void make(const wi::graphics::Texture& like);
};
bool painting_truth(), painting_paths(); // its picture is on; it is being made, and the camera must look through the middle of every pixel
void init_once();
void end_once();
bool once_pending();
void once_again(int surface);
bool lit_once(const wi::scene::MaterialComponent& material);   // the others are drawn the renderer's way afterwards
Once& once_of(const wi::RenderPath3D& path);
}
