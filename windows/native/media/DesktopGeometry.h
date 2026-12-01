#pragma once

#include <windows.h>
#include <dxgi.h>

namespace duet {

enum class DesktopImageFit { Upright, Rotate, Mismatch };

inline bool QuarterTurn(DXGI_MODE_ROTATION rotation)
{
    return rotation == DXGI_MODE_ROTATION_ROTATE90 || rotation == DXGI_MODE_ROTATION_ROTATE270;
}

inline DesktopImageFit FitDesktopImage(unsigned imageWidth, unsigned imageHeight, long desktopWidth, long desktopHeight, DXGI_MODE_ROTATION rotation)
{
    const bool upright = imageWidth == static_cast<unsigned>(desktopWidth) && imageHeight == static_cast<unsigned>(desktopHeight);
    if (QuarterTurn(rotation)) {
        if (imageWidth == static_cast<unsigned>(desktopHeight) && imageHeight == static_cast<unsigned>(desktopWidth)) return DesktopImageFit::Rotate;
        return upright ? DesktopImageFit::Upright : DesktopImageFit::Mismatch;
    }
    if (!upright) return DesktopImageFit::Mismatch;
    return rotation == DXGI_MODE_ROTATION_ROTATE180 ? DesktopImageFit::Rotate : DesktopImageFit::Upright;
}

inline bool OrientationMatches(unsigned long fields, unsigned long orientation, DXGI_MODE_ROTATION rotation)
{
    return !(fields & DM_DISPLAYORIENTATION) || rotation == DXGI_MODE_ROTATION_UNSPECIFIED ||
        static_cast<int>(orientation) + DXGI_MODE_ROTATION_IDENTITY == rotation;
}

}
