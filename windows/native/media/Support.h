#pragma once

#include "duet_media.h"
#include "..\shared\Common.h"

#include <algorithm>
#include <exception>
#include <new>

namespace duet {

template <typename Body>
int32_t Guard(Body&& body) noexcept
{
    try {
        return body();
    } catch (const std::bad_alloc&) {
        return E_OUTOFMEMORY;
    } catch (const std::exception&) {
        return E_UNEXPECTED;
    }
}


class LatencyMeter {
public:
    void Record(double milliseconds) noexcept
    {
        snapshot_.lastMilliseconds = milliseconds;
        snapshot_.maximumMilliseconds = (std::max)(snapshot_.maximumMilliseconds, milliseconds);
        total_ += milliseconds;
        ++snapshot_.count;
        snapshot_.averageMilliseconds = total_ / static_cast<double>(snapshot_.count);
    }
    void Drop(uint64_t count) noexcept { snapshot_.dropped += count; }
    void Pad(uint64_t count) noexcept { snapshot_.padded += count; }
    const DuetLatency& Snapshot() const noexcept { return snapshot_; }

private:
    DuetLatency snapshot_{};
    double total_ = 0;
};

}
