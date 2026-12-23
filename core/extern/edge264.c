// The H.264 decoder edge264 (licenses/edge264.txt), compiled as one piece for any processor with SSE4.1. From github.com/tvlabs/edge264,
// commit 9a9c72ea, with two changes: conversions between vectors are written out, which GCC wants to see, and Windows does without
// pthread.h and its own headers, because video.hpp runs it on a thread of its own and never asks for more. Visual C++ cannot compile it, see video.hpp.
#if !defined(_MSC_VER) || defined(__clang__)
#ifdef _WIN32
typedef int pthread_t,pthread_mutex_t,pthread_cond_t;
#define pthread_mutex_init(a,b) 1
#define pthread_cond_init(a,b) 1
#define pthread_create(a,b,c,d) 1
#define pthread_join(a,b)
#define pthread_mutex_destroy(a)
#define pthread_cond_destroy(a)
#define pthread_mutex_lock(a)
#define pthread_mutex_unlock(a)
#define pthread_cond_wait(a,b)
#define pthread_cond_signal(a)
#define pthread_cond_broadcast(a)
#endif
#ifdef __clang__
#pragma clang attribute push(__attribute__((target("sse4.1,popcnt"))),apply_to=function)
#define __SSE3__ 1
#define __SSSE3__ 1
#define __SSE4_1__ 1
#define __POPCNT__ 1
#define FREE(x) (x)
#include <immintrin.h>
#else
#pragma GCC optimize("O3")
#pragma GCC target("sse4.1,popcnt")
#include <immintrin.h>
#include "edge264/gcc.h"
#endif
#include "edge264/src/edge264.c"
#ifdef __clang__
#pragma clang attribute pop
#endif
#endif
