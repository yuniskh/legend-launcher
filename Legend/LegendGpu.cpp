// Build in an x64 MSVC console with the Windows SDK. Add these SDK include
// directories to INCLUDE: NVIDIA Streamline 2.14.16 include, and AMD FidelityFX
// Kits/api/include and Kits/framegeneration/include in their original hierarchy.
// cl /nologo /std:c++17 /EHsc /O2 /MT /DLEGEND_STREAMLINE /DLEGEND_FIDELITYFX LegendGpu.cpp d3d12.lib dxgi.lib user32.lib
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <d3d12.h>
#include <dxgi1_6.h>
#include <wrl/client.h>
#include <cstdio>
#include <string>
#ifdef LEGEND_STREAMLINE
#include "sl.h"
#include "sl_dlss_g.h"
#endif
#ifdef LEGEND_FIDELITYFX
#include "ffx_framegeneration.h"
#include "dx12/ffx_api_framegeneration_dx12.h"
#endif

using Microsoft::WRL::ComPtr;

struct ProbeWindow {
    HWND window = CreateWindowExW(0, L"STATIC", L"Legend GPU probe", WS_POPUP, 0, 0, 1920, 1080,
                                  nullptr, nullptr, GetModuleHandleW(nullptr), nullptr);
    ~ProbeWindow() { if (window) DestroyWindow(window); }
};

static DXGI_SWAP_CHAIN_DESC1 ProbeChainDescription() {
    DXGI_SWAP_CHAIN_DESC1 desc{};
    desc.Width = 1920; desc.Height = 1080; desc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.SampleDesc.Count = 1; desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 3; desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    return desc;
}

static void WriteJsonString(const wchar_t* s) {
    std::putchar('"');
    for (; *s; ++s) {
        if (*s == '"' || *s == '\\') std::putchar('\\');
        if (*s < 32 || *s > 126) std::printf("\\u%04x", static_cast<unsigned>(*s));
        else std::putchar(static_cast<int>(*s));
    }
    std::putchar('"');
}

#ifdef LEGEND_STREAMLINE
// Use Legend's public project identifier and the renderer's device and hooking modes.
// Only query capabilities. There is no present loop, simulated input or game load.
static unsigned MaxGenerated(const wchar_t* dir, ID3D12Device* device, IDXGIFactory4* factory,
                             std::wstring& reason) {
    const auto path = std::wstring(dir) + L"\\sl.interposer.dll";
    HMODULE mod = LoadLibraryExW(path.c_str(), nullptr,
        LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
    if (!mod) { reason = L"Streamline interposer could not be loaded."; return 0; }
    const auto init = reinterpret_cast<decltype(&slInit)>(GetProcAddress(mod, "slInit"));
    const auto shutdown = reinterpret_cast<decltype(&slShutdown)>(GetProcAddress(mod, "slShutdown"));
    const auto setDevice = reinterpret_cast<decltype(&slSetD3DDevice)>(GetProcAddress(mod, "slSetD3DDevice"));
    const auto supported = reinterpret_cast<decltype(&slIsFeatureSupported)>(GetProcAddress(mod, "slIsFeatureSupported"));
    const auto getFeature = reinterpret_cast<decltype(&slGetFeatureFunction)>(GetProcAddress(mod, "slGetFeatureFunction"));
    const auto upgrade = reinterpret_cast<decltype(&slUpgradeInterface)>(GetProcAddress(mod, "slUpgradeInterface"));
    if (!init || !shutdown || !setDevice || !supported || !getFeature || !upgrade) {
        reason = L"The installed Streamline ABI is missing a required export."; return 0;
    }
    sl::Preferences prefs{};
    const sl::Feature features[] = {sl::kFeatureDLSS_G, sl::kFeatureReflex, sl::kFeaturePCL};
    prefs.featuresToLoad = features; prefs.numFeaturesToLoad = 3;
    prefs.pathsToPlugins = &dir; prefs.numPathsToPlugins = 1;
    prefs.renderAPI = sl::RenderAPI::eD3D12;
    prefs.flags = sl::PreferenceFlags::eDisableCLStateTracking | sl::PreferenceFlags::eUseManualHooking
                  | sl::PreferenceFlags::eUseFrameBasedResourceTagging;
    prefs.projectId = "916758a1-fd93-46e2-8447-c8fb669fd5ef";
    prefs.engineVersion = "1.0";
    prefs.showConsole = false;
    prefs.logMessageCallback = [](sl::LogType, const char*) {};
    // R7 and R8 use this ABI version even when a newer interposer is installed.
    constexpr unsigned long long rendererSdkVersion = 0x0002000e0010fedcULL;
    auto r = init(prefs, rendererSdkVersion);
    auto failed = [&reason](const wchar_t* call, sl::Result result) {
        reason = std::wstring(call) + L" returned Streamline result " + std::to_wstring(static_cast<int>(result)) + L".";
        return 0u;
    };
    if (r != sl::Result::eOk) return failed(L"Initialization", r);
    struct Shutdown { decltype(shutdown) fn; ~Shutdown(){ fn(); } } scopedShutdown{shutdown};
    if ((r=setDevice(device)) != sl::Result::eOk) return failed(L"Device selection", r);
    auto luid = device->GetAdapterLuid();
    sl::AdapterInfo adapter{};
    adapter.deviceLUID = reinterpret_cast<uint8_t*>(&luid);
    adapter.deviceLUIDSizeInBytes = sizeof(luid);
    if ((r=supported(sl::kFeatureDLSS_G, adapter)) != sl::Result::eOk) return failed(L"DLSS-G adapter query", r);
    if ((r=supported(sl::kFeatureReflex, adapter)) != sl::Result::eOk) return failed(L"Reflex adapter query", r);
    void* stateFn = nullptr;
    if ((r=getFeature(sl::kFeatureDLSS_G, "slDLSSGGetState", stateFn)) != sl::Result::eOk || !stateFn)
        return failed(L"DLSS-G status lookup", r);
    ComPtr<IDXGIFactory4> proxy = factory;
    if ((r=upgrade(reinterpret_cast<void**>(proxy.GetAddressOf()))) != sl::Result::eOk)
        return failed(L"DXGI proxy", r);
    D3D12_COMMAND_QUEUE_DESC queueDesc{};
    ComPtr<ID3D12CommandQueue> queue;
    if (FAILED(device->CreateCommandQueue(&queueDesc, IID_PPV_ARGS(&queue)))) {
        reason = L"Could not create a graphics queue for the capability check."; return 0;
    }
    ProbeWindow window;
    auto desc = ProbeChainDescription();
    ComPtr<IDXGISwapChain1> chain;
    if (!window.window || FAILED(proxy->CreateSwapChainForHwnd(queue.Get(), window.window, &desc, nullptr, nullptr, &chain))) {
        reason = L"Streamline could not create a test swap chain on this adapter."; return 0;
    }
    const sl::ViewportHandle viewport(0);
    sl::DLSSGState state{};
    const auto getState = reinterpret_cast<PFun_slDLSSGGetState*>(stateFn);
    if ((r=getState(viewport, state, nullptr)) != sl::Result::eOk) return failed(L"DLSS-G multiplier query", r);
    if (!state.numFramesToGenerateMax) reason = L"The driver reported zero supported generated frames.";
    return state.numFramesToGenerateMax;
}
#endif

#ifdef LEGEND_FIDELITYFX
static bool FidelityFxReady(const wchar_t* dir, ID3D12Device* device, IDXGIFactory4* factory, std::wstring& reason) {
    const std::wstring base = std::wstring(dir) + L"\\";
    const auto load = [&](const wchar_t* leaf) {
        return LoadLibraryExW((base + leaf).c_str(), nullptr,
                              LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
    };
    HMODULE loader = nullptr;
    if (GetFileAttributesW((base + L"amd_fidelityfx_loader_dx12.dll").c_str()) != INVALID_FILE_ATTRIBUTES) {
        if (load(L"amd_fidelityfx_framegeneration_dx12.dll")) loader = load(L"amd_fidelityfx_loader_dx12.dll");
    } else {
        loader = load(L"amd_fidelityfx_dx12.dll");
    }
    if (!loader) { reason=L"Could not load the AMD FidelityFX runtime."; return false; }
    const auto create = reinterpret_cast<PfnFfxCreateContext>(GetProcAddress(loader,"ffxCreateContext"));
    const auto destroy = reinterpret_cast<PfnFfxDestroyContext>(GetProcAddress(loader,"ffxDestroyContext"));
    if (!create || !destroy) { reason=L"AMD FidelityFX context functions are unavailable."; return false; }
    D3D12_COMMAND_QUEUE_DESC qd{};
    ComPtr<ID3D12CommandQueue> queue;
    if (FAILED(device->CreateCommandQueue(&qd,IID_PPV_ARGS(&queue)))) {
        reason=L"Could not create the graphics queue."; return false;
    }
    ProbeWindow window;
    auto desc = ProbeChainDescription();
    ComPtr<IDXGISwapChain4> chain;
    ffxCreateContextDescFrameGenerationSwapChainVersionDX12 sv{};
    sv.header.type = FFX_API_CREATE_CONTEXT_DESC_TYPE_FRAMEGENERATIONSWAPCHAIN_VERSION_DX12;
    sv.version = FFX_FRAMEGENERATION_SWAPCHAIN_DX12_MAKE_VERSION(3,1,6); // renderer ABI
    ffxCreateContextDescFrameGenerationSwapChainForHwndDX12 swap{};
    swap.header = {FFX_API_CREATE_CONTEXT_DESC_TYPE_FRAMEGENERATIONSWAPCHAIN_FOR_HWND_DX12, &sv.header};
    swap.swapchain=chain.GetAddressOf(); swap.hwnd=window.window; swap.desc=&desc;
    swap.dxgiFactory=factory; swap.gameQueue=queue.Get();
    ffxContext swapContext{};
    auto rc = create(&swapContext,&swap.header,nullptr);
    if (rc || !chain) { reason = L"AMD FidelityFX swap chain refused (code " + std::to_wstring(rc) + L")."; return false; }
    ffxCreateContextDescFrameGenerationVersion fv{};
    fv.header.type=FFX_API_CREATE_CONTEXT_DESC_TYPE_FRAMEGENERATION_VERSION;
    fv.version=FFX_FRAMEGENERATION_MAKE_VERSION(4,0,0); // renderer ABI
    ffxCreateBackendDX12Desc backend{};
    backend.header={FFX_API_CREATE_CONTEXT_DESC_TYPE_BACKEND_DX12,&fv.header}; backend.device=device;
    ffxCreateContextDescFrameGeneration fg{};
    fg.header={FFX_API_CREATE_CONTEXT_DESC_TYPE_FRAMEGENERATION,&backend.header};
    fg.flags=FFX_FRAMEGENERATION_ENABLE_DEPTH_INVERTED;
    fg.displaySize={desc.Width,desc.Height}; fg.maxRenderSize=fg.displaySize;
    fg.backBufferFormat=ffxApiGetSurfaceFormatDX12(desc.Format);
    ffxContext frameContext{};
    rc = create(&frameContext,&fg.header,nullptr);
    const bool ready = rc == 0 && frameContext;
    if (!ready) reason=L"AMD FidelityFX frame-generation context refused (code " + std::to_wstring(rc) + L").";
    if (frameContext) destroy(&frameContext,nullptr);
    chain.Reset();
    destroy(&swapContext,nullptr);
    return ready;
}
#endif

int wmain(int argc, wchar_t** argv) {
    const bool slMode = argc == 3 && wcscmp(argv[1], L"--streamline") == 0;
    const bool fsrMode = argc == 3 && wcscmp(argv[1], L"--fidelityfx") == 0;
    if (argc != 1 && !slMode && !fsrMode) return 2;
    ComPtr<ID3D12Device> device;
    ComPtr<IDXGIFactory4> factory;
    ComPtr<IDXGIAdapter1> adapter;
    DXGI_ADAPTER_DESC1 desc{};
    if (FAILED(D3D12CreateDevice(nullptr, D3D_FEATURE_LEVEL_12_0, IID_PPV_ARGS(&device))) ||
        FAILED(CreateDXGIFactory2(0, IID_PPV_ARGS(&factory))) ||
        FAILED(factory->EnumAdapterByLuid(device->GetAdapterLuid(), IID_PPV_ARGS(&adapter))) ||
        FAILED(adapter->GetDesc1(&desc))) {
        std::puts("{\"Error\":\"Windows could not open the default Direct3D 12 feature level 12.0 adapter.\"}");
        return 0;
    }
    D3D12_FEATURE_DATA_SHADER_MODEL sm{D3D_SHADER_MODEL_6_6};
    const bool shader = SUCCEEDED(device->CheckFeatureSupport(D3D12_FEATURE_SHADER_MODEL, &sm, sizeof(sm))) &&
                        sm.HighestShaderModel >= D3D_SHADER_MODEL_6_6;
    D3D12_FEATURE_DATA_D3D12_OPTIONS7 tier7{};
    const bool mesh = SUCCEEDED(device->CheckFeatureSupport(D3D12_FEATURE_D3D12_OPTIONS7, &tier7, sizeof(tier7))) &&
                      tier7.MeshShaderTier != D3D12_MESH_SHADER_TIER_NOT_SUPPORTED;
    D3D12_FEATURE_DATA_D3D12_OPTIONS5 tier5{};
    const bool ray = SUCCEEDED(device->CheckFeatureSupport(D3D12_FEATURE_D3D12_OPTIONS5, &tier5, sizeof(tier5))) &&
                     tier5.RaytracingTier >= D3D12_RAYTRACING_TIER_1_1;
    const auto boolean=[](bool v) { return v ? "true" : "false"; };
    unsigned maxGenerated=0;
    bool fsrReady=false;
    std::wstring reason;
    if (slMode) {
#ifdef LEGEND_STREAMLINE
        maxGenerated=MaxGenerated(argv[2], device.Get(), factory.Get(), reason);
#else
        reason=L"This build of the GPU probe has no Streamline support.";
#endif
    }
    if (fsrMode) {
#ifdef LEGEND_FIDELITYFX
        fsrReady = FidelityFxReady(argv[2], device.Get(), factory.Get(), reason);
#else
        reason = L"This build of the GPU probe has no FidelityFX support.";
#endif
    }
    std::printf("{\"Name\":"); WriteJsonString(desc.Description);
    std::printf(",\"VendorId\":%u,\"DeviceId\":%u,\"DedicatedMiB\":%llu,\"Software\":%s,"
                "\"Shader66\":%s,\"MeshShaders\":%s,\"RayTracing\":%s,\"MaxGenerated\":%u,\"FsrReady\":%s,\"FrameGenReason\":",
                desc.VendorId, desc.DeviceId, static_cast<unsigned long long>(desc.DedicatedVideoMemory >> 20),
                boolean(desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE), boolean(shader), boolean(mesh), boolean(ray), maxGenerated, boolean(fsrReady));
    WriteJsonString(reason.c_str()); std::puts("}");
    return 0;
}
