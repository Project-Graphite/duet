#include "AacDecoder.h"

#include <wmcodecdsp.h>

#include <algorithm>
#include <cstring>

using Microsoft::WRL::ComPtr;

namespace duet {

AacDecoder::~AacDecoder()
{
    Reset();
}

void AacDecoder::Reset()
{
    ComPtr<IMFShutdown> shutdown;
    if (transform_ && SUCCEEDED(transform_.As(&shutdown))) shutdown->Shutdown();
    transform_.Reset();
    outputInfo_ = {};
    channels_ = 0;
}

HRESULT AacDecoder::Initialize(UINT32 sampleRate, UINT32 channels, const uint8_t* config, uint32_t configSize)
{
    Reset();
    RETURN_IF_FAILED(CoCreateInstance(CLSID_MSAACDecMFT, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&transform_)));

    std::vector<UINT8> userData(12 + configSize, 0);
    std::memcpy(userData.data() + 12, config, configSize);
    ComPtr<IMFMediaType> input;
    RETURN_IF_FAILED(MFCreateMediaType(&input));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Audio));
    RETURN_IF_FAILED(input->SetGUID(MF_MT_SUBTYPE, MFAudioFormat_AAC));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_SAMPLES_PER_SECOND, sampleRate));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AUDIO_NUM_CHANNELS, channels));
    RETURN_IF_FAILED(input->SetUINT32(MF_MT_AAC_PAYLOAD_TYPE, 0));
    RETURN_IF_FAILED(input->SetBlob(MF_MT_USER_DATA, userData.data(), static_cast<UINT32>(userData.size())));
    RETURN_IF_FAILED(transform_->SetInputType(0, input.Get(), 0));
    channels_ = channels;
    RETURN_IF_FAILED(ConfigureOutput());
    RETURN_IF_FAILED(transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, 0));
    return transform_->ProcessMessage(MFT_MESSAGE_NOTIFY_START_OF_STREAM, 0);
}

HRESULT AacDecoder::ConfigureOutput()
{
    for (DWORD index = 0;; ++index) {
        ComPtr<IMFMediaType> type;
        RETURN_IF_FAILED(transform_->GetOutputAvailableType(0, index, &type));
        GUID subtype{};
        RETURN_IF_FAILED(type->GetGUID(MF_MT_SUBTYPE, &subtype));
        if (subtype != MFAudioFormat_PCM || MFGetAttributeUINT32(type.Get(), MF_MT_AUDIO_BITS_PER_SAMPLE, 0) != 16 ||
            MFGetAttributeUINT32(type.Get(), MF_MT_AUDIO_NUM_CHANNELS, 0) != channels_) {
            continue;
        }
        RETURN_IF_FAILED(transform_->SetOutputType(0, type.Get(), 0));
        return transform_->GetOutputStreamInfo(0, &outputInfo_);
    }
}

HRESULT AacDecoder::Decode(const uint8_t* data, uint32_t size, int64_t ptsMicroseconds, std::vector<uint8_t>& pcm)
{
    if (data == nullptr || size == 0 || !transform_) return E_INVALIDARG;
    ComPtr<IMFMediaBuffer> buffer;
    RETURN_IF_FAILED(MFCreateMemoryBuffer(size, &buffer));
    {
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        std::memcpy(lock.Data(), data, size);
    }
    RETURN_IF_FAILED(buffer->SetCurrentLength(size));

    ComPtr<IMFSample> sample;
    RETURN_IF_FAILED(MFCreateSample(&sample));
    RETURN_IF_FAILED(sample->AddBuffer(buffer.Get()));
    RETURN_IF_FAILED(sample->SetSampleTime(ptsMicroseconds * 10));

    HRESULT accepted = transform_->ProcessInput(0, sample.Get(), 0);
    if (accepted == MF_E_NOTACCEPTING) {
        RETURN_IF_FAILED(Collect(pcm));
        accepted = transform_->ProcessInput(0, sample.Get(), 0);
    }
    RETURN_IF_FAILED(accepted);
    return Collect(pcm);
}

HRESULT AacDecoder::Collect(std::vector<uint8_t>& pcm)
{
    for (;;) {
        ComPtr<IMFSample> allocated;
        if ((outputInfo_.dwFlags & (MFT_OUTPUT_STREAM_PROVIDES_SAMPLES | MFT_OUTPUT_STREAM_CAN_PROVIDE_SAMPLES)) == 0) {
            ComPtr<IMFMediaBuffer> buffer;
            const DWORD alignment = outputInfo_.cbAlignment;
            RETURN_IF_FAILED(MFCreateAlignedMemoryBuffer((std::max)(outputInfo_.cbSize, DWORD{16384}), alignment == 0 ? 0 : alignment - 1, &buffer));
            RETURN_IF_FAILED(MFCreateSample(&allocated));
            RETURN_IF_FAILED(allocated->AddBuffer(buffer.Get()));
        }

        MFT_OUTPUT_DATA_BUFFER result{0, allocated.Get(), 0, nullptr};
        DWORD status = 0;
        const HRESULT produced = transform_->ProcessOutput(0, 1, &result, &status);
        ComPtr<IMFCollection> outputEvents;
        outputEvents.Attach(result.pEvents);
        ComPtr<IMFSample> sample;
        if (result.pSample == allocated.Get()) sample = allocated;
        else sample.Attach(result.pSample);
        if (produced == MF_E_TRANSFORM_NEED_MORE_INPUT) return S_OK;
        if (produced == MF_E_TRANSFORM_STREAM_CHANGE) {
            RETURN_IF_FAILED(ConfigureOutput());
            continue;
        }
        RETURN_IF_FAILED(produced);
        if (!sample) continue;

        ComPtr<IMFMediaBuffer> buffer;
        RETURN_IF_FAILED(sample->ConvertToContiguousBuffer(&buffer));
        BufferLock lock(buffer.Get());
        RETURN_IF_FAILED(lock.Lock());
        pcm.insert(pcm.end(), lock.Data(), lock.Data() + lock.Length());
    }
}

}
