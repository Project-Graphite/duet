#include "../media/DesktopGeometry.h"

#include <cstdio>

using namespace duet;

namespace {

int failures = 0;

void Expect(bool condition, const char* what)
{
    if (condition) return;
    ++failures;
    std::printf("FAIL %s\n", what);
}

}

int main()
{
    Expect(FitDesktopImage(2560, 1440, 2560, 1440, DXGI_MODE_ROTATION_IDENTITY) == DesktopImageFit::Upright, "primary landscape monitor is upright");
    Expect(FitDesktopImage(1920, 464, 1920, 464, DXGI_MODE_ROTATION_IDENTITY) == DesktopImageFit::Upright, "indirect display strip is upright");
    Expect(FitDesktopImage(1920, 1080, 1080, 1920, DXGI_MODE_ROTATION_ROTATE90) == DesktopImageFit::Rotate, "portrait monitor with a native landscape image is rotated");
    Expect(FitDesktopImage(1920, 1080, 1080, 1920, DXGI_MODE_ROTATION_ROTATE270) == DesktopImageFit::Rotate, "portrait monitor turned the other way is rotated");
    Expect(FitDesktopImage(1080, 1920, 1080, 1920, DXGI_MODE_ROTATION_ROTATE90) == DesktopImageFit::Upright, "portrait monitor whose image already has the desktop size is not rotated again");
    Expect(FitDesktopImage(1080, 1080, 1080, 1080, DXGI_MODE_ROTATION_ROTATE90) == DesktopImageFit::Rotate, "a square monitor still follows its rotation");
    Expect(FitDesktopImage(1920, 1080, 1920, 1080, DXGI_MODE_ROTATION_ROTATE180) == DesktopImageFit::Rotate, "an upside-down monitor is rotated");
    Expect(FitDesktopImage(1920, 1080, 1920, 1200, DXGI_MODE_ROTATION_IDENTITY) == DesktopImageFit::Mismatch, "a resized monitor does not fit");
    Expect(FitDesktopImage(1920, 1080, 1280, 1920, DXGI_MODE_ROTATION_ROTATE90) == DesktopImageFit::Mismatch, "a rotated monitor with another size does not fit");
    Expect(FitDesktopImage(1080, 1920, 1920, 1080, DXGI_MODE_ROTATION_IDENTITY) == DesktopImageFit::Mismatch, "a landscape monitor does not accept a portrait image");

    Expect(OrientationMatches(DM_DISPLAYORIENTATION, DMDO_DEFAULT, DXGI_MODE_ROTATION_IDENTITY), "landscape orientation matches identity");
    Expect(OrientationMatches(DM_DISPLAYORIENTATION, DMDO_90, DXGI_MODE_ROTATION_ROTATE90), "portrait orientation matches rotate 90");
    Expect(OrientationMatches(DM_DISPLAYORIENTATION, DMDO_270, DXGI_MODE_ROTATION_ROTATE270), "flipped portrait orientation matches rotate 270");
    Expect(!OrientationMatches(DM_DISPLAYORIENTATION, DMDO_DEFAULT, DXGI_MODE_ROTATION_ROTATE90), "a monitor turned since listing no longer matches");
    Expect(OrientationMatches(0, DMDO_90, DXGI_MODE_ROTATION_IDENTITY), "a display without orientation data is not compared");
    Expect(OrientationMatches(DM_DISPLAYORIENTATION, DMDO_90, DXGI_MODE_ROTATION_UNSPECIFIED), "an unspecified DXGI rotation is not compared");

    std::printf(failures == 0 ? "All desktop geometry checks passed\n" : "%d desktop geometry checks failed\n", failures);
    return failures == 0 ? 0 : 1;
}
