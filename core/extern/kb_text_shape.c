// The code of kb_text_shape.h, once, and the one table of it that core/native/text.cpp needs and the library keeps to itself.
#define KB_TEXT_SHAPE_IMPLEMENTATION
#include "kb_text_shape.h"

// 0 neutral, 1 ignored, 2 left to right, 3 right to left, 4 mark, 5 Arabic letter, 6 Arabic digit, 7 digit, 8 plus and minus, 9 percent and money, 10 comma and point
int kb_bidi_class(unsigned int codepoint) {return kbts__GetUnicodeBidirectionalClass(codepoint);}
