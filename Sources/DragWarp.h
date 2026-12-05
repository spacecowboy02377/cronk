#pragma once
#include <stdint.h>
typedef struct { float x, y; } CrocoOffset;
typedef struct {
    CrocoOffset pin, weight, lag, tailLag, look;
    float breath, amount, match;
} CrocoDeform;
enum { CrocoPad = 48, CrocoMask = 48 };
void croco_warp(const uint8_t *src, uint8_t *dest, int side, const uint8_t *material,
                CrocoDeform pose, const uint8_t *head, const uint8_t *picks, const uint16_t *triangles,
                const int16_t *vertices, CrocoOffset matchedPin);
