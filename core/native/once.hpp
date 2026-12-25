#pragma once
// See once.cpp
#include "WickedEngine.h"
#include <memory>
#include <vector>

namespace ara {
struct Once {
    // the depth as it was drawn, a copy of it in five sizes, and what the steps fill. wide: the gathered light of every pixel. gathered: rays bring the bounced light and the reflections of every pixel
    struct Frame {const wi::graphics::Texture *drawn,*depth,*velocity,*light,*normal,*wide;bool gathered;};
    struct Step {const wi::graphics::Shader* shader;std::shared_ptr<wi::graphics::Shader> keep;uint32_t material=0,list=0;};
    wi::graphics::Texture colour,shine,under,chosen,total,smooth[2];
    wi::graphics::Texture left[2];   // the light that goes out of every second pixel, whichever way: what the rays of the next picture find there, and the glint of the sun. For Frame.gathered alone
    const wi::graphics::Texture* half[3]{}; // the gathered light of every fourth pixel, where the light widens it itself: the light, its ways, the faces there
    bool left_some=false,left_ready=false; // this picture leaves some, the last one did
    wi::graphics::GPUBuffer groups,squares,counts,table;
    XMUINT2 tiles{};
    std::vector<uint32_t> list_of;   // for each material of the scene
    bool coats=false,later=false;    // there are some with clear coat, some that are drawn the renderer's way
    std::vector<Step> steps;         // one for each material
    uint32_t lists=0;
    void prepare(const wi::scene::Scene& around,const wi::graphics::Texture& light);
    void sort(const Frame& f,float front,wi::graphics::CommandList cmd);
    void matter(const Frame& f,wi::graphics::CommandList cmd);
    void light(const Frame& f,wi::graphics::CommandList cmd);
    bool widens(const Frame& f) const; // light() widens the gathered light itself: nobody else needs it
private:
    void look(const wi::scene::Scene& around);
    void make(const wi::graphics::Texture& like);
};
bool painting_truth(), painting_paths(); // its picture is on; it is being made, and the camera must look through the middle of every pixel
extern float contact; // how far things cast shadows that no map has, in metres. See AraContact
void init_once();
void end_once();
bool once_pending();
void once_again(int surface);
bool weathered(const wi::scene::MaterialComponent& material);  // whether rain, snow or a pool can change it now, see resources.cpp
bool lit_once(const wi::scene::MaterialComponent& material);   // the others are drawn the renderer's way afterwards
Once& once_of(const wi::RenderPath3D& path);
}
