// XrShift's SteamVR driver: makes XR glasses a seated, rotation-only VR headset.
//
// The picture: SteamVR hands each finished frame to this driver (its "virtual display" interface), the driver
// copies it into one of three textures shared with XrShift ("Local\XrShift.VrFrame" says which is newest), and
// XrShift shows it in its own window on the glasses. That window never takes the keyboard focus, so the game keeps
// it and the controller works, and no SteamVR window has to stay in front. When XrShift draws on a different
// graphics card from the one the game should use, the driver falls back to SteamVR's own window on the glasses
// (its "extended" display mode).
//
// The head's direction comes from XrShift, which already reads and fuses the glasses' motion sensor: XrShift
// publishes the latest orientation in a small shared-memory block ("Local\XrShift.VrPose"), and this driver
// hands it to SteamVR every frame. Where the glasses sit on the desktop, whether they are in their side-by-side
// 3D mode, their field of view and which way the picture goes come from %LOCALAPPDATA%\XrShift\vr.txt, written
// by XrShift when VR mode starts.
//
// Licence: MIT (see LICENSE at the root). Uses Valve's OpenVR driver header (BSD-3, third_party/openvr).

#include <windows.h>
#include <d3d11.h>
#include <dxgi.h>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <string>
#include "third_party/openvr/openvr_driver.h"

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")

using namespace vr;

namespace
{
    // ---- what XrShift tells the driver -------------------------------------------------------------

    struct Settings
    {
        int x = 1920, y = 0, width = 1920, height = 1080; // the glasses' place on the Windows desktop
        bool stereo = false;                             // side-by-side 3D: each eye gets half the width
        float hz = 60.f;
        float fovDeg = 50.7f;                            // horizontal field of view of the whole picture (one eye)
        bool picture = false;                            // frames go to XrShift (virtual display), not a SteamVR window
        unsigned long long luid = 0;                     // the graphics card XrShift draws on (and the game should use)
    };

    void Say(const char *text)
    {
        if (VRDriverLog()) VRDriverLog()->Log(text);
    }

    Settings ReadSettings()
    {
        Settings s;
        char folder[MAX_PATH] = {};
        if (GetEnvironmentVariableA("LOCALAPPDATA", folder, MAX_PATH) == 0) return s;
        std::string path = std::string(folder) + "\\XrShift\\vr.txt";
        FILE *file = nullptr;
        if (fopen_s(&file, path.c_str(), "r") != 0 || file == nullptr) return s;
        int stereo = 0, picture = 0;
        Settings read;
        int fields = fscanf_s(file, "%d,%d,%d,%d,%d,%f,%f,%d,%llx", &read.x, &read.y, &read.width, &read.height, &stereo, &read.hz, &read.fovDeg, &picture, &read.luid);
        if (fields >= 7 && read.width > 0 && read.height > 0 && read.hz > 1 && read.fovDeg > 10 && read.fovDeg < 150)
        {
            s = read;
            s.stereo = stereo != 0;
            s.picture = fields >= 8 && picture != 0;
            if (fields < 9) s.luid = 0;
        }
        fclose(file);
        return s;
    }

    // The block XrShift writes: a sequence number that is odd while a write is under way, then the pose.
    struct SharedPose
    {
        volatile LONG sequence;
        LONG magic;      // 'XRSV'
        double w, x, y, z;
        LONGLONG written; // QueryPerformanceCounter ticks
    };
    const LONG Magic = 0x56535258;

    class PoseReader
    {
    public:
        ~PoseReader() { Close(); }

        bool Read(HmdQuaternion_t &q, LONGLONG &written)
        {
            if (!_view && !Open()) return false;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                LONG before = _view->sequence;
                if (before & 1) { YieldProcessor(); continue; }
                MemoryBarrier();
                if (_view->magic != Magic) return false;
                HmdQuaternion_t copy{ _view->w, _view->x, _view->y, _view->z };
                LONGLONG when = _view->written;
                MemoryBarrier();
                if (_view->sequence != before) continue;
                q = copy;
                written = when;
                return true;
            }
            return false;
        }

    private:
        bool Open()
        {
            _mapping = OpenFileMappingW(FILE_MAP_READ, FALSE, L"Local\\XrShift.VrPose");
            if (!_mapping) return false;
            _view = static_cast<SharedPose *>(MapViewOfFile(_mapping, FILE_MAP_READ, 0, 0, sizeof(SharedPose)));
            if (!_view) { CloseHandle(_mapping); _mapping = nullptr; return false; }
            return true;
        }

        void Close()
        {
            if (_view) UnmapViewOfFile(const_cast<SharedPose *>(_view));
            if (_mapping) CloseHandle(_mapping);
            _view = nullptr;
            _mapping = nullptr;
        }

        HANDLE _mapping = nullptr;
        const SharedPose *_view = nullptr;
    };

    // ---- the picture, handed to XrShift ----------------------------------------------------------------

    // The block XrShift makes (see VrBridge.cs, same offsets): a sequence number that is odd while the driver
    // writes, then which shared texture holds the newest frame. XrShift writes only "vsync".
    struct SharedFrame
    {
        volatile LONG sequence;   // 0
        LONG magic;               // 4  'XRSF'
        LONG width, height;       // 8, 12
        LONG viewFormat;          // 16 the DXGI format to read the textures as
        LONG latest;              // 20 the newest finished texture, -1 none yet
        LONGLONG handles[3];      // 24, 32, 40 shared handles of the three textures
        LONGLONG frameId;         // 48
        LONGLONG written;         // 56 QueryPerformanceCounter when that frame was finished
        volatile LONGLONG vsync;  // 64 XrShift: when its last frame reached the glasses
        LONG generation;          // 72 changes when the textures are made anew
    };
    const LONG FrameMagic = 0x46535258;

    // A format SteamVR may hand over, as the typeless family it belongs to and the plain format to read it as
    // (an sRGB picture is read as plain numbers: they are already what the glasses should show).
    bool Family(DXGI_FORMAT f, DXGI_FORMAT &typeless, DXGI_FORMAT &view)
    {
        switch (f)
        {
        case DXGI_FORMAT_R8G8B8A8_TYPELESS: case DXGI_FORMAT_R8G8B8A8_UNORM: case DXGI_FORMAT_R8G8B8A8_UNORM_SRGB:
            typeless = DXGI_FORMAT_R8G8B8A8_TYPELESS; view = DXGI_FORMAT_R8G8B8A8_UNORM; return true;
        case DXGI_FORMAT_B8G8R8A8_TYPELESS: case DXGI_FORMAT_B8G8R8A8_UNORM: case DXGI_FORMAT_B8G8R8A8_UNORM_SRGB:
            typeless = DXGI_FORMAT_B8G8R8A8_TYPELESS; view = DXGI_FORMAT_B8G8R8A8_UNORM; return true;
        case DXGI_FORMAT_B8G8R8X8_TYPELESS: case DXGI_FORMAT_B8G8R8X8_UNORM: case DXGI_FORMAT_B8G8R8X8_UNORM_SRGB:
            typeless = DXGI_FORMAT_B8G8R8X8_TYPELESS; view = DXGI_FORMAT_B8G8R8X8_UNORM; return true;
        case DXGI_FORMAT_R10G10B10A2_TYPELESS: case DXGI_FORMAT_R10G10B10A2_UNORM:
            typeless = DXGI_FORMAT_R10G10B10A2_TYPELESS; view = DXGI_FORMAT_R10G10B10A2_UNORM; return true;
        default:
            return false;
        }
    }

    class PictureOut
    {
    public:
        ~PictureOut() { Close(); }

        void Init(unsigned long long luid, float hz)
        {
            _luid = luid;
            _period = 1.0 / (hz > 1 ? hz : 60.0);
            QueryPerformanceFrequency(&_frequency);
            QueryPerformanceCounter(&_start);
        }

        void Present(const PresentInfo_t *info)
        {
            if (!info || !Device() || !Block()) return;
            ID3D11Texture2D *source = Source(reinterpret_cast<HANDLE>(info->backbufferTextureHandle));
            if (!source) return;
            D3D11_TEXTURE2D_DESC d;
            source->GetDesc(&d);
            if (!Ring(d)) return;
            // SteamVR's frame is guarded by a keyed mutex: without taking it the copy reads nothing (all zeros),
            // and taking it also waits until SteamVR has finished drawing the frame.
            IDXGIKeyedMutex *lock = nullptr;
            if (SUCCEEDED(source->QueryInterface(__uuidof(IDXGIKeyedMutex), reinterpret_cast<void **>(&lock))) && lock)
            {
                if (!_saidLock) { _saidLock = true; Say("XrShift: SteamVR's frames are locked (keyed mutex); taking the lock for each copy.\n"); }
                if (lock->AcquireSync(0, 10) != S_OK)
                {
                    lock->Release();
                    return;
                }
            }
            int slot = (_latest + 1) % 3;
            _context->CopyResource(_ring[slot], source);
            _context->End(_done);
            _context->Flush();
            if (lock)
            {
                lock->ReleaseSync(0);
                lock->Release();
            }
            _pending = slot;
            _pendingFrame = info->nFrameId;
        }

        void WaitForPresent()
        {
            if (_pending < 0 || !_context) return;
            // Until the copy is finished on the graphics card, so XrShift never shows half a frame.
            LARGE_INTEGER from, now;
            QueryPerformanceCounter(&from);
            BOOL finished = FALSE;
            while (_context->GetData(_done, &finished, sizeof(finished), 0) == S_FALSE)
            {
                QueryPerformanceCounter(&now);
                if (double(now.QuadPart - from.QuadPart) / double(_frequency.QuadPart) > 0.05) break;
                SwitchToThread();
            }
            QueryPerformanceCounter(&now);
            _block->sequence++;
            MemoryBarrier();
            _block->latest = _pending;
            _block->frameId = LONGLONG(_pendingFrame);
            _block->written = now.QuadPart;
            MemoryBarrier();
            _block->sequence++;
            _latest = _pending;
            _pending = -1;
            if (!_saidFirst)
            {
                _saidFirst = true;
                Say("XrShift: first frame handed to XrShift.\n");
            }
        }

        // Refresh timing from XrShift's own window when it is fresh, otherwise a steady clock of the glasses' rate.
        bool TimeSinceVsync(float *since, uint64_t *counter)
        {
            LARGE_INTEGER now;
            QueryPerformanceCounter(&now);
            double f = double(_frequency.QuadPart);
            double t = double(now.QuadPart - _start.QuadPart) / f, offset = 0;
            if (_block)
            {
                LONGLONG vsync = _block->vsync;
                double age = double(now.QuadPart - vsync) / f;
                if (vsync != 0 && age >= 0 && age < 0.25)
                    offset = std::fmod(double(vsync - _start.QuadPart) / f, _period);
                if (offset < 0) offset += _period;
            }
            double shifted = t - offset;
            uint64_t n = shifted > 0 ? uint64_t(shifted / _period) : 0;
            if (n < _lastCounter) n = _lastCounter;
            _lastCounter = n;
            double s = shifted - double(n) * _period;
            *since = float(s < 0 ? 0 : (s > _period ? _period : s));
            *counter = n;
            return true;
        }

    private:
        bool Device()
        {
            if (_device) return true;
            if (_failed) return false;
            IDXGIFactory1 *factory = nullptr;
            IDXGIAdapter1 *chosen = nullptr;
            if (_luid != 0 && SUCCEEDED(CreateDXGIFactory1(__uuidof(IDXGIFactory1), reinterpret_cast<void **>(&factory))))
            {
                IDXGIAdapter1 *a = nullptr;
                for (UINT i = 0; factory->EnumAdapters1(i, &a) != DXGI_ERROR_NOT_FOUND; i++)
                {
                    DXGI_ADAPTER_DESC1 desc;
                    a->GetDesc1(&desc);
                    unsigned long long id = (unsigned long long(unsigned(desc.AdapterLuid.HighPart)) << 32) | desc.AdapterLuid.LowPart;
                    if (id == _luid) { chosen = a; break; }
                    a->Release();
                }
                factory->Release();
            }
            D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
            HRESULT hr = D3D11CreateDevice(chosen, chosen ? D3D_DRIVER_TYPE_UNKNOWN : D3D_DRIVER_TYPE_HARDWARE, nullptr, 0,
                levels, 2, D3D11_SDK_VERSION, &_device, nullptr, &_context);
            if (chosen) chosen->Release();
            if (FAILED(hr))
            {
                _failed = true;
                Say("XrShift: could not make a graphics device for the picture.\n");
                return false;
            }
            D3D11_QUERY_DESC q = { D3D11_QUERY_EVENT, 0 };
            _device->CreateQuery(&q, &_done);
            Say(chosen ? "XrShift: picture device made on XrShift's graphics card.\n" : "XrShift: picture device made on the default graphics card.\n");
            return _done != nullptr;
        }

        bool Block()
        {
            if (_block) return true;
            _mapping = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, L"Local\\XrShift.VrFrame");
            if (!_mapping) return false;
            _block = static_cast<SharedFrame *>(MapViewOfFile(_mapping, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, sizeof(SharedFrame)));
            if (!_block) { CloseHandle(_mapping); _mapping = nullptr; return false; }
            return true;
        }

        ID3D11Texture2D *Source(HANDLE handle)
        {
            if (!handle) return nullptr;
            for (int i = 0; i < _sourceCount; i++)
                if (_sources[i].handle == handle) return _sources[i].texture;
            if (_sourceCount == 8) // SteamVR made new back buffers: let the old ones go
            {
                for (int i = 0; i < _sourceCount; i++) _sources[i].texture->Release();
                _sourceCount = 0;
            }
            ID3D11Texture2D *texture = nullptr;
            if (FAILED(_device->OpenSharedResource(handle, __uuidof(ID3D11Texture2D), reinterpret_cast<void **>(&texture))) || !texture)
            {
                if (!_saidOpenFailed) { _saidOpenFailed = true; Say("XrShift: could not open SteamVR's frame (another graphics card?).\n"); }
                return nullptr;
            }
            _sources[_sourceCount++] = { handle, texture };
            return texture;
        }

        bool Ring(const D3D11_TEXTURE2D_DESC &d)
        {
            if (_ring[0] && d.Width == _desc.Width && d.Height == _desc.Height && d.Format == _sourceFormat) return true;
            DXGI_FORMAT typeless, view;
            if (!Family(d.Format, typeless, view) || d.SampleDesc.Count != 1)
            {
                if (!_saidFormat) { _saidFormat = true; Say("XrShift: SteamVR's frames are in a format XrShift cannot show.\n"); }
                return false;
            }
            for (auto &t : _ring) if (t) { t->Release(); t = nullptr; }
            _desc = {};
            _desc.Width = d.Width;
            _desc.Height = d.Height;
            _desc.MipLevels = 1;
            _desc.ArraySize = 1;
            _desc.Format = typeless;
            _desc.SampleDesc.Count = 1;
            _desc.Usage = D3D11_USAGE_DEFAULT;
            _desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
            _desc.MiscFlags = D3D11_RESOURCE_MISC_SHARED;
            LONGLONG handles[3] = {};
            for (int i = 0; i < 3; i++)
            {
                IDXGIResource *resource = nullptr;
                HANDLE shared = nullptr;
                if (FAILED(_device->CreateTexture2D(&_desc, nullptr, &_ring[i])) ||
                    FAILED(_ring[i]->QueryInterface(__uuidof(IDXGIResource), reinterpret_cast<void **>(&resource))) ||
                    FAILED(resource->GetSharedHandle(&shared)))
                {
                    if (resource) resource->Release();
                    for (auto &t : _ring) if (t) { t->Release(); t = nullptr; }
                    Say("XrShift: could not make the textures shared with XrShift.\n");
                    return false;
                }
                resource->Release();
                handles[i] = LONGLONG(reinterpret_cast<uintptr_t>(shared));
            }
            _sourceFormat = d.Format;
            _latest = -1;
            _block->sequence++;
            MemoryBarrier();
            _block->magic = FrameMagic;
            _block->width = LONG(d.Width);
            _block->height = LONG(d.Height);
            _block->viewFormat = LONG(view);
            _block->latest = -1;
            for (int i = 0; i < 3; i++) _block->handles[i] = handles[i];
            _block->generation++;
            MemoryBarrier();
            _block->sequence++;
            char text[160];
            sprintf_s(text, "XrShift: sharing frames of %ux%u (format %d) with XrShift.\n", d.Width, d.Height, int(d.Format));
            Say(text);
            return true;
        }

        void Close()
        {
            for (int i = 0; i < _sourceCount; i++) _sources[i].texture->Release();
            _sourceCount = 0;
            for (auto &t : _ring) if (t) { t->Release(); t = nullptr; }
            if (_done) { _done->Release(); _done = nullptr; }
            if (_context) { _context->Release(); _context = nullptr; }
            if (_device) { _device->Release(); _device = nullptr; }
            if (_block) { UnmapViewOfFile(_block); _block = nullptr; }
            if (_mapping) { CloseHandle(_mapping); _mapping = nullptr; }
        }

        struct Opened { HANDLE handle; ID3D11Texture2D *texture; };
        unsigned long long _luid = 0;
        double _period = 1.0 / 60.0;
        LARGE_INTEGER _frequency{}, _start{};
        uint64_t _lastCounter = 0;
        ID3D11Device *_device = nullptr;
        ID3D11DeviceContext *_context = nullptr;
        ID3D11Query *_done = nullptr;
        bool _failed = false, _saidFirst = false, _saidOpenFailed = false, _saidFormat = false, _saidLock = false;
        HANDLE _mapping = nullptr;
        SharedFrame *_block = nullptr;
        Opened _sources[8] = {};
        int _sourceCount = 0;
        ID3D11Texture2D *_ring[3] = {};
        D3D11_TEXTURE2D_DESC _desc{};
        DXGI_FORMAT _sourceFormat = DXGI_FORMAT_UNKNOWN;
        int _latest = -1, _pending = -1;
        uint64_t _pendingFrame = 0;
    };

    // ---- the headset ------------------------------------------------------------------------------------

    // The play area SteamVR is given (see Glasses::Activate). The universe id matches Prop_CurrentUniverseId (0x58525348).
    const char *const kChaperone = R"({"jsonid":"chaperone_info","version":5,"universes":[{"universeID":"1481790280",
"play_area":[2.0,2.0],
"collision_bounds":[[[-1,0,-1],[-1,2.4,-1],[-1,2.4,1],[-1,0,1]],[[-1,0,1],[-1,2.4,1],[1,2.4,1],[1,0,1]],[[1,0,1],[1,2.4,1],[1,2.4,-1],[1,0,-1]],[[1,0,-1],[1,2.4,-1],[-1,2.4,-1],[-1,0,-1]]],
"seated":{"translation":[0,0,0],"yaw":0},
"standing":{"translation":[0,1.25,0],"yaw":0}}]})";

    class Glasses : public ITrackedDeviceServerDriver, public IVRDisplayComponent, public IVRVirtualDisplay
    {
    public:
        explicit Glasses(const Settings &s) : _s(s) { _picture.Init(s.luid, s.hz); }

        EVRInitError Activate(uint32_t id) override
        {
            _id = id;
            PropertyContainerHandle_t p = VRProperties()->TrackedDeviceToPropertyContainer(id);
            VRProperties()->SetStringProperty(p, Prop_ModelNumber_String, "XrShift glasses");
            VRProperties()->SetStringProperty(p, Prop_ManufacturerName_String, "XrShift");
            VRProperties()->SetStringProperty(p, Prop_TrackingSystemName_String, "xrshift");
            VRProperties()->SetFloatProperty(p, Prop_UserIpdMeters_Float, 0.063f);
            VRProperties()->SetFloatProperty(p, Prop_UserHeadToEyeDepthMeters_Float, 0.f);
            VRProperties()->SetFloatProperty(p, Prop_DisplayFrequency_Float, _s.hz);
            VRProperties()->SetFloatProperty(p, Prop_SecondsFromVsyncToPhotons_Float, 0.008f);
            VRProperties()->SetUint64Property(p, Prop_CurrentUniverseId_Uint64, 0x58525348ull);
            VRProperties()->SetBoolProperty(p, Prop_IsOnDesktop_Bool, !_s.picture);
            VRProperties()->SetBoolProperty(p, Prop_DisplayDebugMode_Bool, false);
            VRProperties()->SetBoolProperty(p, Prop_HasDisplayComponent_Bool, true);
            VRProperties()->SetBoolProperty(p, Prop_HasVirtualDisplayComponent_Bool, _s.picture);
            // The game and SteamVR draw on the card XrShift uses, so the frames can be shared without a copy between cards.
            if (_s.picture && _s.luid != 0) VRProperties()->SetUint64Property(p, Prop_GraphicsAdapterLuid_Uint64, _s.luid);
            Say(_s.picture ? "XrShift: VR picture goes through XrShift.\n" : "XrShift: VR picture in SteamVR's own window on the glasses.\n");
            // The glasses follow head turns only: nobody walks about. So SteamVR gets a play area from the driver
            // itself (2 m square around you, eyes 1.25 m up, seated or standing), and its boundary is never drawn.
            // Without this it asks for Room Setup and then warns that you are outside the play area.
            VRProperties()->SetStringProperty(p, Prop_DriverProvidedChaperoneJson_String, kChaperone);
            VRProperties()->SetBoolProperty(p, Prop_DriverProvidedChaperoneVisibility_Bool, false);
            return VRInitError_None;
        }

        void Deactivate() override { _id = k_unTrackedDeviceIndexInvalid; }
        void EnterStandby() override {}
        void DebugRequest(const char *, char *response, uint32_t size) override { if (size) response[0] = 0; }

        void *GetComponent(const char *name) override
        {
            if (std::strcmp(name, IVRDisplayComponent_Version) == 0) return static_cast<IVRDisplayComponent *>(this);
            if (_s.picture && std::strcmp(name, IVRVirtualDisplay_Version) == 0) return static_cast<IVRVirtualDisplay *>(this);
            return nullptr;
        }

        DriverPose_t GetPose() override
        {
            DriverPose_t pose{};
            pose.qWorldFromDriverRotation.w = 1;
            pose.qDriverFromHeadRotation.w = 1;
            pose.qRotation.w = 1;
            pose.vecPosition[1] = 0; // seated: the head stays where the game puts it
            pose.deviceIsConnected = true;

            HmdQuaternion_t q;
            LONGLONG written = 0;
            if (_reader.Read(q, written))
            {
                LARGE_INTEGER now, frequency;
                QueryPerformanceCounter(&now);
                QueryPerformanceFrequency(&frequency);
                double age = double(now.QuadPart - written) / double(frequency.QuadPart);
                pose.qRotation = q;
                pose.poseIsValid = age < 0.5; // XrShift stopped publishing: say so rather than freeze
                pose.result = pose.poseIsValid ? TrackingResult_Running_OK : TrackingResult_Running_OutOfRange;
            }
            else
            {
                pose.poseIsValid = false;
                pose.result = TrackingResult_Uninitialized;
            }
            return pose;
        }

        void RunFrame()
        {
            if (_id != k_unTrackedDeviceIndexInvalid)
            {
                DriverPose_t pose = GetPose();
                VRServerDriverHost()->TrackedDevicePoseUpdated(_id, pose, sizeof(DriverPose_t));
            }
        }

        // ---- the display: a window on the glasses' part of the desktop ----

        void GetWindowBounds(int32_t *x, int32_t *y, uint32_t *w, uint32_t *h) override
        {
            *x = _s.picture ? 0 : _s.x; *y = _s.picture ? 0 : _s.y; *w = uint32_t(_s.width); *h = uint32_t(_s.height);
        }
        bool IsDisplayOnDesktop() override { return !_s.picture; }
        bool IsDisplayRealDisplay() override { return !_s.picture; }

        // ---- the virtual display: SteamVR's finished frames, for XrShift ----

        void Present(const PresentInfo_t *info, uint32_t) override { _picture.Present(info); }
        void WaitForPresent() override { _picture.WaitForPresent(); }
        bool GetTimeSinceLastVsync(float *since, uint64_t *counter) override { return _picture.TimeSinceVsync(since, counter); }

        void GetRecommendedRenderTargetSize(uint32_t *w, uint32_t *h) override
        {
            // The eye's own pixels: the glasses' optics need no correction, so drawing larger only costs speed.
            *w = uint32_t(EyeWidth());
            *h = uint32_t(_s.height);
        }

        void GetEyeOutputViewport(EVREye eye, uint32_t *x, uint32_t *y, uint32_t *w, uint32_t *h) override
        {
            *y = 0;
            *h = uint32_t(_s.height);
            *w = uint32_t(EyeWidth());
            *x = (_s.stereo && eye == Eye_Right) ? uint32_t(EyeWidth()) : 0;
            if (!_s.stereo) *w = uint32_t(_s.width); // flat picture: both eyes see the same, whole width
        }

        void GetProjectionRaw(EVREye, float *left, float *right, float *top, float *bottom) override
        {
            float tanX = std::tan(_s.fovDeg * 0.5f * 3.14159265f / 180.f);
            float tanY = tanX * float(_s.height) / float(EyeWidth());
            *left = -tanX; *right = tanX;
            *top = -tanY; *bottom = tanY;
        }

        DistortionCoordinates_t ComputeDistortion(EVREye, float u, float v) override
        {
            // The glasses' optics need no correction from the PC.
            DistortionCoordinates_t c{};
            c.rfRed[0] = c.rfGreen[0] = c.rfBlue[0] = u;
            c.rfRed[1] = c.rfGreen[1] = c.rfBlue[1] = v;
            return c;
        }

        bool ComputeInverseDistortion(HmdVector2_t *result, EVREye, uint32_t, float u, float v) override
        {
            result->v[0] = u;
            result->v[1] = v;
            return true;
        }

    private:
        float EyeWidth() const { return _s.stereo ? _s.width / 2.f : float(_s.width); }

        Settings _s;
        uint32_t _id = k_unTrackedDeviceIndexInvalid;
        PoseReader _reader;
        PictureOut _picture;
    };

    // ---- the provider SteamVR loads -----------------------------------------------------------------

    class Provider : public IServerTrackedDeviceProvider
    {
    public:
        EVRInitError Init(IVRDriverContext *context) override
        {
            VR_INIT_SERVER_DRIVER_CONTEXT(context);
            _glasses = new Glasses(ReadSettings());
            VRServerDriverHost()->TrackedDeviceAdded("XRSHIFT-GLASSES", TrackedDeviceClass_HMD, _glasses);
            return VRInitError_None;
        }

        void Cleanup() override
        {
            delete _glasses;
            _glasses = nullptr;
            VR_CLEANUP_SERVER_DRIVER_CONTEXT();
        }

        const char *const *GetInterfaceVersions() override { return k_InterfaceVersions; }
        void RunFrame() override { if (_glasses) _glasses->RunFrame(); }
        bool ShouldBlockStandbyMode() override { return false; }
        void EnterStandby() override {}
        void LeaveStandby() override {}

    private:
        Glasses *_glasses = nullptr;
    };

    Provider g_provider;
}

extern "C" __declspec(dllexport) void *HmdDriverFactory(const char *interfaceName, int *returnCode)
{
    if (std::strcmp(interfaceName, IServerTrackedDeviceProvider_Version) == 0) return &g_provider;
    if (returnCode) *returnCode = VRInitError_Init_InterfaceNotFound;
    return nullptr;
}
