#pragma once

#include "..\shared\Common.h"

#include <algorithm>
#include <cstring>
#include <vector>

namespace duet {

class PacketParser {
public:
    template <typename OnPacket>
    HRESULT Feed(const uint8_t* data, size_t size, OnPacket&& onPacket)
    {
        for (;;) {
            if (headerFill_ < PacketHeaderSize) {
                const size_t taken = (std::min)(size, size_t{PacketHeaderSize} - headerFill_);
                std::memcpy(header_ + headerFill_, data, taken);
                headerFill_ += taken;
                data += taken;
                size -= taken;
                if (headerFill_ < PacketHeaderSize) {
                    return S_OK;
                }
                const uint32_t length = ReadBigEndian32(header_ + 9);
                if ((header_[0] & ~(PacketCodecConfig | PacketKeyFrame)) != 0 || length > MaxPacketPayload) {
                    return HRESULT_FROM_WIN32(ERROR_INVALID_DATA);
                }
                payload_.resize(length);
                payloadFill_ = 0;
            }
            const size_t taken = (std::min)(size, payload_.size() - payloadFill_);
            std::memcpy(payload_.data() + payloadFill_, data, taken);
            payloadFill_ += taken;
            data += taken;
            size -= taken;
            if (payloadFill_ < payload_.size()) {
                return S_OK;
            }
            headerFill_ = 0;
            RETURN_IF_FAILED(onPacket(header_[0], ReadBigEndian64(header_ + 1), payload_.data(), static_cast<uint32_t>(payload_.size())));
            if (size == 0) {
                return S_OK;
            }
        }
    }

private:
    uint8_t header_[PacketHeaderSize]{};
    size_t headerFill_ = 0;
    std::vector<uint8_t> payload_;
    size_t payloadFill_ = 0;
};

}
