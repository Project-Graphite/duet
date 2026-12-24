#pragma once

#include <windows.h>
#include <powrprof.h>

#include <atomic>
#include <chrono>

namespace duet {

class WakePace {
public:
    bool Due(bool off, std::chrono::steady_clock::time_point now)
    {
        if (!off || (woken_ && now - last_ < std::chrono::seconds(2))) return false;
        woken_ = true;
        last_ = now;
        return true;
    }

private:
    bool woken_ = false;
    std::chrono::steady_clock::time_point last_{};
};

class DisplayPower {
public:
    DisplayPower()
    {
        wchar_t text[] = L"A phone is viewing this PC";
        REASON_CONTEXT reason{};
        reason.Version = POWER_REQUEST_CONTEXT_VERSION;
        reason.Flags = POWER_REQUEST_CONTEXT_SIMPLE_STRING;
        reason.Reason.SimpleReasonString = text;
        request_ = PowerCreateRequest(&reason);
        if (request_ != INVALID_HANDLE_VALUE) {
            PowerSetRequest(request_, PowerRequestDisplayRequired);
            PowerSetRequest(request_, PowerRequestSystemRequired);
        }
        DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS changes{Changed, this};
        if (PowerSettingRegisterNotification(&GUID_CONSOLE_DISPLAY_STATE, DEVICE_NOTIFY_CALLBACK, &changes, &registration_) != ERROR_SUCCESS)
            registration_ = nullptr;
    }

    DisplayPower(const DisplayPower&) = delete;
    DisplayPower& operator=(const DisplayPower&) = delete;

    ~DisplayPower()
    {
        if (registration_ != nullptr) PowerSettingUnregisterNotification(registration_);
        if (request_ != INVALID_HANDLE_VALUE) CloseHandle(request_);
    }

    bool Off() const { return off_; }

    void KeepOn()
    {
        if (!pace_.Due(off_, std::chrono::steady_clock::now())) return;
        INPUT nudge[2]{};
        for (auto& move : nudge) {
            move.type = INPUT_MOUSE;
            move.mi.dwFlags = MOUSEEVENTF_MOVE;
        }
        nudge[0].mi.dx = 1;
        nudge[1].mi.dx = -1;
        SendInput(2, nudge, sizeof(INPUT));
    }

private:
    static ULONG CALLBACK Changed(PVOID context, ULONG type, PVOID setting)
    {
        if (type == PBT_POWERSETTINGCHANGE) {
            const auto* state = static_cast<const POWERBROADCAST_SETTING*>(setting);
            if (state->PowerSetting == GUID_CONSOLE_DISPLAY_STATE) static_cast<DisplayPower*>(context)->off_ = state->Data[0] == 0;
        }
        return ERROR_SUCCESS;
    }

    HANDLE request_ = INVALID_HANDLE_VALUE;
    HPOWERNOTIFY registration_ = nullptr;
    std::atomic<bool> off_{false};
    WakePace pace_;
};

}
