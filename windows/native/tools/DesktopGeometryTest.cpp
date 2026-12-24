#include "../media/DesktopGeometry.h"
#include "../media/DisplayPower.h"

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

    const RECT desk[] = {{0, 0, 2560, 1440}, {-1440, 0, 0, 2560}, {-3360, 1920, -1440, 2384}};
    const RECT around = DesktopBounds(desk, 3);
    Expect(around.left == -3360 && around.top == 0 && around.right == 2560 && around.bottom == 2560, "three displays are bounded by their outer edges");
    const RECT alone = PlaceInPicture(desk[0], desk[0], 1920, 1080);
    Expect(alone.left == 0 && alone.top == 0 && alone.right == 1920 && alone.bottom == 1080, "one display fills the whole picture");
    const RECT primary = PlaceInPicture(around, desk[0], 3840, 1660);
    const RECT portrait = PlaceInPicture(around, desk[1], 3840, 1660);
    const RECT strip = PlaceInPicture(around, desk[2], 3840, 1660);
    Expect(primary.right == 3840 && primary.top == 0 && primary.bottom == 934, "the primary display keeps its place at the right of the picture");
    Expect(portrait.right == primary.left && portrait.top == 0 && portrait.bottom == 1660, "neighbouring displays meet without a gap");
    Expect(strip.left == 0 && strip.right == portrait.left && strip.top == 1245 && strip.bottom == 1546, "a display below the top edge keeps its offset");

    WakePace pace;
    const auto start = std::chrono::steady_clock::now();
    Expect(!pace.Due(false, start), "a display that is on is left alone");
    Expect(pace.Due(true, start), "a display that is off is woken at once");
    Expect(!pace.Due(true, start + std::chrono::milliseconds(1900)), "a display gets time to turn on");
    Expect(pace.Due(true, start + std::chrono::seconds(2)), "a display that stays off is woken again");

    std::printf(failures == 0 ? "All desktop geometry checks passed\n" : "%d desktop geometry checks failed\n", failures);
    return failures == 0 ? 0 : 1;
}
