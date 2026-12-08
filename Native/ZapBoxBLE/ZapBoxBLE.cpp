// ZapBoxBLE: a tiny native plugin that finds ZapBox controllers over Bluetooth Low Energy on
// Windows 10/11 and exposes their latest input to Unity through a plain C API.
//
// Protocol: https://github.com/zappar-xr/zapbox-controller-protocol (MIT)
// The controllers need no pairing: we scan for their GATT service, connect, enable
// notifications on the streaming characteristic and parse each packet.
//
// Threading: one worker thread (multithreaded apartment) owns the scanner and the connects;
// notifications arrive on WinRT thread-pool threads. Each slot's state is guarded by a mutex,
// and Unity reads a snapshot with ZB_ReadSlot once per frame.

#include <windows.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Devices.Bluetooth.h>
#include <winrt/Windows.Devices.Bluetooth.Advertisement.h>
#include <winrt/Windows.Devices.Bluetooth.GenericAttributeProfile.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Devices.Radios.h>

#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstring>
#include <cwctype>
#include <deque>
#include <map>
#include <mutex>
#include <string>
#include <set>
#include <thread>
#include <vector>

using namespace winrt;
using namespace winrt::Windows::Devices::Bluetooth;
using namespace winrt::Windows::Devices::Bluetooth::Advertisement;
using namespace winrt::Windows::Devices::Bluetooth::GenericAttributeProfile;
using namespace winrt::Windows::Storage::Streams;

#define ZB_API extern "C" __declspec(dllexport)

namespace
{
    // 121aXXXX-f6e4-4bb8-aec5-9e814ab54443
    guid ZapUuid(uint16_t shortId)
    {
        return guid{ 0x121a0000u | shortId, 0xf6e4, 0x4bb8, { 0xae, 0xc5, 0x9e, 0x81, 0x4a, 0xb5, 0x44, 0x43 } };
    }

    const guid ServiceUuid = ZapUuid(0x0001);
    const guid DataUuid = ZapUuid(0x0002);
    const guid IntervalUuid = ZapUuid(0x0003);
    const guid InfoUuid = ZapUuid(0x0004);

    constexpr int MaxSlots = 8;
    // Scanning shares the radio with the open connections and delays their packets, so it
    // pauses once this many controllers are connected and resumes if one drops. Unity raises it
    // for multiplayer games with ZB_SetWantedCount (default: one pair).
    std::atomic<int> controllersWanted{ 2 };
    constexpr float AccelScale = 16.0f / 32768.0f;   // raw -> g
    constexpr float GyroScale = 2000.0f / 32768.0f;  // raw -> degrees/second

    struct Slot
    {
        std::mutex lock;

        // Owned by the worker thread.
        BluetoothLEDevice device{ nullptr };
        GattSession session{ nullptr };
        GattCharacteristic data{ nullptr };
        GattCharacteristic info{ nullptr };
        event_token valueToken{};
        event_token statusToken{};
        // Windows keeps a preferred-connection-parameters request only while this object lives.
        BluetoothLEPreferredConnectionParametersRequest connectionRequest{ nullptr };
        std::chrono::steady_clock::time_point connectedAt{};
        std::chrono::steady_clock::time_point nextIntervalCheck{};
        bool infoRefreshed = false;

        // Shared (guarded by lock).
        bool used = false;
        bool connected = false;
        uint64_t address = 0;
        int major = 0, minor = 0;
        int connectionInterval = 0;
        uint8_t buttons = 0, trigger = 0, stickX = 0x80, stickY = 0x80;
        uint32_t samples = 0;     // total IMU samples received
        uint32_t packets = 0;     // total notifications received
        float accelSum[3]{}, gyroSum[3]{};
        int pending = 0;          // samples summed since the last read
        float accel[3]{}, gyro[3]{};   // last averaged values handed to Unity
    };

    Slot slots[MaxSlots];

    std::thread worker;
    std::atomic<bool> running{ false };
    std::mutex queueLock;
    std::deque<uint64_t> discovered;
    // Controllers the game set aside (nobody holds them during a match): disconnected and not reconnected
    // until ZB_ClearReleased. Guarded by queueLock.
    std::set<uint64_t> released;
    std::vector<uint64_t> releaseRequests;
    std::mutex statusLock;
    std::string status = "Not started";

    // Scan diagnostics: every advertiser seen, so "stuck on Scanning" can be told apart from
    // "Bluetooth sees nothing at all" and "the controller advertises under another name".
    std::atomic<uint32_t> advertCount{ 0 };
    std::mutex seenLock;
    std::map<uint64_t, std::string> seenDevices;   // address -> name ("" if unnamed)
    std::atomic<int> watcherState{ -1 };
    std::string adapterInfo = "adapter unknown";   // guarded by seenLock

    std::string Narrow(const std::wstring& text)
    {
        std::string result;
        for (wchar_t c : text) result += (c >= 32 && c < 127) ? static_cast<char>(c) : '?';
        return result;
    }

    bool ContainsZap(const std::wstring& name)
    {
        std::wstring lower = name;
        for (wchar_t& c : lower) c = static_cast<wchar_t>(towlower(c));
        return lower.find(L"zap") != std::wstring::npos;
    }

    std::string Diagnostics()
    {
        static const char* states[] = { "created", "started", "stopping", "stopped", "aborted" };
        int state = watcherState.load();
        std::string text = "scanner ";
        text += state >= 0 && state <= 4 ? states[state] : "not created";
        std::lock_guard<std::mutex> guard(seenLock);
        text += ", " + adapterInfo;
        text += ", " + std::to_string(advertCount.load()) + " adverts from " + std::to_string(seenDevices.size()) + " devices";
        std::string names;
        int listed = 0;
        for (auto const& entry : seenDevices)
        {
            if (entry.second.empty()) continue;
            if (listed++ >= 12) { names += ", ..."; break; }
            names += (names.empty() ? "" : ", ") + entry.second;
        }
        if (!names.empty()) text += ". Names: " + names;
        return text;
    }

    void SetStatus(const std::string& text)
    {
        std::lock_guard<std::mutex> guard(statusLock);
        status = text;
    }

    std::string Hex(uint64_t address)
    {
        char buffer[32];
        snprintf(buffer, sizeof(buffer), "%012llX", static_cast<unsigned long long>(address));
        return buffer;
    }

    int16_t BigEndian16(const uint8_t* p) { return static_cast<int16_t>((p[0] << 8) | p[1]); }

    void Parse(Slot& slot, const uint8_t* bytes, uint32_t length)
    {
        std::lock_guard<std::mutex> guard(slot.lock);
        bool v2 = slot.major >= 2 || (slot.major == 1 && slot.minor >= 10);
        uint32_t header = v2 ? 4u : 8u;
        uint32_t stride = v2 ? 14u : 12u;
        if (length < 4) return;

        slot.packets++;
        slot.buttons = bytes[0] & 0x1F;
        slot.trigger = bytes[1];
        slot.stickX = bytes[2];
        slot.stickY = bytes[3];

        for (uint32_t i = header; i + stride <= length; i += stride)
        {
            const uint8_t* s = bytes + i;
            for (int axis = 0; axis < 3; axis++)
            {
                slot.accelSum[axis] += BigEndian16(s + axis * 2) * AccelScale;
                slot.gyroSum[axis] += BigEndian16(s + 6 + axis * 2) * GyroScale;
            }
            slot.pending++;
            slot.samples++;
        }
    }

    bool IsKnown(uint64_t address)
    {
        for (Slot& slot : slots)
        {
            std::lock_guard<std::mutex> guard(slot.lock);
            if (slot.used && slot.address == address) return true;
        }
        return false;
    }

    int FreeSlot()
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            std::lock_guard<std::mutex> guard(slots[i].lock);
            if (!slots[i].used) return i;
        }
        return -1;
    }

    std::vector<uint8_t> ReadBytes(const GattCharacteristic& characteristic)
    {
        std::vector<uint8_t> result;
        GattReadResult read = characteristic.ReadValueAsync(BluetoothCacheMode::Uncached).get();
        if (read.Status() != GattCommunicationStatus::Success) return result;
        IBuffer buffer = read.Value();
        result.assign(buffer.data(), buffer.data() + buffer.Length());
        return result;
    }

    void ApplyInfo(Slot& slot, const std::vector<uint8_t>& info)
    {
        if (info.size() < 5) return;
        std::lock_guard<std::mutex> guard(slot.lock);
        slot.major = info[0];
        slot.minor = info[1];
        slot.connectionInterval = info[4];
    }

    // Releases every WinRT object of a slot (worker thread only) and frees it.
    void Release(Slot& slot)
    {
        try
        {
            if (slot.data) slot.data.ValueChanged(slot.valueToken);
            if (slot.device) slot.device.ConnectionStatusChanged(slot.statusToken);
            if (slot.connectionRequest) slot.connectionRequest.Close();
            if (slot.session) slot.session.Close();
            if (slot.device) slot.device.Close();
        }
        catch (...) {}
        slot.data = nullptr;
        slot.info = nullptr;
        slot.connectionRequest = nullptr;
        slot.session = nullptr;
        slot.device = nullptr;
        slot.infoRefreshed = false;

        std::lock_guard<std::mutex> guard(slot.lock);
        slot.used = false;
        slot.connected = false;
        slot.pending = 0;
        for (int axis = 0; axis < 3; axis++) slot.accelSum[axis] = slot.gyroSum[axis] = 0;
    }

    GattCharacteristic FindCharacteristic(const GattDeviceService& service, const guid& uuid)
    {
        GattCharacteristicsResult result = service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode::Uncached).get();
        if (result.Status() != GattCommunicationStatus::Success || result.Characteristics().Size() == 0)
            return nullptr;
        return result.Characteristics().GetAt(0);
    }

    bool IsReleased(uint64_t address)
    {
        std::lock_guard<std::mutex> guard(queueLock);
        return released.count(address) != 0;
    }

    // Disconnects the controllers the game released (worker thread only). Notifications are turned
    // off first so the controller stops sending at once, even if Windows keeps the link a moment longer.
    void ProcessReleaseRequests()
    {
        std::vector<uint64_t> requests;
        {
            std::lock_guard<std::mutex> guard(queueLock);
            requests.swap(releaseRequests);
        }
        for (uint64_t address : requests)
        {
            for (Slot& slot : slots)
            {
                bool match;
                {
                    std::lock_guard<std::mutex> guard(slot.lock);
                    match = slot.used && slot.address == address;
                }
                if (!match) continue;
                try
                {
                    if (slot.data)
                        slot.data.WriteClientCharacteristicConfigurationDescriptorAsync(
                            GattClientCharacteristicConfigurationDescriptorValue::None).get();
                }
                catch (...) {}
                if (slot.session) { try { slot.session.MaintainConnection(false); } catch (...) {} }
                Release(slot);
                SetStatus("Released " + Hex(address));
            }
        }
    }

    void Connect(uint64_t address)
    {
        if (IsKnown(address) || IsReleased(address)) return;
        int index = FreeSlot();
        if (index < 0) return;
        Slot& slot = slots[index];
        {
            std::lock_guard<std::mutex> guard(slot.lock);
            slot.used = true;
            slot.connected = false;
            slot.address = address;
            slot.packets = slot.samples = 0;
        }

        try
        {
            SetStatus("Connecting " + Hex(address));
            slot.device = BluetoothLEDevice::FromBluetoothAddressAsync(address).get();
            if (!slot.device) throw hresult_error(E_FAIL, L"device not found");

            // Keep the link up even though no other app holds the device.
            slot.session = GattSession::FromDeviceIdAsync(slot.device.BluetoothDeviceId()).get();
            if (slot.session) slot.session.MaintainConnection(true);

            // Windows 11 lets us ask for the shortest connection interval (lower latency). The
            // request is cancelled when its object is released, so the slot keeps it.
            try { slot.connectionRequest = slot.device.RequestPreferredConnectionParameters(BluetoothLEPreferredConnectionParameters::ThroughputOptimized()); }
            catch (...) { slot.connectionRequest = nullptr; }

            GattDeviceServicesResult services = slot.device.GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode::Uncached).get();
            if (services.Status() != GattCommunicationStatus::Success || services.Services().Size() == 0)
                throw hresult_error(E_FAIL, L"ZapBox service not found");
            GattDeviceService service = services.Services().GetAt(0);

            slot.data = FindCharacteristic(service, DataUuid);
            slot.info = FindCharacteristic(service, InfoUuid);
            if (!slot.data) throw hresult_error(E_FAIL, L"streaming characteristic not found");
            if (slot.info) ApplyInfo(slot, ReadBytes(slot.info));

            // Ask the controller to request a 7.5 ms interval (the central still decides).
            if (GattCharacteristic interval = FindCharacteristic(service, IntervalUuid))
            {
                try
                {
                    DataWriter writer;
                    writer.WriteByte(6);
                    interval.WriteValueAsync(writer.DetachBuffer()).get();
                }
                catch (...) {}
            }

            Slot* target = &slot;
            slot.valueToken = slot.data.ValueChanged([target](GattCharacteristic const&, GattValueChangedEventArgs const& args)
            {
                IBuffer buffer = args.CharacteristicValue();
                Parse(*target, buffer.data(), buffer.Length());
            });
            slot.statusToken = slot.device.ConnectionStatusChanged([target](BluetoothLEDevice const& sender, winrt::Windows::Foundation::IInspectable const&)
            {
                bool up = sender.ConnectionStatus() == BluetoothConnectionStatus::Connected;
                std::lock_guard<std::mutex> guard(target->lock);
                target->connected = up;
            });

            GattCommunicationStatus notify = slot.data.WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue::Notify).get();
            if (notify != GattCommunicationStatus::Success)
                throw hresult_error(E_FAIL, L"could not enable notifications");

            slot.connectedAt = std::chrono::steady_clock::now();
            {
                std::lock_guard<std::mutex> guard(slot.lock);
                slot.connected = true;
            }
            SetStatus("Connected " + Hex(address));
        }
        catch (hresult_error const& error)
        {
            SetStatus("Connect " + Hex(address) + " failed: " + to_string(error.message()));
            Release(slot);
        }
        catch (...)
        {
            SetStatus("Connect " + Hex(address) + " failed");
            Release(slot);
        }
    }

    void Housekeeping()
    {
        auto now = std::chrono::steady_clock::now();
        for (Slot& slot : slots)
        {
            bool used, connected;
            {
                std::lock_guard<std::mutex> guard(slot.lock);
                used = slot.used;
                connected = slot.connected;
            }
            if (!used || !slot.device) continue;

            // A controller that went to sleep or out of range: free the slot so it can be found again.
            if (!connected && now - slot.connectedAt > std::chrono::seconds(3))
            {
                SetStatus("Lost " + Hex(slot.address));
                Release(slot);
                continue;
            }

            // The negotiated interval settles a moment after connecting: read it once more.
            if (connected && !slot.infoRefreshed && slot.info && now - slot.connectedAt > std::chrono::seconds(2))
            {
                slot.infoRefreshed = true;
                try { ApplyInfo(slot, ReadBytes(slot.info)); } catch (...) {}
            }

            // Windows 11 reports the interval it actually uses; it can change while connected.
            if (connected && now >= slot.nextIntervalCheck && now - slot.connectedAt > std::chrono::seconds(1))
            {
                slot.nextIntervalCheck = now + std::chrono::seconds(2);
                try
                {
                    int interval = slot.device.GetConnectionParameters().ConnectionInterval();
                    std::lock_guard<std::mutex> guard(slot.lock);
                    slot.connectionInterval = interval;
                }
                catch (...) {}
            }
        }
    }

    int ConnectedCount()
    {
        int count = 0;
        for (Slot& slot : slots)
        {
            std::lock_guard<std::mutex> guard(slot.lock);
            if (slot.used && slot.connected) count++;
        }
        return count;
    }

    void WorkerMain()
    {
        init_apartment(apartment_type::multi_threaded);
        BluetoothLEAdvertisementWatcher watcher{ nullptr };
        event_token receivedToken{};

        // What Windows says about the radio: helps when nothing at all shows up while scanning.
        try
        {
            BluetoothAdapter adapter = BluetoothAdapter::GetDefaultAsync().get();
            std::string info;
            if (!adapter) info = "no default adapter";
            else
            {
                info = "LE " + std::string(adapter.IsLowEnergySupported() ? "yes" : "NO");
                info += ", central " + std::string(adapter.IsCentralRoleSupported() ? "yes" : "NO");
                auto radio = adapter.GetRadioAsync().get();
                if (radio)
                {
                    static const char* radioStates[] = { "unknown", "on", "OFF", "disabled" };
                    int state = static_cast<int>(radio.State());
                    info += ", radio ";
                    info += state >= 0 && state <= 3 ? radioStates[state] : "?";
                }
            }
            std::lock_guard<std::mutex> guard(seenLock);
            adapterInfo = info;
        }
        catch (hresult_error const& error)
        {
            std::lock_guard<std::mutex> guard(seenLock);
            adapterInfo = "adapter query failed: " + to_string(error.message());
        }
        try
        {
            watcher = BluetoothLEAdvertisementWatcher();
            watcher.ScanningMode(BluetoothLEScanningMode::Active);
            receivedToken = watcher.Received([](BluetoothLEAdvertisementWatcher const&, BluetoothLEAdvertisementReceivedEventArgs const& args)
            {
                advertCount++;
                std::wstring name = args.Advertisement().LocalName().c_str();
                {
                    std::lock_guard<std::mutex> guard(seenLock);
                    std::string& known = seenDevices[args.BluetoothAddress()];
                    if (known.empty() && !name.empty()) known = Narrow(name);
                }

                bool match = false;
                for (guid const& uuid : args.Advertisement().ServiceUuids())
                    if (uuid == ServiceUuid) { match = true; break; }
                if (!match) match = ContainsZap(name);
                if (!match) return;
                std::lock_guard<std::mutex> guard(queueLock);
                if (released.count(args.BluetoothAddress()) != 0) return;
                for (uint64_t known : discovered)
                    if (known == args.BluetoothAddress()) return;
                discovered.push_back(args.BluetoothAddress());
            });
            watcher.Start();
            SetStatus("Scanning");
        }
        catch (hresult_error const& error)
        {
            SetStatus("Bluetooth unavailable: " + to_string(error.message()));
            watcher = nullptr;
        }

        while (running)
        {
            // Scan only while a hand is missing: scanning delays the connected controllers'
            // packets. If Bluetooth was off at start (or the radio stopped), keep trying.
            if (watcher)
            {
                try
                {
                    bool wantScan = ConnectedCount() < controllersWanted.load();
                    BluetoothLEAdvertisementWatcherStatus state = watcher.Status();
                    watcherState = static_cast<int>(state);
                    bool idle = state == BluetoothLEAdvertisementWatcherStatus::Aborted ||
                        state == BluetoothLEAdvertisementWatcherStatus::Stopped ||
                        state == BluetoothLEAdvertisementWatcherStatus::Created;
                    if (wantScan && idle)
                        watcher.Start();
                    else if (!wantScan && state == BluetoothLEAdvertisementWatcherStatus::Started)
                        watcher.Stop();
                }
                catch (...) {}
            }

            uint64_t next = 0;
            {
                std::lock_guard<std::mutex> guard(queueLock);
                if (!discovered.empty())
                {
                    next = discovered.front();
                    discovered.pop_front();
                }
            }
            ProcessReleaseRequests();
            if (next != 0) Connect(next);
            Housekeeping();
            std::this_thread::sleep_for(std::chrono::milliseconds(50));
        }

        try
        {
            if (watcher)
            {
                watcher.Received(receivedToken);
                watcher.Stop();
            }
        }
        catch (...) {}
        // Every WinRT object must be released before the apartment is torn down.
        watcher = nullptr;
        for (Slot& slot : slots) Release(slot);
        SetStatus("Stopped");
        uninit_apartment();
    }
}

#pragma pack(push, 4)
struct ZBState
{
    uint64_t address;
    int32_t connected;
    int32_t firmware;            // (major << 8) | minor
    int32_t connectionInterval;  // 1.25 ms units
    uint32_t samples;
    uint32_t packets;
    int32_t buttons;             // A=1, B=2, Menu=4, Grip=8, Stick=16
    int32_t trigger;             // raw, roughly 0x2A..0x80
    int32_t stickX;              // raw, ~0x80 centre, lower = right
    int32_t stickY;              // raw, ~0x80 centre, lower = down
    float accel[3];              // g, ZapBox sensor axes, averaged since the last read
    float gyro[3];               // degrees/second, ZapBox sensor axes, averaged since the last read
};
#pragma pack(pop)

ZB_API int ZB_Start()
{
    if (running.exchange(true)) return 1;
    worker = std::thread(WorkerMain);
    return 1;
}

ZB_API void ZB_Stop()
{
    if (!running.exchange(false)) return;
    if (worker.joinable()) worker.join();
    std::lock_guard<std::mutex> guard(queueLock);
    discovered.clear();
}

ZB_API int ZB_SlotCount() { return MaxSlots; }

// Returns 1 and fills the state if the slot holds a controller (connected or still connecting).
ZB_API int ZB_ReadSlot(int index, ZBState* out)
{
    if (index < 0 || index >= MaxSlots || out == nullptr) return 0;
    Slot& slot = slots[index];
    std::lock_guard<std::mutex> guard(slot.lock);
    if (!slot.used) return 0;

    if (slot.pending > 0)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            slot.accel[axis] = slot.accelSum[axis] / slot.pending;
            slot.gyro[axis] = slot.gyroSum[axis] / slot.pending;
            slot.accelSum[axis] = slot.gyroSum[axis] = 0;
        }
        slot.pending = 0;
    }

    out->address = slot.address;
    out->connected = slot.connected && slot.packets > 0 ? 1 : 0;
    out->firmware = (slot.major << 8) | slot.minor;
    out->connectionInterval = slot.connectionInterval;
    out->samples = slot.samples;
    out->packets = slot.packets;
    out->buttons = slot.buttons;
    out->trigger = slot.trigger;
    out->stickX = slot.stickX;
    out->stickY = slot.stickY;
    std::memcpy(out->accel, slot.accel, sizeof(out->accel));
    std::memcpy(out->gyro, slot.gyro, sizeof(out->gyro));
    return 1;
}

// Copies a short human-readable status (scanning, connect errors) for debug display.
ZB_API int ZB_GetStatus(char* buffer, int capacity)
{
    if (buffer == nullptr || capacity <= 0) return 0;
    std::string text;
    {
        std::lock_guard<std::mutex> guard(statusLock);
        text = status;
    }
    text += " (" + Diagnostics() + ")";
    int count = static_cast<int>(text.size() < static_cast<size_t>(capacity - 1) ? text.size() : capacity - 1);
    std::memcpy(buffer, text.data(), count);
    buffer[count] = '\0';
    return count;
}

BOOL APIENTRY DllMain(HMODULE, DWORD reason, LPVOID)
{
    // Stopping on unload is done from ZB_Stop (called by Unity on quit / domain reload);
    // joining threads inside DllMain would deadlock.
    (void)reason;
    return TRUE;
}

// How many controllers the game wants connected (0..8; 0 = do not scan). Scanning stops once that many are
// connected, because scanning delays the packets of the controllers already connected.
ZB_API void ZB_SetWantedCount(int count)
{
    controllersWanted = count < 0 ? 0 : (count > MaxSlots ? MaxSlots : count);
}

// Disconnects this controller and keeps it disconnected (it is not reconnected while scanning) until
// ZB_ClearReleased. Used during a match for controllers nobody holds: their traffic delays the others.
ZB_API void ZB_Release(uint64_t address)
{
    std::lock_guard<std::mutex> guard(queueLock);
    released.insert(address);
    releaseRequests.push_back(address);
    for (auto it = discovered.begin(); it != discovered.end();)
        it = *it == address ? discovered.erase(it) : it + 1;
}

// Lets every released controller connect again (when scanning).
ZB_API void ZB_ClearReleased()
{
    std::lock_guard<std::mutex> guard(queueLock);
    released.clear();
    releaseRequests.clear();
}
