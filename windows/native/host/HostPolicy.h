#pragma once

#include <windows.h>

#include <cmath>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <utility>

namespace duet::host {

inline bool SameText(const wchar_t* first, const wchar_t* second)
{
    return first && second && CompareStringOrdinal(first, -1, second, -1, TRUE) == CSTR_EQUAL;
}

inline bool CallerAllowed(const wchar_t* image, const wchar_t* installed, DWORD session, DWORD console,
    DWORD integrity, bool appContainer, const wchar_t* userSid, const wchar_t* consoleUserSid)
{
    return image && installed && userSid && *image && *installed && *userSid && console != 0 && console != MAXDWORD &&
        session == console && integrity >= SECURITY_MANDATORY_MEDIUM_RID && !appContainer &&
        SameText(userSid, consoleUserSid) && SameText(image, installed);
}

inline bool DesktopAllowed(const wchar_t* inputDesktop, bool noticeShown)
{
    return SameText(inputDesktop, L"Default") || noticeShown;
}

inline bool ServiceMayRun(bool enabled, const wchar_t* directory, const wchar_t* installedDirectory)
{
    return enabled && directory && *directory && SameText(directory, installedDirectory);
}

inline bool SasAllowed(bool viewing, ULONGLONG now, ULONGLONG last)
{
    return viewing && (last == 0 || (now >= last && now - last >= 1000));
}

inline bool ValidNonce(const wchar_t* nonce)
{
    size_t length = 0;
    for (; nonce && nonce[length]; ++length)
        if (!((nonce[length] >= L'0' && nonce[length] <= L'9') || (nonce[length] >= L'a' && nonce[length] <= L'f'))) return false;
    return length == 32;
}

inline bool ValidStart(int32_t width, int32_t height, int32_t fps, int32_t bitrate)
{
    return width >= 2 && width <= 3840 && height >= 2 && height <= 3840 && !((width | height) & 1) &&
        fps >= 1 && fps <= 120 && bitrate >= 100000 && bitrate <= 50000000;
}

inline bool ValidPointer(double x, double y, int32_t button, int32_t down, int32_t dx, int32_t dy)
{
    const bool moving = down == -1;
    return std::isfinite(x) && std::isfinite(y) && x >= 0 && x <= 1 && y >= 0 && y <= 1 &&
        (moving ? button == 0 : (down == 0 || down == 1) && button >= 1 && button <= 3 && dx == 0 && dy == 0) &&
        dx >= -1200 && dx <= 1200 && dy >= -1200 && dy <= 1200;
}

inline bool ModifierKey(uint16_t key)
{
    return key == 0xA0 || key == 0xA2 || key == 0xA4 || key == 0x5B;
}

inline bool KeyAllowed(uint16_t key)
{
    constexpr uint16_t others[] = {
        0x1B, 0x09, 0x0D, 0x08, 0x20, 0x25, 0x26, 0x27, 0x28, 0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x2C, 0x14, 0x90, 0x91,
        0x13, 0x5D, 0xBD, 0xBB, 0xDB, 0xDD, 0xDC, 0xBA, 0xDE, 0xBC, 0xBE, 0xBF, 0xC0
    };
    if (ModifierKey(key) || (key >= 0x30 && key <= 0x39) || (key >= 0x41 && key <= 0x5A) || (key >= 0x70 && key <= 0x7B)) return true;
    for (const auto other : others)
        if (other == key) return true;
    return false;
}

inline bool ValidKey(uint16_t key, const uint16_t* modifiers, size_t count)
{
    if (!KeyAllowed(key) || count > 4) return false;
    for (size_t i = 0; i < count; ++i) {
        if (!ModifierKey(modifiers[i]) || modifiers[i] == key) return false;
        for (size_t j = 0; j < i; ++j)
            if (modifiers[j] == modifiers[i]) return false;
    }
    return true;
}

inline bool ValidText(const wchar_t* text, size_t length)
{
    if (!text || length < 1 || length > 256) return false;
    for (size_t i = 0; i < length; ++i)
        if (text[i] < 0x20 || (text[i] >= 0x7F && text[i] < 0xA0)) return false;
    return true;
}

inline std::optional<DWORD> SasToSet(std::optional<DWORD> current)
{
    if (!current || *current == 0) return 1;
    if (*current == 2) return 3;
    return std::nullopt;
}

struct SasRestore {
    bool touch;
    std::optional<DWORD> value;
};

inline SasRestore SasRestoreFor(std::optional<DWORD> current, std::optional<DWORD> set, std::optional<DWORD> previous)
{
    if (!set || current != set) return {false, std::nullopt};
    return {true, previous};
}

inline bool SasMarkersClear(const SasRestore& restore, bool restoreWritten)
{
    return !restore.touch || restoreWritten;
}

inline std::wstring Printable(std::wstring text)
{
    for (size_t i = 0; i < text.size(); ++i) {
        const wchar_t c = text[i];
        if (c == 0xDB40) {
            text[i] = L' ';
            if (i + 1 < text.size() && text[i + 1] >= 0xDC00 && text[i + 1] <= 0xDFFF) text[++i] = L' ';
        } else if (c < 0x20 || (c >= 0x7F && c < 0xA0) || c == 0xAD || (c >= 0x600 && c <= 0x605) || c == 0x61C || c == 0x6DD ||
            c == 0x70F || c == 0x890 || c == 0x891 || c == 0x8E2 || c == 0x180E || (c >= 0x200B && c <= 0x200F) ||
            (c >= 0x202A && c <= 0x202E) || (c >= 0x2060 && c <= 0x2064) || (c >= 0x2066 && c <= 0x206F) || c == 0xFEFF ||
            (c >= 0xFFF9 && c <= 0xFFFB)) text[i] = L' ';
    }
    return text;
}

class HeldButtons {
public:
    bool Set(int button, bool down)
    {
        const unsigned bit = 1u << button;
        if (((mask_ & bit) != 0) == down) return false;
        mask_ ^= bit;
        return true;
    }
    unsigned Take() { return std::exchange(mask_, 0u); }

private:
    unsigned mask_ = 0;
};

}
