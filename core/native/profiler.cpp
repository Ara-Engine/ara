// The renderer keeps its timings private. Build its profiler here with a reader at the end.
#include "wiProfiler.cpp"
#include "api.h"
#include <map>
namespace ara {
std::string profile_text(float* gpu_ms) {
    std::map<std::string,std::pair<float,float>> rows; // cpu, gpu
    std::string out;
    for (auto& [id,range]:wi::profiler::ranges) {
        if (!range.in_use) continue;
        auto& row=rows[range.name];
        (range.IsCPURange()?row.first:row.second)+=range.time;
        if (range.name=="GPU Frame" && gpu_ms) *gpu_ms=range.time;
    }
    char line[256];
    for (auto& [name,time]:rows) {
        snprintf(line,sizeof line,"%s\t%.3f\t%.3f\n",name.c_str(),time.first,time.second);
        out+=line;
    }
    return out;
}
}
