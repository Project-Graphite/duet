#include "AacEncoder.h"

#include <wmcodecdsp.h>

#include <algorithm>
#include <cstddef>
#include <cstring>
#include <utility>

using Microsoft::WRL::ComPtr;

namespace duet {

AacEncoder::~AacEncoder()
{
    Reset();
}

void AacEncoder::Reset()
{
    ComPtr<IMFShutdown> shutdown;
    if (transform_ && SUCCEEDED(transform_.As(&shutdown))) shutdown->Shutdown();
    transform_.Reset();
    outputInfo_ = {};
    inputId_ = 0;
    outputId_ = 0;
    sampleRate_ = 0;
    frameBytes_ = 0;
    config_.clear();
    sentConfig_.clear();
}

HRESULT AacEncoder::Initialize(UINT32 sampleRate, UINT32 channels, UINT32 bitrate)
{
    Reset();
    RETURN_IF_FAILED(CoCreateInstance(CLSID_AACMFTEncoder, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&transform_)));
    const HRESULT streams = transform_->GetStreamIDs(1, &inputId_, 1, &outputId_);
    if (streams != E_NOTIMPL) RETURN_IF_FAILED(streams);

    const UINT32 blockAlign = channels * 2;
    ComPtr<IMFMediaType> input;
    RETURN_IF_FAILED(MFCreateMediaType(&input));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_PCM));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, sampleRate));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, channels));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_BLOCK_ALIGNMENT, blockAlign));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, sampleRate * blockAlign));
    RETURN_IF_FAILED(transform_->SetInputType(inputId_, input.Get(), 0));

    ComPtr<IMFMediaType> output;
    RETURN_IF_FAILED(MFCreateMediaType(&output));
    RETURN_IF_FAILED(output->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio));
    RETURN_IF_FAILED(output->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AUDIO_BITS_PER_SAMPLE, 16));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, sampleRate));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, channels));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AUDIO_AVG_BYTES_PER_SECOND, bitrate / 8));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AAC_PAYLOAD_TYPE, 0));
    RETURN_IF_FAILED(output->SetUINT32(MF_MT_AAC_AUDIO_PROFILE_LEVEL_INDICATION, 0x29));
    RETURN_IF_FAILED(transform_->SetOutputType(outputId_, output.Get(), 0));

    RETURN_IF_FAILED(transform_->GetOutputStreamInfo(outputId_, &outputInfo_));
    RETURN_IF_FAILED(ReadConfig());
    sampleRate_ = sampleRate;
    frameBytes_ = blockAlign;
    RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0));
    return transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
}

HRESULT AacEncoder::Encode(const uint8_t* pcm, uint32_t size, int64_t ptsMicroseconds, std::vector<AacPacket>& packets)
{
    if (pcm == nullptr || size == 0 || frameBytes_ == 0 || (size % frameBytes_) != 0) return E_INVALIDARG;
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(MFCreateMemoryBuffer(size, &buffer));
    {
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        std::memcpy(lock.Data(), pcm, size);
    }
    RETURN_IF_FAILED(buffer->SetCurrentLength(size));

    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(ptsMicroseconds * 10));
    RETURN_IF_FAILED(sample->SetSampleDuration(
        static_cast<LONGLONG>(size / frameBytes_) * 10'000'000 / static_cast<LONGLONG>(sampleRate_)));

    HRESULT accepted = transform_->ProcessInput(inputId_, sample.Get(), 0);
    if (accepted == MF_E_NOTACCEPTING) {
        RETURN_IF_FAILED(Collect(packets));
        accepted = transform_->ProcessInput(inputId_, sample.Get(), 0);
    }
    RETURN_IF_FAILED(accepted);
    return Collect(packets);
}

HRESULT AacEncoder::Collect(std::vector<AacPacket>& packets)
{
    for (;;) {
        ComPtr<IMFSample> allocated;
        if ((outputInfo_.dwFlags & (MFT_OUTPUT_STREAM_PROVIDES_SAMPLES | MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) == 0) {
            ComPtr<IMFMediaBuffer> buffer;
            const DWORD alignment = outputInfo_.cbAlignment;
            RETURN_IF_FAILED(MFCreateAlignedMemoryBuffer((std::max)(outputInfo_.cbSize, DWORD{4096}), alignment == 0 ? 0 : alignment - 1, &buffer));
            RETURN_IF_FAILED(MFCreateSample(&allocated));
            RETURN_IF_FAILED(allocated->AddBuffer(buffer.Get()));
        }

        MFT_OUTPUT_DATA_BUFFER result{outputId_, allocated.Get(), 0, nullptr};
        DWORD status = 0;
        const HRESULT produced = transform_->ProcessOutput(0, 1, &result, &status);
        ComPtr<IMFCollection> outputEvents;
        outputEvents.Attach(result.pEvents);
        ComPtr<IMFSample> sample;
        if (result.pSample == allocated.Get()) sample = allocated;
        else sample.Attach(result.pSample);
        if (produced == MF_E_TRANSFORM_NEED_MORE_INPUT) return S_OK;
        if (produced == MF_E_TRANSFORM_STREAM_CHANGE) {
            ComPtr<IMFMediaType> type;
            RETURN_IF_FAILED(transform_->GetOutputAvailableType(outputId_, 0, &type));
            RETURN_IF_FAILED(transform_->SetOutputType(outputId_, type.Get(), 0));
            RETURN_IF_FAILED(transform_->GetOutputStreamInfo(outputId_, &outputInfo_));
            RETURN_IF_FAILED(ReadConfig());
            continue;
        }
        RETURN_IF_FAILED(produced);
        if (!sample) continue;

        ComPtr<IMFMediaBuffer> buffer;
        RETURN_IF_FAILED(sample->ConvertToContiguousBuffer(&buffer));
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        if (lock.Length() > MaxPacketPayload) return MF_E_BUFFERTOOSMALL;
        if (lock.Length() == 0) continue;

        LONGLONG time = 0;
        RETURN_IF_FAILED(sample->GetSampleTime(&time));
        const int64_t pts = time / 10;
        if (!config_.empty() && config_ != sentConfig_) {
            sentConfig_ = config_;
            packets.push_back({PacketCodecConfig, pts, config_});
        }
        packets.push_back({0, pts, {lock.Data(), lock.Data() + lock.Length()}});
    }
}

HRESULT AacEncoder::ReadConfig()
{
    ComPtr<IMFMediaType> type;
    RETURN_IF_FAILED(transform_->GetOutputCurrentType(outputId_, &type));
    UINT32 size = 0;
    RETURN_IF_FAILED(type->GetBlobSize(MF_MT_USER_DATA, &size));
    if (size < 2 || size >= MaxPacketPayload) return MF_E_INVALIDMEDIATYPE;
    std::vector<BYTE> blob(size);
    RETURN_IF_FAILED(type->GetBlob(MF_MT_USER_DATA, blob.data(), size, nullptr));
    const size_t offset = size > 12 ? 12 : 0;
    config_.assign(blob.begin() + static_cast<std::ptrdiff_t>(offset), blob.end());
    return config_.size() >= 2 ? S_OK : MF_E_INVALIDMEDIATYPE;
}

}
