#include "MediaSource.h"

#pragma warning(push)
#pragma warning(disable : 4324)
#include <wrl/module.h>
#pragma warning(pop)

using Microsoft::WRL::ComPtr;

namespace duet {

class CameraActivator : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>,
                            Microsoft::WRL::ChainInterfaces<IMFActivate, IMFAttributes>> {
public:
    HRESULT RuntimeClassInitialize() { return MFCreateAttributes(&attributes_, 4); }

    STDMETHODIMP ActivateObject(REFIID riid, void** object) override
    {
        ComPtr<MediaSource> source;
        RETURN_IF_FAILED(Microsoft::WRL::MakeAndInitialize<MediaSource>(&source, attributes_.Get()));
        return source.CopyTo(riid, object);
    }
    STDMETHODIMP ShutdownObject() override { return E_NOTIMPL; }
    STDMETHODIMP DetachObject() override { return E_NOTIMPL; }

    STDMETHODIMP GetItem(REFGUID key, PROPVARIANT* item) override { return attributes_->GetItem(key, item); }
    STDMETHODIMP GetItemType(REFGUID key, MF_ATTRIBUTE_TYPE* type) override { return attributes_->GetItemType(key, type); }
    STDMETHODIMP CompareItem(REFGUID key, REFPROPVARIANT item, BOOL* result) override { return attributes_->CompareItem(key, item, result); }
    STDMETHODIMP Compare(IMFAttributes* other, MF_ATTRIBUTES_MATCH_TYPE type, BOOL* result) override { return attributes_->Compare(other, type, result); }
    STDMETHODIMP GetUINT32(REFGUID key, UINT32* item) override { return attributes_->GetUINT32(key, item); }
    STDMETHODIMP GetUINT64(REFGUID key, UINT64* item) override { return attributes_->GetUINT64(key, item); }
    STDMETHODIMP GetDouble(REFGUID key, double* item) override { return attributes_->GetDouble(key, item); }
    STDMETHODIMP GetGUID(REFGUID key, GUID* item) override { return attributes_->GetGUID(key, item); }
    STDMETHODIMP GetStringLength(REFGUID key, UINT32* length) override { return attributes_->GetStringLength(key, length); }
    STDMETHODIMP GetString(REFGUID key, LPWSTR item, UINT32 size, UINT32* length) override { return attributes_->GetString(key, item, size, length); }
    STDMETHODIMP GetAllocatedString(REFGUID key, LPWSTR* item, UINT32* length) override { return attributes_->GetAllocatedString(key, item, length); }
    STDMETHODIMP GetBlobSize(REFGUID key, UINT32* size) override { return attributes_->GetBlobSize(key, size); }
    STDMETHODIMP GetBlob(REFGUID key, UINT8* item, UINT32 size, UINT32* length) override { return attributes_->GetBlob(key, item, size, length); }
    STDMETHODIMP GetAllocatedBlob(REFGUID key, UINT8** item, UINT32* size) override { return attributes_->GetAllocatedBlob(key, item, size); }
    STDMETHODIMP GetUnknown(REFGUID key, REFIID riid, LPVOID* item) override { return attributes_->GetUnknown(key, riid, item); }
    STDMETHODIMP SetItem(REFGUID key, REFPROPVARIANT item) override { return attributes_->SetItem(key, item); }
    STDMETHODIMP DeleteItem(REFGUID key) override { return attributes_->DeleteItem(key); }
    STDMETHODIMP DeleteAllItems() override { return attributes_->DeleteAllItems(); }
    STDMETHODIMP SetUINT32(REFGUID key, UINT32 item) override { return attributes_->SetUINT32(key, item); }
    STDMETHODIMP SetUINT64(REFGUID key, UINT64 item) override { return attributes_->SetUINT64(key, item); }
    STDMETHODIMP SetDouble(REFGUID key, double item) override { return attributes_->SetDouble(key, item); }
    STDMETHODIMP SetGUID(REFGUID key, REFGUID item) override { return attributes_->SetGUID(key, item); }
    STDMETHODIMP SetString(REFGUID key, LPCWSTR item) override { return attributes_->SetString(key, item); }
    STDMETHODIMP SetBlob(REFGUID key, const UINT8* item, UINT32 size) override { return attributes_->SetBlob(key, item, size); }
    STDMETHODIMP SetUnknown(REFGUID key, IUnknown* item) override { return attributes_->SetUnknown(key, item); }
    STDMETHODIMP LockStore() override { return attributes_->LockStore(); }
    STDMETHODIMP UnlockStore() override { return attributes_->UnlockStore(); }
    STDMETHODIMP GetCount(UINT32* count) override { return attributes_->GetCount(count); }
    STDMETHODIMP GetItemByIndex(UINT32 index, GUID* key, PROPVARIANT* item) override { return attributes_->GetItemByIndex(index, key, item); }
    STDMETHODIMP CopyAllItems(IMFAttributes* destination) override { return attributes_->CopyAllItems(destination); }

private:
    ComPtr<IMFAttributes> attributes_;
};

CoCreatableClass(CameraActivator);

}

extern "C" IMAGE_DOS_HEADER __ImageBase;

namespace {

struct KeyCloser {
    void operator()(HKEY key) const noexcept { RegCloseKey(key); }
};

HRESULT SetRegistryString(HKEY key, const wchar_t* name, const wchar_t* item)
{
    const LSTATUS status = RegSetValueExW(key, name, 0, REG_SZ, reinterpret_cast<const BYTE*>(item), static_cast<DWORD>((wcslen(item) + 1) * sizeof(wchar_t)));
    return HRESULT_FROM_WIN32(status);
}

}

STDAPI DllGetClassObject(REFCLSID clsid, REFIID riid, LPVOID* object)
{
    return Microsoft::WRL::Module<Microsoft::WRL::InProc>::GetModule().GetClassObject(clsid, riid, object);
}

STDAPI DllCanUnloadNow()
{
    return Microsoft::WRL::Module<Microsoft::WRL::InProc>::GetModule().Terminate() ? S_OK : S_FALSE;
}

STDAPI DllRegisterServer()
{
    wchar_t path[MAX_PATH];
    const DWORD length = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), path, ARRAYSIZE(path));
    if (length == 0) {
        return duet::LastError();
    }
    if (length == ARRAYSIZE(path)) {
        return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
    }
    HKEY created = nullptr;
    const LSTATUS status = RegCreateKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Classes\\CLSID\\{" DUET_CAMERA_CLSID "}\\InprocServer32", 0, nullptr, 0,
        KEY_SET_VALUE, nullptr, &created, nullptr);
    if (status != ERROR_SUCCESS) {
        return HRESULT_FROM_WIN32(status);
    }
    const std::unique_ptr<std::remove_pointer_t<HKEY>, KeyCloser> key(created);
    RETURN_IF_FAILED(SetRegistryString(key.get(), nullptr, path));
    return SetRegistryString(key.get(), L"ThreadingModel", L"Both");
}

STDAPI DllUnregisterServer()
{
    const LSTATUS status = RegDeleteTreeW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Classes\\CLSID\\{" DUET_CAMERA_CLSID "}");
    return status == ERROR_SUCCESS || status == ERROR_FILE_NOT_FOUND ? S_OK : HRESULT_FROM_WIN32(status);
}
