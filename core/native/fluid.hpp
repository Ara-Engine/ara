#pragma once
// See fluid.cpp
#include "WickedEngine.h"

namespace ara {
struct Wet {                    // what one view needs to draw liquids
    wi::graphics::Texture front,smooth[2],thick,wet;
};
Wet& wet_of(const wi::RenderPath3D& path);
bool cook_fluids();            // for a shipped game
bool fluids_pending();
void step_fluids(wi::graphics::CommandList cmd,bool measured=true);
void draw_fluids(const wi::RenderPath3D& path,const wi::graphics::Texture& light,const wi::graphics::Texture& depth,const wi::graphics::Texture& velocity,wi::graphics::CommandList cmd); // called by the renderer
void clear_fluids();
}
