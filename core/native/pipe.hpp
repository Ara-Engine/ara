#pragma once
#include <algorithm>
#include <chrono>
#include <condition_variable>
#include <mutex>
#include <vector>
namespace video {
// The sound of a video on its way from the thread that decodes it to the mixer.
struct Pipe {
    static constexpr size_t size=1<<16; // pairs
    std::mutex lock;
    std::condition_variable more;
    std::vector<float> ring=std::vector<float>(size*2);
    size_t wrote=0,taken=0;             // since the last jump
    double from=0;                      // the video's time at that jump
    int rate=48000;
    bool done=false,closed=false,wait=false;
    // How many pairs were there. None is a gap, less than none the end.
    int hear(float* to,int frames) {
        std::unique_lock hold(lock);
        if (wait) more.wait_for(hold,std::chrono::seconds(5),[&] {return wrote-taken>=size_t(frames) || done || closed;});
        if (closed) return -1;
        int n=int(std::min(wrote-taken,size_t(frames)));
        for (int i=0;i<n;++i) {auto k=(taken+size_t(i))%size*2;to[i*2]=ring[k];to[i*2+1]=ring[k+1];}
        taken+=size_t(n);
        return n || !done?n:-1;
    }
};
}
