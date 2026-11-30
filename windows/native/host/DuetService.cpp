#include "HostSession.h"

#include <shlobj.h>

#include <optional>
#include <type_traits>

using namespace duet;
using namespace duet::host;

namespace {

constexpr wchar_t SettingsKey[] = L"SOFTWARE\\ProjectGraphite\\Duet";
constexpr wchar_t PolicyKey[] = L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System";
constexpr wchar_t PolicyValue[] = L"SoftwareSASGeneration";
constexpr wchar_t SettingsAccess[] = L"D:P(A;OICI;KA;;;SY)(A;OICI;KA;;;BA)(A;OICI;KR;;;BU)";
constexpr wchar_t DisplayName[] = L"Duet desktop access";
constexpr wchar_t Description[] =
    L"Lets Duet on this PC show the lock screen and administrator prompts to your paired phone. Turned on from Duet's PC screen page.";

struct ServiceCloser {
    void operator()(SC_HANDLE handle) const noexcept { if (handle) CloseServiceHandle(handle); }
};
using ServiceHandle = std::unique_ptr<std::remove_pointer_t<SC_HANDLE>, ServiceCloser>;

SERVICE_STATUS_HANDLE statusHandle = nullptr;
HANDLE stopEvent = nullptr;

std::optional<DWORD> ReadValue(const wchar_t* key, const wchar_t* name)
{
    DWORD value = 0, size = sizeof value;
    if (RegGetValueW(HKEY_LOCAL_MACHINE, key, name, RRF_RT_REG_DWORD, nullptr, &value, &size) != ERROR_SUCCESS) return std::nullopt;
    return value;
}

bool WriteValue(const wchar_t* key, const wchar_t* name, std::optional<DWORD> value)
{
    HKEY opened = nullptr;
    if (RegCreateKeyExW(HKEY_LOCAL_MACHINE, key, 0, nullptr, 0, KEY_SET_VALUE, nullptr, &opened, nullptr) != ERROR_SUCCESS) return false;
    LSTATUS result = ERROR_SUCCESS;
    if (value) {
        const DWORD data = *value;
        result = RegSetValueExW(opened, name, 0, REG_DWORD, reinterpret_cast<const BYTE*>(&data), sizeof data);
    } else {
        result = RegDeleteValueW(opened, name);
        if (result == ERROR_FILE_NOT_FOUND) result = ERROR_SUCCESS;
    }
    RegCloseKey(opened);
    return result == ERROR_SUCCESS;
}

bool ProtectSettingsKey()
{
    PSECURITY_DESCRIPTOR raw = nullptr;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(SettingsAccess, SDDL_REVISION_1, &raw, nullptr)) return false;
    const LocalMemory descriptor(raw);
    SECURITY_ATTRIBUTES security{sizeof security, descriptor.get(), FALSE};
    HKEY opened = nullptr;
    if (RegCreateKeyExW(HKEY_LOCAL_MACHINE, SettingsKey, 0, nullptr, 0, WRITE_DAC, &security, &opened, nullptr) != ERROR_SUCCESS) return false;
    const auto result = RegSetKeySecurity(opened, DACL_SECURITY_INFORMATION | PROTECTED_DACL_SECURITY_INFORMATION, descriptor.get());
    RegCloseKey(opened);
    return result == ERROR_SUCCESS;
}

bool SwitchOn()
{
    return ReadValue(SettingsKey, L"LockScreenService") == DWORD{1};
}

std::wstring InstalledDirectory()
{
    PWSTR path = nullptr;
    if (FAILED(SHGetKnownFolderPath(FOLDERID_ProgramFilesX64, KF_FLAG_DEFAULT, nullptr, &path))) return {};
    const std::wstring directory = std::wstring(path) + L"\\Duet\\";
    CoTaskMemFree(path);
    return directory;
}

class SystemHelper final : public Helper {
public:
    SystemHelper(UniqueHandle process, UniqueHandle job, UniqueHandle streaming, DWORD pid) :
        process_(std::move(process)), job_(std::move(job)), streaming_(std::move(streaming)), pid_(pid) {}
    ~SystemHelper() override { Terminate(0); }
    DWORD Pid() const override { return pid_; }
    bool Alive() override { return WaitForSingleObject(process_.get(), 0) == WAIT_TIMEOUT; }
    bool Streaming() override { return WaitForSingleObject(streaming_.get(), 0) == WAIT_OBJECT_0; }
    void Terminate(DWORD graceMs) override
    {
        if (graceMs && WaitForSingleObject(process_.get(), graceMs) == WAIT_OBJECT_0) return;
        TerminateProcess(process_.get(), 1);
        WaitForSingleObject(process_.get(), 5000);
    }

private:
    UniqueHandle process_, job_, streaming_;
    DWORD pid_;
};

class SystemPlatform final : public ServicePlatform {
public:
    SystemPlatform() : directory_(Directory()), installed_(InstalledDirectory()) {}

    bool Enabled() override { return ServiceMayRun(SwitchOn(), directory_.c_str(), installed_.c_str()); }

    DWORD Console() override { return WTSGetActiveConsoleSessionId(); }

    Caller Verify(HANDLE pipe) override
    {
        const auto console = Console();
        return duet::host::Verify(pipe, directory_ + L"Duet.exe", console, ConsoleUserSid(console));
    }

    std::unique_ptr<Helper> Launch(const Caller& caller, const std::wstring& nonce) override
    {
        HANDLE own = nullptr;
        if (!OpenProcessToken(GetCurrentProcess(), TOKEN_DUPLICATE, &own)) return nullptr;
        const UniqueHandle ownToken(own);
        HANDLE copied = nullptr;
        if (!DuplicateTokenEx(own, TOKEN_ALL_ACCESS, nullptr, SecurityImpersonation, TokenPrimary, &copied)) return nullptr;
        const UniqueHandle token(copied);
        DWORD session = caller.session;
        if (!SetTokenInformation(token.get(), TokenSessionId, &session, sizeof session)) return nullptr;

        PSECURITY_DESCRIPTOR raw = nullptr;
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(L"D:P(A;;GA;;;SY)", SDDL_REVISION_1, &raw, nullptr)) return nullptr;
        const LocalMemory descriptor(raw);
        SECURITY_ATTRIBUTES security{sizeof security, descriptor.get(), FALSE};
        SetLastError(ERROR_SUCCESS);
        UniqueHandle streaming(CreateEventW(&security, TRUE, FALSE, StreamingName(nonce).c_str()));
        if (!streaming || GetLastError() == ERROR_ALREADY_EXISTS) return nullptr;

        UniqueHandle job(CreateJobObjectW(nullptr, nullptr));
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!job || !SetInformationJobObject(job.get(), JobObjectExtendedLimitInformation, &limits, sizeof limits)) return nullptr;

        const auto image = directory_ + L"DuetDesktopHost.exe";
        auto command = L"\"" + image + L"\" --desktop " + nonce;
        wchar_t desktop[] = L"winsta0\\default";
        STARTUPINFOW startup{sizeof startup};
        startup.lpDesktop = desktop;
        PROCESS_INFORMATION created{};
        if (!CreateProcessAsUserW(token.get(), image.c_str(), command.data(), nullptr, nullptr, FALSE, CREATE_SUSPENDED,
            nullptr, directory_.c_str(), &startup, &created)) return nullptr;
        UniqueHandle process(created.hProcess);
        const UniqueHandle thread(created.hThread);
        if (!AssignProcessToJobObject(job.get(), process.get()) || ResumeThread(thread.get()) == static_cast<DWORD>(-1)) {
            TerminateProcess(process.get(), 1);
            return nullptr;
        }
        return std::make_unique<SystemHelper>(std::move(process), std::move(job), std::move(streaming), created.dwProcessId);
    }

    void SendSas() override
    {
        using SendFunction = void(WINAPI*)(BOOL);
        static const auto send = reinterpret_cast<SendFunction>(
            GetProcAddress(LoadLibraryExW(L"sas.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32), "SendSAS"));
        if (send) send(FALSE);
    }

private:
    std::wstring directory_, installed_;
};

void Report(DWORD state, DWORD exitCode = NO_ERROR)
{
    SERVICE_STATUS status{SERVICE_WIN32_OWN_PROCESS, state, state == SERVICE_RUNNING ? SERVICE_ACCEPT_STOP : 0u, exitCode, 0, 0, 0};
    SetServiceStatus(statusHandle, &status);
}

void WINAPI Control(DWORD code)
{
    if (code != SERVICE_CONTROL_STOP) return;
    Report(SERVICE_STOP_PENDING);
    SetEvent(stopEvent);
}

void WINAPI ServiceMain(DWORD, LPWSTR*)
{
    statusHandle = RegisterServiceCtrlHandlerW(ServiceName, Control);
    if (!statusHandle) return;
    stopEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
    const auto pipe = Pipe(PipePath(ProductPrefix, L"Host"), ServiceAccess, PIPE_ACCESS_DUPLEX);
    if (!stopEvent || !pipe) {
        Report(SERVICE_STOPPED, ERROR_PIPE_BUSY);
        return;
    }
    Report(SERVICE_RUNNING);
    SystemPlatform platform;
    ServeForever(pipe.get(), platform, [] { return WaitForSingleObject(stopEvent, 0) == WAIT_OBJECT_0; });
    Report(SERVICE_STOPPED);
}

bool Elevated()
{
    HANDLE opened = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &opened)) return false;
    const UniqueHandle token(opened);
    TOKEN_ELEVATION elevation{};
    DWORD size = sizeof elevation;
    return GetTokenInformation(token.get(), TokenElevation, &elevation, size, &size) && elevation.TokenIsElevated;
}

ServiceHandle OpenManager()
{
    return ServiceHandle(OpenSCManagerW(nullptr, nullptr, SC_MANAGER_ALL_ACCESS));
}

ServiceHandle OpenOwnService(SC_HANDLE manager)
{
    return ServiceHandle(OpenServiceW(manager, ServiceName, SERVICE_ALL_ACCESS));
}

bool WaitFor(SC_HANDLE service, DWORD wanted)
{
    for (int i = 0; i < 100; ++i) {
        SERVICE_STATUS status{};
        if (!QueryServiceStatus(service, &status)) return false;
        if (status.dwCurrentState == wanted) return true;
        Sleep(100);
    }
    return false;
}

bool StartOwnService(SC_HANDLE service)
{
    if (!StartServiceW(service, 0, nullptr) && GetLastError() != ERROR_SERVICE_ALREADY_RUNNING) return false;
    return WaitFor(service, SERVICE_RUNNING);
}

bool StopOwnService(SC_HANDLE service)
{
    SERVICE_STATUS status{};
    if (!ControlService(service, SERVICE_CONTROL_STOP, &status) && GetLastError() != ERROR_SERVICE_NOT_ACTIVE) return false;
    return WaitFor(service, SERVICE_STOPPED);
}

bool Disable()
{
    bool done = WriteValue(SettingsKey, L"LockScreenService", std::nullopt);
    const auto manager = OpenManager();
    if (const auto service = manager ? OpenOwnService(manager.get()) : ServiceHandle()) {
        done = StopOwnService(service.get()) && done;
        done = ChangeServiceConfigW(service.get(), SERVICE_NO_CHANGE, SERVICE_DISABLED, SERVICE_NO_CHANGE, nullptr, nullptr,
            nullptr, nullptr, nullptr, nullptr, nullptr) && done;
    }
    const auto restore = SasRestoreFor(ReadValue(PolicyKey, PolicyValue), ReadValue(SettingsKey, L"SasSet"), ReadValue(SettingsKey, L"SasPrevious"));
    if (!SasMarkersClear(restore, restore.touch && WriteValue(PolicyKey, PolicyValue, restore.value))) return false;
    return WriteValue(SettingsKey, L"SasSet", std::nullopt) && WriteValue(SettingsKey, L"SasPrevious", std::nullopt) && done;
}

bool Enable()
{
    if (!ServiceMayRun(true, Directory().c_str(), InstalledDirectory().c_str()) || !ProtectSettingsKey()) return false;
    const auto manager = OpenManager();
    const auto service = manager ? OpenOwnService(manager.get()) : ServiceHandle();
    if (!service) return false;
    const auto policy = ReadValue(PolicyKey, PolicyValue);
    const auto set = SasToSet(policy);
    const bool done = (!set || (WriteValue(SettingsKey, L"SasPrevious", policy) && WriteValue(SettingsKey, L"SasSet", set) &&
        WriteValue(PolicyKey, PolicyValue, set))) && WriteValue(SettingsKey, L"LockScreenService", 1) &&
        ChangeServiceConfigW(service.get(), SERVICE_NO_CHANGE, SERVICE_AUTO_START, SERVICE_NO_CHANGE, nullptr, nullptr, nullptr,
            nullptr, nullptr, nullptr, nullptr) && StartOwnService(service.get());
    if (!done) Disable();
    return done;
}

bool Install()
{
    if (!ServiceMayRun(true, Directory().c_str(), InstalledDirectory().c_str()) || !ProtectSettingsKey()) return false;
    const auto manager = OpenManager();
    if (!manager) return false;
    const auto path = L"\"" + Directory() + L"DuetService.exe\"";
    auto service = OpenOwnService(manager.get());
    if (service) {
        if (!ChangeServiceConfigW(service.get(), SERVICE_NO_CHANGE, SERVICE_NO_CHANGE, SERVICE_NO_CHANGE, path.c_str(), nullptr,
            nullptr, nullptr, nullptr, nullptr, nullptr)) return false;
    } else {
        service.reset(CreateServiceW(manager.get(), ServiceName, DisplayName, SERVICE_ALL_ACCESS, SERVICE_WIN32_OWN_PROCESS,
            SwitchOn() ? SERVICE_AUTO_START : SERVICE_DISABLED, SERVICE_ERROR_NORMAL, path.c_str(), nullptr, nullptr, nullptr, nullptr, nullptr));
        if (!service) return false;
    }
    SERVICE_DESCRIPTIONW description{const_cast<LPWSTR>(Description)};
    return ChangeServiceConfig2W(service.get(), SERVICE_CONFIG_DESCRIPTION, &description) && (!SwitchOn() || StartOwnService(service.get()));
}

bool Uninstall()
{
    const bool disabled = Disable();
    bool done = disabled;
    const auto manager = OpenManager();
    if (const auto service = manager ? OpenOwnService(manager.get()) : ServiceHandle())
        done = DeleteService(service.get()) && done;
    if (!disabled) return false;
    const auto removed = RegDeleteKeyW(HKEY_LOCAL_MACHINE, SettingsKey);
    return (removed == ERROR_SUCCESS || removed == ERROR_FILE_NOT_FOUND) && done;
}

bool Stop()
{
    const auto manager = OpenManager();
    const auto service = manager ? OpenOwnService(manager.get()) : ServiceHandle();
    return !service || StopOwnService(service.get());
}

}

int wmain(int argc, wchar_t** argv)
{
    if (!SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32)) return static_cast<int>(GetLastError());
    if (argc == 1) {
        SERVICE_TABLE_ENTRYW table[] = {{const_cast<LPWSTR>(ServiceName), ServiceMain}, {nullptr, nullptr}};
        return StartServiceCtrlDispatcherW(table) ? 0 : 1;
    }
    if (argc != 2 || !Elevated()) return ERROR_ACCESS_DENIED;
    const std::wstring mode = argv[1];
    const bool done = mode == L"--enable" ? Enable() : mode == L"--disable" ? Disable() : mode == L"--install" ? Install() :
        mode == L"--uninstall" ? Uninstall() : mode == L"--stop" && Stop();
    return done ? 0 : 1;
}
