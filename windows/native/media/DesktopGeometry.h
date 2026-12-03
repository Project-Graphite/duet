#pragma once

#include <windows.h>
#include <dxgi.h>

#include <algorithm>
#include <cmath>

namespace duet {

enum class DesktopImageFit { Upright, Rotate, Mismatch };

inline DesktopImageFit FitDesktopImage(unsigned imageWidth, unsigned imageHeight, long desktopWidth, long desktopHeight, DXGI_MODE_ROTATION rotation)
{
    const bool upright = imageWidth == static_cast<unsigned>(desktopWidth) && imageHeight == static_cast<unsigned>(desktopHeight);
    if (rotation == DXGI_MODE_ROTATION_ROTATE90 || rotation == DXGI_MODE_ROTATION_ROTATE270) {
        if (imageWidth == static_cast<unsigned>(desktopHeight) && imageHeight == static_cast<unsigned>(desktopWidth)) return DesktopImageFit::Rotate;
        return upright ? DesktopImageFit::Upright : DesktopImageFit::Mismatch;
    }
    if (!upright) return DesktopImageFit::Mismatch;
    return rotation == DXGI_MODE_ROTATION_ROTATE180 ? DesktopImageFit::Rotate : DesktopImageFit::Upright;
}

inline RECT DesktopBounds(const RECT* monitors, size_t count)
{
    RECT bounds = monitors[0];
    for (size_t i = 1; i < count; ++i) {
        bounds.left = (std::min)(bounds.left, monitors[i].left);
        bounds.top = (std::min)(bounds.top, monitors[i].top);
        bounds.right = (std::max)(bounds.right, monitors[i].right);
        bounds.bottom = (std::max)(bounds.bottom, monitors[i].bottom);
    }
    return bounds;
}

inline long PlaceEdge(long edge, long origin, long extent, unsigned size)
{
    return std::lround(static_cast<double>(edge - origin) * size / extent);
}

inline RECT PlaceInPicture(const RECT& bounds, const RECT& monitor, unsigned width, unsigned height)
{
    return {PlaceEdge(monitor.left, bounds.left, bounds.right - bounds.left, width), PlaceEdge(monitor.top, bounds.top, bounds.bottom - bounds.top, height),
        PlaceEdge(monitor.right, bounds.left, bounds.right - bounds.left, width), PlaceEdge(monitor.bottom, bounds.top, bounds.bottom - bounds.top, height)};
}

inline bool OrientationMatches(unsigned long fields, unsigned long orientation, DXGI_MODE_ROTATION rotation)
{
    return !(fields & DM_DISPLAYORIENTATION) || rotation == DXGI_MODE_ROTATION_UNSPECIFIED ||
        static_cast<int>(orientation) + DXGI_MODE_ROTATION_IDENTITY == rotation;
}

}
