#pragma once

#include <windows.h>

#include <cstring>

namespace duet {

inline constexpr BYTE PlaceholderBackground = 40;
inline constexpr BYTE PlaceholderBox = 72;
inline constexpr BYTE PlaceholderChroma = 128;

inline bool PlaceholderBoxRow(UINT32 row, UINT32 height) noexcept
{
    return row >= height / 3 && row < height * 2 / 3;
}

inline void DrawPlaceholder(BYTE* target, size_t pitch, UINT32 width, UINT32 height) noexcept
{
    for (UINT32 row = 0; row < height; ++row) {
        BYTE* line = target + row * pitch;
        std::memset(line, PlaceholderBackground, width);
        if (PlaceholderBoxRow(row, height)) {
            std::memset(line + width / 3, PlaceholderBox, width / 3);
        }
    }
    std::memset(target + pitch * height, PlaceholderChroma, pitch * height / 2);
}

inline bool MatchesPlaceholder(const BYTE* frame, size_t pitch, UINT32 width, UINT32 height) noexcept
{
    for (UINT32 row = 0; row < height; ++row) {
        const BYTE* line = frame + row * pitch;
        const bool boxRow = PlaceholderBoxRow(row, height);
        for (UINT32 column = 0; column < width; ++column) {
            const bool inBox = boxRow && column >= width / 3 && column < width / 3 * 2;
            if (line[column] != (inBox ? PlaceholderBox : PlaceholderBackground)) {
                return false;
            }
        }
    }
    const BYTE* chroma = frame + pitch * height;
    for (UINT32 row = 0; row < height / 2; ++row) {
        for (UINT32 column = 0; column < width; ++column) {
            if (chroma[row * pitch + column] != PlaceholderChroma) {
                return false;
            }
        }
    }
    return true;
}

}
